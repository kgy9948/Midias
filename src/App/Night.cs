// 자기 전: 고른 기기들이 정한 시간에 소리를 서서히 줄이고 함께 멈춤.
//  시계는 기기마다 자기 것을 씀 → 도중에 네트워크가 끊기거나 이 PC 가 꺼져도, 한 번 약속을 받은 기기는 스스로 멈춤.
//  부탁한 쪽은 누가 약속을 받았는지와 끝난 뒤 정말 멈췄는지를 물어보고, 답이 없는 기기는 이름으로 알려 줌.
//  0.9.x 기기에는 전부터 있던 취침 타이머(sleep)로 부탁함 (줄이는 시간은 그 기기가 정한 대로)
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NowKit;
using J = System.Collections.Generic.Dictionary<string, object>;

namespace Midias
{
    /// <summary>이 기기의 타이머: 언제 멈추고 얼마 동안 줄이는지</summary>
    public static class Sleeper
    {
        public const int Plain = 6, Step = 1000, Bump = 3;      // 보통 취침 타이머가 줄이는 초 · 한 걸음(ms) · 사람이 올렸다고 보는 볼륨 차이
        static readonly object L = new object(); static long _at; static int _fade = Plain, _run; static string _id; public static string By; static volatile bool _fading; static int _back = -1;
        public static long At { get { lock (L) return _at; } } public static string Id { get { lock (L) return _at > 0 || _fading ? _id : null; } } public static bool Fading => _fading;
        /// <summary>줄이다가 끝까지 못 간 볼륨 (앱이 꺼졌거나, 멈추라고 해도 계속 재생하는 앱). 조용해지면 되돌림</summary>
        static int Back { get => _back >= 0 ? _back : (int)Kit.GetNum("fade.back", -1); set { _back = value; Kit.Set("fade.back", value); } }

        public static void Set(double min, int fade = Plain, string id = null)
        {
            lock (L) { _run++; _fading = false; _at = min <= 0 ? 0 : Mono.Now + (long)(Math.Min(min, 1440) * 60e9); _fade = Math.Max(0, Math.Min(600, fade)); _id = min <= 0 ? null : id; Keep(); }
#if LINUX
            Hub.Kick();
#endif
            Undo();
        }
        /// <summary>같은 약속이면 뒤로 미룸</summary>
        public static bool More(string id, double min) { lock (L) { if (id == null || _id != id) return false; } double left = Math.Max(0, (At - Mono.Now) / 60e9); Set(left + Math.Max(1, Math.Min(120, min)), _fade, id); return true; }
        static void Keep() => Kit.Set("sleep.keep", _at <= 0 ? null : MiniJson.Write(MiniJson.O("until", DateTime.UtcNow.AddSeconds((_at - Mono.Now) / 1e9).ToString("o"), "fade", _fade, "id", _id)));
        /// <summary>앱을 다시 켰을 때 남은 약속을 이어 감</summary>
        public static void Restore()
        {
            try { var j = MiniJson.Parse(Kit.Get("sleep.keep", "null")); if (j != null && DateTime.TryParse(MiniJson.Str(j, "until"), null, DateTimeStyles.RoundtripKind, out var u)) { double m = (u.ToUniversalTime() - DateTime.UtcNow).TotalMinutes; if (m > 0.05 && m < 1440) Set(m, (int)MiniJson.Num(j, Plain, "fade"), MiniJson.Str(j, "id")); else Kit.Set("sleep.keep", null); } } catch { Kit.Set("sleep.keep", null); }
            Undo();
        }
#if LINUX
        /// <summary>잠들었다 깸: 우리 시계는 잠든 동안 멈춰 있었으므로 남은 시간을 벽시계로 다시 셈. 이미 지났으면 바로 멈춤</summary>
        public static void Woke() { long a; int f; string id; lock (L) { a = _at; f = _fade; id = _id; } if (a == 0 || _fading) return; try { if (DateTime.TryParse(MiniJson.Str(MiniJson.Parse(Kit.Get("sleep.keep", "null")), "until"), null, DateTimeStyles.RoundtripKind, out var u)) Set(Math.Max(.01, (u.ToUniversalTime() - DateTime.UtcNow).TotalMinutes), f, id); } catch (FormatException) { } }
#endif
        static void Undo() { int b = Back; if (b > 0 && !_fading && !Hub.AnyPlaying()) { Back = -1; Hub.VolSet(b); } }

        /// <summary>1 → 0. 처음에는 천천히, 끝에서도 뚝 끊기지 않게</summary>
        public static double Curve(double x) { x = Math.Max(0, Math.Min(1, x)); return 1 - x * x * (3 - 2 * x); }
        /// <summary>2초마다 불림: 줄이기를 시작할 때가 됐으면 시작</summary>
        public static void Tick()
        {
            int run; lock (L) { if (_at == 0 || _fading) { if (_at == 0 && !_fading) Undo(); return; } int f = Kit.GetBool("sleep.fade", true) || _id != null ? _fade : 0; if (Mono.Now < _at - (long)(f * 1e9) - 1_000_000_000L) return; _fading = true; run = _run; }
            Hub.Touch(); new Thread(() => { try { Down(run); } catch (Exception ex) { Kit.Log("취침 타이머 오류: " + ex.Message); } }) { IsBackground = true, Name = "mn-sleep" }.Start();
        }
        static bool Mine(int run) { lock (L) return run == _run; }
        static void Down(int run)
        {
            int fade; string id; long at; lock (L) { fade = Kit.GetBool("sleep.fade", true) || _id != null ? _fade : 0; id = _id; at = _at; }
            int v0 = Hub.VolGet(), last = v0; bool on = Hub.AnyPlaying() || Hub.Guest != null; long from = at - (long)(fade * 1e9);
            if (on && fade > 0 && v0 > 1)
            {
                Back = v0;
                while (Mono.Now < at)
                {
                    Thread.Sleep(Math.Min(Step, Math.Max(100, fade * 1000 / 20))); if (!Mine(run)) { if (Hub.Running) Restore1(v0); return; }
                    int now = Hub.VolGet(); if (now > last + Bump) { Awake(id, now); return; }           // 줄어드는 소리를 사람이 다시 올림 = 아직 안 잠
                    int v = Math.Max(1, (int)Math.Round(v0 * Curve((Mono.Now - from) / (double)Math.Max(1, at - from)))); if (v < now) { Hub.VolSet(v); last = Hub.VolGet(); } else last = now;
                }
            }
            else while (Mono.Now < at) { Thread.Sleep(200); if (!Mine(run)) return; }
            if (!Mine(run)) return; if (Hub.Guest != null) Hub.LeaveGuest();
            for (int i = 0; i < 6 && Hub.AnyPlaying(); i++) { Hub.PauseAll(); for (int k = 0; k < 10 && Hub.AnyPlaying(); k++) Thread.Sleep(200); }
            if (id != null && Hub.Jam != null) Hub.StopJam(); Thread.Sleep(Mono.Test ? 100 : 700);
            lock (L) { if (run != _run) { _fading = false; return; } _at = 0; _id = null; _fading = false; Keep(); }
            // 아무래도 멈추지 않는 앱이 있으면 작은 소리 그대로 두고, 조용해진 뒤에 되돌림 (자다가 큰 소리가 나지 않게)
            if (!Hub.AnyPlaying()) Undo(); else Kit.Log("취침 타이머: 멈추지 않는 앱이 있어 볼륨을 낮춘 채로 둠"); Hub.Touch();
        }
        /// <summary>앱이 끝날 때: 줄이던 중이면 볼륨을 돌려 놓음 (안 그러면 다음에 Midias 를 켤 때까지 이 PC 가 작은 소리로 남음)</summary>
        public static void Leave() { if (!_fading) return; lock (L) { _run++; _fading = false; } int b = Back; if (b > 0) { _back = -1; Kit.Set("fade.back", -1); Hub.VolSet(b); } }
        static void Restore1(int v0) { _back = -1; Kit.Set("fade.back", -1); Hub.VolSet(v0); }
        static void Awake(string id, int vol) { _back = -1; Kit.Set("fade.back", -1); lock (L) { _fading = false; _at = Mono.Now; } if (id != null) Night.More(10, id); else Set(10, _fade); Hub.VolSet(vol); Hub.Tell("소리를 다시 올려서 10분 뒤로 미뤘습니다", ""); Hub.Touch(); }
        public static J State() { lock (L) return _at == 0 && !_fading ? null : MiniJson.O("id", _id, "fade", _fade, "fading", _fading); }
    }

    /// <summary>여러 기기에 함께 부탁하기와 그 결과</summary>
    public static class Night
    {
        /// <summary>State: ask(묻는 중) · ok(약속함) · none(답이 없음) · off(연결 안 됨) · denied · stopped(멈춘 것을 확인) · lost(약속했지만 끝난 뒤 답이 없음) · still(계속 재생 중)</summary>
        public sealed class Who { public string Id, Name, State = "ask"; public bool Got; public J ToJson() => MiniJson.O("id", Id, "name", Name, "state", State, "got", Got); }
        public sealed class Group
        {
            public string Id; public DateTime Until; public int Fade; public bool Done, Off; public List<Who> L = new List<Who>();
            public double Left => (Until - DateTime.UtcNow).TotalMinutes; public List<Who> Bad => L.Where(w => w.State == "none" || w.State == "off" || w.State == "denied" || w.State == "lost" || w.State == "still").ToList();
            public J ToJson() => MiniJson.O("id", Id, "until", Until.ToString("o"), "fade", Fade, "done", Done, "devices", L.Select(w => (object)w.ToJson()).ToList());
        }
        public static Group G { get; private set; } static CancellationTokenSource _stop; static readonly object K = new object(); static string PathOf => Path.Combine(Kit.DataDir, "night.json");
        public const string Feat = "night";

        public static async Task<Group> Start(double min, int fade, IEnumerable<string> devs)
        {
            min = Math.Max(0.05, Math.Min(720, min)); var g = new Group { Id = Cr.Hex(Cr.Rand(4)), Until = DateTime.UtcNow.AddMinutes(min), Fade = Math.Max(0, Math.Min(600, Math.Min(fade, (int)(min * 60)))) };
            var all = Hub.Devs(); foreach (var id in devs.Distinct()) { var d = all.FirstOrDefault(x => x.Id == id); if (d != null) g.L.Add(new Who { Id = d.Id, Name = d.Name }); } var old = G; if (old != null && !old.Done) await Tell(old, 0).ConfigureAwait(false);
            G = g; Save(); Hub.Touch(); await Tell(g, min).ConfigureAwait(false); Watch(g); return g;
        }
        /// <summary>약속한 시간을 모두에게. 0 = 끄기. 답이 온 기기와 안 온 기기를 적어 둠</summary>
        static async Task Tell(Group g, double min) { await Task.WhenAll(g.L.Select(w => One(g, w, min))).ConfigureAwait(false); Save(); Hub.Touch(); }
        static async Task One(Group g, Who w, double min)
        {
            var d = Hub.Devs().FirstOrDefault(x => x.Id == w.Id); if (d == null || !d.Online) { w.State = "off"; return; } if (min > 0) w.State = "ask";
            Outcome r; if (d.Me || d.S.Has(Feat)) r = await Hub.Do(w.Id, null, "night", MiniJson.O("id", g.Id, "min", min, "fade", (double)g.Fade, "by", Hub.Node.Me.Id)).ConfigureAwait(false); else r = await Hub.Do(w.Id, null, "sleep", min).ConfigureAwait(false);
            if (min > 0) { if (r.Ok) w.Got = true; w.State = r.Ok ? "ok" : r.Code == "timeout" ? "none" : r.Code == "offline" ? "off" : r.Code == "denied" ? "denied" : "none"; }
        }
        public static async Task Cancel() { var g = G; if (g == null) return; _stop?.Cancel(); if (g.Done) { G = null; Save(); Hub.Touch(); return; } g.Off = true; await Tell(g, 0).ConfigureAwait(false); if (G == g) G = null; Save(); Hub.Touch(); }
        /// <summary>모두 min 분 미루기. 줄어드는 소리를 누가 올렸을 때도 불림 (그 기기가 부탁한 쪽이 아니면 연결된 기기들에게 알려 줌)</summary>
        public static void More(double min, string id = null)
        {
            var g = G; if (g != null && !g.Done && (id == null || g.Id == id)) { g.Until = (g.Until > DateTime.UtcNow ? g.Until : DateTime.UtcNow).AddMinutes(min); double left = g.Left; Watch(g); Task.Run(() => Tell(g, left)); Save(); Hub.Touch(); return; }
            if (id == null) return; string by = Sleeper.By; Sleeper.More(id, min); var ls = Hub.Node.Links.Where(l => !l.Guest && l.State.Has(Feat)).ToList(); if (ls.Any(l => l.Id == by)) ls = ls.Where(l => l.Id == by).ToList();   // 부탁한 기기가 있으면 그쪽이 모두에게 다시 알림
            foreach (var l in ls) { var x = l.Id; Task.Run(() => Hub.Do(x, null, "night", MiniJson.O("id", id, "more", min))); }
        }
        /// <summary>이 기기가 받은 부탁</summary>
        public static bool Got(object v)
        {
            string id = MiniJson.Str(v, "id"); if (id == null || id.Length > 40) return false; double more = MiniJson.Num(v, 0, "more");
            if (more > 0) { var g = G; if (g != null && g.Id == id && !g.Done) { More(Math.Min(120, more), id); return true; } return Sleeper.More(id, more); }
            double min = MiniJson.Num(v, 0, "min"); if (double.IsNaN(min) || min < 0) return false; if (min == 0 && Sleeper.Id != id) return true; Sleeper.By = MiniJson.Str(v, "by"); Sleeper.Set(min, (int)MiniJson.Num(v, Sleeper.Plain, "fade"), id); return true;
        }
        /// <summary>아직 약속을 못 받은 기기가 다시 연결되면 남은 시간으로 부탁</summary>
        public static void OnUp(string id) { var g = G; if (g == null || g.Done || g.Off || g.Left < 0.05) return; var w = g.L.FirstOrDefault(x => x.Id == id); if (w == null || w.Got) return; Later.Run(1200, () => Task.Run(async () => { if (G != g || g.Done || g.Left < 0.05) return; await One(g, w, g.Left).ConfigureAwait(false); Save(); Hub.Touch(); })); }

        static void Watch(Group g) { _stop?.Cancel(); var c = _stop = new CancellationTokenSource(); Task.Run(async () => { try { while (DateTime.UtcNow < g.Until.AddSeconds(Mono.Test ? 2 : 8)) await Task.Delay(Math.Max(50, (int)Math.Min(15000, (g.Until.AddSeconds(Mono.Test ? 2 : 8) - DateTime.UtcNow).TotalMilliseconds)), c.Token).ConfigureAwait(false); await End(g, c.Token).ConfigureAwait(false); } catch (OperationCanceledException) { } catch (Exception ex) { Kit.Log("자기 전 확인 오류: " + ex.Message); } }); }
        static async Task End(Group g, CancellationToken c)
        {
            async Task See(Who w)
            {
                for (int i = 0; i < 2; i++)
                {
                    for (int k = 0; k < 24 && w.Got && w.Id != Hub.Node.Me.Id && Hub.Node.LinkOf(w.Id) == null; k++) await Task.Delay(500, c).ConfigureAwait(false);     // 막 끊겼거나 이 앱이 방금 다시 켜졌으면 12초까지 기다려 봄
                    var s = await Hub.Ask(w.Id).ConfigureAwait(false); if (s == null) { w.State = w.Got ? "lost" : w.State == "denied" ? "denied" : w.State == "off" ? "off" : "none"; return; }
                    if (!s.Plays.Any(p => p.Playing)) { w.State = "stopped"; return; } w.State = "still"; if (i == 0 && w.Got) { await Hub.Do(w.Id, null, "pauseall").ConfigureAwait(false); await Task.Delay(1500, c).ConfigureAwait(false); }
                }
            }
            await Task.WhenAll(g.L.Select(See)).ConfigureAwait(false); if (c.IsCancellationRequested || G != g) return; g.Done = true; Save(); Hub.Touch(); if (g.Bad.Count > 0) Hub.Tell("자기 전", Say(g));
        }
        static void Save() { lock (K) try { if (G == null) File.Delete(PathOf); else Store.Write(PathOf, MiniJson.Write(G.ToJson())); } catch (Exception ex) { Kit.Log("자기 전 저장 실패: " + ex.Message); } }
        public static void Load()
        {
            try
            {
                if (!File.Exists(PathOf)) return; var j = Store.Read(PathOf); if (!DateTime.TryParse(MiniJson.Str(j, "until"), null, DateTimeStyles.RoundtripKind, out var u)) return;
                var g = new Group { Id = MiniJson.Str(j, "id"), Until = u.ToUniversalTime(), Fade = (int)MiniJson.Num(j, 0, "fade"), Done = MiniJson.Bool(j, false, "done") }; foreach (var o in MiniJson.Arr(MiniJson.Get(j, "devices")) ?? new List<object>()) g.L.Add(new Who { Id = MiniJson.Str(o, "id"), Name = MiniJson.Str(o, "name"), State = MiniJson.Str(o, "state") ?? "none", Got = MiniJson.Bool(o, false, "got") });
                if (DateTime.UtcNow - g.Until > TimeSpan.FromHours(20)) { G = null; Save(); return; } G = g; if (!g.Done) { if (g.Left > -10) Watch(g); else { foreach (var w in g.L) if (w.State == "ok" || w.State == "ask") w.State = "lost"; g.Done = true; Save(); } }
            }
            catch (Exception ex) { Kit.Log("자기 전 읽기 실패: " + ex.Message); }
        }
        internal static void Demo(Group g) => G = g;

        static string Names(IEnumerable<Who> l) => string.Join(", ", l.Select(w => w.Name));
        /// <summary>화면 · 알림 · 명령줄이 같이 쓰는 한 줄</summary>
        public static string Say(Group g) => string.Join("\n", Parts(g).Select(x => x.Key));
        /// <summary>한 줄씩 (글, 눈여겨볼 것인지)</summary>
        public static List<KeyValuePair<string, bool>> Parts(Group g)
        {
            var r = new List<KeyValuePair<string, bool>>(); void Add(string t, bool bad = true) => r.Add(new KeyValuePair<string, bool>(t, bad)); List<Who> S(params string[] st) => g.L.Where(w => st.Contains(w.State)).ToList();
            if (!g.Done)
            {
                var ok = S("ok"); var ask = S("ask"); int m = (int)Math.Ceiling(Math.Max(0, g.Left)); if (ok.Count > 0) Add(m == 0 ? I18n.F("곧 멈춥니다: {0}", Names(ok)) : I18n.F("{0}분 뒤에 멈춥니다: {1}", m, Names(ok)), false); if (ask.Count > 0) Add(I18n.F("답을 기다리는 중: {0}", Names(ask)), false);
                if (S("none").Count > 0) Add(I18n.F("답이 없는 기기: {0}", Names(S("none")))); if (S("off").Count > 0) Add(I18n.F("연결되지 않은 기기: {0} (다시 연결되면 부탁합니다)", Names(S("off")))); if (S("denied").Count > 0) Add(I18n.F("조작을 허용하지 않은 기기: {0}", Names(S("denied"))));
            }
            else
            {
                var st = S("stopped"); if (st.Count > 0) Add(I18n.F("{0}에 멈췄습니다: {1}", g.Until.ToLocalTime().ToString("HH:mm"), Names(st)), false); if (S("lost").Count > 0) Add(I18n.F("타이머는 걸었지만 끝난 뒤 답이 없는 기기: {0}", Names(S("lost")))); if (S("still").Count > 0) Add(I18n.F("멈추지 않은 기기: {0}", Names(S("still")))); var no = S("none", "off", "ask"); if (no.Count > 0) Add(I18n.F("끝까지 답이 없던 기기: {0}", Names(no))); if (S("denied").Count > 0) Add(I18n.F("조작을 허용하지 않은 기기: {0}", Names(S("denied"))));
            }
            return r;
        }
    }
}
