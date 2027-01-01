// 재생 정보 모델과 JSON. Android core/Model.kt 와 같은 이름을 씀
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using NowKit;
using J = System.Collections.Generic.Dictionary<string, object>;

namespace Midias
{
    public sealed class Track
    {
        public string Title = "", Artist = "", Album = "";
        public double Dur;                       // 초 (모르면 0)
        public string Yt, Spotify, Url;          // 유튜브 영상 ID · spotify:track:… · 그 밖의 웹 주소
        public bool Video;                       // 유튜브 뮤직이 아니라 일반 유튜브 영상
        public string Art;                       // 그림 이름 (내용 해시)
        /// <summary>같은 곡인지 견주는 열쇠 (띄어쓰기 · 대소문자 · 괄호 속 덧말 무시)</summary>
        public string Key => Norm(Title) + "|" + Norm(Artist);
        public bool Empty => string.IsNullOrWhiteSpace(Title) && Yt == null && Spotify == null && Url == null;
        public static string Norm(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            var sb = new StringBuilder(); int depth = 0;
            foreach (char c0 in s.Normalize(NormalizationForm.FormKC).ToLowerInvariant())
            {
                char c = c0;
                if (c == '(' || c == '[' || c == '{') depth++;
                else if (c == ')' || c == ']' || c == '}') depth = Math.Max(0, depth - 1);
                else if (depth == 0 && char.IsLetterOrDigit(c)) sb.Append(c);
            }
            string r = sb.ToString();
            if (r.EndsWith("topic") && r.Length > 5) r = r.Substring(0, r.Length - 5);   // 유튜브 자동 채널 "가수 - Topic"
            return r == "" ? new string(s.Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant() : r;
        }
        public bool Same(Track o) => o != null && ((Yt != null && Yt == o.Yt) || (Spotify != null && Spotify == o.Spotify) || (Key.Length > 1 && Key == o.Key));
        public J ToJson() { var j = MiniJson.O("title", Title, "artist", Artist, "album", Album, "dur", Math.Round(Dur, 2)); if (Yt != null) j["yt"] = Yt; if (Video) j["video"] = true; if (Spotify != null) j["sp"] = Spotify; if (Url != null) j["url"] = Url; if (Art != null) j["art"] = Art; return j; }
        public static Track From(object j) => j == null ? new Track() : new Track
        {
            Title = S(j, "title", 300), Artist = S(j, "artist", 300), Album = S(j, "album", 300), Dur = Num(j, "dur", 0, 864000),
            Yt = Links.YtId(MiniJson.Str(j, "yt")), Video = MiniJson.Bool(j, false, "video"), Spotify = Links.SpotifyUri(MiniJson.Str(j, "sp")), Url = Links.Web(MiniJson.Str(j, "url")), Art = Hash(MiniJson.Str(j, "art")),
        };
        internal static string S(object j, string k, int max) { var s = MiniJson.Str(j, k) ?? ""; return s.Length > max ? s.Substring(0, max) : s; }
        internal static double Num(object j, string k, double lo, double hi) { double d = MiniJson.Num(j, 0, k); return double.IsNaN(d) ? lo : Math.Max(lo, Math.Min(hi, d)); }
        internal static string Hash(string h) => h != null && h.Length == 16 && h.All(c => c >= '0' && c <= '9' || c >= 'a' && c <= 'f') ? h : null;
        public Track Copy() => (Track)MemberwiseClone();
    }

    /// <summary>재생 중인 앱 하나 (미디어 세션)</summary>
    public sealed class Play
    {
        public string Sid = "", App = "", AppName = "";
        public Track T = new Track();
        public double Pos; public long At = Mono.Now;   // At 시각에 Pos 초
        public double Rate = 1; public bool Playing; public bool Hold;   // Hold: 재생 중이지만 불러오느라(또는 광고라) 위치가 멈춰 있음
        public bool? Shuffle; public string Repeat;      // Repeat: null(모름) · off · one · all
        public int Like = -1;                            // -1 모름 · 0 · 1
        public string Quality;                           // 알 수 있을 때만 (예: 48 kHz · 256 kbps)
        public HashSet<string> Can = new HashSet<string>();
        public List<KeyValuePair<string, string>> Extra = new List<KeyValuePair<string, string>>();   // 앱이 내놓은 다른 단추 (id, 이름)
        public bool HasQueue;
        public double LoopA, LoopB;                       // 구간 되풀이 중이면 LoopB > 0 (초)
        public double Now { get { double p = Playing && !Hold ? Pos + (Mono.Now - At) / 1e9 * Rate : Pos; if (T.Dur > 0) p = Math.Min(p, T.Dur); return Math.Max(0, p); } }

        public Play Copy() => (Play)MemberwiseClone();
        public J ToJson()
        {
            var j = MiniJson.O("sid", Sid, "app", App, "name", AppName, "tr", T.ToJson(), "pos", Math.Round(Now, 3), "rate", Rate, "play", Playing, "can", Can.OrderBy(x => x).Cast<object>().ToList());
            if (Shuffle != null) j["shuffle"] = Shuffle.Value; if (Repeat != null) j["repeat"] = Repeat; if (Like >= 0) j["like"] = Like == 1; if (Quality != null) j["quality"] = Quality;
            if (HasQueue) j["queue"] = true; if (Hold) j["hold"] = true; if (LoopB > 0) j["loop"] = new List<object> { Math.Round(LoopA, 2), Math.Round(LoopB, 2) };
            if (Extra.Count > 0) j["extra"] = Extra.Select(x => (object)MiniJson.O("id", x.Key, "name", x.Value)).ToList();
            return j;
        }
        public static Play From(object j)
        {
            var p = new Play { Sid = Track.S(j, "sid", 120), App = Track.S(j, "app", 160), AppName = Track.S(j, "name", 80), T = Track.From(MiniJson.Get(j, "tr")), Pos = Track.Num(j, "pos", 0, 864000), Rate = MiniJson.Num(j, 1, "rate"), Playing = MiniJson.Bool(j, false, "play"), HasQueue = MiniJson.Bool(j, false, "queue"), Hold = MiniJson.Bool(j, false, "hold") };
            if (p.Rate <= 0 || p.Rate > 4) p.Rate = 1;
            foreach (var c in MiniJson.Arr(MiniJson.Get(j, "can")) ?? new List<object>()) if (c is string s && s.Length < 20 && p.Can.Count < 30) p.Can.Add(s);
            if (MiniJson.Get(j, "shuffle") is bool sh) p.Shuffle = sh;
            if (MiniJson.Str(j, "repeat") is string r && (r == "off" || r == "one" || r == "all")) p.Repeat = r;
            if (MiniJson.Get(j, "like") is bool lk) p.Like = lk ? 1 : 0;
            if (MiniJson.Arr(MiniJson.Get(j, "loop")) is List<object> lp && lp.Count == 2 && lp[0] is double la && lp[1] is double lb && la >= 0 && lb > la && lb < 864000) { p.LoopA = la; p.LoopB = lb; }
            var q = Track.S(j, "quality", 60); if (q != "") p.Quality = q;
            foreach (var x in (MiniJson.Arr(MiniJson.Get(j, "extra")) ?? new List<object>()).Take(12)) p.Extra.Add(new KeyValuePair<string, string>(Track.S(x, "id", 200), Track.S(x, "name", 60)));
            return p;
        }
    }

    public sealed class OutDev
    {
        public string Id = "", Name = "", Kind = "speaker"; public bool On;   // Kind: speaker · head · bt · hdmi · usb · cast
        public J ToJson() => MiniJson.O("id", Id, "name", Name, "kind", Kind, "on", On);
        public static OutDev From(object j) => new OutDev { Id = Track.S(j, "id", 200), Name = Track.S(j, "name", 100), Kind = Track.S(j, "kind", 12), On = MiniJson.Bool(j, false, "on") };
    }

    public sealed class DevState
    {
        public List<Play> Plays = new List<Play>();
        public int Vol = -1; public bool Mute;
        public List<OutDev> Outs = new List<OutDev>(); public bool CanOut;
        public double Sleep;                         // 남은 초 (0 = 꺼짐)
        public long SleepAt = 0;                     // 받은 쪽에서 계산한 끝나는 시각 (Mono)
        public string Open = "yes";                  // 이어 듣기를 받을 수 있는지: yes · tap(알림을 눌러야 함) · no
        public bool NeedAccess;                      // 폰에서 알림 접근을 아직 허용하지 않음
        public HashSet<string> Feats = new HashSet<string>(); public bool Has(string f) => Feats.Contains(f);   // 0.10 부터: 그 기기가 할 줄 아는 것 (night · today · dj). 0.9.x 는 보내지 않으므로 비어 있음
        public string Night; public bool Fading;     // 함께 멈추기로 한 약속 · 지금 소리를 줄이는 중
        /// <summary>이 판이 할 줄 아는 것</summary>
        public static readonly string[] Mine = { "night", "today", "dj", "keep", "loop" };
        /// <summary>가장 볼 만한 것: 재생 중인 것 먼저</summary>
        public Play Main => Plays.FirstOrDefault(p => p.Playing) ?? Plays.FirstOrDefault();
        public OutDev Out => Outs.FirstOrDefault(o => o.On) ?? Outs.FirstOrDefault();
        public J ToJson()
        {
            var j = MiniJson.O("t", "state", "plays", Plays.Select(p => (object)p.ToJson()).ToList(), "vol", Vol, "mute", Mute, "outs", Outs.Select(o => (object)o.ToJson()).ToList(), "canout", CanOut, "open", Open);
            double left = SleepAt > 0 ? (SleepAt - Mono.Now) / 1e9 : 0; if (left > 0) j["sleep"] = Math.Round(left);
            if (NeedAccess) j["access"] = false; if (Feats.Count > 0) j["feat"] = Feats.OrderBy(x => x).Cast<object>().ToList(); if (Night != null) j["night"] = Night; if (Fading) j["fading"] = true;
            return j;
        }
        public static DevState From(object j)
        {
            var s = new DevState { Vol = (int)MiniJson.Num(j, -1, "vol"), Mute = MiniJson.Bool(j, false, "mute"), CanOut = MiniJson.Bool(j, false, "canout"), Sleep = Track.Num(j, "sleep", 0, 86400), Open = Track.S(j, "open", 5), NeedAccess = !MiniJson.Bool(j, true, "access") };
            foreach (var p in (MiniJson.Arr(MiniJson.Get(j, "plays")) ?? new List<object>()).Take(12)) s.Plays.Add(Play.From(p));
            foreach (var o in (MiniJson.Arr(MiniJson.Get(j, "outs")) ?? new List<object>()).Take(20)) s.Outs.Add(OutDev.From(o));
            foreach (var x in (MiniJson.Arr(MiniJson.Get(j, "feat")) ?? new List<object>()).Take(30)) if (x is string f && f.Length < 20) s.Feats.Add(f); var ng = Track.S(j, "night", 40); if (ng != "") s.Night = ng; s.Fading = MiniJson.Bool(j, false, "fading");
            if (s.Sleep > 0) s.SleepAt = Mono.Now + (long)(s.Sleep * 1e9);
            return s;
        }
    }

    public sealed class QueueItem
    {
        public string Id = "", Title = "", Artist = ""; public bool Now;
        public J ToJson() => MiniJson.O("id", Id, "title", Title, "artist", Artist, "now", Now);
        public static QueueItem From(object j) => new QueueItem { Id = Track.S(j, "id", 200), Title = Track.S(j, "title", 300), Artist = Track.S(j, "artist", 300), Now = MiniJson.Bool(j, false, "now") };
    }

    /// <summary>이 기기의 재생을 읽고 다루는 쪽 (Windows 미디어 세션 · 시험용 가짜 · 내장 플레이어)</summary>
    public interface IMedia
    {
        event Action Changed;
        List<Play> Plays();
        /// <summary>c: play pause next prev seek(초) shuffle(bool) repeat(off/one/all) like(bool) extra(id) item(대기열 id)</summary>
        bool Cmd(string sid, string c, object v);
        byte[] Art(string hash);
        List<QueueItem> Queue(string sid);
    }
}
