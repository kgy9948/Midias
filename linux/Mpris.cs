// 이 컴퓨터에서 재생 중인 것: MPRIS (데스크톱 음악 앱 · 브라우저 탭이 세션 버스에 스스로 알리는 곡 정보와 조작). 바뀌었다는 신호가 올 때만 읽음
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using NowKit;
using Tmds.DBus.Protocol;
using Dict = System.Collections.Generic.Dictionary<string, Tmds.DBus.Protocol.VariantValue>;

namespace Midias
{
    public sealed class ArtStore
    {
        readonly Dictionary<string, byte[]> _d = new(); readonly LinkedList<string> _use = new(); readonly object _l = new(); const int Max = 80;
        /// <summary>그림을 320 px JPEG 로 줄여 담고 이름(내용 해시)을 돌려줌</summary>
        public string Put(byte[] raw)
        {
            if (raw == null || raw.Length < 60 || raw.Length > 24 << 20) return null;
            try
            {
                using var c = SkiaSharp.SKCodec.Create(new SkiaSharp.SKMemoryStream(raw)); if (c == null || (long)c.Info.Width * c.Info.Height > 60_000_000) return null; using var im = SkiaSharp.SKBitmap.Decode(raw); if (im == null) return null; double k = Math.Min(1, 320.0 / Math.Max(im.Width, im.Height)); int w = Math.Max(1, (int)(im.Width * k)), h = Math.Max(1, (int)(im.Height * k));
                using var s = SkiaSharp.SKSurface.Create(new SkiaSharp.SKImageInfo(w, h)); s.Canvas.Clear(SkiaSharp.SKColors.White); using var i = SkiaSharp.SKImage.FromBitmap(im); s.Canvas.DrawImage(i, new SkiaSharp.SKRect(0, 0, w, h), new SkiaSharp.SKSamplingOptions(SkiaSharp.SKFilterMode.Linear, SkiaSharp.SKMipmapMode.Linear)); using var o = s.Snapshot(); using var e = o.Encode(SkiaSharp.SKEncodedImageFormat.Jpeg, 85);
                var b = e.ToArray(); var id = Cr.Hex(Cr.Sha(b), 8); Keep(id, b); return id;
            }
            catch (Exception ex) { Kit.Log("그림 읽기: " + ex.Message); return null; }
        }
        public void Keep(string id, byte[] d) { lock (_l) { if (_d.ContainsKey(id)) { _use.Remove(id); _use.AddLast(id); return; } _d[id] = d; _use.AddLast(id); while (_use.Count > Max) { _d.Remove(_use.First.Value); _use.RemoveFirst(); } } }
        public byte[] Get(string id) { if (id == null) return null; lock (_l) return _d.TryGetValue(id, out var d) ? d : null; }
    }

    public static class AppNames
    {
        static readonly (string key, string name)[] Known = { ("google-chrome", "Chrome"), ("chromium", "Chromium"), ("chrome", "Chrome"), ("microsoft-edge", "Edge"), ("msedge", "Edge"), ("brave", "Brave"), ("whale", "웨일"), ("firefox", "Firefox"), ("librewolf", "LibreWolf"), ("zen", "Zen"), ("opera", "Opera"), ("vivaldi", "Vivaldi"), ("spotify", "Spotify"), ("vlc", "VLC"), ("rhythmbox", "Rhythmbox"), ("elisa", "Elisa"), ("strawberry", "Strawberry"), ("mpv", "mpv"), ("tidal", "TIDAL"), ("youtube-music", "YouTube Music"), ("test", "Test") };
        static readonly string[] Browsers = { "google-chrome", "chromium", "chrome", "microsoft-edge", "msedge", "brave", "whale", "firefox", "opera", "vivaldi", "zen", "librewolf", "epiphany" }; static readonly Dictionary<string, string> Told = new();
        internal static void Tell(string app, string name) { lock (Told) Told[app] = name; }
        public static bool IsBrowser(string app) => app != null && Browsers.Any(b => Exe(app) == b || app.StartsWith(b, StringComparison.OrdinalIgnoreCase));
        /// <summary>실행 파일 · 버스 이름 → 비교할 이름표 ("chromium.instance123" · "chrome" · "google-chrome-stable" → 같은 앱끼리 같게)</summary>
        public static string Exe(string app)
        {
            if (app == null) return null; string a = app.ToLowerInvariant(); if (a.EndsWith(".exe")) a = a[..^4]; a = Regex.Replace(a, @"(\.instance.*|-bin|-stable|-browser|-nightly|-esr|-beta)$", ""); return a is "google-chrome" ? "chrome" : a is "microsoft-edge" or "edge" ? "msedge" : a;
        }
        public static string Of(string app)
        {
            if (string.IsNullOrEmpty(app)) return ""; lock (Told) if (Told.TryGetValue(app, out var t) && t.Length > 0) return t; string e = Exe(app); foreach (var (k, n) in Known) if (e == k || e.StartsWith(k)) return n; return e.Length > 0 ? char.ToUpperInvariant(e[0]) + e[1..] : app;
        }
    }

    public sealed class Mpris : IMedia, IDisposable
    {
        const string Pre = "org.mpris.MediaPlayer2.", P = "/org/mpris/MediaPlayer2", I = "org.mpris.MediaPlayer2.Player", Props = "org.freedesktop.DBus.Properties";
        sealed class S { public string Bus, Owner, Sid, App, Name; public uint Pid; public Play P; public Dict V = new(); public PosTrack Pos = new(); public long Ev, Rest; public bool Dirty = true, Plasma; public string ArtUrl, ArtId, TrackId; public double At = double.NaN; public int Step; public readonly SemaphoreSlim One = new(1, 1); }
        readonly ArtStore _art; readonly List<S> _s = new(); readonly object _l = new(); DBusConnection _c; volatile bool _gone; readonly Timer _t; int _busy, _again; public event Action Changed; public string Error; public static string Down;
        public Mpris(ArtStore art) { _art = art; _t = new Timer(_ => _ = Refresh(), null, Timeout.Infinite, Timeout.Infinite); _ = Task.Run(Init); }

        async Task Init()
        {
            for (int i = 0; !_gone; i++)
            {
                try
                {
                    if (DBusAddress.Session is not { } addr) throw new InvalidOperationException("no session bus"); var c = new DBusConnection(addr); await c.ConnectAsync();
                    await c.AddMatchAsync(new MatchRule { Type = MessageType.Signal, Sender = "org.freedesktop.DBus", Interface = "org.freedesktop.DBus", Member = "NameOwnerChanged" }, (Message m, object s) => { var r = m.GetBodyReader(); return (r.ReadString(), r.ReadString(), r.ReadString()); }, (Exception ex, (string n, string was, string now) x, object a, object b) => { if (ex == null && x.n.StartsWith(Pre)) Owner(x.n, x.now); }, ObserverFlags.None, null, null, false);
                    await c.AddMatchAsync(new MatchRule { Type = MessageType.Signal, Interface = Props, Member = "PropertiesChanged", Path = P }, (Message m, object s) => { var r = m.GetBodyReader(); return (m.SenderAsString, r.ReadString(), r.ReadDictionaryOfStringToVariantValue(), r.ReadArrayOfString()); }, (Exception ex, (string who, string iface, Dict d, string[] gone) x, object a, object b) => { if (ex == null && x.iface == I) Got(x.who, x.d, x.gone); }, ObserverFlags.None, null, null, false);
                    await c.AddMatchAsync(new MatchRule { Type = MessageType.Signal, Interface = I, Member = "Seeked", Path = P }, (Message m, object s) => (m.SenderAsString, m.GetBodyReader().ReadInt64()), (Exception ex, (string who, long us) x, object a, object b) => { if (ex != null) return; lock (_l) foreach (var s in _s.Where(s => s.Owner == x.who)) { s.At = x.us / 1e6; s.Step = 0; } Soon(); }, ObserverFlags.None, null, null, false);
                    _c = c; Error = Down = null; foreach (var n in await c.ListServicesAsync()) if (n.StartsWith(Pre)) await Add(n, null); Soon(); await c.DisconnectedAsync(); if (_gone) return; lock (_l) _s.Clear(); _c = null; Changed?.Invoke();
                }
                catch (Exception ex) { Error = Down = ex.Message; if (i == 0) Kit.Log("세션 버스(D-Bus)에 연결하지 못함: " + ex.Message); }
                await Task.Delay(Math.Min(60, 3 << Math.Min(i, 5)) * 1000);
            }
        }
        /// <summary>우리 것 · 다른 것을 그대로 베껴 보여 주는 것은 뺌</summary>
        static bool Skip(string bus) => bus.StartsWith(Pre + "midias") || bus == Pre + "playerctld" || bus.StartsWith(Pre + "kdeconnect");
        void Owner(string bus, string now) { if (Skip(bus)) return; if (now.Length == 0) { lock (_l) _s.RemoveAll(s => s.Bus == bus); Soon(); } else _ = Add(bus, now); }
        async Task Add(string bus, string owner)
        {
            if (Skip(bus)) return; var c = _c; if (c == null) return; try
            {
                owner ??= await Ask(c, "org.freedesktop.DBus", "/org/freedesktop/DBus", "org.freedesktop.DBus", "GetNameOwner", bus, m => m.GetBodyReader().ReadString()); string tail = bus[Pre.Length..], app = tail; var s = new S { Bus = bus, Owner = owner, Sid = tail, Plasma = tail.StartsWith("plasma-browser") };
                // 진짜 실행 파일 이름 (브라우저는 버스 이름만으로 어느 것인지 알 수 없음). Flatpak 이면 대리인의 이름이 나오므로 그때는 버스 이름으로
                try { uint pid = await Ask(c, "org.freedesktop.DBus", "/org/freedesktop/DBus", "org.freedesktop.DBus", "GetConnectionUnixProcessID", owner, m => m.GetBodyReader().ReadUInt32()); s.Pid = pid; string e = Path.GetFileName(new FileInfo("/proc/" + pid + "/exe").LinkTarget ?? File.ReadAllText("/proc/" + pid + "/comm").Trim()); if (e.Length > 0 && !e.Contains("dbus-proxy") && !e.StartsWith("python") && !e.StartsWith("node") && !s.Plasma) app = e; } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or DBusErrorReplyException) { }
                s.App = AppNames.Exe(app); lock (_l) { _s.RemoveAll(x => x.Bus == bus); _s.Add(s); } Soon();
            }
            catch (Exception ex) { Kit.Log("재생 앱 읽기 " + bus + ": " + ex.Message); }
        }
        void Got(string who, Dict d, string[] gone) { lock (_l) foreach (var s in _s.Where(s => s.Owner == who)) { if (d.ContainsKey("PlaybackStatus") || d.ContainsKey("Metadata")) Interlocked.CompareExchange(ref s.Ev, Mono.Now, 0); foreach (var kv in d) s.V[kv.Key] = kv.Value; if (gone.Length > 0) s.Dirty = true; s.Step = 0; } Soon(); }
        void Soon() { try { _t.Change(60, Timeout.Infinite); } catch (ObjectDisposedException) { } }      // 신호가 몰려 와도 한 번에

        static readonly int[] Again = { 300, 1000, 3000 };      // 앱이 위치를 뒤늦게 고치는 일이 있어 잠시 뒤 다시 봄. 그 뒤로는 누가 보고 있고 재생 중일 때만 15초마다
        async Task Refresh()
        {
            if (Interlocked.CompareExchange(ref _busy, 1, 0) != 0) { _again = 1; return; } int next = Timeout.Infinite;
            try
            {
                List<S> l; lock (_l) l = _s.ToList(); await Task.WhenAll(l.Where(s => Mono.True >= s.Rest).Select(Read)); bool play = l.Any(s => s.P?.Playing == true); int k = l.Count == 0 ? 9 : l.Min(s => s.Step); foreach (var s in l) s.Step++;
                next = k < Again.Length ? Again[k] : play && (Hub.UiOpen || Hub.Jam != null || Hub.Node?.Links.Count > 0) ? 15000 : Timeout.Infinite; Changed?.Invoke();
            }
            catch (Exception ex) { Kit.Log("재생 정보 읽기 오류: " + ex.Message); }
            finally { _busy = 0; if (Interlocked.Exchange(ref _again, 0) == 1) Soon(); else try { _t.Change(next, Timeout.Infinite); } catch (ObjectDisposedException) { } }
        }
        /// <summary>창을 열었을 때 등: 위치를 지금 다시</summary>
        public void Look() { lock (_l) foreach (var s in _s) s.Step = 0; Soon(); }
        static string Str(Dict d, string k) { try { return d.TryGetValue(k, out var v) ? v.Type == VariantValueType.String ? v.GetString() : v.Type == VariantValueType.ObjectPath ? v.GetObjectPathAsString() : null : null; } catch (Exception) { return null; } }
        static double Num(Dict d, string k, double def) { if (!d.TryGetValue(k, out var v)) return def; return v.Type switch { VariantValueType.Int64 => v.GetInt64(), VariantValueType.UInt64 => v.GetUInt64(), VariantValueType.Int32 => v.GetInt32(), VariantValueType.UInt32 => v.GetUInt32(), VariantValueType.Double => v.GetDouble(), _ => def }; }
        static bool Flag(Dict d, string k) => d.TryGetValue(k, out var v) && v.Type == VariantValueType.Bool && v.GetBool();
        static string First(Dict d, string k) { if (!d.TryGetValue(k, out var v)) return ""; if (v.Type == VariantValueType.String) return v.GetString(); return v.Type == VariantValueType.Array && v.ItemType == VariantValueType.String ? string.Join(", ", v.GetArray<string>()) : ""; }

        async Task Read(S s)
        {
            var c = _c; if (c == null) return; await s.One.WaitAsync(); try
            {
                if (s.Dirty || s.P == null) { s.Dirty = false; try { s.V = await Ask(c, s.Bus, P, Props, "GetAll", I, m => m.GetBodyReader().ReadDictionaryOfStringToVariantValue()); s.Name ??= await Ask2(c, s.Bus, "org.mpris.MediaPlayer2", "Identity", v => v.GetString()) ?? ""; if (!AppNames.IsBrowser(s.App) && s.Name.Length is > 0 and < 60) AppNames.Tell(s.App, s.Name); } catch { s.Dirty = true; throw; } }
                Dict md = new(); if (s.V.TryGetValue("Metadata", out var mv) && mv.Type == VariantValueType.Dictionary) try { md = mv.GetDictionary<string, VariantValue>(); } catch (Exception) { }
                var t = new Track { Title = Str(md, "xesam:title") ?? "", Artist = First(md, "xesam:artist"), Album = Str(md, "xesam:album") ?? "", Dur = Math.Max(0, Num(md, "mpris:length", 0) / 1e6) }; if (t.Artist.Length == 0) t.Artist = First(md, "xesam:albumArtist"); if (t.Artist.EndsWith(" - Topic")) t.Artist = t.Artist[..^8]; s.TrackId = Str(md, "mpris:trackid");
                string url = Str(md, "xesam:url") ?? ""; if (t.Title.Length == 0 && url.StartsWith("file:")) try { t.Title = Path.GetFileNameWithoutExtension(new Uri(url).LocalPath); } catch (UriFormatException) { }
                var p = new Play { Sid = s.Sid, App = s.App, AppName = AppNames.Of(s.App), T = t };
                // 브라우저가 주소를 알려 주면 확장 프로그램이 없어도 곡을 정확히 앎
                if (url.StartsWith("http")) { var k = Links.Parse(url); if (k?.Yt != null) { t.Yt = k.Yt; t.Video = !url.Contains("music.youtube.com"); if (AppNames.IsBrowser(s.App) || s.Plasma) p.AppName = (t.Video ? "YouTube" : "YouTube Music") + " (" + p.AppName + ")"; } else if (k?.Spotify != null) t.Spotify = k.Spotify; else t.Url = Links.Web(url); }
                if (s.TrackId != null && t.Spotify == null && s.TrackId.Contains("/com/spotify/track/")) t.Spotify = "spotify:track:" + s.TrackId[(s.TrackId.LastIndexOf('/') + 1)..]; if (s.P != null && s.P.T.Key == t.Key) { t.Yt ??= s.P.T.Yt; if (t.Dur <= 0) t.Dur = s.P.T.Dur; }
                t.Art = await Cover(s, Str(md, "mpris:artUrl"), url); p.Playing = Str(s.V, "PlaybackStatus") == "Playing"; p.Rate = Num(s.V, "Rate", 1); if (!(p.Rate > 0)) p.Rate = 1; long ev = Interlocked.Exchange(ref s.Ev, 0);
                double at = s.At; s.At = double.NaN; long now = Mono.Now; if (double.IsNaN(at)) { at = (await Ask2(c, s.Bus, I, "Position", v => (double?)(v.Type == VariantValueType.Int64 ? v.GetInt64() : v.Type == VariantValueType.UInt64 ? v.GetUInt64() : v.Type == VariantValueType.Double ? v.GetDouble() : 0)) ?? 0) / 1e6; now = (now + Mono.Now) / 2; }      // 묻고 답한 가운데 때의 위치
                p.At = now; p.Pos = s.Pos.Feed(t.Key, at, now, 0, t.Dur, p.Playing, p.Rate, now, ev); p.Rate = s.Pos.Rate; if (s.V.ContainsKey("Shuffle")) p.Shuffle = Flag(s.V, "Shuffle"); if (Str(s.V, "LoopStatus") is { } lp) p.Repeat = lp == "Track" ? "one" : lp == "Playlist" ? "all" : "off";
                bool ctl = !s.V.ContainsKey("CanControl") || Flag(s.V, "CanControl"); void C(string k, string n) { if (ctl && Flag(s.V, k)) p.Can.Add(n); } C("CanPlay", "play"); C("CanPause", "pause"); C("CanGoNext", "next"); C("CanGoPrevious", "prev"); C("CanSeek", "seek"); if (ctl && p.Shuffle != null) p.Can.Add("shuffle"); if (ctl && p.Repeat != null) p.Can.Add("repeat"); s.P = p; s.Rest = 0;
            }
            catch (Exception ex) when (ex is TimeoutException or DBusErrorReplyException or DBusConnectionException or DBusConnectionClosedException or InvalidOperationException or OperationCanceledException) { if (ex is TimeoutException) { s.Rest = Mono.True + 60_000_000_000L; Kit.Log("재생 정보에 답하지 않는 앱이 있어 1분 동안 건너뜀"); } }
            finally { s.One.Release(); }
        }
        static System.Net.Http.HttpClient _web;
        /// <summary>표지: 앱이 파일로 준 것만. 인터넷 주소로 준 것(스포티파이 등)은 설정에서 켰을 때만 받음. 없으면 음악 파일 옆의 그림</summary>
        async Task<string> Cover(S s, string u, string song)
        {
            string key = u ?? song; if (key == s.ArtUrl) return s.ArtId; byte[] b = null; try
            {
                if (u?.StartsWith("file:") == true) { string f = new Uri(u).LocalPath; if (File.Exists(f) && new FileInfo(f).Length < 24 << 20) b = await File.ReadAllBytesAsync(f); } else if (u?.StartsWith("data:") == true) { int i = u.IndexOf("base64,"); if (i > 0) b = Convert.FromBase64String(u[(i + 7)..]); }
                else if (u?.StartsWith("https://") == true && Kit.GetBool("art.web", false)) { _web ??= new System.Net.Http.HttpClient { Timeout = TimeSpan.FromSeconds(8), MaxResponseContentBufferSize = 8 << 20 }; b = await _web.GetByteArrayAsync(u); } else if (song?.StartsWith("file:") == true) b = Audio.Tags.Beside(new Uri(song).LocalPath);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or UriFormatException or FormatException or System.Net.Http.HttpRequestException or TaskCanceledException) { }
            s.ArtUrl = key; return s.ArtId = _art.Put(b);
        }

        static async Task<T> Ask<T>(DBusConnection c, string to, string path, string iface, string member, string arg, Func<Message, T> read) { MessageBuffer Msg() { using var w = c.GetMessageWriter(); w.WriteMethodCallHeader(to, path, iface, member, "s", MessageFlags.NoAutoStart); w.WriteString(arg); return w.CreateMessage(); } return await c.CallMethodAsync(Msg(), (Message m, object s) => read(m)).WaitAsync(TimeSpan.FromSeconds(4)); }
        static async Task<T> Ask2<T>(DBusConnection c, string to, string iface, string prop, Func<VariantValue, T> read) { MessageBuffer Msg() { using var w = c.GetMessageWriter(); w.WriteMethodCallHeader(to, P, Props, "Get", "ss", MessageFlags.NoAutoStart); w.WriteString(iface); w.WriteString(prop); return w.CreateMessage(); } try { return await c.CallMethodAsync(Msg(), (Message m, object s) => read(m.GetBodyReader().ReadVariantValue())).WaitAsync(TimeSpan.FromSeconds(4)); } catch (DBusErrorReplyException) { return default; } }
        /// <summary>같은 재생이 둘로 보이면(이름을 둘 내거는 VLC, 브라우저 자신 + KDE 의 브라우저 연동) 하나만</summary>
        public List<Play> Plays() { lock (_l) { var l = _s.Where(s => s.P != null && !s.P.T.Empty).GroupBy(s => (s.Pid > 0 ? s.Pid.ToString() : s.Owner, s.P.T.Key)).Select(g => g.OrderBy(s => s.Sid.Length).First()).ToList(); return l.Where(s => !(s.Plasma && l.Any(o => !o.Plasma && AppNames.IsBrowser(o.App) && Track.Norm(o.P.T.Title) == Track.Norm(s.P.T.Title)))).Select(s => s.P).ToList(); } }
        public byte[] Art(string h) => _art.Get(h); public List<QueueItem> Queue(string sid) => new();
        public bool Cmd(string sid, string cmd, object v)
        {
            S s; lock (_l) s = _s.FirstOrDefault(x => x.Sid == sid); var c = _c; if (s == null || c == null) return false; double N() => Convert.ToDouble(v, System.Globalization.CultureInfo.InvariantCulture);
            MessageBuffer Call(string m) { using var w = c.GetMessageWriter(); w.WriteMethodCallHeader(s.Bus, P, I, m, null, MessageFlags.NoAutoStart); return w.CreateMessage(); }
            MessageBuffer Set(string k, VariantValue x) { using var w = c.GetMessageWriter(); w.WriteMethodCallHeader(s.Bus, P, Props, "Set", "ssv", MessageFlags.NoAutoStart); w.WriteString(I); w.WriteString(k); w.WriteVariant(x); return w.CreateMessage(); }
            MessageBuffer Jump(double to)
            {
                using var w = c.GetMessageWriter(); if (s.TrackId != null && s.TrackId.StartsWith('/') && !s.TrackId.EndsWith("/NoTrack")) { w.WriteMethodCallHeader(s.Bus, P, I, "SetPosition", "ox", MessageFlags.NoAutoStart); w.WriteObjectPath(s.TrackId); w.WriteInt64((long)(to * 1e6)); } else { w.WriteMethodCallHeader(s.Bus, P, I, "Seek", "x", MessageFlags.NoAutoStart); w.WriteInt64((long)((to - (s.P?.Now ?? 0)) * 1e6)); } return w.CreateMessage();
            }
            MessageBuffer q; switch (cmd) { case "play": q = Call("Play"); break; case "pause": q = Call("Pause"); break; case "next": q = Call("Next"); break; case "prev": q = Call("Previous"); break; case "seek": q = Jump(N()); break; case "shuffle": q = Set("Shuffle", VariantValue.Bool(v is true)); break; case "repeat": q = Set("LoopStatus", VariantValue.String(v as string == "one" ? "Track" : v as string == "all" ? "Playlist" : "None")); break; default: return false; }
            try { c.CallMethodAsync(q).WaitAsync(TimeSpan.FromSeconds(5)).GetAwaiter().GetResult(); } catch (Exception ex) { Kit.Log("재생 조작 실패 (" + cmd + "): " + ex.Message); return false; }
            if (cmd == "seek") lock (_l) if (s.P != null) { s.Pos.Seek(N(), Mono.Now); s.P.Pos = N(); s.P.At = Mono.Now; } s.Step = 0; if (cmd is "shuffle" or "repeat") s.Dirty = true; Soon(); return true;
        }
        public void Dispose() { _gone = true; _t.Dispose(); _c?.Dispose(); }
    }

    /// <summary>우리의 MPRIS: 다른 기기에서 나는 음악(또는 MusiConnect 의 음악 파일)을 이 데스크톱의 미디어 키 · 잠금 화면에서 다루게. 보여 줄 것이 있을 때만 이름을 내걺</summary>
    public sealed class OwnMpris : IPathMethodHandler, IDisposable
    {
        const string Bus = "org.mpris.MediaPlayer2.midias", I = "org.mpris.MediaPlayer2.Player", R = "org.mpris.MediaPlayer2", Pr = "org.freedesktop.DBus.Properties"; DBusConnection _c; bool _on, _busy, _again; Dev _d; Play _p; string _was; public static Action Raise;
        public string Path => "/org/mpris/MediaPlayer2"; public bool HandlesChildPaths => false;
        static bool Want => Kit.GetBool("mpris.own", true);
        /// <summary>무엇을 보일지: MusiConnect 파일 → 재생 중인 다른 기기 → 방금까지 다루던 다른 기기. 이 컴퓨터의 앱이 재생 중이면 물러남 (그 앱이 키를 받게)</summary>
        (Dev d, Play p) Choose()
        {
            if (!Want || Hub.Node == null) return default; var ds = Hub.Devs(); var me = ds[0]; var f = me.S.Plays.FirstOrDefault(p => p.Sid == "musiconnect"); if (f != null) return (me, f); if (me.S.Plays.Any(p => p.Playing)) return default;
            var r = ds.Skip(1).Where(d => d.Online && d.S.Main != null).ToList(); var x = r.FirstOrDefault(d => d.S.Main.Playing) ?? r.FirstOrDefault(d => d.Id == _d?.Id); return x == null ? default : (x, x.S.Main);
        }
        public async void Update()
        {
            if (_busy) { _again = true; return; } _busy = true; try
            {
                do
                {
                    _again = false; var (d, p) = Choose(); _d = d; _p = p; if (p == null) { if (_on) { _on = false; _was = null; if (_c != null) await _c.ReleaseNameAsync(Bus); } continue; }
                    if (_c == null) { if (DBusAddress.Session is not { } a) return; var c = new DBusConnection(a); await c.ConnectAsync(); c.AddMethodHandler(this); _c = c; } if (!_on) { _on = await _c.TryRequestNameAsync(Bus, RequestNameOptions.Default); if (!_on) return; }
                    string k = d.Id + p.T.Key + p.T.Art + p.Playing + p.Shuffle + p.Repeat + p.T.Dur + string.Join("", p.Can.OrderBy(x => x)); if (k == _was) continue; _was = k; Signal();
                } while (_again);
            }
            catch (Exception ex) { Kit.Log("미디어 키 연결: " + ex.Message); _c?.Dispose(); _c = null; _on = false; } finally { _busy = false; }
        }
        void Signal() { MessageBuffer M() { using var w = _c.GetMessageWriter(); w.WriteSignalHeader(null, Path, Pr, "PropertiesChanged", "sa{sv}as"); w.WriteString(I); w.WriteDictionary(Player()); w.WriteArray(Array.Empty<string>()); return w.CreateMessage(); } _c.TrySendMessage(M()); }
        static VariantValue S(string s) => VariantValue.String(s ?? ""); static VariantValue B(bool b) => VariantValue.Bool(b);
        string ArtFile() { try { var b = Hub.ArtOf(_d.Id, _p.T.Art); if (b == null) return null; string f = System.IO.Path.Combine(Kit.CacheDir, "cover-" + _p.T.Art + ".jpg"); if (!File.Exists(f)) { foreach (var o in Directory.GetFiles(Kit.CacheDir, "cover-*.jpg")) File.Delete(o); File.WriteAllBytes(f, b); } return new Uri(f).AbsoluteUri; } catch (IOException) { return null; } }
        Dict Player()
        {
            var p = _p; var md = new Tmds.DBus.Protocol.Dict<string, VariantValue> { ["mpris:trackid"] = VariantValue.ObjectPath("/kr/namulabs/midias/" + Cr.Hex(Cr.Sha(Cr.U(p?.T.Key ?? "")), 8)), ["xesam:title"] = S(p?.T.Title), ["xesam:artist"] = VariantValue.Array(new[] { p?.T.Artist ?? "" }), ["xesam:album"] = S(p?.T.Album) }; if (p?.T.Dur > 0) md["mpris:length"] = VariantValue.Int64((long)(p.T.Dur * 1e6)); if (p != null && ArtFile() is { } f) md["mpris:artUrl"] = S(f); bool Can(string c) => p?.Can.Contains(c) == true;
            return new Dict { ["PlaybackStatus"] = S(p == null ? "Stopped" : p.Playing ? "Playing" : "Paused"), ["Metadata"] = md.AsVariantValue(), ["CanPlay"] = B(Can("play")), ["CanPause"] = B(Can("pause")), ["CanGoNext"] = B(Can("next")), ["CanGoPrevious"] = B(Can("prev")), ["CanSeek"] = B(Can("seek")), ["CanControl"] = B(true), ["Rate"] = VariantValue.Double(1), ["MinimumRate"] = VariantValue.Double(1), ["MaximumRate"] = VariantValue.Double(1), ["Volume"] = VariantValue.Double(Math.Max(0, (_d?.S.Vol ?? 0) / 100.0)), ["Position"] = VariantValue.Int64((long)((p?.Now ?? 0) * 1e6)), ["LoopStatus"] = S(p?.Repeat == "one" ? "Track" : p?.Repeat == "all" ? "Playlist" : "None"), ["Shuffle"] = B(p?.Shuffle == true) };
        }
        Dict Root() => new() { ["CanQuit"] = B(false), ["CanRaise"] = B(Raise != null), ["HasTrackList"] = B(false), ["Identity"] = S(_d == null || _d.Me ? "Midias" : "Midias · " + _d.Name), ["DesktopEntry"] = S("midias"), ["SupportedUriSchemes"] = VariantValue.Array(Array.Empty<string>()), ["SupportedMimeTypes"] = VariantValue.Array(Array.Empty<string>()) };
        static readonly byte[] Xml = System.Text.Encoding.UTF8.GetBytes("<interface name=\"" + R + "\"><method name=\"Raise\"/><method name=\"Quit\"/><property name=\"CanQuit\" type=\"b\" access=\"read\"/><property name=\"CanRaise\" type=\"b\" access=\"read\"/><property name=\"HasTrackList\" type=\"b\" access=\"read\"/><property name=\"Identity\" type=\"s\" access=\"read\"/><property name=\"DesktopEntry\" type=\"s\" access=\"read\"/><property name=\"SupportedUriSchemes\" type=\"as\" access=\"read\"/><property name=\"SupportedMimeTypes\" type=\"as\" access=\"read\"/></interface><interface name=\"" + I + "\"><method name=\"Next\"/><method name=\"Previous\"/><method name=\"Pause\"/><method name=\"PlayPause\"/><method name=\"Stop\"/><method name=\"Play\"/><method name=\"Seek\"><arg name=\"Offset\" type=\"x\" direction=\"in\"/></method><method name=\"SetPosition\"><arg name=\"TrackId\" type=\"o\" direction=\"in\"/><arg name=\"Position\" type=\"x\" direction=\"in\"/></method><signal name=\"Seeked\"><arg name=\"Position\" type=\"x\"/></signal><property name=\"PlaybackStatus\" type=\"s\" access=\"read\"/><property name=\"LoopStatus\" type=\"s\" access=\"readwrite\"/><property name=\"Rate\" type=\"d\" access=\"readwrite\"/><property name=\"Shuffle\" type=\"b\" access=\"readwrite\"/><property name=\"Metadata\" type=\"a{sv}\" access=\"read\"/><property name=\"Volume\" type=\"d\" access=\"readwrite\"/><property name=\"Position\" type=\"x\" access=\"read\"/><property name=\"CanGoNext\" type=\"b\" access=\"read\"/><property name=\"CanGoPrevious\" type=\"b\" access=\"read\"/><property name=\"CanPlay\" type=\"b\" access=\"read\"/><property name=\"CanPause\" type=\"b\" access=\"read\"/><property name=\"CanSeek\" type=\"b\" access=\"read\"/><property name=\"CanControl\" type=\"b\" access=\"read\"/></interface>");
        public ValueTask HandleMethodAsync(MethodContext x)
        {
            if (x.IsDBusIntrospectRequest) { x.ReplyIntrospectXml(new ReadOnlyMemory<byte>[] { Xml }, ReadOnlySpan<string>.Empty); return default; } string iface = x.Request.InterfaceAsString, m = x.Request.MemberAsString; var r = x.Request.GetBodyReader(); void Ok() { if (x.NoReplyExpected) return; using var w = x.CreateReplyWriter(null); x.Reply(w.CreateMessage()); } void Go(string c, object v = null) { var d = _d; var p = _p; if (d != null && p != null) _ = Hub.Do(d.Id, p.Sid, c, v); }
            if (iface == Pr)
            {
                string of = r.ReadString(); var all = of == R ? Root() : Player(); if (m == "GetAll") { using var w = x.CreateReplyWriter("a{sv}"); w.WriteDictionary(all); x.Reply(w.CreateMessage()); return default; } string k = r.ReadString();
                if (m == "Get") { if (!all.TryGetValue(k, out var v)) { x.ReplyError("org.freedesktop.DBus.Error.UnknownProperty", k); return default; } using var w = x.CreateReplyWriter("v"); w.WriteVariant(v); x.Reply(w.CreateMessage()); return default; }
                if (m == "Set") { var v = r.ReadVariantValue(); if (k == "Shuffle" && v.Type == VariantValueType.Bool) Go("shuffle", v.GetBool()); else if (k == "LoopStatus" && v.Type == VariantValueType.String) Go("repeat", v.GetString() == "Track" ? "one" : v.GetString() == "Playlist" ? "all" : "off"); else if (k == "Volume" && v.Type == VariantValueType.Double && _d != null) _ = Hub.Do(_d.Id, null, "vol", Math.Round(Math.Clamp(v.GetDouble(), 0, 1) * 100)); Ok(); return default; }
            }
            else if (iface == R && m == "Raise") { Raise?.Invoke(); Ok(); return default; }
            else if (iface == I) { switch (m) { case "PlayPause": Go("toggle"); break; case "Play": Go("play"); break; case "Pause": case "Stop": Go("pause"); break; case "Next": Go("next"); break; case "Previous": Go("prev"); break; case "Seek": Go("seek", Math.Max(0, (_p?.Now ?? 0) + r.ReadInt64() / 1e6)); break; case "SetPosition": r.ReadObjectPathAsString(); Go("seek", r.ReadInt64() / 1e6); break; default: x.ReplyUnknownMethodError(); return default; } Ok(); return default; }
            x.ReplyUnknownMethodError(); return default;
        }
        public void Dispose() { _c?.Dispose(); _c = null; }
    }

    /// <summary>잠들었다 깸 · 망이 바뀜: 기다리지 않고 바로 기기들을 다시 찾음 (systemd-logind · 네트워크 신호)</summary>
    static class Awake
    {
        static DBusConnection _c; static Timer _t;
        public static async void Watch()
        {
            _t = new Timer(_ => { try { var n = Hub.Node; if (n == null) return; n.Announce(); foreach (var p in n.Peers) if (n.LinkOf(p.Id) == null) n.Retry(p.Id); } catch (Exception ex) { Kit.Log("다시 찾기: " + ex.Message); } }, null, -1, -1); System.Net.NetworkInformation.NetworkChange.NetworkAddressChanged += (s, e) => _t.Change(1500, -1);
            try { var c = new DBusConnection(DBusAddress.System); await c.ConnectAsync(); _c = c; await c.AddMatchAsync(new MatchRule { Type = MessageType.Signal, Interface = "org.freedesktop.login1.Manager", Member = "PrepareForSleep", Path = "/org/freedesktop/login1" }, (Message m, object s) => m.GetBodyReader().ReadBool(), (Exception ex, bool going, object a, object b) => { if (ex != null) return; if (going) { if (Hub.Jam == null) return; Kit.Log("잠들기 전에 MusiConnect 를 끝냄"); Hub.StopJam(); } else { Sleeper.Woke(); Links2(); _t.Change(1500, -1); (Hub.Media as Mpris)?.Look(); } }, ObserverFlags.None, null, null, false); } catch (Exception ex) { Kit.Log("잠들기 알림을 받을 수 없음: " + ex.Message); }
        }
        /// <summary>잠든 사이에 끊긴 줄을 붙들고 있지 않게</summary>
        static void Links2() { foreach (var l in Hub.Node?.Links ?? new List<Link>()) l.Ch.Dispose(); }
    }
}
