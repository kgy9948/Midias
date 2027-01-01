// 이 PC 에서 곡을 이어 재생: 공식 주소로 앱 · 브라우저를 열고, 새로 생긴 미디어 세션을 찾아 같은 초로 맞춤
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
#if !LINUX
using Microsoft.Win32;
#endif
using NowKit;

namespace Midias
{
    public static class Opener
    {
        /// <summary>열 주소. 유튜브 뮤직에서 듣던 것이면 유튜브 뮤직, 일반 영상이면 유튜브, 스포티파이는 앱이 있으면 앱</summary>
        public static string UrlFor(Track t, double pos)
        {
            if (t.Yt != null) return t.Video ? Links.YtWatch(t.Yt, pos) : Links.YtMusic(t.Yt, pos);
            if (t.Spotify != null) return SpotifyApp ? t.Spotify : Links.Share(t);
            return Links.Web(t.Url);
        }
        /// <summary>null = 재생 시작됨. 주소를 모르는 곡은 공식 검색 화면을 열고(stage "choose") 사용자가 고른 곡이 재생되기를 기다림. 아니면 이유: need-id(제목도 모름) · timeout(열었지만 재생이 확인되지 않음) · failed</summary>
        public static async Task<string> Open(IMedia media, ExtBridge ext, Track t, double pos, bool advancing, CancellationToken ct, Action<string> stage = null, string app = null)
        {
            string url = UrlFor(t, pos + 1); bool find = url == null; if (find) { if (Track.Norm(t.Title) == "") return "need-id"; url = app != null && app.IndexOf("spotify", StringComparison.OrdinalIgnoreCase) >= 0 ? SpotifySearch(t) : Links.YtMusicSearch(t); stage?.Invoke("choose"); }
            long t0 = Mono.Now; double Want() => pos + (advancing ? (Mono.Now - t0) / 1e9 : 0);
            var before = media.Plays().ToDictionary(p => p.Sid, p => p.T.Key + "|" + p.Playing);
            bool viaExt = false;
            if (media is FakeMedia fm) fm.Opened(t, "test");
            else if (find && ext != null && ext.On && url.StartsWith("https://music.")) viaExt = ext.Search(Links.Query(t)); else if (t.Yt != null && ext != null && ext.On) viaExt = ext.Open(t.Yt, t.Video, pos + 1, true);
            if (!viaExt && !(media is FakeMedia)) { try { Go(url); } catch (Exception ex) { Kit.Log("곡 열기 실패: " + ex.Message); return "failed"; } }
            bool Fresh(Play p) => !before.TryGetValue(p.Sid, out var b) || b != p.T.Key + "|" + p.Playing;
            Play Pick() { var l = media.Plays(); if (find) return l.FirstOrDefault(p => p.Playing && Fresh(p) && (p.T.Same(t) || Like(p.T, t))); return l.FirstOrDefault(p => p.T.Same(t)) ?? l.FirstOrDefault(p => Fresh(p) && Like(p.T, t)) ?? (t.Title == "" || t.Yt != null ? l.FirstOrDefault(p => Fresh(p) && (AppNames.IsBrowser(p.App) || p.App == "test")) : null); }
            Func<Play> Pick2 = null; int asked = 0; long until = Mono.True + (find ? 150_000_000_000L : 25_000_000_000L); Play cur = null;
            while (Mono.True < until && !ct.IsCancellationRequested)
            {
                await Task.Delay(250).ConfigureAwait(false); cur = Pick(); if (cur == null) continue;
                if (cur.Playing) break; if (asked++ % 6 == 2) media.Cmd(cur.Sid, "play", null);   // 자동 재생이 막혔으면 재생을 눌러 줌
            }
            if (cur == null || !cur.Playing) return ct.IsCancellationRequested ? "failed" : "timeout";
            if (find) { find = false; var g = cur; Pick2 = () => media.Plays().FirstOrDefault(p => p.Sid == g.Sid); var tab = AppNames.IsBrowser(g.App) ? ext?.Match(g.T) : null; string id = tab?.P.T.Yt ?? g.T.Yt ?? g.T.Spotify; if (id != null) TrackMap.Learn(t, id); }
            for (int i = 0; i < 3; i++)
            {
                await Task.Delay(i == 0 ? 700 : 1300).ConfigureAwait(false); cur = Pick2 != null ? Pick2() : Pick(); if (cur == null) break; double d = Want() - cur.Now;
                if (Math.Abs(d) < 1.2 || !cur.Can.Contains("seek") || (cur.T.Dur > 0 && Want() > cur.T.Dur - 2)) break; media.Cmd(cur.Sid, "seek", Want() + 0.25);
            }
            return null;
        }
#if LINUX
        static bool SpotifyApp => Handlers.Has("spotify");
#else
        static bool SpotifyApp { get { try { using (var k = Registry.ClassesRoot.OpenSubKey(@"spotify\shell\open\command")) return k != null; } catch { return false; } } }
#endif
        static string SpotifySearch(Track t) { if (SpotifyApp) return Links.SpotifySearch(t); return "https://open.spotify.com/search/" + Uri.EscapeDataString(Links.Query(t)); }
#if LINUX
        static void Go(string url) => Kit.Open(url);
#else
        static void Go(string url) => Process.Start(new ProcessStartInfo(url) { UseShellExecute = true })?.Dispose();
#endif
        static bool Like(Track a, Track b) { string x = Track.Norm(a.Title), y = Track.Norm(b.Title); return x != "" && y != "" && (x.Contains(y) || y.Contains(x)); }
    }

    /// <summary>MusiConnect 의 '각자 앱으로' 방식: 내 앱의 위치를 주인과 맞춤. 앱마다 찾아가는 데 걸리는 시간을 배워 다음번에 미리 더함</summary>
    public sealed class OwnFollower
    {
        readonly IMedia _m; readonly ExtBridge _x; Track _t; long _seekAt, _openAt; double _lead; bool _check; public string Note; public double Diff; int _busy;
        public OwnFollower(IMedia m, ExtBridge x) { _m = m; _x = x; }
        public async void Update(Track t, double pos, bool play, bool fresh)
        {
            if (Interlocked.CompareExchange(ref _busy, 1, 0) != 0) return;
            try
            {
                long now = Mono.True; TrackMap.Fill(t); var cur = _m.Plays().FirstOrDefault(p => p.T.Same(t));
                if (cur == null)
                {
                    if (_t != null && _t.Same(t) && now - _openAt < 40_000_000_000L) return; _t = t; _openAt = now; if (!play) return;
                    var err = await Opener.Open(_m, _x, t, pos, true, CancellationToken.None).ConfigureAwait(false); Note = err; return;
                }
                _t = t; Note = null; if (cur.Playing != play) { _m.Cmd(cur.Sid, play ? "play" : "pause", null); return; }
                Diff = cur.Now - pos; if (_check && now - _seekAt > 2_500_000_000L) { _check = false; if (Math.Abs(Diff) < 3) _lead = Math.Max(-1.5, Math.Min(1.5, _lead - Diff * 0.7)); }
                if (play && Math.Abs(Diff) > 0.6 && now - _seekAt > 5_000_000_000L && cur.Can.Contains("seek")) { _seekAt = now; _check = true; _m.Cmd(cur.Sid, "seek", Math.Max(0, pos + _lead)); }
            }
            catch (Exception ex) { Kit.Log("위치 맞추기 실패: " + ex.Message); }
            finally { _busy = 0; }
        }
    }
}
