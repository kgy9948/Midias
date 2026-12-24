// 공식 링크만 다룸: 유튜브 · 유튜브 뮤직 · 스포티파이 주소에서 곡을 알아내고, 열 주소를 만든다 (로그인 정보 · 비공개 API 없음)
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Midias
{
    public static class Links
    {
        static readonly Regex Yt = new Regex(@"^[A-Za-z0-9_-]{11}$");
        static readonly Regex YtUrl = new Regex(@"^https?://(?:[a-z0-9-]+\.)?(?:youtube\.com|youtube-nocookie\.com)/(?:watch\?(?:[^#]*&)?v=|shorts/|embed/|live/|v/)([A-Za-z0-9_-]{11})(?:[?&#/]|$)", RegexOptions.IgnoreCase);
        static readonly Regex YtShort = new Regex(@"^https?://youtu\.be/([A-Za-z0-9_-]{11})(?:[?&#/]|$)", RegexOptions.IgnoreCase);
        static readonly Regex YtThumb = new Regex(@"^https?://i\d?\.ytimg\.com/(?:vi|vi_webp)/([A-Za-z0-9_-]{11})/", RegexOptions.IgnoreCase);
        static readonly Regex Sp = new Regex(@"^spotify:(track|episode):([A-Za-z0-9]{22})$");
        static readonly Regex SpUrl = new Regex(@"^https?://open\.spotify\.com/(?:intl-[a-z]+/)?(track|episode)/([A-Za-z0-9]{22})(?:[?#/]|$)", RegexOptions.IgnoreCase);

        /// <summary>영상 ID · 주소 · 미리보기 그림 주소 → 11글자 ID (아니면 null)</summary>
        public static string YtId(string s)
        {
            if (string.IsNullOrEmpty(s)) return null; s = s.Trim();
            if (Yt.IsMatch(s)) return s;
            foreach (var r in new[] { YtUrl, YtShort, YtThumb }) { var m = r.Match(s); if (m.Success) return m.Groups[1].Value; }
            return null;
        }
        public static string SpotifyUri(string s)
        {
            if (string.IsNullOrEmpty(s)) return null; s = s.Trim();
            if (Sp.IsMatch(s)) return s;
            var m = SpUrl.Match(s); return m.Success ? "spotify:" + m.Groups[1].Value.ToLowerInvariant() + ":" + m.Groups[2].Value : null;
        }
        /// <summary>http(s) 주소만 통과</summary>
        public static string Web(string s) => !string.IsNullOrEmpty(s) && s.Length < 2000 && Uri.TryCreate(s.Trim(), UriKind.Absolute, out var u) && (u.Scheme == "http" || u.Scheme == "https") ? u.AbsoluteUri : null;

        /// <summary>붙여 넣은 글에서 곡 (주소가 아니면 null)</summary>
        public static Track Parse(string text)
        {
            foreach (var w in (text ?? "").Split(' ', '\n', '\r', '\t'))
            {
                if (w.Length < 12) continue;
                if (!w.StartsWith("http") && !w.StartsWith("spotify:")) continue;
                var y = YtId(w); if (y != null) return new Track { Yt = y, Video = w.IndexOf("music.youtube.com", StringComparison.OrdinalIgnoreCase) < 0 };
                var s = SpotifyUri(w); if (s != null) return new Track { Spotify = s };
                var u = Web(w); if (u != null) return new Track { Url = u };
            }
            return null;
        }

        public static bool IsMusicApp(string app) => app != null && (app.IndexOf("youtube.music", StringComparison.OrdinalIgnoreCase) >= 0 || app.IndexOf("music.youtube", StringComparison.OrdinalIgnoreCase) >= 0 || app == "ytmusic");
        public static string YtMusic(string id, double pos) => "https://music.youtube.com/watch?v=" + id + (pos >= 1 ? "&t=" + (int)pos : "");
        public static string YtWatch(string id, double pos) => "https://www.youtube.com/watch?v=" + id + (pos >= 1 ? "&t=" + (int)pos + "s" : "");
        public static string YtMusicSearch(Track t) => "https://music.youtube.com/search?q=" + Uri.EscapeDataString(Query(t));
        public static string SpotifySearch(Track t) => "spotify:search:" + Uri.EscapeDataString(Query(t));
        public static string Query(Track t) => ((t.Title ?? "") + " " + (t.Artist ?? "")).Trim();
        /// <summary>곡에 맞는 웹 주소 (공유 · 붙여 넣기용)</summary>
        public static string Share(Track t, bool music = true) => t.Yt != null ? (music ? YtMusic(t.Yt, 0) : YtWatch(t.Yt, 0)) : t.Spotify != null ? "https://open.spotify.com/" + t.Spotify.Substring(8).Replace(':', '/') : t.Url;
    }
}
