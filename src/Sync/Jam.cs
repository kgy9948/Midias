// MusiConnect: 여러 기기에서 같은 음악을 같은 순간에.
//  share 방식 : 주인의 소리(앱 하나 · 전체 · 음악 파일)를 모두에게 보냄. 시간줄 0번 = C0, 모두에게 들리는 시각 = C0 + 버퍼
//  own 방식   : 각자 자기 앱 · 자기 계정으로 같은 곡을 열고 위치만 맞춤 (덜 정확함)
// 메시지는 모두 이미 암호화된 기기 연결로, 소리는 UDP 로 (Stream.cs). 손님은 초대 링크의 토큰으로 이 세션에만 들어옴
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using Midias.Audio;
using NowKit;
using J = System.Collections.Generic.Dictionary<string, object>;

namespace Midias.Sync
{
    public sealed class Member
    {
        public string Id, Name, Kind; public bool Guest, Me; public string State = "wait";   // wait · on · no · gone
        public int Vol = 100; public bool Mute; public double OffsetMs; public double Err, Rtt = -1, Buf, Lat; public long Lost, Jumps; public bool Playing; public string Note; public long At;
        public string Out; public double? Left; internal double? LastE; internal double Moved; internal int Mk = -1; public bool CanDj;       // 소리 내는 장치 "종류|이름" · 마지막으로 잰 남은 차이(ms) · 보정을 옮기고 있는 동안(이때 잰 값은 버림) · 표시 소리 번호
        internal Link Link; internal Receiver Rx; internal bool Fell;      // Fell: 스스로 나간 것이 아니라 연결이 끊겨 빠짐
        public J ToJson() => MiniJson.O("id", Id, "name", Name, "kind", Kind, "guest", Guest, "state", State, "vol", Vol, "mute", Mute, "offset", Math.Round(OffsetMs, 1), "err", Math.Round(Err, 2), "rtt", Math.Round(Rtt, 1), "buf", Math.Round(Buf), "lost", Lost, "lat", Math.Round(Lat, 1), "playing", Playing, "note", Note, "left", Left == null ? (object)null : Math.Round(Left.Value, 2));
        public static Member From(object j) => new Member { Id = Track.S(j, "id", 60), Name = Track.S(j, "name", 60), Kind = Track.S(j, "kind", 12), Guest = MiniJson.Bool(j, false, "guest"), State = Track.S(j, "state", 8), Vol = (int)MiniJson.Num(j, 100, "vol"), Mute = MiniJson.Bool(j, false, "mute"), OffsetMs = MiniJson.Num(j, 0, "offset"), Err = MiniJson.Num(j, 0, "err"), Rtt = MiniJson.Num(j, -1, "rtt"), Buf = MiniJson.Num(j, 0, "buf"), Lost = (long)MiniJson.Num(j, 0, "lost"), Lat = MiniJson.Num(j, 0, "lat"), Playing = MiniJson.Bool(j, false, "playing"), Note = MiniJson.Str(j, "note"), Left = MiniJson.Get(j, "left") == null ? (double?)null : MiniJson.Num(j, 0, "left") };
    }
    public sealed class Suggestion { public string Id, By, Text, Link; public J ToJson() => MiniJson.O("id", Id, "by", By, "text", Text, "link", Link); }

    public sealed class JamSource
    {
        public string Kind = "system";      // system · app · files · tone(시험)
        public string Exe, Title;           // app 일 때
        public string Label => Kind == "app" ? Title ?? Exe : Kind;
    }

    /// <summary>내가 주인인 세션</summary>
    public sealed class JamHost : IDisposable
    {
        public const int MaxMembers = 8;
        public readonly string Sid = Cr.Hex(Cr.Rand(6)); public string Name; public readonly string Mode; public readonly JamSource Source; public readonly byte[] Token = Cr.Rand(16);
        public int BufMs { get; private set; } public Codec Codec { get; } public bool Suggest = true, WebOk, PlayHere = true; public string Error; public readonly DateTime Since = DateTime.Now;
        readonly Node _node; readonly Net _net; readonly object _lock = new object(); readonly List<Member> _m = new List<Member>(); public readonly List<Suggestion> Suggestions = new List<Suggestion>();
        public readonly Ring Ring = new Ring(); readonly StreamHost _sh; public readonly double C0; long _front; volatile bool _stop; Thread _t; Capture _cap; CaptureLock _cl; readonly object _clock = new object(); Devices.Duck _duck; volatile float _gain = 1; public FilePlayer Files; public Speaker Speaker; readonly Mono.Fine _fine;
        public Func<Play> Follow;            // own 방식 · 곡 정보: 지금 따라가는 재생
        public event Action Changed; public Action<J, byte[]> Tap;
        double T0 => C0 + BufMs * 1e6;

        // ── 방장: 주인이 한 사람에게 재생 조작과 신청 곡을 맡김. 이 세션 안에서만이고, 주인은 언제든 되찾을 수 있음 ──
        public string Dj { get; private set; } public Func<string, object, Task<string>> Control;
        public bool SetDj(string id) { if (id != null) { var m = Get(id); if (m == null || m.Me || m.State != "on" || !m.CanDj) return false; } if (Dj == id) return true; Dj = id; SendInfo(); Changed?.Invoke(); return true; }
        void Ctl(Member m, J j)
        {
            string c = Track.S(j, "c", 10); var l = m.Link; void Res(string err) => l?.Send(MiniJson.O("t", "mc.ctlr", "sid", Sid, "c", c, "err", err));
            if (m.Id != Dj) { Res("dj"); return; } if (c == "back") { SetDj(null); return; } if (c == "drop") { DropSuggestion(MiniJson.Str(j, "v")); return; } if (Control == null || !new[] { "play", "pause", "next", "prev", "seek", "ask" }.Contains(c)) { Res("no"); return; }
            var v = MiniJson.Get(j, "v"); Task.Run(async () => { string e; try { e = await Control(c, v); } catch (Exception ex) { Kit.Log("방장 조작 오류: " + ex.Message); e = "failed"; } Res(e); });
        }

        public JamHost(Node node, string mode, JamSource src, Codec codec, int bufMs, bool playHere, string deviceId, double myOffset, int myVol)
        {
            _node = node; Mode = mode; Source = src; Codec = codec; BufMs = Math.Max(100, Math.Min(2000, bufMs)); PlayHere = playHere; Name = node.Me.Name; C0 = Mono.Now;
            _m.Add(new Member { Id = node.Me.Id, Name = node.Me.Name, Kind = "pc", Me = true, State = "on", OffsetMs = myOffset, Vol = myVol });
            if (mode != "share") { _t = new Thread(OwnLoop) { IsBackground = true, Name = "mn-own" }; _t.Start(); return; }
            _fine = new Mono.Fine(); _net = new Net(node.Udp); _sh = new StreamHost(_net, codec, Ring);
            if (src.Kind == "files") Files = new FilePlayer();
            else if (src.Kind == "system" || src.Kind == "app")
            {
                _cl = new CaptureLock(48000);
                if (Com.ProcessLoopbackOk) { _duck = new Devices.Duck(src.Kind == "app" ? src.Exe : null); _gain = 1 / Devices.Duck.Level; } else { PlayHere = false; Error = "old-windows"; }
                _cap = new Capture(src.Kind == "app" ? CapKind.App : CapKind.System, () => Devices.RootPid(src.Exe), Got, () => { lock (_clock) _cl.Gap(); });
            }
            _speakerDevice = deviceId; if (PlayHere) StartSpeaker();
            _t = new Thread(Loop) { IsBackground = true, Name = "mn-jam", Priority = ThreadPriority.Highest }; _t.Start();
        }
        readonly string _speakerDevice;
        void StartSpeaker() { var me = Me; Speaker = new Speaker(Ring, x => x, () => true, T0, _speakerDevice) { OffsetMs = me.OffsetMs, Volume = me.Vol }; Speaker.Start(); }
        public Member Me => _m[0]; public List<Member> Members { get { lock (_lock) return _m.ToList(); } }
        public Member Get(string id) { lock (_lock) return _m.FirstOrDefault(x => x.Id == id); }
        public long PlayIndex => (long)((Mono.Now - T0) * 48e-6);
        public long Bytes => _sh?.Bytes ?? 0;

        // 받아 온 소리: 낮춰 둔 만큼 다시 키움. 아직 안 낮춰진 앱(막 새로 켜진 것)이 섞이면 1 을 넘지 않게만 키움 → 갑자기 커지지 않음
        float _lim = 1;
        void Got(float[] s, int n, double t)
        {
            float g = _gain, p = 0; for (int i = 0; i < n * 2; i++) { float a = Math.Abs(s[i]); if (a > p) p = a; }
            float want = p * g > 1f ? 1f / (p * g) : 1f; if (want < _lim) _lim = want; else _lim += (want - _lim) * 0.02f;
            g *= _lim; if (g != 1) for (int i = 0; i < n * 2; i++) s[i] *= g;
            lock (_clock) _cl.Push(s, n, t);
        }
        void Loop()
        {
            Action<long, float[], int> put = (i, s, n) => Ring.Write(i, s, 0, n); var quiet = new float[Ring.Block * 2]; var tone = new float[Ring.Block * 2]; int nstat = 0; long nextStat = 0;
            while (!_stop)
            {
                try
                {
                    long now = (long)((Mono.Now - C0) * 48e-6);
                    if (now - _front > 48000) _front = now / Ring.Block * Ring.Block - 4800;     // 절전에서 깨어남
                    if (Files != null) { long lim = now + 4800; while (_front < lim) { Ring.Write(_front, Files.Block(_front), 0, Ring.Block); _front += Ring.Block; } }
                    else if (Source.Kind == "tone") while (_front + Ring.Block <= now) { for (int i = 0; i < Ring.Block; i++) tone[i * 2] = tone[i * 2 + 1] = TestTone(_front + i); Ring.Write(_front, tone, 0, Ring.Block); _front += Ring.Block; }
                    else
                    {
                        lock (_clock) _front = _cl.Pull(_front, C0, now, put);
                        while (now - _front > 48 * 70) { Ring.Write(_front, quiet, 0, Ring.Block); _front += Ring.Block; }   // 소리가 없는 동안은 무음으로 시간을 이어 감
                    }
                    _sh.Advance(_front);
                    if (Mono.True > nextStat) { nextStat = Mono.True + 1_000_000_000L; Stat(); if (++nstat % 2 == 0) SendInfo(); }
                }
                catch (Exception ex) { if (_stop) return; Kit.Log("MusiConnect 오류: " + ex.Message); Thread.Sleep(20); }
                Thread.Sleep(3);
            }
        }
        /// <summary>시험용 소리: 자리마다 값이 달라 두 기기의 녹음을 견줄 수 있음 (겹치지 않는 처프의 되풀이)</summary>
        public static float TestTone(long i) { double p = i % 24000, f = 400 + 60 * (i / 24000 % 7); double t = p / 48000; return (float)(0.25 * Math.Sin(2 * Math.PI * (f * t + 1500 * t * t)) * Math.Min(1, Math.Min(p, 24000 - p) / 480)); }

        void Stat()
        {
            var me = Me; if (Speaker != null) { me.Err = Speaker.ErrMs; me.Lat = Speaker.LatencyMs; me.Playing = Speaker.Peak > 1e-5; me.Jumps = Speaker.Jumps; me.Note = Speaker.Error; me.Rtt = 0; me.Buf = BufMs; OutNow(me, Speaker.Out); } else me.Playing = false;
            foreach (var m in Members) if (m.Rx?.Web != null && Mono.True - m.At > 15_000_000_000L) Drop(m.Id, "gone");
            Changed?.Invoke();
        }

        // ── 기기 넣고 빼기 ──
        public string Invite(Link l, bool ask, bool tell = true)
        {
            lock (_lock)
            {
                var m = _m.FirstOrDefault(x => x.Id == l.Id);
                if (m != null && m.State != "gone" && m.State != "no") return null;
                if (_m.Count(x => !x.Me && x.State != "gone" && x.State != "no") >= MaxMembers) return "full";
                if (m == null) _m.Add(m = new Member { Id = l.Id, Name = l.Name, Kind = l.Kind, Guest = l.Guest, OffsetMs = l.Peer?.OffsetMs ?? 0, Vol = l.Peer?.GroupVol ?? 100 }); m.Link = l; m.State = "wait"; m.Note = null; m.Fell = false;
            }
            if (tell) l.Send(MiniJson.O("t", "mc.invite", "sid", Sid, "name", Name, "mode", Mode, "ask", ask)); Changed?.Invoke(); return null;
        }
        public void Drop(string id, string state = null)
        {
            if (id == WatchMic) SetWatch(null); if (id == Dj) Dj = null;
            Member m; lock (_lock) { m = _m.FirstOrDefault(x => x.Id == id && !x.Me); if (m == null) return; if (state == null) _m.Remove(m); else m.State = state; }
            _sh?.Remove(id); m.Rx = null; if (state == null) m.Link?.Send(MiniJson.O("t", "mc.end", "sid", Sid)); SendInfo(); Changed?.Invoke();
        }
        /// <summary>브라우저로 들어온 기기</summary>
        public Member AddWeb(string id, string name, Action<long, float[]> push)
        {
            lock (_lock)
            {
                if (_sh == null || !WebOk || _m.Count(x => !x.Me && x.State != "gone" && x.State != "no") >= MaxMembers) return null;
                var m = new Member { Id = id, Name = name, Kind = "web", Guest = true, State = "on", At = Mono.True }; m.Rx = _sh.Add(id, name); m.Rx.Web = push; _m.Add(m); Changed?.Invoke(); return m;
            }
        }
        public void OnLinkDown(Link l) { var m = Get(l.Id); if (m == null || m.Link != l) return; bool was = m.State == "on" || m.State == "wait"; Drop(m.Id, "gone"); m.Fell = was && !m.Guest; }
        /// <summary>Wi-Fi 가 잠깐 끊겼던 기기가 돌아오면 다시 부름 (스스로 나간 기기는 부르지 않음)</summary>
        public void Back(Link l) { var m = Get(l.Id); if (m == null) return; if ((m.State == "on" || m.State == "wait") && m.Link != null && m.Link != l) Drop(m.Id, "gone"); else if (!m.Fell || m.State != "gone") return; m.Fell = false; Invite(l, false); }      // 끊긴 줄 알기 전에 새 연결이 먼저 오기도 함 (그대로 두면 죽은 연결에 대고 말함)

        public bool OnMessage(Link l, J j)
        {
            string t = MiniJson.Str(j, "t"); if (t == null || !t.StartsWith("mc.") || MiniJson.Str(j, "sid") != Sid) return false; var m = Get(l.Id);
            if (t == "mc.join")
            {
                if (m == null || m.State == "gone") { if (Invite(l, false, false) == "full") { l.Send(MiniJson.O("t", "mc.end", "sid", Sid, "why", "full")); return true; } m = Get(l.Id); }
                m.Link = l; m.State = "on"; m.At = Mono.True; m.Note = null; m.CanDj = (MiniJson.Arr(MiniJson.Get(j, "feat")) ?? new List<object>()).Contains("dj");
                if (_sh != null)
                {
                    m.Rx = _sh.Add(m.Id, m.Name);
                    l.Send(MiniJson.O("t", "mc.start", "sid", Sid, "name", Name, "stream", (double)_sh.Id, "key", Cr.B64(_sh.Key), "codec", Codec.Name, "slot", m.Rx.Slot, "t0", T0, "buf", BufMs, "port", _node.Port, "vol", m.Vol, "mute", m.Mute, "offset", m.OffsetMs, "master", Master));
                }
                else l.Send(MiniJson.O("t", "mc.start", "sid", Sid, "name", Name, "own", true));
                SendInfo(); if (WatchMic != null) SetWatch(WatchMic); Changed?.Invoke(); return true;
            }
            if (m == null) return true;
            switch (t)
            {
                case "mc.no": Drop(m.Id, "no"); m.Note = Track.S(j, "why", 40); break;
                case "mc.leave": Drop(m.Id, "gone"); m.Fell = false; break; case "mc.ctl": Ctl(m, j); break;
                case "mc.stat": m.At = Mono.True; m.Err = MiniJson.Num(j, 0, "err"); m.Rtt = MiniJson.Num(j, -1, "rtt"); m.Buf = MiniJson.Num(j, 0, "buf"); m.Lost = (long)MiniJson.Num(j, 0, "lost"); m.Jumps = (long)MiniJson.Num(j, 0, "jumps"); m.Lat = MiniJson.Num(j, 0, "lat"); m.Playing = MiniJson.Bool(j, false, "playing"); m.Note = MiniJson.Str(j, "note"); OutNow(m, Track.S(j, "out", 160)); break;
                case "mc.suggest": AddSuggestion(m.Name, Track.S(j, "text", 200), Links.Web(MiniJson.Str(j, "link"))); break;
                case "mc.vol": SetMember(m.Id, vol: (int)MiniJson.Num(j, m.Vol, "vol")); break;      // 그 기기에서 직접 바꾼 볼륨
                case "mc.heard": _heard?.TrySetResult(j); break;
                case "mc.adj": SetMember(m.Id, offset: m.OffsetMs + Math.Max(-50, Math.Min(50, MiniJson.Num(j, 0, "d")))); break;      // 그 기기에서 직접 누른 ±1 ms
                case "mc.mark": if (m.Id != WatchMic) break; if (MiniJson.Str(j, "err") is string we) { SetWatch(null); WatchError = we == "mic-off" || we == "mic-bg" ? we : "mic"; } else Marks(MiniJson.Num(j, 0, "from"), (MiniJson.Arr(MiniJson.Get(j, "r")) ?? new List<object>()).Select(x => MiniJson.Arr(x).Select(Convert.ToDouble).ToArray()).ToList()); break;
            }
            return true;
        }
        public void AddSuggestion(string by, string text, string link)
        {
            text = (text ?? "").Trim(); if (!Suggest || (text == "" && link == null)) return;
            lock (_lock) { if (Suggestions.Count >= 50 || Suggestions.Count(s => s.By == by) >= 10) return; Suggestions.Add(new Suggestion { Id = Cr.Hex(Cr.Rand(4)), By = by, Text = text, Link = link }); } SendInfo(); Changed?.Invoke();
        }
        public void DropSuggestion(string id) { lock (_lock) Suggestions.RemoveAll(s => s.Id == id); SendInfo(); Changed?.Invoke(); }

        // ── 볼륨 · 보정 · 버퍼 ──
        public int Master { get; private set; } = 100;
        public void SetMaster(int v) { Master = Math.Max(0, Math.Min(100, v)); if (Speaker != null) Speaker.Master = Master; foreach (var m in Members) SendSet(m); Changed?.Invoke(); }
        public void SetMember(string id, int? vol = null, bool? mute = null, double? offset = null)
        {
            var m = Get(id); if (m == null) return; if (vol != null) m.Vol = Math.Max(0, Math.Min(100, vol.Value)); if (mute != null) m.Mute = mute.Value; if (offset != null) { double o = Math.Round(Math.Max(-500, Math.Min(1500, offset.Value)), 1); m.Moved = Mono.Now + (Math.Abs(o - m.OffsetMs) > Slave.JumpMs ? 0.5e9 : Math.Abs(o - m.OffsetMs) < 0.05 ? 0 : Math.Abs(o - m.OffsetMs) * Slew + 6e9); m.OffsetMs = o; m.LastE = null; if (!m.Guest) SyncStore.Put(m.Id, m.Out, o); }
            if (m.Me) { if (Speaker != null) { Speaker.Volume = m.Vol; Speaker.Mute = m.Mute; Speaker.OffsetMs = m.OffsetMs; } if (vol != null) Kit.Set("mc.vol", m.Vol); if (offset != null) Kit.Set("mc.offset", m.OffsetMs); }
            else { SendSet(m); if (m.Link?.Peer != null) { m.Link.Peer.GroupVol = m.Vol; m.Link.Peer.OffsetMs = m.OffsetMs; _node.Save(); } }
            Changed?.Invoke();
        }
        void SendSet(Member m) => m.Link?.Send(MiniJson.O("t", "mc.set", "sid", Sid, "vol", m.Vol, "mute", m.Mute, "offset", m.OffsetMs, "master", Master));
        public void SetBuffer(int ms)
        {
            BufMs = Math.Max(100, Math.Min(2000, ms)); if (Speaker != null) Speaker.T0 = T0;
            foreach (var m in Members) m.Link?.Send(MiniJson.O("t", "mc.time", "sid", Sid, "t0", T0, "buf", BufMs)); Changed?.Invoke();
        }
        public void SetPlayHere(bool on) { if (_sh == null || on == (Speaker != null) || on && Error == "old-windows") return; PlayHere = on; if (on) { StartSpeaker(); Speaker.MarkK = Me.Mk; } else { Speaker.Dispose(); Speaker = null; } Changed?.Invoke(); }

        // ── 곡 정보 나누기 ──
        public Play NowPlay()
        {
            if (Files != null)
            {
                var it = Files.Heard(PlayIndex, out double pos, out bool play); if (it == null) return null;
                var p = new Play { Sid = "musiconnect", App = "midias", AppName = "Midias", T = it.T, Pos = pos, Playing = play, Shuffle = Files.Shuffle, Repeat = Files.Repeat, HasQueue = true }; foreach (var c in new[] { "play", "pause", "next", "prev", "seek", "shuffle", "repeat", "item" }) p.Can.Add(c); return p;
            }
            var f = Follow?.Invoke(); if (f == null) return null;
            // 소리를 나눠 듣는 동안 들리는 위치는 버퍼만큼 뒤
            return Heard(f);
        }
        /// <summary>앱이 말하는 위치 → 이 세션에서 모두에게 들리는 위치 (다른 앱의 재생이면 그대로)</summary>
        public Play Heard(Play p)
        {
            if (Mode != "share" || Files != null || Error == "old-windows" || !p.Playing || p.Sid == "musiconnect" || Source.Kind == "app" && !string.Equals(AppNames.Exe(p.App) + ".exe", Source.Exe, StringComparison.OrdinalIgnoreCase)) return p;
            var c = p.Copy(); c.Pos = Math.Max(0, p.Now - (p.Hold ? 0 : BufMs / 1000.0 * p.Rate)); c.At = Mono.Now; return c;
        }
        public J Info()
        {
            var p = NowPlay(); var j = MiniJson.O("t", "mc.info", "sid", Sid, "name", Name, "mode", Mode, "suggest", Suggest, "buf", BufMs, "master", Master, "members", Members.Where(m => m.State == "on" || m.State == "wait").Select(m => (object)m.ToJson()).ToList());
            if (p != null) j["now"] = p.ToJson(); if (Files != null) { var cur = Files.Heard(PlayIndex, out _, out _); j["queue"] = Hub.Near(Files.Items.Select(x => new QueueItem { Id = x.Id, Title = x.T.Title, Artist = x.T.Artist, Now = x == cur }).ToList()).Select(x => (object)x.ToJson()).ToList(); }
            if (Dj != null) j["dj"] = Dj; lock (_lock) j["asks"] = Suggestions.Select(s => (object)s.ToJson()).ToList(); return j;
        }
        public void SendInfo() { var j = Info(); foreach (var m in Members) if (m.State == "on") m.Link?.Send(j); Tap?.Invoke(j, null); }

        // ── own 방식 ──
        void OwnLoop()
        {
            string last = null; long next = 0; double lp = 0; long la = 0; bool lplay = false;
            while (!_stop)
            {
                try
                {
                    var p = Follow?.Invoke(); long now = Mono.True;
                    if (p != null)
                    {
                        string k = p.T.Yt ?? p.T.Spotify ?? p.T.Key; double exp = lp + (lplay ? (now - la) / 1e9 : 0); bool jump = Math.Abs(p.Now - exp) > 1.5 || p.Playing != lplay;
                        if (k != last || jump || now > next) { bool fresh = k != last; last = k; lp = p.Now; la = now; lplay = p.Playing; next = now + 4_000_000_000L; var j = MiniJson.O("t", "mc.own", "sid", Sid, "tr", p.T.ToJson(), "app", p.App, "pos", p.Now, "play", p.Playing, "fresh", fresh); foreach (var m in Members) if (m.State == "on") m.Link?.Send(j); SendInfo(); }
                    }
                    Changed?.Invoke();
                }
                catch (Exception ex) { Kit.Log("위치 맞추기 오류: " + ex.Message); }
                Thread.Sleep(500);
            }
        }

        // ── 완벽한 싱크: 기기 · 출력 장치마다의 보정 ──
        public static bool Lab => Kit.GetBool("lab.sync", false);
        public const double Slew = 1.2e9;         // 1 ms 를 옮기는 데 걸리는 시간 (빠르기를 0.1% 까지만 바꾸므로 약 1초)
        /// <summary>지금 소리 내는 장치. 바뀌면 그 장치에 기억해 둔 보정을 씀</summary>
        void OutNow(Member m, string o)
        {
            if (string.IsNullOrEmpty(o) || o == m.Out) return; m.Out = o.Length > 160 ? o.Substring(0, 160) : o; m.Left = null; m.LastE = null; m.Moved = Mono.Now + 1e9; if (!Lab) return;
            var v = SyncStore.Get(m.Id, m.Out); if (v == null && !SyncStore.Knows(m.Id) && m.OffsetMs != 0) { SyncStore.Put(m.Id, m.Out, m.OffsetMs); return; }      // 0.9.2 까지는 기기마다 하나였음 → 지금 장치의 값으로
            if (Math.Abs((v ?? 0) - m.OffsetMs) > 0.04) SetMember(m.Id, offset: v ?? 0); Room();
        }
        /// <summary>늦는 기기는 그만큼 먼저 내보내야 하므로 버퍼가 그보다 길어야 함</summary>
        void Room()
        {
            double need = Members.Where(m => m.State == "on" && m.Rx?.Web == null).Select(m => m.OffsetMs + Math.Max(20, m.Lat) + 120).DefaultIfEmpty(0).Max(); if (need > BufMs) SetBuffer((int)Math.Ceiling(need / 50) * 50);
        }

        TaskCompletionSource<J> _heard; volatile int _clicks; public volatile bool Measuring;
        /// <summary>list 의 기기들이 차례로 rounds 바퀴 '삑' 을 내고 mic 이 들음</summary>
        async Task<List<double[]>> Hear(Member mic, List<Member> list, int rounds, double start)
        {
            const double Gap = 1.0e9; int n = list.Count * rounds; double end = start + Gap * n; _heard = new TaskCompletionSource<J>();
            for (int i = 0; i < n; i++) { var m = list[i % list.Count]; if (m.Me) Speaker.AddChirp(start + i * Gap); else m.Link.Send(MiniJson.O("t", "mc.chirp", "sid", Sid, "at", start + i * Gap)); }
            if (mic.Me) { var h = await Task.Run(() => Ear.Listen(start, Gap, n, x => x)); Kit.Log("들린 때: " + string.Join(" ", h.Select(x => x[0].ToString("0.00") + "/" + x[1].ToString("0.0")))); return h; }
            mic.Link.Send(MiniJson.O("t", "mc.mic", "sid", Sid, "at", start, "gap", Gap, "n", n)); var done = await Task.WhenAny(_heard.Task, Task.Delay((int)((end - Mono.Now) / 1e6) + 9000)); if (done != _heard.Task) throw new TimeoutException();
            var j = _heard.Task.Result; if (MiniJson.Str(j, "err") is string e) throw new WireException(e == "quiet" || e == "mic-off" || e == "mic-bg" ? e : "mic"); return MiniJson.Arr(MiniJson.Get(j, "r")).Select(x => MiniJson.Arr(x).Select(Convert.ToDouble).ToArray()).ToList();
        }
        /// <summary>기기마다 세 번씩 재서 맞춘 뒤, 두 번씩 더 재서 남은 차이를 확인. 돌려주는 값 = 맞추기 전에 가장 빠른 기기보다 늦던 만큼 (못 들었으면 NaN)</summary>
        public async Task<List<KeyValuePair<Member, double>>> Calibrate(string micId)
        {
            var list = Members.Where(m => m.State == "on" && m.Rx?.Web == null && (!m.Me || Speaker != null)).ToList(); if (list.Count < 2) throw new WireException("few"); if (Measuring) throw new WireException("busy"); var mic = Get(micId) ?? throw new WireException("no-device");
            Clicks(false); Measuring = true; foreach (var m in list) if (m.Me) Speaker.Calib(true); else m.Link.Send(MiniJson.O("t", "mc.quiet", "sid", Sid, "on", true));
            try
            {
                double lead = 1200 + list.Max(m => Math.Max(0, m.OffsetMs) + Math.Max(0, m.Lat)); int n = list.Count;
                var r = Ear.Settle(await Hear(mic, list, 3, Mono.Now + lead * 1e6), n); var good = Enumerable.Range(0, n).Where(i => !double.IsNaN(r[i][0])).ToList(); if (good.Count < 2) throw new WireException("quiet");
                double min = good.Min(i => r[i][0]); var res = new List<KeyValuePair<Member, double>>(); for (int i = 0; i < n; i++) { res.Add(new KeyValuePair<Member, double>(list[i], r[i][0] - min)); list[i].Left = null; list[i].LastE = null; }
                // 가장 빨리 들린 기기를 기준으로, 늦게 들린 만큼 먼저 내보내게. 가장 작은 보정은 0
                void Apply(Func<int, double> late) { double low = good.Min(i => list[i].OffsetMs + late(i)); foreach (int i in good) SetMember(list[i].Id, offset: Math.Round(list[i].OffsetMs + late(i) - low, 1)); Room(); }
                Apply(i => r[i][0] - min); lead = 900 + good.Max(i => list[i].OffsetMs + Math.Max(0, list[i].Lat));
                var c = Ear.Settle(await Hear(mic, good.Select(i => list[i]).ToList(), 2, Mono.Now + lead * 1e6), good.Count); int rf = Math.Max(0, good.FindIndex(i => list[i].Me)); if (double.IsNaN(c[rf][0])) rf = Array.FindIndex(c, x => !double.IsNaN(x[0]));
                if (rf >= 0) for (int k = 0; k < good.Count; k++) if (!double.IsNaN(c[k][0])) list[good[k]].Left = c[k][0] - c[rf][0];
                if (rf >= 0 && c.All(x => !double.IsNaN(x[0])) && good.Any(i => Math.Abs(list[i].Left.Value) > 0.3)) { var left = good.ToDictionary(i => i, i => list[i].Left.Value); Apply(i => left[i]); }
                return res;
            }
            finally { Measuring = false; Quiet(false); _heard = null; Changed?.Invoke(); }
        }
        // ── 방 소리 맞추기 (실험실): 마이크 자리에서 모든 기기가 같은 크기로 들리게 볼륨을 고름 ──
        Dictionary<string, int> _was; public bool CanUneven => _was != null;
        /// <summary>돌려주는 값: 기기 · 맞추기 전에 가장 작은 기기보다 몇 dB 크게 들렸는지 (못 들었으면 NaN)</summary>
        public async Task<List<KeyValuePair<Member, double>>> Even(string micId)
        {
            var list = Members.Where(m => m.State == "on" && m.Rx?.Web == null && (!m.Me || Speaker != null)).ToList(); if (list.Count < 2) throw new WireException("few"); if (Measuring) throw new WireException("busy"); var mic = Get(micId) ?? throw new WireException("no-device");
            Clicks(false); Measuring = true; foreach (var m in list) if (m.Me) Speaker.Calib(true); else m.Link.Send(MiniJson.O("t", "mc.quiet", "sid", Sid, "on", true));
            try
            {
                double lead = 1200 + list.Max(m => Math.Max(0, m.OffsetMs) + Math.Max(0, m.Lat)); var lv = Ear.Levels(await Hear(mic, list, 3, Mono.Now + lead * 1e6), list.Count); if (lv == null) throw new WireException("old-mic"); if (lv.Count(x => x > 0) < 2) throw new WireException("quiet");
                var to = Ear.Even(lv); double min = lv.Where(x => x > 0).Min(); _was = _was ?? list.ToDictionary(m => m.Id, m => m.Vol); for (int i = 0; i < list.Count; i++) if (to[i] >= 0) SetMember(list[i].Id, vol: to[i]);
                return list.Select((m, i) => new KeyValuePair<Member, double>(m, lv[i] <= 0 ? double.NaN : 20 * Math.Log10(lv[i] / min))).ToList();
            }
            finally { Measuring = false; Quiet(false); _heard = null; Changed?.Invoke(); }
        }
        public void Uneven() { var w = _was; _was = null; if (w == null) return; foreach (var k in w) if (Get(k.Key) != null) SetMember(k.Key, vol: k.Value); }
        void Quiet(bool on) { Speaker?.Calib(on); foreach (var m in Members) if (!m.Me && m.State == "on") m.Link?.Send(MiniJson.O("t", "mc.quiet", "sid", Sid, "on", on)); }

        /// <summary>귀로 맞추기: 모든 기기가 1초마다 같은 순간에 '딸깍'. 하나로 들리면 맞은 것. 5분 뒤 저절로 멈춤</summary>
        public bool Clicking { get; private set; }
        public void Clicks(bool on)
        {
            if (on == Clicking || on && (_sh == null || Measuring)) return; int id = ++_clicks; Clicking = on; if (!on) { Quiet(false); Changed?.Invoke(); return; }
            double Lead() => 900 + Members.Where(m => m.State == "on").Max(m => Math.Max(0, m.OffsetMs) + Math.Max(0, m.Lat)); double t = Mono.Now + Lead() * 1e6;
            Task.Run(async () =>
            {
                for (int k = 0; k < 300 && id == _clicks && !_stop; k++)
                {
                    foreach (var m in Members) if (m.State == "on") { if (m.Me) Speaker?.AddChirp(t, true); else m.Link?.Send(MiniJson.O("t", "mc.chirp", "sid", Sid, "at", t, "click", true)); }
                    t += 1e9; await Task.Delay(Math.Max(100, (int)((t - Mono.Now) / 1e6 - Lead())));
                }
                if (id == _clicks) Clicks(false);
            }); Changed?.Invoke();
        }

        // 듣는 동안 다시 재기: 기기마다 다른 아주 작은 소리(Mark)를 음악에 섞고, 마이크 하나가 16초씩 모아 늦은 만큼을 잼. 두 번 이어 같은 쪽으로 어긋났을 때만 고침
        Watch _watch; public string WatchMic { get; private set; } public string WatchError { get; private set; } public double WatchAt { get; private set; }
        public void SetWatch(string micId)
        {
            if (micId != null && (!Lab || _sh == null || Get(micId) == null)) return; _watch?.Dispose(); _watch = null; WatchMic = micId; WatchError = null; WatchAt = 0; int k = 0; lock (_lock) foreach (var m in _m) { m.Mk = micId == null ? -1 : m.Rx?.Web != null || m.State != "on" ? -1 : k++; m.LastE = null; }
            var ks = Members.Where(m => m.Mk >= 0).Select(m => m.Mk).ToArray();
            foreach (var m in Members)
            {
                if (m.Me) { if (Speaker != null) Speaker.MarkK = m.Mk; if (m.Id == micId) _watch = new Watch(ks, x => x, Marks); }
                else if (m.State == "on") m.Link?.Send(MiniJson.O("t", "mc.watch", "sid", Sid, "on", micId != null, "k", m.Mk, "ks", m.Id == micId ? ks.Select(x => (object)x).ToList() : null));
            }
            Changed?.Invoke();
        }
        void Marks(double from, List<double[]> r)
        {
            if (Measuring || Clicking || WatchMic == null) return; var ms = Members; var good = new List<KeyValuePair<Member, double>>(); foreach (var x in r) if (x.Length >= 3 && x[2] >= Mark.MinQ && ms.FirstOrDefault(m => m.Mk == (int)x[0] && m.State == "on") is Member m0) good.Add(new KeyValuePair<Member, double>(m0, x[1]));
            if (good.Count < 2) { Changed?.Invoke(); return; } WatchAt = Mono.Now; WatchError = null; var rf = good[0]; if (from < rf.Key.Moved) return; rf.Key.Left = 0;
            foreach (var g in good.Skip(1))
            {
                var m = g.Key; if (from < m.Moved) continue; double e = g.Value - rf.Value; m.Left = e; bool sure = m.LastE is double p && Math.Abs(p - e) < 1; if (sure) e = (e + m.LastE.Value) / 2; m.LastE = g.Value - rf.Value;
                if (sure && Math.Abs(e) >= 0.3) { SetMember(m.Id, offset: m.OffsetMs + e); m.Left = e; m.LastE = null; Room(); }
            }
            Changed?.Invoke();
        }

        public void OnPacket(byte[] b, IPEndPoint from, long at) { if (_sh != null && Pkt.R32(b, 1) == _sh.Id) _sh.OnPacket(b, from, at); }
        public string JoinUri() => "midias://join?id=" + _node.Me.Id + "&n=" + Uri.EscapeDataString(Name) + "&k=" + Cr.B64(Token) + "&a=" + string.Join(",", _node.MyAddrs());
        public string WebUrl(string addr) => "http://" + addr + "/listen#" + Cr.B64(Token);
        public void Dispose()
        {
            if (_stop) return; _stop = true; foreach (var m in Members) m.Link?.Send(MiniJson.O("t", "mc.end", "sid", Sid)); Tap?.Invoke(MiniJson.O("t", "mc.end"), null);
            _watch?.Dispose(); _t?.Join(1500); _cap?.Dispose(); Speaker?.Dispose(); _duck?.Dispose(); Files?.Dispose(); _sh?.Dispose(); _fine?.Dispose();
        }
    }

    /// <summary>내가 참여한 세션 (소리 받기)</summary>
    public sealed class JamGuest : IDisposable
    {
        public readonly Link Host; public readonly string Sid; public string Name; public bool Own; public J Info; public StreamClient Stream; public Speaker Speaker; readonly Mono.Fine _fine = new Mono.Fine(); readonly Net _net; readonly Timer _stat; public bool Muted; public int Vol = 100; public double OffsetMs; public event Action Changed; public Action<Track, string, double, bool, bool> OnOwn;
        public JamGuest(Node node, Link host, J j, string deviceId)
        {
            Host = host; Sid = MiniJson.Str(j, "sid"); Name = Track.S(j, "name", 60); Own = MiniJson.Bool(j, false, "own"); if (Own) return;
            var c = new Codec { Name = MiniJson.Str(j, "codec") == "pcm" ? "pcm" : "opus" }; var key = Cr.UnB64(MiniJson.Str(j, "key")); if (key == null || key.Length != 32) throw new WireException("proto");
            var ip = ((IPEndPoint)IPEp(host.Ch.Address)).Address; _net = new Net(node.Udp); double t0 = MiniJson.Num(j, 0, "t0");
            Stream = new StreamClient(_net, new IPEndPoint(ip, (int)MiniJson.Num(j, 0, "port")), (uint)MiniJson.Num(j, 0, "stream"), key, (int)MiniJson.Num(j, 0, "slot"), c, t0, (int)MiniJson.Num(j, 500, "buf"));
            Speaker = new Speaker(Stream.Ring, Stream.Clock.ToRemote, () => Stream.Clock.Ready, t0, deviceId); Set(j); Speaker.Start(); _stat = new Timer(_ => Stat(), null, 1000, 1000);
        }
        static EndPoint IPEp(string s) { int i = s.LastIndexOf(':'); return new IPEndPoint(IPAddress.Parse(s.Substring(0, i).Trim('[', ']')), int.Parse(s.Substring(i + 1))); }
        void Set(J j) { Vol = (int)MiniJson.Num(j, 100, "vol"); Muted = MiniJson.Bool(j, false, "mute"); OffsetMs = MiniJson.Num(j, 0, "offset"); if (Speaker != null) { Speaker.Volume = Vol; Speaker.Mute = Muted; Speaker.OffsetMs = OffsetMs; Speaker.Master = (int)MiniJson.Num(j, 100, "master"); } }
        void Stat()
        {
            try { Host.Send(MiniJson.O("t", "mc.stat", "sid", Sid, "err", Math.Round(Speaker.ErrMs, 2), "rtt", Math.Round(Stream.Clock.RttMs, 2), "buf", Math.Round(Stream.BufferedMs), "lost", Stream.Lost, "jumps", Speaker.Jumps, "lat", Math.Round(Speaker.LatencyMs, 1), "drift", Math.Round(Speaker.DriftPpm), "playing", Speaker.Peak > 1e-5, "note", Speaker.Error, "out", Speaker.Out)); if (_watch?.Error != null) { StopWatch(); Host.Send(MiniJson.O("t", "mc.mark", "sid", Sid, "err", "mic")); } } catch { }
            Changed?.Invoke();
        }
        public bool OnMessage(J j)
        {
            string t = MiniJson.Str(j, "t"); if (MiniJson.Str(j, "sid") != Sid) return false;
            switch (t)
            {
                case "mc.info": Info = j; Name = Track.S(j, "name", 60); break;
                case "mc.set": Set(j); break;
                case "mc.time": if (Stream != null) { double t0 = MiniJson.Num(j, 0, "t0"); Stream.T0 = t0; Stream.BufMs = (int)MiniJson.Num(j, 500, "buf"); Speaker.T0 = t0; } break;
                case "mc.ctlr": if (MiniJson.Str(j, "err") is string ce) CtlFailed?.Invoke(ce); break;
                case "mc.quiet": Speaker?.Calib(MiniJson.Bool(j, false, "on")); break;
                case "mc.chirp": Speaker?.AddChirp(MiniJson.Num(j, 0, "at"), MiniJson.Bool(j, false, "click")); break;
                case "mc.watch":
                    StopWatch(); if (Speaker == null) break; bool won = MiniJson.Bool(j, false, "on"); Speaker.MarkK = won ? (int)MiniJson.Num(j, -1, "k") : -1; var ks = MiniJson.Arr(MiniJson.Get(j, "ks"))?.Take(Mark.Kinds).Select(x => Math.Max(0, Math.Min(Mark.Kinds - 1, Convert.ToInt32(x)))).ToArray(); if (!won || ks == null) break;
                    if (Host.Peer == null || !JamHost.Lab) { Host.Send(MiniJson.O("t", "mc.mark", "sid", Sid, "err", "mic-off")); break; }      // 마이크를 계속 켜 두는 일이라 이 PC 에서도 실험실을 켠 때만
                    _watch = new Watch(ks, Stream.Clock.ToRemote, (from, r) => Host.Send(MiniJson.O("t", "mc.mark", "sid", Sid, "from", from, "r", r.Select(x => (object)x.Cast<object>().ToList()).ToList()))); break;
                case "mc.mic": if (Stream != null && Host.Peer == null) Host.Send(MiniJson.O("t", "mc.heard", "sid", Sid, "err", "mic-off")); else if (Stream != null) { double at = MiniJson.Num(j, 0, "at"), gap = MiniJson.Num(j, 1.2e9, "gap"); int n = Math.Max(1, Math.Min(64, (int)MiniJson.Num(j, 0, "n"))); Task.Run(() => { try { var r = Ear.Listen(at, gap, n, Stream.Clock.ToRemote); Host.Send(MiniJson.O("t", "mc.heard", "sid", Sid, "r", r.Select(x => (object)x.Cast<object>().ToList()).ToList())); } catch (Exception ex) { Host.Send(MiniJson.O("t", "mc.heard", "sid", Sid, "err", ex.Message == "quiet" ? "quiet" : "mic")); } }); } break;
                case "mc.own": OnOwn?.Invoke(Track.From(MiniJson.Get(j, "tr")), Track.S(j, "app", 160), MiniJson.Num(j, 0, "pos"), MiniJson.Bool(j, false, "play"), MiniJson.Bool(j, false, "fresh")); break;
                default: return false;
            }
            Changed?.Invoke(); return true;
        }
        Watch _watch; public bool MicOn => _watch != null; void StopWatch() { var w = _watch; _watch = null; if (w != null) Task.Run(new Action(w.Dispose)); }
        /// <summary>내 소리를 d ms 앞당김 (주인이 기억함)</summary>
        public void Adjust(double d) => Host.Send(MiniJson.O("t", "mc.adj", "sid", Sid, "d", d));
        /// <summary>주인이 나에게 방장을 맡겼는지</summary>
        public bool IsDj(string me) => MiniJson.Str(Info, "dj") == me; public Action<string> CtlFailed;
        public void Ctl(string c, object v = null) => Host.Send(MiniJson.O("t", "mc.ctl", "sid", Sid, "c", c, "v", v));
        public void MyVolume(int v) { Vol = v; if (Speaker != null) Speaker.Volume = v; Host.Send(MiniJson.O("t", "mc.vol", "sid", Sid, "vol", v)); }
        public void Suggest(string text) { var l = Links.Parse(text); Host.Send(MiniJson.O("t", "mc.suggest", "sid", Sid, "text", text, "link", l == null ? null : Links.Share(l))); }
        public void OnPacket(byte[] b, IPEndPoint from, long at) { if (Stream != null && Pkt.R32(b, 1) == Stream.Id) Stream.OnPacket(b, from, at); }
        public void Leave() { Host.Send(MiniJson.O("t", "mc.leave", "sid", Sid)); Dispose(); }
        public void Dispose() { StopWatch(); _stat?.Dispose(); Speaker?.Dispose(); Stream?.Dispose(); _fine.Dispose(); }
    }
}
