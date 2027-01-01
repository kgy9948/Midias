// 이 PC 에서 재생 중인 것: Windows 의 미디어 세션 (재생 중인 앱 · 브라우저 탭이 스스로 알린 곡 정보와 조작)
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NowKit;
using Windows.Foundation;
using Windows.Media;
using Windows.Media.Control;

namespace Midias
{
    public sealed class ArtStore
    {
        readonly Dictionary<string, byte[]> _d = new Dictionary<string, byte[]>(); readonly LinkedList<string> _use = new LinkedList<string>(); readonly object _l = new object(); const int Max = 80;
        /// <summary>그림을 320 px JPEG 로 줄여 담고 이름(내용 해시)을 돌려줌</summary>
        public string Put(byte[] raw)
        {
            if (raw == null || raw.Length < 60) return null;
            try
            {
                using (var ms = new MemoryStream(raw)) using (var im = Image.FromStream(ms, false, false))      // 크기부터 봄: 작은 파일이 수만 픽셀로 펼쳐지는 그림은 열지 않음
                {
                    if ((long)im.Width * im.Height > 64_000_000) return null;
                    double k = Math.Min(1, 320.0 / Math.Max(im.Width, im.Height)); int w = Math.Max(1, (int)(im.Width * k)), h = Math.Max(1, (int)(im.Height * k));
                    using (var b = new Bitmap(w, h, PixelFormat.Format24bppRgb)) { using (var g = Graphics.FromImage(b)) { g.Clear(Color.White); g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.HighQuality; g.DrawImage(im, 0, 0, w, h); } var o = new MemoryStream(); var enc = ImageCodecInfo.GetImageEncoders().First(c => c.FormatID == ImageFormat.Jpeg.Guid); using (var p = new EncoderParameters(1)) { p.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 85L); b.Save(o, enc, p); } var d = o.ToArray(); var id = Cr.Hex(Cr.Sha(d), 8); Keep(id, d); return id; }
                }
            }
            catch { return null; }
        }
        public void Keep(string id, byte[] d) { lock (_l) { if (_d.ContainsKey(id)) { _use.Remove(id); _use.AddLast(id); return; } _d[id] = d; _use.AddLast(id); while (_use.Count > Max) { _d.Remove(_use.First.Value); _use.RemoveFirst(); } } }
        public byte[] Get(string id) { if (id == null) return null; lock (_l) return _d.TryGetValue(id, out var d) ? d : null; }
    }

    public static class AppNames
    {
        static readonly Dictionary<string, string> Known = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        { ["chrome"] = "Chrome", ["msedge"] = "Edge", ["brave"] = "Brave", ["whale"] = "웨일", ["firefox"] = "Firefox", ["308046B0AF4A39CB"] = "Firefox", ["opera"] = "Opera", ["vivaldi"] = "Vivaldi", ["spotify"] = "Spotify", ["melon"] = "멜론", ["genie"] = "지니", ["vlc"] = "VLC", ["foobar2000"] = "foobar2000", ["aimp"] = "AIMP", ["tidal"] = "TIDAL", ["itunes"] = "iTunes", ["applemusic"] = "Apple Music", ["zunemusic"] = "미디어 플레이어", ["youtubemusic"] = "YouTube Music", ["youtube-music"] = "YouTube Music", ["discord"] = "Discord" };
        static readonly string[] Browsers = { "chrome", "msedge", "brave", "whale", "firefox", "308046B0AF4A39CB", "opera", "vivaldi", "arc", "zen", "librewolf" };
        static readonly Dictionary<string, string> Cache = new Dictionary<string, string>();
        public static bool IsBrowser(string app) => app != null && Browsers.Any(b => app.IndexOf(b, StringComparison.OrdinalIgnoreCase) >= 0);
        public static string Exe(string app) { if (app == null) return null; foreach (var b in Browsers) if (app.IndexOf(b, StringComparison.OrdinalIgnoreCase) >= 0) return b == "308046B0AF4A39CB" ? "firefox" : b; return Path.GetFileNameWithoutExtension(app.Split('!')[0]); }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHCreateItemFromParsingName(string name, IntPtr bc, ref Guid iid, [MarshalAs(UnmanagedType.Interface)] out IShellItem o);
        [ComImport, Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IShellItem { void a(); void b(); [PreserveSig] int GetDisplayName(int form, [MarshalAs(UnmanagedType.LPWStr)] out string s); }
        public static string Of(string app)
        {
            if (string.IsNullOrEmpty(app)) return ""; lock (Cache) if (Cache.TryGetValue(app, out var c)) return c; string n = null;
            foreach (var kv in Known) if (app.IndexOf(kv.Key, StringComparison.OrdinalIgnoreCase) >= 0) { n = kv.Value; break; }
            if (n == null) try { var g = new Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe"); if (SHCreateItemFromParsingName("shell:AppsFolder\\" + app, IntPtr.Zero, ref g, out var it) >= 0 && it.GetDisplayName(0, out var s) >= 0) n = s; } catch { }
            if (string.IsNullOrEmpty(n)) { n = Path.GetFileNameWithoutExtension(app.Split('!')[0]); int u = n.IndexOf('_'); if (u > 0) n = n.Substring(0, u); }
            lock (Cache) Cache[app] = n; return n;
        }

        delegate bool EnumProc(IntPtr h, IntPtr l);
        [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc f, IntPtr l); [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int n); [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        /// <summary>브라우저가 내는 소리가 유튜브 뮤직인지: 창 제목에 곡 이름과 사이트 이름이 같이 보이는지 확인 (확장 프로그램이 없을 때의 어림)</summary>
        public static string SiteOf(string title)
        {
            if (string.IsNullOrEmpty(title) || title.Length < 2) return null; string found = null; var sb = new StringBuilder(512);
            EnumWindows((h, l) => { if (!IsWindowVisible(h)) return true; sb.Length = 0; GetWindowText(h, sb, 512); var s = sb.ToString(); if (s.IndexOf("YouTube Music", StringComparison.OrdinalIgnoreCase) >= 0 && s.IndexOf(title, StringComparison.OrdinalIgnoreCase) >= 0) { found = "YouTube Music"; return false; } if (s.IndexOf("- YouTube", StringComparison.OrdinalIgnoreCase) >= 0 && s.IndexOf(title, StringComparison.OrdinalIgnoreCase) >= 0) found = "YouTube"; return true; }, IntPtr.Zero); return found;
        }
    }

    public sealed class Smtc : IMedia, IDisposable
    {
        sealed class S { public GlobalSystemMediaTransportControlsSession G; public string Sid; public Play P; public bool PropsDirty = true; public PosTrack Pos = new PosTrack(); public long Ev, Rest; }      // Rest: 답하지 않는 앱을 잠시 건너뛸 때까지
        GlobalSystemMediaTransportControlsSessionManager _m; readonly List<S> _s = new List<S>(); readonly object _l = new object(); readonly ArtStore _art; readonly Timer _t; int _busy, _again, _step; public event Action Changed; public string Error;
        public Smtc(ArtStore art) { _art = art; _t = new Timer(_ => Refresh(), null, Timeout.Infinite, Timeout.Infinite); Task.Run(Init); }
        async Task Init()
        {
            // 로그온 직후에는 Windows 쪽이 아직 준비되지 않았을 수 있음 → 될 때까지 다시
            for (int i = 0; !_gone; i++)
            {
                try { var m = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync(); m.SessionsChanged += (a, b) => Soon(true); _m = m; Error = null; Soon(true); return; }
                catch (Exception ex) { Error = ex.Message; if (i == 0) Kit.Log("Windows 미디어 세션을 열지 못함: " + ex.Message); }
                await Task.Delay(Math.Min(60, 3 << Math.Min(i, 5)) * 1000);
            }
        }
        volatile bool _gone; bool _list; void Soon(bool list = false) { if (list) _list = true; _step = 0; try { _t.Change(60, Timeout.Infinite); } catch { } }   // 사건이 몰려 와도 한 번에
        static readonly int[] Again = { 300, 1000, 3000, 15000 };   // 앱이 위치를 뒤늦게 고치는 일이 있어 잠시 뒤 다시 봄. 그 뒤로는 15초마다
        void Refresh()
        {
            if (_m == null) return; if (Interlocked.CompareExchange(ref _busy, 1, 0) != 0) { _again = 1; return; }
            try
            {
                if (_list || _s.Count == 0) { _list = false; Relist(); }
                List<S> l; lock (_l) l = _s.ToList(); foreach (var s in l) if (Mono.True >= s.Rest) try { Read(s); } catch (TimeoutException) { s.Rest = Mono.True + 60_000_000_000L; Kit.Log("재생 정보에 답하지 않는 앱이 있어 1분 동안 건너뜀"); } catch { }
                Changed?.Invoke();
            }
            catch (Exception ex) { Kit.Log("미디어 세션 읽기 오류: " + ex.Message); _list = true; }
            finally { _busy = 0; if (Interlocked.Exchange(ref _again, 0) == 1) Soon(); else { int k = _step; if (k < Again.Length - 1) _step = k + 1; try { _t.Change(Again[Math.Min(k, Again.Length - 1)], Timeout.Infinite); } catch { } } }
        }
        void Relist()
        {
            var now = _m.GetSessions(); lock (_l)
            {
                var n = new List<S>(); var used = new Dictionary<string, int>();
                foreach (var g in now)
                {
                    string app = g.SourceAppUserModelId ?? ""; if (app.IndexOf("Midias", StringComparison.OrdinalIgnoreCase) >= 0) continue; used.TryGetValue(app, out int k); used[app] = k + 1;
                    var s = new S { G = g, Sid = app + (k > 0 ? "#" + k : "") }; var old = _s.FirstOrDefault(x => x.Sid == s.Sid); if (old != null) { s.P = old.P; s.Pos = old.Pos; s.Ev = old.Ev; s.Rest = old.Rest; Unhook(old); }
                    g.MediaPropertiesChanged += OnProps; g.PlaybackInfoChanged += OnPlay; g.TimelinePropertiesChanged += OnTime; n.Add(s);
                }
                foreach (var o in _s) if (n.All(x => x.Sid != o.Sid)) Unhook(o); _s.Clear(); _s.AddRange(n);
            }
        }
        void Unhook(S o) { try { o.G.MediaPropertiesChanged -= OnProps; o.G.PlaybackInfoChanged -= OnPlay; o.G.TimelinePropertiesChanged -= OnTime; } catch { } }
        void OnProps(GlobalSystemMediaTransportControlsSession g, MediaPropertiesChangedEventArgs e) { lock (_l) foreach (var s in _s) if (s.G.Equals(g) || s.G.SourceAppUserModelId == g.SourceAppUserModelId) { s.PropsDirty = true; Mark(s); } Soon(); }
        static void Mark(S s) => Interlocked.CompareExchange(ref s.Ev, Mono.Now, 0);   // 처음 알게 된 때
        void OnPlay(GlobalSystemMediaTransportControlsSession g, PlaybackInfoChangedEventArgs e) { lock (_l) foreach (var s in _s) if (s.G.Equals(g) || s.G.SourceAppUserModelId == g.SourceAppUserModelId) Mark(s); Soon(); }
        void OnTime(GlobalSystemMediaTransportControlsSession g, TimelinePropertiesChangedEventArgs e) => Soon();

        void Read(S s)
        {
            var g = s.G; string app = g.SourceAppUserModelId ?? ""; var p = new Play { Sid = s.Sid, App = app, AppName = AppNames.Of(app) };
            if (s.PropsDirty || s.P == null)
            {
                s.PropsDirty = false; GlobalSystemMediaTransportControlsSessionMediaProperties mp; try { mp = Audio.Tags.Await(g.TryGetMediaPropertiesAsync(), 4000); } catch { s.PropsDirty = true; throw; }      // 못 읽었으면 다음에 다시 (안 그러면 앞 곡의 제목이 남음)
                 var t = new Track { Title = mp.Title ?? "", Artist = !string.IsNullOrEmpty(mp.Artist) ? mp.Artist : mp.AlbumArtist ?? "", Album = mp.AlbumTitle ?? "" };
                if (t.Artist.EndsWith(" - Topic")) t.Artist = t.Artist.Substring(0, t.Artist.Length - 8);
                if (s.P != null && s.P.T.Key == t.Key) { t.Art = s.P.T.Art; t.Yt = s.P.T.Yt; }
                if (mp.Thumbnail != null) try { using (var st = Audio.Tags.Await(mp.Thumbnail.OpenReadAsync(), 4000)) using (var i = System.IO.WindowsRuntimeStreamExtensions.AsStreamForRead(st)) { var ms = new MemoryStream(); i.CopyTo(ms); t.Art = _art.Put(ms.ToArray()) ?? t.Art; } } catch { }
                if (AppNames.IsBrowser(app)) { var site = AppNames.SiteOf(t.Title); if (site != null) p.AppName = site + " (" + p.AppName + ")"; } p.T = t;
            }
            else { p.T = s.P.T; p.AppName = s.P.AppName; }
            long ev = Interlocked.Exchange(ref s.Ev, 0); var pi = g.GetPlaybackInfo(); var tl = g.GetTimelineProperties();   // 그림을 읽는 동안 바뀔 수 있어 맨 나중에
            p.T.Dur = Math.Max(0, (tl.EndTime - tl.StartTime).TotalSeconds); p.Playing = pi.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing; p.Rate = pi.PlaybackRate ?? 1; if (p.Rate <= 0) p.Rate = 1;
            bool told = tl.LastUpdatedTime.Year > 2000;
            p.At = Mono.Now; p.Pos = s.Pos.Feed(p.T.Key, (tl.Position - tl.StartTime).TotalSeconds, told ? tl.LastUpdatedTime.UtcTicks : 0, told ? (DateTimeOffset.UtcNow - tl.LastUpdatedTime).TotalSeconds : 0, p.T.Dur, p.Playing, p.Rate, p.At, ev); p.Rate = s.Pos.Rate;
            if (pi.IsShuffleActive != null) p.Shuffle = pi.IsShuffleActive; if (pi.AutoRepeatMode != null) p.Repeat = pi.AutoRepeatMode == MediaPlaybackAutoRepeatMode.Track ? "one" : pi.AutoRepeatMode == MediaPlaybackAutoRepeatMode.List ? "all" : "off";
            var c = pi.Controls; void C(bool on, string n) { if (on) p.Can.Add(n); } C(c.IsPlayEnabled || c.IsPlayPauseToggleEnabled, "play"); C(c.IsPauseEnabled || c.IsPlayPauseToggleEnabled, "pause"); C(c.IsNextEnabled, "next"); C(c.IsPreviousEnabled, "prev"); C(c.IsPlaybackPositionEnabled, "seek"); C(c.IsShuffleEnabled, "shuffle"); C(c.IsRepeatEnabled, "repeat"); s.P = p;
        }
        public List<Play> Plays() { lock (_l) return _s.Where(s => s.P != null && !s.P.T.Empty).Select(s => s.P).ToList(); }
        public byte[] Art(string h) => _art.Get(h);
        public List<QueueItem> Queue(string sid) => new List<QueueItem>();
        public bool Cmd(string sid, string c, object v)
        {
            GlobalSystemMediaTransportControlsSession g; lock (_l) g = _s.FirstOrDefault(s => s.Sid == sid)?.G; if (g == null) return false;
            bool Do(IAsyncOperation<bool> op) { try { return Audio.Tags.Await(op, 5000); } catch (Exception ex) { Kit.Log("미디어 조작 실패 (" + c + "): " + ex.Message); return false; } }
            bool ok; switch (c)
            {
                case "play": ok = Do(g.TryPlayAsync()); break; case "pause": ok = Do(g.TryPauseAsync()); break; case "next": ok = Do(g.TrySkipNextAsync()); break; case "prev": ok = Do(g.TrySkipPreviousAsync()); break;
                case "seek": ok = Do(g.TryChangePlaybackPositionAsync((long)((Convert.ToDouble(v) + g.GetTimelineProperties().StartTime.TotalSeconds) * 1e7))); break; case "shuffle": ok = Do(g.TryChangeShuffleActiveAsync(v is bool b && b)); break;
                case "repeat": ok = Do(g.TryChangeAutoRepeatModeAsync(v as string == "one" ? MediaPlaybackAutoRepeatMode.Track : v as string == "all" ? MediaPlaybackAutoRepeatMode.List : MediaPlaybackAutoRepeatMode.None)); break; default: return false;
            }
            if (ok && c == "seek") lock (_l) { var s = _s.FirstOrDefault(x => x.Sid == sid); if (s?.P != null) { s.Pos.Seek(Convert.ToDouble(v), Mono.Now); s.P.Pos = Convert.ToDouble(v); s.P.At = Mono.Now; } }
            Soon(); return ok;
        }
        public void Dispose() { _gone = true; _t.Dispose(); lock (_l) { foreach (var s in _s) Unhook(s); _s.Clear(); } }
    }

    /// <summary>시험용 가짜 재생 (MIDIAS_TEST=1). MIDIAS_TEST_MEDIA 에 처음 상태 JSON 을 줌. 사용자의 진짜 재생은 읽지도 건드리지도 않음</summary>
    public sealed class FakeMedia : IMedia
    {
        public readonly List<Play> List = new List<Play>(); readonly List<QueueItem> _q = new List<QueueItem>(); readonly ArtStore _art; readonly object _l = new object(); public event Action Changed; public readonly List<string> Log = new List<string>();
        public FakeMedia(ArtStore art, string json)
        {
            _art = art; foreach (var o in MiniJson.Arr(string.IsNullOrEmpty(json) ? null : MiniJson.Parse(json)) ?? new List<object>()) { if (MiniJson.Arr(MiniJson.Get(o, "raw")) is List<object> raw) { new System.Threading.Thread(() => Script(o, raw)) { IsBackground = true }.Start(); continue; } var p = Play.From(o); foreach (var c in new[] { "play", "pause", "next", "prev", "seek", "shuffle", "repeat" }) p.Can.Add(c); if (MiniJson.Str(o, "artfile") is string f && File.Exists(f)) p.T.Art = art.Put(File.ReadAllBytes(f)); List.Add(p); foreach (var q in MiniJson.Arr(MiniJson.Get(o, "items")) ?? new List<object>()) _q.Add(QueueItem.From(q)); }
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
                switch (c) { case "play": p.Playing = true; break; case "pause": p.Playing = false; break; case "seek": p.Pos = Convert.ToDouble(v); break; case "shuffle": p.Shuffle = v is bool b && b; break; case "repeat": p.Repeat = v as string; break; case "next": case "prev": p.Pos = 0; p.T = p.T.Copy(); p.T.Title += c == "next" ? " ▸" : " ◂"; p.T.Yt = null; break; case "like": p.Like = v is bool k && k ? 1 : 0; break; case "item": p.Pos = 0; break; default: return false; }
            }
            Changed?.Invoke(); return true;
        }
        /// <summary>'앱을 열었다' 고 치기: 잠시 뒤 새 세션이 생김</summary>
        public void Opened(Track t, string app) { Later.Run(900, () => { lock (_l) { List.RemoveAll(x => x.Sid == "opened"); var p = new Play { Sid = "opened", App = app, AppName = "Opened", T = t.Copy(), Pos = 0, At = Mono.Now, Playing = true }; if (p.T.Dur <= 0) p.T.Dur = 200; foreach (var c in new[] { "play", "pause", "next", "prev", "seek" }) p.Can.Add(c); List.Insert(0, p); } Changed?.Invoke(); }); }
    }
}
