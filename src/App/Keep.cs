// 곡 손질 · 갈피 · 구간 되풀이 · 모두 멈춤 · 밤 소리 한도
//  손질과 갈피는 짝지은 기기끼리 서로 맞춰 둠(나중에 고친 것이 이김). 실제로 건너뛰고 되풀이하는 일은 '재생하는 기기' 가 스스로 함 → 연결이 끊겨도 됨
//  아무것도 켜 두지 않으면 시계도 돌지 않음. Android 는 Keep.kt 가 같은 규칙
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NowKit;
using J = System.Collections.Generic.Dictionary<string, object>;

namespace Midias
{
    /// <summary>곡 하나에 해 둔 손질. From: 여기부터 시작 · To: 여기에서 다음 곡 · Skip: 나오면 건너뜀</summary>
    public sealed class SongNote
    {
        public string Title = "", Artist = ""; public double Dur, From, To; public bool Skip, Gone; public long At;
        public string Key => new Track { Title = Title, Artist = Artist }.Key; public bool Empty => From <= 0 && To <= 0 && !Skip;
        /// <summary>같은 제목이라도 길이가 다르면 다른 음원이라 자리가 맞지 않음</summary>
        public bool Fits(Track t) => Dur <= 0 || t.Dur <= 0 || Math.Abs(Dur - t.Dur) <= 3;
        public J ToJson() { var j = MiniJson.O("title", Title, "artist", Artist, "dur", Math.Round(Dur, 1), "at", (double)At); if (From > 0) j["from"] = Math.Round(From, 2); if (To > 0) j["to"] = Math.Round(To, 2); if (Skip) j["skip"] = true; if (Gone) j["gone"] = true; return j; }
        public static SongNote Of(object j) { var n = new SongNote { Title = Track.S(j, "title", 300), Artist = Track.S(j, "artist", 300), Dur = Track.Num(j, "dur", 0, 864000), From = Track.Num(j, "from", 0, 864000), To = Track.Num(j, "to", 0, 864000), Skip = MiniJson.Bool(j, false, "skip"), Gone = MiniJson.Bool(j, false, "gone"), At = (long)Track.Num(j, "at", 0, 4e12) }; if (n.To > 0 && n.To < n.From + 1) n.To = 0; return n.Key.Length < 3 ? null : n; }
        public string Say() => Skip ? I18n.T("나오면 건너뜀") : string.Join("  ·  ", new[] { From > 0 ? I18n.F("{0}부터", Ui.Time(From)) : null, To > 0 ? I18n.F("{0}에서 다음 곡", Ui.Time(To)) : null }.Where(x => x != null));
    }
    /// <summary>곡의 한 자리. 어느 기기에서든 그 자리부터 이어 들음</summary>
    public sealed class Bookmark
    {
        public string Id = "", Note = "", Where = ""; public Track T = new Track(); public double Pos; public bool Gone; public long At, Made;
        public DateTime Time => new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddMilliseconds(Made).ToLocalTime();
        public J ToJson() { var t = T.Copy(); t.Art = null; var j = MiniJson.O("id", Id, "tr", t.ToJson(), "pos", Math.Round(Pos, 1), "where", Where, "at", (double)At, "made", (double)Made); if (Note != "") j["note"] = Note; if (Gone) j["gone"] = true; return j; }
        public static Bookmark Of(object j) { var b = new Bookmark { Id = Track.S(j, "id", 24), T = Track.From(MiniJson.Get(j, "tr")), Pos = Track.Num(j, "pos", 0, 864000), Where = Track.S(j, "where", 60), Note = Track.S(j, "note", 200), Gone = MiniJson.Bool(j, false, "gone"), At = (long)Track.Num(j, "at", 0, 4e12), Made = (long)Track.Num(j, "made", 0, 4e12) }; return b.Id.Length < 6 || b.T.Empty ? null : b; }
    }

    public static class Keep
    {
        public const string Feat = "keep"; public const int MaxSongs = 1500, MaxMarks = 500; static string PathOf => Path.Combine(Kit.DataDir, "songs.json"); static readonly object L = new object();
        static Dictionary<string, SongNote> _s; static Dictionary<string, Bookmark> _m;
        static long Now => (long)(DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalMilliseconds;
        static void Load()
        {
            if (_s != null) return; var s = new Dictionary<string, SongNote>(); var m = new Dictionary<string, Bookmark>(); var o = File.Exists(PathOf) || File.Exists(PathOf + ".bak") ? Store.Read(PathOf) : null;
            foreach (var x in MiniJson.Arr(MiniJson.Get(o, "songs")) ?? new List<object>()) { var n = SongNote.Of(x); if (n != null) s[n.Key] = n; } foreach (var x in MiniJson.Arr(MiniJson.Get(o, "marks")) ?? new List<object>()) { var b = Bookmark.Of(x); if (b != null) m[b.Id] = b; } _m = m; _s = s;
        }
        static void Save()
        {
            long old = Now - 180L * 86400000; foreach (var k in _s.Where(x => x.Value.Gone && x.Value.At < old).Select(x => x.Key).ToList()) _s.Remove(k); foreach (var k in _m.Where(x => x.Value.Gone && x.Value.At < old).Select(x => x.Key).ToList()) _m.Remove(k);
            if (_s.Count > MaxSongs) foreach (var k in _s.OrderBy(x => x.Value.At).Take(_s.Count - MaxSongs).Select(x => x.Key).ToList()) _s.Remove(k); if (_m.Count > MaxMarks) foreach (var k in _m.OrderBy(x => x.Value.At).Take(_m.Count - MaxMarks).Select(x => x.Key).ToList()) _m.Remove(k);
            try { Store.Write(PathOf, MiniJson.Write(MiniJson.O("songs", _s.Values.Select(x => (object)x.ToJson()).ToList(), "marks", _m.Values.Select(x => (object)x.ToJson()).ToList())), true); } catch (Exception ex) { Kit.Log("곡 손질 저장 실패: " + ex.Message); }
        }
        internal static void Demo(IEnumerable<SongNote> s, IEnumerable<Bookmark> m) { lock (L) { _s = s.ToDictionary(x => x.Key); _m = m.ToDictionary(x => x.Id); } }
        public static List<SongNote> Songs { get { lock (L) { Load(); return _s.Values.Where(x => !x.Gone).OrderByDescending(x => x.At).ToList(); } } }
        public static List<Bookmark> Marks { get { lock (L) { Load(); return _m.Values.Where(x => !x.Gone).OrderByDescending(x => x.Made).ToList(); } } }
        public static SongNote Song(Track t) { var k = t.Key; if (k.Length < 3) return null; lock (L) { Load(); return _s.TryGetValue(k, out var n) && !n.Gone ? n : null; } }
        static bool Any { get { lock (L) { Load(); return _s.Values.Any(x => !x.Gone); } } }

        /// <summary>바꾸고 다른 기기에도 알림. 아무 손질도 남지 않으면 지운 것으로</summary>
        public static bool Set(Track t, Action<SongNote> f)
        {
            SongNote n; var k = t.Key; if (k.Length < 3) return false;
            lock (L) { Load(); _s.TryGetValue(k, out var o); n = new SongNote { Title = t.Title, Artist = t.Artist, Dur = t.Dur > 0 ? t.Dur : o?.Dur ?? 0, At = Math.Max(Now, (o?.At ?? 0) + 1) }; if (o != null && !o.Gone && o.Fits(t)) { n.From = o.From; n.To = o.To; } if (o != null && !o.Gone) n.Skip = o.Skip; f(n); if (n.To > 0 && n.To < n.From + 1) return false; n.Gone = n.Empty; _s[k] = n; Save(); }
            Tell(new[] { n }, null); Touch.Look(); Hub.Touch(); return true;
        }
        public static Bookmark Mark(Track t, double pos, string where, string note = "")
        {
            if (t == null || t.Empty) return null; var c = t.Copy(); TrackMap.Fill(c); var b = new Bookmark { Id = Cr.Hex(Cr.Rand(6)), T = c, Pos = Math.Max(0, pos), Where = where ?? "", Note = (note ?? "").Trim(), At = Now, Made = Now }; if (b.Note.Length > 200) b.Note = b.Note.Substring(0, 200); lock (L) { Load(); _m[b.Id] = b; Save(); } Tell(null, new[] { b }); Hub.Touch(); return b;
        }
        public static void Edit(string id, string note, bool gone = false) { Bookmark b; lock (L) { Load(); if (!_m.TryGetValue(id, out var o)) return; b = Bookmark.Of(MiniJson.Parse(MiniJson.Write(o.ToJson()))); if (note != null) b.Note = note.Length > 200 ? note.Substring(0, 200) : note; b.Gone = gone; b.At = Math.Max(Now, o.At + 1); _m[id] = b; Save(); } Tell(null, new[] { b }); Hub.Touch(); }
        public static Task<Outcome> Go(Bookmark b, string to, Action<string> stage = null) { var t = b.T.Copy(); TrackMap.Fill(t); return Hub.OpenOn(to, t, b.Pos, false, "", stage); }

        // ── 기기끼리 맞추기 ──
        static J Msg(IEnumerable<SongNote> s, IEnumerable<Bookmark> m) => MiniJson.O("t", "keep", "now", (double)Now, "songs", (s ?? new SongNote[0]).Select(x => (object)x.ToJson()).ToList(), "marks", (m ?? new Bookmark[0]).Select(x => (object)x.ToJson()).ToList());
        static void Tell(IEnumerable<SongNote> s, IEnumerable<Bookmark> m, string but = null) { if (Hub.Node == null || Midias.Demo.On) return; var j = Msg(s, m); foreach (var l in Hub.Node.Links) if (!l.Guest && l.Id != but && l.State.Has(Feat)) l.Send(j); }
        /// <summary>그 기기가 이것을 할 줄 안다고 처음 알려 왔을 때: 가진 것을 모두 보냄 (서로)</summary>
        public static void Greet(Link l) { if (l.Kept || l.Guest || !l.State.Has(Feat)) return; l.Kept = true; J j; lock (L) { Load(); if (_s.Count + _m.Count == 0) return; j = Msg(_s.Values, _m.Values); } l.Send(j); }
        public static void Got(Link l, J m)
        {
            double skew = Now - MiniJson.Num(m, Now, "now"); if (double.IsNaN(skew) || Math.Abs(skew) < 3000) skew = 0; long Fix(long at) => Math.Min(Now + 1000, (long)(at + skew)); var s = new List<SongNote>(); var b = new List<Bookmark>();
            lock (L)
            {
                Load(); foreach (var x in (MiniJson.Arr(MiniJson.Get(m, "songs")) ?? new List<object>()).Take(MaxSongs)) { var n = SongNote.Of(x); if (n == null) continue; n.At = Fix(n.At); if (_s.TryGetValue(n.Key, out var o) && o.At >= n.At - (skew == 0 ? 0 : 2000)) continue; _s[n.Key] = n; s.Add(n); }
                foreach (var x in (MiniJson.Arr(MiniJson.Get(m, "marks")) ?? new List<object>()).Take(MaxMarks)) { var n = Bookmark.Of(x); if (n == null) continue; n.At = Fix(n.At); if (_m.TryGetValue(n.Id, out var o) && o.At >= n.At - (skew == 0 ? 0 : 2000)) continue; _m[n.Id] = n; b.Add(n); }
                if (s.Count + b.Count == 0) return; Save();
            }
            Tell(s, b, l.Id); Touch.Look(); Hub.Touch();      // 서로 짝짓지 않은 두 기기 사이에 내가 있을 수 있음
        }

        /// <summary>이 기기에서 나오는 곡에 손질과 되풀이를 실제로 적용</summary>
        public static class Touch
        {
            sealed class Run { public string Key; public long Born, Wait; public long LastT; public double Last = -1; public bool Started, Skipped;
                /// <summary>사람이 옮긴 것이 아니라 재생이 흘러서 여기까지 왔는지 (바쁜 PC 에서 늦게 봐도 알아보게)</summary>
                public bool Flow(double at, double rate, long now) => Last >= 0 && Math.Abs(at - Last - (now - LastT) / 1e9 * rate) < 1.2; }
            static readonly Dictionary<string, Run> _r = new Dictionary<string, Run>(); static readonly object M = new object(); static Timer _t; static string _ls, _lk; static double _la, _lb; static readonly Queue<long> _skips = new Queue<long>(); const long Sec = 1_000_000_000L;
            /// <summary>되풀이 (b 가 0 이하면 끔). 곡이 바뀌면 저절로 꺼짐</summary>
            public static bool Loop(Play p, double a, double b)
            {
                if (b <= 0) { lock (M) _ls = null; Hub.Touch(); return true; }
                lock (M) { if (p == null || !p.Can.Contains("seek") || double.IsNaN(a) || double.IsNaN(b)) return false; a = Math.Max(0, a); if (p.T.Dur > 0) b = Math.Min(b, p.T.Dur - .6); if (b - a < 1) return false; _ls = p.Sid; _lk = p.T.Key; _la = a; _lb = b; bool go = p.Now > b || p.Now < a; _r[p.Sid] = new Run { Key = p.T.Key + "|" + Math.Round(p.T.Dur), Born = Mono.True, Wait = go ? Mono.True + Sec * 12 / 10 : 0 }; }
                if (p.Now > b || p.Now < a) Cmd(p.Sid, "seek", a); Look(); Hub.Touch(); return true;
            }
            /// <summary>지금 되풀이 중인 구간을 재생 정보에 적음</summary>
            public static void Fill(Play p) { lock (M) if (_ls == p.Sid && _lk == p.T.Key) { p.LoopA = _la; p.LoopB = _lb; } else p.LoopA = p.LoopB = 0; }
            static void Cmd(string sid, string c, object v) => Task.Run(() => { try { Hub.Here(sid, c, v); } catch (Exception ex) { Kit.Log("곡 손질 오류: " + ex.Message); } });
            /// <summary>재생 상태가 바뀔 때 불리고, 지켜볼 자리가 있는 동안만 스스로 다시 불림</summary>
            public static void Look()
            {
                bool tell = false;
                try
                {
                    lock (M)
                    {
                        if (_ls == null && !Any) { _r.Clear(); _t?.Change(Timeout.Infinite, Timeout.Infinite); return; } if (!Hub.Running || Midias.Demo.On) return;
                        double due = -1; var on = new HashSet<string>(); long now = Mono.True; void Due(double s) { if (due < 0 || s < due) due = s; }
                        foreach (var p in Hub.LocalPlays())
                        {
                            on.Add(p.Sid); string k = p.T.Key + "|" + Math.Round(p.T.Dur); if (!_r.TryGetValue(p.Sid, out var r) || r.Key != k) { if (r != null && r.Key.StartsWith(p.T.Key + "|")) { r.Key = k; } else _r[p.Sid] = r = new Run { Key = k, Born = now }; }
                            if (_ls == p.Sid && _lk != p.T.Key && p.T.Title != "") { _ls = null; tell = true; } if (!p.Playing || p.Hold) { r.Last = -1; continue; } double at = p.Now, rate = Math.Max(.1, p.Rate);
                            if (now < r.Wait) { Due((r.Wait - now) / 1e9); continue; }
                            if (_ls == p.Sid) { if (at >= _lb - .03) { if (at < _lb + 1.5 || r.Flow(at, rate, now)) { Cmd(p.Sid, "seek", _la); r.Wait = now + Sec * 12 / 10; r.Last = -1; Due(1.2); } else { _ls = null; tell = true; } } else { r.Last = at; r.LastT = now; Due((_lb - at) / rate); } continue; }      // 사람이 구간 뒤로 멀리 옮겼으면 그만두라는 뜻
                            var n = Song(p.T); if (n == null) { r.Last = at; continue; }
                            if (n.Skip) { if (!r.Skipped && p.Can.Contains("next")) { r.Skipped = true; while (_skips.Count > 0 && now - _skips.Peek() > 20 * Sec) _skips.Dequeue(); if (_skips.Count < 12) { _skips.Enqueue(now); Cmd(p.Sid, "next", null); } } continue; }      // 건너뛸 곡만 이어지면 끝없이 돌지 않게
                            if (!n.Fits(p.T)) continue;
                            if (n.From > 0 && !r.Started) { if (at < Math.Min(8, n.From - .7) && now - r.Born < 20 * Sec) { r.Started = true; if (p.Can.Contains("seek")) { Cmd(p.Sid, "seek", n.From); r.Wait = now + Sec; r.Last = -1; Due(1); continue; } } else if (now - r.Born > 4 * Sec) r.Started = true; else Due(.5); }      // 처음부터 나올 때만. 듣는 사람이 앞으로 되돌리면 그대로 둠
                            if (n.To > 0) { if (at >= n.To - .03) { if (r.Last >= 0 && r.Last < n.To - .03 && r.Flow(at, rate, now)) { bool one = p.Repeat == "one"; if (one && p.Can.Contains("seek")) Cmd(p.Sid, "seek", n.From); else Cmd(p.Sid, p.Can.Contains("next") ? "next" : "pause", null); r.Wait = now + 2 * Sec; r.Last = -1; Due(2); continue; } } else Due((n.To - at) / rate); }
                            r.Last = at; r.LastT = now;
                        }
                        foreach (var x in _r.Keys.Where(x => !on.Contains(x)).ToList()) _r.Remove(x); if (_ls != null && !on.Contains(_ls)) { _ls = null; tell = true; }
                        if (_t == null) _t = new Timer(_ => Look(), null, Timeout.Infinite, Timeout.Infinite); _t.Change(due < 0 ? Timeout.Infinite : (int)Math.Max(15, Math.Min(5000, due > 1 ? (due - .5) * 1000 : due * 1000)), Timeout.Infinite);
                    }
                }
                catch (Exception ex) { Kit.Log("곡 손질 오류: " + ex.Message); }
                if (tell) Hub.Touch();
            }
        }
    }

    /// <summary>모든 기기를 한 번에 멈추고, 나중에 그때 나오던 것만 다시 재생</summary>
    public static class Hush
    {
        static List<(string dev, string sid, string key)> _l = new List<(string, string, string)>(); static long _at; static readonly object L = new object();
        /// <summary>다시 재생할 것이 몇 개인지 (6시간 지나면 잊음)</summary>
        public static int Waiting { get { lock (L) return _l.Count > 0 && Mono.True - _at < 6 * 3600 * 1_000_000_000L ? _l.Count : 0; } }
        public static async Task<int> All()
        {
            var now = Hub.Devs().Where(d => d.Online).SelectMany(d => d.S.Plays.Where(p => p.Playing).Select(p => (d.Id, p.Sid, p.T.Key))).ToList(); if (now.Count == 0) return 0; var r = await Task.WhenAll(now.Select(x => Hub.Do(x.Item1, x.Item2, "pause"))).ConfigureAwait(false); var ok = now.Where((x, i) => r[i].Ok).ToList(); lock (L) { _l = ok; _at = Mono.True; } Hub.Touch(); return ok.Count;
        }
        public static async Task<int> Back()
        {
            List<(string dev, string sid, string key)> l; lock (L) { l = Waiting > 0 ? _l : new List<(string, string, string)>(); _l = new List<(string, string, string)>(); } var ds = Hub.Devs(); var r = await Task.WhenAll(l.Where(x => ds.Any(d => d.Id == x.dev && d.Online && d.S.Plays.Any(p => p.Sid == x.sid && !p.Playing && p.T.Key == x.key))).Select(x => Hub.Do(x.dev, x.sid, "play"))).ConfigureAwait(false); Hub.Touch(); return r.Count(x => x.Ok);
        }
        public static void Forget() { lock (L) _l = new List<(string, string, string)>(); Hub.Touch(); }
    }

    /// <summary>정한 시간대에는 이 기기의 볼륨이 한도를 넘지 않게. 넘으면 서서히 낮춤</summary>
    public static class Cap
    {
        public static bool On => Kit.GetBool("cap.on", false); public static int Vol => (int)Math.Max(5, Math.Min(100, Kit.GetNum("cap.vol", 35))); public static int From => (int)Kit.GetNum("cap.h1", 23) % 24; public static int To => (int)Kit.GetNum("cap.h2", 7) % 24;
        public static bool In(int h, int a, int b) => a == b || (a < b ? h >= a && h < b : h >= a || h < b);
        static int Hour => Mono.Env("MIDIAS_TEST_HOUR") is string s && int.TryParse(s, out int h) ? h : DateTime.Now.Hour;
        public static bool Active => On && In(Hour, From, To);
        public static int Limit(int v) => Active ? Math.Min(v, Vol) : v;
        /// <summary>한 걸음 낮춘 볼륨. 그대로 둘 때는 -1</summary>
        public static int Step(int v) => Active && v > Vol && !Sleeper.Fading ? Math.Max(Vol, v - 4) : -1;
    }
}
