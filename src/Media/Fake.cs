// 시험용 가짜 재생: Windows · 리눅스가 같이 씀
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NowKit;

namespace Midias
{
    /// <summary>시험용 가짜 재생 (MIDIAS_TEST=1). MIDIAS_TEST_MEDIA 에 처음 상태 JSON 을 줌. 사용자의 진짜 재생은 읽지도 건드리지도 않음</summary>
    public sealed class FakeMedia : IMedia
    {
        public readonly List<Play> List = new List<Play>(); readonly List<QueueItem> _q = new List<QueueItem>(); readonly ArtStore _art; readonly object _l = new object(); public event Action Changed; public readonly List<string> Log = new List<string>();
        readonly Dictionary<string, List<string>> _then = new Dictionary<string, List<string>>();      // 시험: 다음 곡들의 제목
        public FakeMedia(ArtStore art, string json)
        {
            _art = art; foreach (var o in MiniJson.Arr(string.IsNullOrEmpty(json) ? null : MiniJson.Parse(json)) ?? new List<object>()) if (MiniJson.Arr(MiniJson.Get(o, "then")) is List<object> th) _then[MiniJson.Str(o, "sid") ?? ""] = th.OfType<string>().ToList(); foreach (var o in MiniJson.Arr(string.IsNullOrEmpty(json) ? null : MiniJson.Parse(json)) ?? new List<object>()) { if (MiniJson.Arr(MiniJson.Get(o, "raw")) is List<object> raw) { new System.Threading.Thread(() => Script(o, raw)) { IsBackground = true }.Start(); continue; } var p = Play.From(o); foreach (var c in new[] { "play", "pause", "next", "prev", "seek", "shuffle", "repeat" }) p.Can.Add(c); if (MiniJson.Str(o, "artfile") is string f && File.Exists(f)) p.T.Art = art.Put(File.ReadAllBytes(f)); List.Add(p); foreach (var q in MiniJson.Arr(MiniJson.Get(o, "items")) ?? new List<object>()) _q.Add(QueueItem.From(q)); }
        }
        /// <summary>앱이 Windows 에 알리는 순서를 그대로 흉내: raw = [{at(Stopwatch 초), title, dur, pos(적으면 그때 시각도 적힘), play, rate}]. 읽는 쪽은 Smtc 와 같은 PosTrack</summary>
        void Script(object o, List<object> raw)
        {
            var tk = new PosTrack(); var t = new Track(); double pos = 0, rate = 1; DateTime stamp = default; bool play = false; long ev = 0, due = long.MaxValue; int i = 0, step = 0; string app = MiniJson.Str(o, "app") ?? "chrome", sid = MiniJson.Str(o, "sid") ?? "s1"; var again = new[] { 300, 1000, 3000, 15000 };
            double t0 = 0; string go = MiniJson.Str(o, "go"); while (go != null && t0 == 0) { try { t0 = double.Parse(File.ReadAllText(go), System.Globalization.CultureInfo.InvariantCulture); } catch { System.Threading.Thread.Sleep(50); } }   // 두 쪽이 다 켜진 뒤에 시작
            while (true)
            {
                while (i < raw.Count && (t0 + MiniJson.Num(raw[i], 0, "at")) * 1e9 <= Mono.True)
                {
                    var x = raw[i++]; if (MiniJson.Str(x, "title") is string s) { t = new Track { Title = s, Artist = "시험", Dur = t.Dur }; if (ev == 0) ev = Mono.Now; }
                    if (MiniJson.Get(x, "dur") != null) t.Dur = MiniJson.Num(x, 0, "dur"); if (MiniJson.Get(x, "pos") != null) { pos = MiniJson.Num(x, 0, "pos"); stamp = DateTime.UtcNow.AddTicks(-(long)(Mono.True / 100 - (t0 + MiniJson.Num(x, 0, "at")) * 1e7)); } if (MiniJson.Get(x, "rate") != null) rate = MiniJson.Num(x, 1, "rate");
                    if (MiniJson.Get(x, "play") is bool b && b != play) { play = b; if (ev == 0) ev = Mono.Now; } if (due > Mono.True + 60_000_000L) due = Mono.True + 60_000_000L; step = 0;
                }
                if (Mono.True >= due)
                {
                    long now = Mono.Now; double at = tk.Feed(t.Key, pos, stamp.Ticks, stamp.Ticks == 0 ? 0 : (DateTime.UtcNow - stamp).TotalSeconds, t.Dur, play, rate, now, ev); ev = 0; due = Mono.True + again[Math.Min(step++, 3)] * 1_000_000L;
                    var p = new Play { Sid = sid, App = app, AppName = app, T = t.Copy(), Pos = at, At = now, Playing = play, Rate = tk.Rate }; foreach (var c in new[] { "play", "pause", "seek" }) p.Can.Add(c); lock (_l) { List.RemoveAll(q => q.Sid == sid); List.Add(p); } Changed?.Invoke();
                }
                System.Threading.Thread.Sleep(2);
            }
        }
        public List<Play> Plays() { lock (_l) return List.ToList(); }
        public byte[] Art(string h) => _art.Get(h); public List<QueueItem> Queue(string sid) => _q.ToList();
        public bool Cmd(string sid, string c, object v)
        {
            lock (_l)
            {
                Log.Add(c + (v == null ? "" : "=" + Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture))); var p = List.FirstOrDefault(x => x.Sid == sid); if (p == null) return false; p.Pos = p.Now; p.At = Mono.Now;
                switch (c) { case "play": p.Playing = true; break; case "pause": p.Playing = false; break; case "seek": p.Pos = Convert.ToDouble(v); break; case "shuffle": p.Shuffle = v is bool b && b; break; case "repeat": p.Repeat = v as string; break; case "next" when _then.TryGetValue(sid, out var th) && th.Count > 0: p.Pos = 0; p.T = new Track { Title = th[0], Artist = p.T.Artist, Dur = p.T.Dur }; th.RemoveAt(0); break; case "next": case "prev": p.Pos = 0; p.T = p.T.Copy(); p.T.Title += c == "next" ? " ▸" : " ◂"; p.T.Yt = null; break; case "like": p.Like = v is bool k && k ? 1 : 0; break; case "item": p.Pos = 0; break; default: return false; }
            }
            Changed?.Invoke(); return true;
        }
        /// <summary>'앱을 열었다' 고 치기: 잠시 뒤 새 세션이 생김</summary>
        public void Opened(Track t, string app) { Later.Run(900, () => { lock (_l) { List.RemoveAll(x => x.Sid == "opened"); var p = new Play { Sid = "opened", App = app, AppName = "Opened", T = t.Copy(), Pos = 0, At = Mono.Now, Playing = true }; if (p.T.Dur <= 0) p.T.Dur = 200; foreach (var c in new[] { "play", "pause", "next", "prev", "seek" }) p.Can.Add(c); List.Insert(0, p); } Changed?.Invoke(); }); }
    }
}
