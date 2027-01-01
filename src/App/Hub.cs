// 앱의 가운데: 이 PC 의 재생 + 연결된 기기들의 재생을 한 목록으로, 명령을 알맞은 기기로, 이어 듣기 · MusiConnect · 자동화
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using Midias.Audio;
using Midias.Sync;
using NowKit;
using J = System.Collections.Generic.Dictionary<string, object>;

namespace Midias
{
    public sealed class Dev
    {
        public string Id, Name, Kind; public bool Me, Online; public DevState S = new DevState(); public Peer Peer; public Link Link;
        public J ToJson() => MiniJson.O("id", Id, "name", Name, "kind", Kind, "me", Me, "online", Online, "state", Online ? Strip(S.ToJson()) : null);
        static J Strip(J j) { j.Remove("t"); return j; }
    }
    public sealed class Outcome { public bool Ok; public string Code; public static Outcome Good => new Outcome { Ok = true }; public static Outcome Bad(string c) => new Outcome { Code = c ?? "failed" }; }

    public static class Hub
    {
        public static Node Node; public static IMedia Media; public static ArtStore Art = new ArtStore(); public static ExtBridge Ext = new ExtBridge(); public static JamHost Jam; public static JamGuest Guest; public static bool Running;
        public static event Action Changed;                       // 무엇이든 바뀜 (화면이 다시 그림, 스레드 아무 데서나)
        public static event Action<string, string> Notice;        // 알릴 말 (제목, 내용)
        public static event Action<Link, string, string> Invited; // MusiConnect 초대를 물어봐야 할 때 (기기, sid, 이름)
        static System.Threading.Timer _push, _slow; static volatile Dictionary<string, string> _extOf = new Dictionary<string, string>(); static readonly object L = new object(); static OwnFollower _own;
        static int _vol = -1; static bool _mute; static List<OutDev> _outs = new List<OutDev>();
        public static string MyName => Kit.Get("device.name", Mono.Test ? Mono.Env("MIDIAS_TEST_NAME") ?? "PC" : Environment.MachineName);

#if LINUX
        static IMedia OpenMedia() => new Mpris(Art);
#else
        static IMedia OpenMedia() => new Smtc(Art);
#endif
        public static void Start(bool demo = false)
        {
            if (Running) return; Running = true;
            string id = Kit.Get("device.id"); if (id.Length != 16) Kit.Set("device.id", id = Cr.Hex(Cr.Rand(8)));
            Media = Mono.Test || demo ? new FakeMedia(Art, Mono.Env("MIDIAS_TEST_MEDIA")) : OpenMedia(); Media.Changed += Poke; Ext.Changed += Poke;
            if (!Mono.Test) { Devices.Duck.Restore(); if (!demo) { _vol = Devices.Volume; _mute = Devices.Mute; } }
            Node = new Node(id, MyName) { Http = (c, h) => Midias.Http.Serve(c, h, () => Jam, Ext, k => Node.Known(k)), GuestToken = tid => Jam != null && tid == Wire.TokenId(Jam.Token) ? Jam.Token : null, Hello = () => MiniJson.O("t", "hi", "ver", Kit.Version) };
            Node.Message += OnMessage; Node.Changed += Fire; Node.Up += l => { if (!l.Guest) { l.Send(Local().ToJson()); Night.OnUp(l.Id); Jam?.Back(l); } else if (Jam != null) l.Send(Jam.Info()); }; Node.Down += OnDown; Node.PairedWith += w => Notice?.Invoke("연결했습니다", w.Name);
            _push = new System.Threading.Timer(_ => Push(), null, Timeout.Infinite, Timeout.Infinite); _slow = new System.Threading.Timer(_ => Slow(), null, 200, 2000);
#if LINUX
            if (!demo) { Devices.Changed += Kick; Media.Changed += () => { if (_rest && Busy) Kick(); }; }
#endif
            _own = new OwnFollower(Media, Ext); if (demo) return; Sleeper.Restore(); Night.Load(); Node.Start(); TellPorts(); if (Node.Udp != null) new Thread(UdpLoop) { IsBackground = true, Name = "mn-udp", Priority = ThreadPriority.Highest }.Start();
        }
        public static void Stop()
        {
            if (!Running) return; Sleeper.Leave(); Running = false; PortFile.Remove("midias"); StopJam(); LeaveGuest(); History.Flush(); _push?.Dispose(); _slow?.Dispose(); Node?.Dispose(); (Media as IDisposable)?.Dispose(); if (!Mono.Test) Devices.Duck.Restore();
        }
        /// <summary>연 포트를 다른 앱에게 알림 (NowKit/PORTS.md). 못 열었으면 원하던 번호를 적어 충돌로 보이게</summary>
        static void TellPorts()
        {
            if (Mono.Test) PortFile.UseFolder(System.IO.Path.Combine(Kit.DataDir, "ports"));
            int p = Node.Port > 0 ? Node.Port : Node.WantPort;
            PortFile.Write(new PortApp { Id = "midias", Name = "Midias", Version = Kit.Version, Ports = {
                new PortInfo { Port = p, Purpose = "기기 연결 · 웹으로 듣기", PurposeEn = "Devices and listening in the browser", WebPath = "/", WebTitle = "Midias" },
                new PortInfo { Port = p, Proto = "udp", Purpose = "함께 듣기 소리", PurposeEn = "Shared listening audio" } } });
        }
        static void UdpLoop()
        {
            var u = Node.Udp; while (Running)
            {
                try { var ep = new IPEndPoint(IPAddress.Any, 0); var b = u.Receive(ref ep); long at = Mono.Now; if (b.Length < Pkt.Head + 16) continue; if (b[0] == Pkt.Audio || b[0] == Pkt.Pong) Guest?.OnPacket(b, ep, at); else Jam?.OnPacket(b, ep, at); }
                catch (ObjectDisposedException) { return; } catch (SocketException) { if (!Running) return; } catch (Exception ex) { Kit.Log("소리 받기 오류: " + ex.Message); }
            }
        }
        static void Fire() { try { Changed?.Invoke(); } catch (Exception ex) { Kit.Log("화면 갱신 오류: " + ex.Message); } }
        internal static void Touch() { Poke(); Fire(); }
        internal static void Tell(string title, string text) { if (title == null) Notice?.Invoke(text, ""); else Notice?.Invoke(title, text); }
        // 이 PC 의 볼륨 (시험 모드에서는 흉내만 내고 진짜 볼륨은 건드리지 않음)
        static readonly string VolFile = Mono.Env("MIDIAS_TEST_VOL");       // 시험: 이 파일의 숫자가 '진짜 볼륨'
        static int RealVol { get { if (!Mono.Test) return Devices.Volume; try { return VolFile == null ? _vol : int.Parse(File.ReadAllText(VolFile)); } catch { return _vol; } } set { if (!Mono.Test) Devices.SetVolume(value); else if (VolFile != null) File.WriteAllText(VolFile, value.ToString()); } }
        /// <summary>지금의 볼륨. 창이 닫혀 있는 동안에는 _vol 을 가끔만 고치므로, 여기에서 더하고 빼려면 꼭 이것으로 (모르면 -1)</summary>
        internal static int VolGet() { int v = RealVol; if (v >= 0) _vol = v; return v; }
        internal static void VolSet(int v) { _vol = Cap.Limit(Math.Max(0, Math.Min(100, v))); RealVol = _vol; Poke(); }
        internal static bool AnyPlaying() => Media != null && LocalPlays().Any(p => p.Playing);
        internal static void PauseAll() => LocalCmd(null, "pauseall", null);
        internal static OutDev OutNow => _outs.FirstOrDefault(o => o.On);
        static void Outs(List<OutDev> o) { var was = OutNow; _outs = o; var now = OutNow; if (was != null && now != null && was.Id != now.Id && Rules.Any) Task.Run(() => Rules.Changed(was, now)); }
        static void Poke() { try { _push?.Change(150, Timeout.Infinite); } catch { } }

        // ── 이 PC 의 상태 ──
        public static List<Play> LocalPlays()
        {
            var r = new List<Play>(); var jam = Jam; if (jam?.Files != null) { var p = jam.NowPlay(); if (p != null) r.Add(p); }
            var ext = new Dictionary<string, string>();                 // 다 채운 뒤에 바꿔 넣음 (다른 스레드가 빈 것을 보고 좋아요 · 대기열을 엉뚱한 곳에 보내지 않게)
            foreach (var p0 in Media.Plays())
            {
                var p = p0; var tab = AppNames.IsBrowser(p.App) ? Ext.Match(p.T) : null;
                if (tab != null)
                {
                    var q = Play.From(MiniJson.Parse(MiniJson.Write(p.ToJson()))); q.T.Yt = tab.P.T.Yt; q.T.Video = !tab.Music; TrackMap.See(q.T); q.AppName = (tab.Music ? "YouTube Music" : "YouTube") + " (" + AppNames.Of(p.App) + ")"; q.Like = tab.P.Like; if (q.Like >= 0) q.Can.Add("like"); q.Can.Add("seek"); q.HasQueue = tab.Q.Count > 0; if (q.HasQueue) q.Can.Add("item"); if (q.T.Dur <= 0) q.T.Dur = tab.P.T.Dur; if (tab.P.Playing == q.Playing) { q.Pos = tab.P.Now; q.At = Mono.Now; q.Rate = tab.P.Rate; q.Hold = tab.P.Hold; } q.Quality = tab.P.Quality;
                    ext[p.Sid] = tab.Key; p = q;
                }
                else if (p.T.Yt == null) TrackMap.Fill(p.T);
                r.Add(p);
            }
            _extOf = ext; foreach (var p in r) Keep.Touch.Fill(p); return r.OrderByDescending(p => p.Playing).ToList();
        }
        /// <summary>MusiConnect 로 이 PC 의 소리를 나누는 동안 사람이 듣는 소리는 앱이 말하는 위치보다 버퍼만큼 뒤</summary>
        static Play Heard(Play p) => Jam?.Heard(p) ?? p;
        public static DevState Local() { var s = new DevState { Plays = LocalPlays().Select(Heard).ToList(), Vol = _vol, Mute = _mute, Outs = _outs, CanOut = _outs.Count > 1, SleepAt = Sleeper.At, Night = Sleeper.Id, Fading = Sleeper.Fading }; foreach (var f in DevState.Mine) s.Feats.Add(f); return s; }
        static string _lastKey; static string KeyOf(DevState s) => string.Join(";", s.Plays.Select(p => p.Sid + p.T.Key + p.T.Art + p.T.Yt + p.Playing + p.Shuffle + p.Repeat + p.Like + p.HasQueue + p.T.Dur + p.Rate + p.Hold + string.Join("", p.Can.OrderBy(x => x)) + p.LoopA + "-" + p.LoopB)) + s.Vol + s.Mute + string.Join(",", s.Outs.Select(o => o.Id + o.On)) + s.SleepAt + s.Night + s.Fading; static Dictionary<string, double[]> _lastPos = new Dictionary<string, double[]>(); static HashSet<string> _wasPlaying = new HashSet<string>();
        static readonly object PushLock = new object();
        static void Push()
        {
            if (!Running) return; Keep.Touch.Look();
            try
            {
                lock (PushLock)
                {
                    var s = Local(); string k = KeyOf(s); bool jump = false; double now = Mono.True / 1e9; var np = new Dictionary<string, double[]>();
                    foreach (var p in s.Plays) { double pos = p.Now; if (_lastPos.TryGetValue(p.Sid, out var o)) { double exp = o[0] + (p.Playing && !p.Hold ? (now - o[1]) * p.Rate : 0); if (Math.Abs(exp - pos) > 0.15) jump = true; } np[p.Sid] = new[] { pos, now }; }
                    var play = s.Main; History.See("me", MyName, play); if (k == _lastKey && !jump) return; _lastKey = k; _lastPos = np;
                    var playing = new HashSet<string>(s.Plays.Where(p => p.Playing).Select(p => p.Sid)); bool started = playing.Except(_wasPlaying).Any(); _wasPlaying = playing; var j = s.ToJson(); if (started) j["started"] = true;
                    foreach (var l in Node.Links) if (!l.Guest) l.Send(j);
                }
                Fire();
            }
            catch (Exception ex) { Kit.Log("상태 알리기 오류: " + ex.Message); }
        }
        static int _n;
#if LINUX
        // 볼륨 · 장치는 소리 서버가 바뀌었다고 알려 줌 → 셀 것이 있을 때(취침 약속 · MusiConnect · 늘 듣는 볼륨 배우기)만 2초마다, 아니면 5분에 한 번
        static volatile bool _rest; static bool Busy => Sleeper.At > 0 || Jam != null || Cap.Active || Loud.On && Media.Plays().Any(p => p.Playing);
        internal static void Kick() { try { _slow?.Change(120, 2000); } catch (ObjectDisposedException) { } }
        static void Slow() { Slow1(); if (Mono.Test || !Running) return; _rest = !Busy; try { _slow.Change(_rest ? 300000 : 2000, 2000); } catch (ObjectDisposedException) { } }
        static void Slow1()
#else
        static void Slow()
#endif
        {
            if (!Running || Demo.On) return;
            try
            {
                Sleeper.Tick(); if (Jam != null) Poke(); bool learn = Loud.On && Media.Plays().Any(p => p.Playing);
                bool rules = _n % 5 != 0 && Rules.Any, care = Node.Links.Count > 0 || UiOpen || rules || learn || Cap.Active; if (Mono.Test) { int tc = Cap.Step(_n == 0 ? 50 : _vol); if (tc >= 0 && _n > 0) { RealVol = _vol = tc; Poke(); } if (_n++ == 0) { _vol = 50; _outs = new List<OutDev> { new OutDev { Id = "a", Name = "스피커", On = true }, new OutDev { Id = "b", Name = "헤드폰", Kind = "head" } }; Poke(); } if (Loud.On) Loud.See(OutNow, _vol, _mute, learn); return; }
                if (care || _n == 0) { int v = Devices.Volume; bool m = Devices.Mute; bool ch = v != _vol || m != _mute; _vol = v; _mute = m; int cap = Cap.Step(v); if (cap >= 0) { Devices.SetVolume(_vol = cap); ch = true; } if (_n % 5 == 0 || rules || Path.DirectorySeparatorChar == '/') { var o = Devices.Outputs(); if (string.Join(",", o.Select(x => x.Id + x.On)) != string.Join(",", _outs.Select(x => x.Id + x.On))) { Outs(o); ch = true; } } if (ch) Poke(); }
                if (Loud.On) Loud.See(OutNow, _vol, _mute, learn);      // 방금 읽은 볼륨과 장치로 (창이 닫혀 있으면 옛 값을 '늘 듣는 볼륨' 으로 배우던 것)
                if (Jam == null && _n % 5 == 0) Devices.Duck.Restore(); _n++;
            }
            catch (Exception ex) { Kit.Log("상태 확인 오류: " + ex.Message); }
        }
        public static bool UiOpen;
        internal static void DemoState(int vol, IEnumerable<OutDev> outs) { _vol = vol; _outs = outs.ToList(); _n = 1; }

        // ── 기기 목록 ──
        public static List<Dev> Devs()
        {
            var l = new List<Dev> { new Dev { Id = Node.Me.Id, Name = MyName, Kind = "pc", Me = true, Online = true, S = Local() } };
            foreach (var p in Node.Peers) { var k = Node.LinkOf(p.Id); l.Add(new Dev { Id = p.Id, Name = p.Name, Kind = p.Kind, Online = k != null, S = k?.State ?? new DevState(), Peer = p, Link = k }); }
            return l;
        }
        /// <summary>id · 이름(일부) · "this" → 기기</summary>
        public static Dev Find(string key)
        {
            var l = Devs(); if (string.IsNullOrEmpty(key) || key.Equals("this", StringComparison.OrdinalIgnoreCase) || key == "me") return l[0];
            return l.FirstOrDefault(d => d.Id == key) ?? l.FirstOrDefault(d => d.Name.Equals(key, StringComparison.OrdinalIgnoreCase)) ?? l.FirstOrDefault(d => d.Name.IndexOf(key, StringComparison.OrdinalIgnoreCase) >= 0);
        }

        // ── 명령 ──
        static int _req; static readonly ConcurrentDictionary<int, TaskCompletionSource<J>> _wait = new ConcurrentDictionary<int, TaskCompletionSource<J>>(); static readonly ConcurrentDictionary<int, Action<string>> _stage = new ConcurrentDictionary<int, Action<string>>();
        static async Task<J> Ask(Link l, J m, int ms, Action<string> stage = null)
        {
            int id = Interlocked.Increment(ref _req); m["id"] = id; var tc = new TaskCompletionSource<J>(TaskCreationOptions.RunContinuationsAsynchronously); _wait[id] = tc; if (stage != null) _stage[id] = stage;
            try { if (!l.Send(m)) return null; return await Task.WhenAny(tc.Task, Task.Delay(ms)).ConfigureAwait(false) == tc.Task ? tc.Task.Result : null; } finally { _wait.TryRemove(id, out _); _stage.TryRemove(id, out _); }
        }
        internal static Task<J> Query(Link l, J m, int ms) => Ask(l, m, ms);
        /// <summary>그 기기의 지금 상태. 답이 없으면 null</summary>
        internal static async Task<DevState> Ask(string dev) { if (dev == Node.Me.Id) return Local(); var l = Node.LinkOf(dev); if (l == null) return null; var r = await Ask(l, MiniJson.O("t", "now?"), 5000).ConfigureAwait(false); return MiniJson.Get(r, "state") is J s ? DevState.From(s) : null; }
        public static async Task<Outcome> Do(string dev, string sid, string c, object v = null)
        {
            if (dev == Node.Me.Id) return await Task.Run(() => LocalCmd(sid, c, v) ? Outcome.Good : Outcome.Bad("no")).ConfigureAwait(false);
            var l = Node.LinkOf(dev); if (l == null) return Outcome.Bad("offline"); var r = await Ask(l, MiniJson.O("t", "cmd", "sid", sid, "c", c, "v", v), 8000).ConfigureAwait(false); return r == null ? Outcome.Bad("timeout") : MiniJson.Bool(r, false, "ok") ? Outcome.Good : Outcome.Bad(MiniJson.Str(r, "err"));
        }
        /// <summary>이 기기의 재생에 바로 (곡 손질이 씀)</summary>
        internal static bool Here(string sid, string c, object v) => LocalCmd(sid, c, v);
        static bool LocalCmd(string sid, string c, object v)
        {
            double N(double d = 0) => v is double x ? x : v is int i ? i : d; bool B() => v is bool b && b;
            switch (c)
            {
                case "vol": if (!(v is double || v is int) || double.IsNaN(N())) return false; VolSet((int)Math.Round(Math.Max(0, Math.Min(100, N())))); if (_vol > 0) _mute = false; return true;
                case "mute": _mute = B(); if (!Mono.Test) Devices.SetMute(_mute); Poke(); return true;
                case "out": if (Mono.Test) { Outs(_outs.Select(o => new OutDev { Id = o.Id, Name = o.Name, Kind = o.Kind, On = o.Id == v as string }).ToList()); var o1 = OutNow; if (o1 != null) Audio.FileSink.TestOut = (o1.Kind == "head" ? "bt" : o1.Kind) + "|" + o1.Name; Poke(); return true; } bool ok = Devices.SetDefault(v as string); if (ok) { Outs(Devices.Outputs()); Poke(); } return ok;
                case "sleep": Sleeper.Set(N()); Poke(); return true;
                case "night": { bool g = Night.Got(v); Poke(); return g; }
                case "cap": if (v is Dictionary<string, object> cj) { Kit.Set("cap.on", MiniJson.Bool(cj, false, "on")); if (MiniJson.Get(cj, "vol") != null) Kit.Set("cap.vol", Track.Num(cj, "vol", 5, 100)); if (MiniJson.Get(cj, "h1") != null) Kit.Set("cap.h1", Track.Num(cj, "h1", 0, 23)); if (MiniJson.Get(cj, "h2") != null) Kit.Set("cap.h2", Track.Num(cj, "h2", 0, 23)); return true; } return false;
                case "pauseall": foreach (var p in LocalPlays().Where(p => p.Playing)) LocalCmd(p.Sid, "pause", null); return true;
            }
            var plays = LocalPlays(); if (string.IsNullOrEmpty(sid)) sid = (c == "play" ? plays.FirstOrDefault() : plays.FirstOrDefault(p => p.Playing) ?? plays.FirstOrDefault())?.Sid; if (sid == null) return false;
            if (c == "toggle") { var p = plays.FirstOrDefault(x => x.Sid == sid); if (p == null) return false; c = p.Playing ? "pause" : "play"; }
            if (c == "loop") return Keep.Touch.Loop(plays.FirstOrDefault(x => x.Sid == sid), MiniJson.Num(v, 0, "a"), MiniJson.Num(v, 0, "b"));
            var f = Jam?.Files; if (sid == "musiconnect") { if (f == null) return false; switch (c) { case "play": f.Play(true); break; case "pause": f.Play(false); break; case "next": f.Next(); break; case "prev": f.Prev(); break; case "seek": f.Seek(N()); break; case "shuffle": f.Shuffle = B(); break; case "repeat": f.Repeat = v as string ?? "off"; break; case "item": if (!f.Jump(v as string)) return false; break; default: return false; } Poke(); return true; }
            _extOf.TryGetValue(sid, out string key); if (key != null && (c == "like" || c == "item" || c == "seek")) return Ext.Cmd(key, c, v);
            return Media.Cmd(sid, c, c == "seek" ? (object)N() : v);
        }
        public static async Task<List<QueueItem>> Queue(string dev, string sid)
        {
            if (dev == Node.Me.Id) return LocalQueue(sid); var l = Node.LinkOf(dev); if (l == null) return new List<QueueItem>(); var r = await Ask(l, MiniJson.O("t", "queue?", "sid", sid), 6000).ConfigureAwait(false); return (MiniJson.Arr(MiniJson.Get(r, "items")) ?? new List<object>()).Take(200).Select(QueueItem.From).ToList();
        }
        static List<QueueItem> LocalQueue(string sid)
        {
            if (sid == "musiconnect" && Jam?.Files != null) { var cur = Jam.Files.Heard(Jam.PlayIndex, out _, out _); return Jam.Files.Items.Select(x => new QueueItem { Id = x.Id, Title = x.T.Title, Artist = x.T.Artist, Now = x == cur }).ToList(); }
            _extOf.TryGetValue(sid ?? "", out string key); if (key != null) return Ext.Tabs.FirstOrDefault(t => t.Key == key)?.Q ?? new List<QueueItem>(); return Media.Queue(sid);
        }
        /// <summary>다른 기기에 보내는 것은 100곡까지. 긴 목록이면 지금 곡 둘레</summary>
        internal static IEnumerable<QueueItem> Near(List<QueueItem> l) => l.Skip(l.Count <= 100 ? 0 : Math.Max(0, Math.Min(l.Count - 100, l.FindIndex(x => x.Now) - 10))).Take(100);
        static readonly HashSet<string> _artAsked = new HashSet<string>();
        /// <summary>그림. 없으면 그 기기에 부탁하고 null (오면 Changed)</summary>
        public static byte[] ArtOf(string dev, string hash)
        {
            if (hash == null) return null; var b = Art.Get(hash); if (b != null || dev == Node.Me.Id) return b; var l = Node.LinkOf(dev); if (l == null) return null;
            lock (_artAsked) if (!_artAsked.Add(hash)) return null; l.Send(MiniJson.O("t", "art?", "h", hash)); Later.Run(15000, () => { lock (_artAsked) _artAsked.Remove(hash); }); return null;
        }

        // ── 이어 듣기 ──
        /// <summary>from 기기의 재생을 to 기기에서 같은 초부터. stage: choose(받는 기기에 연 공식 검색 화면에서 곡을 눌러야 함) · tap(알림을 눌러야 함)</summary>
        public static async Task<Outcome> Transfer(string from, string sid, string to, Track chosen = null, Action<string> stage = null)
        {
            var src = Devs().FirstOrDefault(d => d.Id == from);
            // 바로 전에 옮긴 위치까지 정확하도록 지금 상태를 한 번 물어봄 (답이 없으면 마지막으로 들은 것)
            if (src?.Link != null) { var n = await Ask(src.Link, MiniJson.O("t", "now?"), 1500).ConfigureAwait(false); if (MiniJson.Get(n, "state") is J fresh) src.S = src.Link.State = DevState.From(fresh); }
            var p = string.IsNullOrEmpty(sid) ? src?.S.Main : src?.S.Plays.FirstOrDefault(x => x.Sid == sid); if (p == null) return Outcome.Bad("nothing"); if (from == to) return Outcome.Bad("same");
            var t = chosen ?? p.T.Copy(); if (chosen == null) TrackMap.Fill(t); if (t.Yt == null && t.Spotify == null && t.Url == null && Track.Norm(t.Title) == "") return Outcome.Bad("need-id"); if (chosen != null && t.Title == "") { t.Title = p.T.Title; t.Artist = p.T.Artist; t.Dur = p.T.Dur; }
            bool on = p.Playing; var r = await OpenOn(to, t, p.Now, on, p.App, stage).ConfigureAwait(false); if (!r.Ok) return r;
            if (on) await Do(from, p.Sid, "pause").ConfigureAwait(false); return r;
        }
        public static async Task<Outcome> OpenOn(string to, Track t, double pos, bool advancing, string app, Action<string> stage = null)
        {
            if (to == Node.Me.Id) { var e = await Opener.Open(Media, Ext, t, pos, advancing, CancellationToken.None, stage, app).ConfigureAwait(false); if (e == null) Loud.Apply(); return e == null ? Outcome.Good : Outcome.Bad(e); }
            var l = Node.LinkOf(to); if (l == null) return Outcome.Bad("offline"); var r = await Ask(l, MiniJson.O("t", "open", "tr", t.ToJson(), "pos", Math.Round(pos, 2), "adv", advancing, "app", app ?? ""), 180000, stage).ConfigureAwait(false);
            return r == null ? Outcome.Bad("timeout") : MiniJson.Bool(r, false, "ok") ? Outcome.Good : Outcome.Bad(MiniJson.Str(r, "err"));
        }

        // ── 다른 기기에서 온 메시지 ──
        static void OnMessage(Link l, J m, byte[] bin)
        {
            string t = MiniJson.Str(m, "t"); if (t == null) return; if (t.StartsWith("mc.")) { JamMessage(l, t, m); return; } if (l.Guest) return;   // 손님은 세션 말고는 아무것도 못 함
            void Res(bool ok, string err = null) => l.Send(MiniJson.O("t", "res", "id", MiniJson.Num(m, 0, "id"), "ok", ok, "err", err));
            switch (t)
            {
                case "state": { var st = DevState.From(m); foreach (var sp in st.Plays) if (sp.Playing && !sp.Hold && l.Rtt > 0) sp.Pos += Math.Min(l.Rtt, 1000) / 2000 * sp.Rate; l.State = st; l.HasState = true; Keep.Greet(l); foreach (var kp in l.State.Plays) TrackMap.See(kp.T); History.See(l.Id, l.Name, l.State.Main); if (MiniJson.Bool(m, false, "started") && Kit.GetBool("auto.single", false)) LocalCmd(null, "pauseall", null); Fire(); break; }
                case "art?": { var h = Track.Hash(MiniJson.Str(m, "h")); var b = Art.Get(h) ?? Media.Art(h); if (b != null) l.Send(MiniJson.O("t", "art", "h", h), b); break; }
                case "art": { var h = Track.Hash(MiniJson.Str(m, "h")); if (h != null && bin != null && bin.Length < 1 << 20 && Cr.Hex(Cr.Sha(bin), 8) == h) { Art.Keep(h, bin); Fire(); } break; }
                case "keep": if (l.Peer.MayControl) Keep.Got(l, m); break;
                case "now?": l.Send(MiniJson.O("t", "res", "id", MiniJson.Num(m, 0, "id"), "ok", true, "state", Local().ToJson())); break;
                case "today?": Task.Run(() => l.Send(l.Peer.MayControl ? Today.Mine(MiniJson.Num(m, 0, "id")) : MiniJson.O("t", "res", "id", MiniJson.Num(m, 0, "id"), "ok", false, "err", "denied"))); break;
                case "queue?": l.Send(MiniJson.O("t", "res", "id", MiniJson.Num(m, 0, "id"), "ok", true, "items", Near(LocalQueue(MiniJson.Str(m, "sid"))).Select(q => (object)q.ToJson()).ToList())); break;
                case "cmd": if (!l.Peer.MayControl) { Res(false, "denied"); break; } Task.Run(() => { try { Res(LocalCmd(MiniJson.Str(m, "sid"), MiniJson.Str(m, "c") ?? "", MiniJson.Get(m, "v"))); } catch (Exception ex) { Kit.Log("명령 처리 오류: " + ex.Message); Res(false, "failed"); } }); break;
                case "open": if (!l.Peer.MayOpen) { Res(false, "denied"); break; } var tr = Track.From(MiniJson.Get(m, "tr")); double pos = MiniJson.Num(m, 0, "pos"); bool adv = MiniJson.Bool(m, false, "adv"); Task.Run(async () => { try { var e = await Opener.Open(Media, Ext, tr, pos, adv, CancellationToken.None, st => l.Send(MiniJson.O("t", "res", "id", MiniJson.Num(m, 0, "id"), "stage", st)), MiniJson.Str(m, "app")); Res(e == null, e); if (e == null) Loud.Apply(); if (e == null) Notice?.Invoke("이어서 재생합니다", tr.Title + (l.Name != "" ? " · " + l.Name : "")); } catch (Exception ex) { Kit.Log("이어 듣기 오류: " + ex.Message); Res(false, "failed"); } }); break;
                case "res": { int id = (int)MiniJson.Num(m, 0, "id"); if (MiniJson.Str(m, "stage") is string st) { if (_stage.TryGetValue(id, out var a)) a(st); break; } if (_wait.TryGetValue(id, out var tc)) tc.TrySetResult(m); break; }
                case "ev": Event(l, MiniJson.Str(m, "e"), MiniJson.Bool(m, false, "on")); break;
            }
        }
        static readonly Dictionary<string, List<string>> _calledOff = new Dictionary<string, List<string>>();
        static void Event(Link l, string e, bool on)
        {
            if (e == "call" && Kit.GetBool("auto.call", true) && l.Peer.MayControl)
            {
                if (on) { var ps = LocalPlays().Where(p => p.Playing).ToList(); lock (_calledOff) _calledOff[l.Id] = ps.Select(p => p.Sid).ToList();      // 지난 통화가 끝났다는 말을 못 들었어도, 그때 멈춘 곡이 이번 통화 뒤에 켜지지 않게
                foreach (var p in ps) LocalCmd(p.Sid, "pause", null); if (ps.Count > 0) Notice?.Invoke("전화가 와서 음악을 멈췄습니다", l.Name); }
                else { List<string> r; lock (_calledOff) { if (!_calledOff.TryGetValue(l.Id, out r)) return; _calledOff.Remove(l.Id); } if (Kit.GetBool("auto.resume", true)) foreach (var s in r) if (LocalPlays().Any(p => p.Sid == s && !p.Playing)) LocalCmd(s, "play", null); }
            }
            else if (e == "headphones" && on && Kit.GetBool("auto.headphones", false)) { var p = LocalPlays().FirstOrDefault(x => x.Playing); if (p != null) Task.Run(() => Transfer(Node.Me.Id, p.Sid, l.Id)); }
        }

        // ── MusiConnect ──
        static void JamMessage(Link l, string t, J m)
        {
            if (Guest != null && Guest.Host == l) { if (t == "mc.end" && MiniJson.Str(m, "sid") == Guest.Sid) { var n = Guest.Name; LeaveGuest(false); Notice?.Invoke("MusiConnect 가 끝났습니다", n); return; } if (Guest.OnMessage(m)) { Fire(); return; } }
            if (t == "mc.invite") { string sid = MiniJson.Str(m, "sid"), name = Track.S(m, "name", 60); if (Jam != null || l.Guest) { l.Send(MiniJson.O("t", "mc.no", "sid", sid, "why", "busy")); return; } if (Kit.GetBool("mc.auto", true) && l.Peer.MayOpen) Accept(l, sid); else if (Invited != null) Invited(l, sid, name); else l.Send(MiniJson.O("t", "mc.no", "sid", sid, "why", "off")); return; }
            if (t == "mc.start") { if (_joining != MiniJson.Str(m, "sid") || Jam != null) return; LeaveGuest(); try { Guest = new JamGuest(Node, l, m, Kit.Get("mc.device")); Guest.Changed += Fire; Guest.CtlFailed = e => Tell(null, I18n.T(Cmds.Why(e))); Guest.OnOwn += (tr, app, pos, play, fresh) => _own.Update(tr, pos + Math.Max(0, l.Rtt) / 2000, play, fresh); } catch (Exception ex) { Kit.Log("MusiConnect 참여 실패: " + ex.Message); Guest = null; l.Send(MiniJson.O("t", "mc.leave", "sid", MiniJson.Str(m, "sid"))); } Fire(); return; }
            if (t == "mc.info" && Guest == null && l.Guest && _joining == null) { Accept(l, MiniJson.Str(m, "sid")); return; }
            if (Jam != null) Jam.OnMessage(l, m); else if (t == "mc.join") l.Send(MiniJson.O("t", "mc.end", "sid", MiniJson.Str(m, "sid")));
        }
        static string _joining;
        public static void Accept(Link l, string sid) { _joining = sid; l.Send(MiniJson.O("t", "mc.join", "sid", sid, "feat", new List<object> { "dj" })); }
        /// <summary>방장이 시킨 일 (주인 쪽). null = 됨</summary>
        static async Task<string> DjControl(JamHost j, string c, object v)
        {
            if (c == "ask") { var s = j.Suggestions.ToList().FirstOrDefault(x => x.Id == v as string); if (s == null) return null; var t = Links.Parse(s.Link ?? ""); if (t == null) return "dj-pick"; if (j.Files != null) return "dj-files"; var r = await OpenOn(Node.Me.Id, t, 0, false, "").ConfigureAwait(false); if (r.Ok) j.DropSuggestion(s.Id); return r.Code; }
            var p = j.NowPlay(); return p == null ? "nothing" : LocalCmd(p.Sid, c, v) ? null : "no";
        }
        public static void Decline(Link l, string sid) => l.Send(MiniJson.O("t", "mc.no", "sid", sid, "why", "no"));
        public static void JoinUri(string uri) { if (Jam != null) throw new WireException("busy"); LeaveGuest(); _joining = null; Node.JoinGuest(uri); }
        public static void LeaveGuest(bool tell = true) { var g = Guest; Guest = null; _joining = null; if (g == null) return; if (tell) g.Leave(); else g.Dispose(); if (g.Host.Guest) Later.Run(400, g.Host.Ch.Dispose); Fire(); }
        public static JamHost StartJam(string mode, JamSource src, IEnumerable<string> devs = null, IEnumerable<string> files = null)
        {
            LeaveGuest(); StopJam(); var codec = new Codec { Name = Kit.Get("mc.codec", "opus") == "pcm" ? "pcm" : "opus", Kbps = (int)Math.Max(64, Math.Min(320, Kit.GetNum("mc.kbps", 192))) };
            var j = new JamHost(Node, mode, src, codec, (int)Kit.GetNum("mc.buffer", 500), Kit.GetBool("mc.here", true), Kit.Get("mc.device"), Kit.GetNum("mc.offset", 0), (int)Kit.GetNum("mc.vol", 100)) { Suggest = Kit.GetBool("mc.suggest", true), WebOk = Kit.GetBool("mc.web", false) };
            j.Follow = () => { var ps = LocalPlays().Where(p => p.Sid != "musiconnect").ToList(); if (src.Kind == "app") ps = ps.Where(p => string.Equals(AppNames.Exe(p.App) + ".exe", src.Exe, StringComparison.OrdinalIgnoreCase)).ToList(); return ps.FirstOrDefault(p => p.Playing) ?? ps.FirstOrDefault(); };
            j.Control = (c, v) => DjControl(j, c, v); j.Changed += Fire; if (j.Files != null) { j.Files.KeepArt = (t, a) => Art.Put(a); j.Files.Changed += Poke; j.Files.Failed += (n, all) => Tell(all ? "재생할 수 없어 멈췄습니다" : "재생할 수 없는 파일을 건너뛰었습니다", n); if (files != null) j.Files.Add(files); } Jam = j;
            foreach (var d in devs ?? new string[0]) { var l = Node.LinkOf(d); if (l != null) j.Invite(l, false); } Fire(); return j;
        }
        public static void StopJam() { var j = Jam; Jam = null; if (j == null) return; j.Dispose(); foreach (var l in Node.Links.Where(l => l.Guest)) Later.Run(400, l.Ch.Dispose); Poke(); Fire(); }
        static void OnDown(Link l) { Jam?.OnLinkDown(l); if (Guest?.Host == l) { LeaveGuest(false); Notice?.Invoke("MusiConnect 연결이 끊겼습니다", l.Name); } if (!l.Guest) History.See(l.Id, l.Name, null); }
    }
}
