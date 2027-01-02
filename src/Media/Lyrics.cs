// 가사 찾기 · 줄 고르기 · 싱크 보정. 인터넷(LRCLIB)은 사용자가 켰을 때만 씀
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using NowKit;

namespace Midias
{
    /// <summary>인터넷 (가사를 켰을 때만)</summary>
    static class Web
    {
        static HttpClient _h; internal static HttpClient H
        {
            get
            {
                if (_h != null) return _h; System.Net.ServicePointManager.SecurityProtocol |= System.Net.SecurityProtocolType.Tls12;
                var h = new HttpClient(new HttpClientHandler { AutomaticDecompression = System.Net.DecompressionMethods.GZip | System.Net.DecompressionMethods.Deflate, UseCookies = false }) { Timeout = TimeSpan.FromSeconds(12), MaxResponseContentBufferSize = 8 << 20 };
                h.DefaultRequestHeaders.UserAgent.ParseAdd("Midias/" + Kit.Version); return _h = h;
            }
        }
    }

    public sealed class Lyric
    {
        public List<KeyValuePair<double, string>> Lines = new List<KeyValuePair<double, string>>(); public bool Synced; public string From;
        public double Dur;                      // 이 가사를 만든 음원의 길이 (모르면 0)
        /// <summary>듣는 곡과 음원 길이가 다름: 다른 버전의 가사라 시각이 어긋날 수 있음 (초, + 면 가사 쪽이 긺)</summary>
        public double Off(double dur) => Dur > 0 && dur > 0 && Math.Abs(Dur - dur) > Lyrics.Near ? Dur - dur : 0;
        static readonly Regex Tm = new Regex(@"\[(\d{1,3}):(\d{1,2})(?:[.:](\d{1,3}))?\]", RegexOptions.Compiled), Word = new Regex(@"<\d{1,3}:\d{1,2}(?:[.:]\d{1,3})?>\s?", RegexOptions.Compiled);      // 낱말마다 적힌 시각은 화면에 보이지 않게
        public static Lyric Parse(string s, string from)
        {
            var l = new Lyric { From = from }; double off = 0; var mo = Regex.Match(s, @"\[offset:\s*([+-]?\d+)\]", RegexOptions.IgnoreCase); if (mo.Success) off = double.Parse(mo.Groups[1].Value, CultureInfo.InvariantCulture) / 1000;
            var ml = Regex.Match(s, @"\[length:\s*(\d+):(\d+(?:\.\d+)?)\]", RegexOptions.IgnoreCase); if (ml.Success && double.TryParse(ml.Groups[2].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double sec)) l.Dur = int.Parse(ml.Groups[1].Value) * 60 + sec;
            foreach (var raw in s.Replace("\r", "").Split('\n')) { var ms = Tm.Matches(raw); if (ms.Count == 0) { if (!Regex.IsMatch(raw, @"^\s*\[[a-z]+:", RegexOptions.IgnoreCase)) l.Lines.Add(new KeyValuePair<double, string>(-1, raw.Trim())); continue; } string text = Word.Replace(Tm.Replace(raw, ""), "").Trim(); foreach (Match m in ms) { string f = m.Groups[3].Value; l.Lines.Add(new KeyValuePair<double, string>(Math.Max(0, int.Parse(m.Groups[1].Value) * 60 + int.Parse(m.Groups[2].Value) + (f == "" ? 0 : int.Parse(f) / Math.Pow(10, f.Length)) - off), text)); } }
            l.Synced = l.Lines.Count(x => x.Key >= 0) >= 2; if (l.Synced) l.Lines = l.Lines.Where(x => x.Key >= 0).OrderBy(x => x.Key).ToList(); else l.Lines = l.Lines.Select(x => new KeyValuePair<double, string>(-1, x.Value)).ToList(); if (!l.Synced)
            {
                int end = l.Lines.FindLastIndex(x => x.Value.Trim(' ', '\t', '\u200b', '\ufeff', '\u3000').Length > 0) + 1;
                l.Lines.RemoveRange(end, l.Lines.Count - end);
            }
            return l.Lines.Any(x => x.Value != "") ? l : null;
        }
        const double Lead = 0.03;               // 그리는 데 걸리는 만큼 미리
        /// <summary>pos 초에 보일 줄. cur 를 주면 위치가 조금(0.3초) 뒤로 고쳐질 때 앞줄로 돌아가 깜박이지 않음</summary>
        public int At(double pos, int cur = -1) { int k = -1; for (int i = 0; i < Lines.Count && Lines[i].Key <= pos + Lead; i++) k = i; return cur == k + 1 && cur >= 0 && cur < Lines.Count && Lines[cur].Key - pos < 0.3 ? cur : k; }
        /// <summary>다음 줄까지 남은 초 (없으면 1)</summary>
        public double Next(double pos) { foreach (var l in Lines) if (l.Key > pos + Lead) return l.Key - pos - Lead; return 1; }
    }

    /// <summary>가사 싱크 보정 (ms, + 면 가사를 늦게). 곡마다 · 듣는 장치마다 따로 기억</summary>
    public static class LyricSync
    {
        public const int Step = 100, Max = 10000, BtDefault = 150;       // Windows 앱은 블루투스가 늦게 들리는 만큼을 모름 → 흔한 만큼을 처음 값으로
        static Dictionary<string, object> _d; static readonly object L = new object(); static string PathOf => Path.Combine(Kit.DataDir, "lyrics-sync.json");
        static Dictionary<string, object> D => _d ?? (_d = Store.Map(PathOf));
        static int? Get(string k) { lock (L) return D.TryGetValue(k, out var v) && v is double d ? (int)d : v is int i ? i : (int?)null; }
        static void Put(string k, int? v) { lock (L) { if (v == null) D.Remove(k); else { Store.Trim(D, 4000); D[k] = (double)Math.Max(-Max, Math.Min(Max, v.Value)); } try { Store.Write(PathOf, MiniJson.Write(D)); } catch (Exception ex) { Kit.Log("가사 싱크 저장 실패: " + ex.Message); } } }
        static string SongKey(Track t) => "song|" + t.Key;
        static string OutKey(string dev, OutDev o) => "out|" + dev + "|" + o?.Kind + "|" + o?.Name;
        public static int Song(Track t) => Get(SongKey(t)) ?? 0;
        public static void SetSong(Track t, int? ms) => Put(SongKey(t), ms == 0 ? null : ms);
        /// <summary>kind: 기기 종류. 폰은 앱이 블루투스 지연을 알고 위치에 넣어 주므로 처음 값이 0</summary>
        public static int Out(string dev, string kind, OutDev o) => Get(OutKey(dev, o)) ?? (kind == "pc" && o?.Kind == "bt" ? BtDefault : 0);
        public static void SetOut(string dev, OutDev o, int? ms) => Put(OutKey(dev, o), ms);
    }

    public static class LyricMood
    {
        public static bool Enabled => Kit.GetBool("lyrics.mood", false);
        public static readonly string[] Styles = { "auto", "meme", "pixel", "mono", "cinema", "game", "soft", "energy", "jazz", "pop", "night", "p3", "p4", "p5", "off" };
        public static string Pref(Track t) => "lyrics.design." + Cr.Hex(Cr.Sha(Cr.U(t.Key)), 12);
        public static string Of(Track t)
        {
            if (t == null || !Enabled) return "";
            var choice = Kit.Get(Pref(t), "auto");
            if (choice == "off") return "";
            return choice != "auto" && Styles.Contains(choice) ? choice : Auto(t);
        }
        internal static string Auto(Track t)
        {
            string id = Track.Norm(Lyrics.OriginalTitle(t.Title ?? ""));
            string artist = Track.Norm(t.Artist);
            var series = Regex.Match((t.Album + " " + t.Title).Normalize(NormalizationForm.FormKC),
                @"(?:persona|페르소나|ペルソナ|(?<![\p{L}\d])p)[\s:_-]*([345])(?!\d)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            if (series.Success) return "p" + series.Groups[1].Value;
            switch (id)
            {
                case "massdestruction": case "itsgoingdownnow": case "coloryournight":
                case "burnmydread": case "changingseasons": case "キミの記憶": case "memoriesofyou":
                    if (id == "massdestruction" || id == "changingseasons" || id == "memoriesofyou")
                        if (!Regex.IsMatch(artist, "lotusjuice|kawamura|kitajoh|meguro|takahashi|atlus")) break;
                    return "p3";
                case "reachouttothetruth": case "pursuingmytrueself": case "timetomakehistory":
                case "heaven": case "shadowworld": case "youraffection": case "heartbeatheartbreak":
                    if ((id == "heaven" || id == "shadowworld" || id == "youraffection") &&
                        !Regex.IsMatch(artist, "hirata|平田志穂子|meguro|atlus")) break;
                    return "p4";
                case "lifewillchange": case "lastsurprise": case "riversinthedesert":
                case "beneaththemask": case "takeover": case "wakeupgetupgetoutthere":
                    if (id == "takeover" && !artist.Contains("lyn")) break;
                    return "p5";
            }
            if (id == "nyancat" || id == "nyanyanyanyanyanyanya" || id == "caramelldansen" || id == "runninginthe90s") return "pixel";
            if (id == "badapple" || id == "badapplefeatnomico" || id == "coffindance" ||
                id == "astronomia" && (artist.Contains("vicetone") || artist.Contains("tonyigy"))) return "mono";
            if (id == "nevergonnagiveyouup" || id == "rickroll" || id == "gangnamstyle" || id == "강남스타일" ||
                id == "trololo" || id == "wearenumberone" || id == "bakamitai" || id == "ばかみたい" ||
                id == "allstar" && artist.Contains("smashmouth") || id == "sandstorm" && artist.Contains("darude") ||
                id == "shootingstars" && artist.Contains("bagraiders")) return "meme";
            if (id == "wantyougone" && Lyrics.PortalCredit(t.Artist) ||
                id == "kakera" && (Lyrics.KakeraHint(t) || artist.Contains("clth"))) return "game";
            string known = Detect(t.Title + " " + t.Album);
            return known != "" ? known : "night";
        }
        public static string Detect(string meta)
        {
            var s = meta.Normalize(NormalizationForm.FormKC).ToLowerInvariant();
            if (Regex.IsMatch(s, @"\b(persona [345]|djmax|game ost|game soundtrack|final fantasy|undertale|genshin impact|minecraft|arcade|bgm)\b|페르소나|게임\s*(음악|ost)|원신|ゲーム音楽")) return "game";
            if (Regex.IsMatch(s, @"\b(jazz|swing|bossa nova|blues|saxophone)\b|재즈|보사노바")) return "jazz";
            if (Regex.IsMatch(s, @"\b(k-?pop|j-?pop|synthpop|idol|pop)\b|아이돌|케이팝")) return "pop";
            if (Regex.IsMatch(s, @"\b(hip hop|hip-hop|rap|phonk|punk|dubstep)\b|힙합|록밴드")) return "energy";
            if (Regex.IsMatch(s, @"\b(anime|drama|movie|film score)\b|애니메이션|드라마|극장판|오프닝|엔딩|주제곡|ost\s*\d")) return "cinema";
            if (Regex.IsMatch(s, @"\b(ost|o\.s\.t|soundtrack|original score|ending theme|opening theme|dmrv)\b|사운드트랙|오리지널 스코어|주제가|サントラ")) return "cinema";
            if (Regex.IsMatch(s, @"\b(bgm|game music|battle|arcade|8.bit|chiptune|djmax)\b|게임 음악|전투|ゲーム音楽")) return "game";
            if (Regex.IsMatch(s, @"\b(acoustic|ballad|piano|calm|sleep|lo.fi|chill)\b|발라드|피아노|어쿠스틱|자장가")) return "soft";
            if (Regex.IsMatch(s, @"\b(edm|rock|metal|dance|remix|techno)\b|리믹스|댄스|메탈")) return "energy";
            return "";
        }
        public static int Ink(string mood, bool dark) =>
            mood == "p3" ? (dark ? 0x6AEEFF : 0x004E89) :
            mood == "p4" ? (dark ? 0xFFE12C : 0x412A00) :
            mood == "p5" ? (dark ? 0xFF6477 : 0xA50023) :
            mood == "meme" ? (dark ? 0xFFE336 : 0x832E00) :
            mood == "pixel" ? (dark ? 0xFF96DE : 0x922175) :
            mood == "mono" ? (dark ? 0xFFFFFF : 0x151515) :
            mood == "night" ? (dark ? 0x91D6FF : 0x19437D) :
            mood == "jazz" ? (dark ? 0xF6BC82 : 0x833F00) :
            mood == "pop" ? (dark ? 0xFFAFCD : 0x9A1853) :
            mood == "cinema" ? (dark ? 0xFFD98C : 0x7B4C00) :
            mood == "game" ? (dark ? 0x65E6DC : 0x006561) :
            mood == "soft" ? (dark ? 0xC0C9FF : 0x454897) :
            mood == "energy" ? (dark ? 0xFF98B4 : 0xAA1849) : 0;
    }

    public static class Lyrics
    {
        /// <summary>이만큼까지는 같은 음원으로 봄 (초)</summary>
        public const double Near = 2.5; const double Far = 15;
        public static string Dir { get { var d = Path.Combine(Kit.DataDir, "lyrics"); try { Directory.CreateDirectory(d); } catch { } return d; } }
        public static bool Online => Kit.GetBool("lyrics.online", false);
        static string Safe(string s) { foreach (char c in Path.GetInvalidFileNameChars()) s = s.Replace(c, '_'); return s.Length > 120 ? s.Substring(0, 120) : s; }
        static string Stem(Track t) => "_" + Cr.Hex(Cr.Sha(Cr.U(t.Key)), 8);
        /// <summary>받아 둔 가사는 음원 길이까지 이름에 적음 (같은 곡의 라이브 · 뮤직비디오 가사와 섞이지 않게)</summary>
        static string CacheOf(Track t) => Path.Combine(Dir, Stem(t) + "-" + (int)Math.Round(t.Dur) + ".lrc");
        static Lyric Cached(Track t)
        {
            var best = Directory.GetFiles(Dir, Stem(t) + "-*.lrc").Select(f => (f, d: int.TryParse(Path.GetFileNameWithoutExtension(f).Split('-').Last(), out int x) ? x : -999)).Where(x => t.Dur <= 0 || Math.Abs(x.d - t.Dur) <= Near).OrderBy(x => Math.Abs(x.d - t.Dur)).FirstOrDefault().f;
            return best == null ? null : Lyric.Parse(File.ReadAllText(best, Encoding.UTF8), "lrclib");
        }
        public static Lyric Local(Track t, string file = null)
        {
            try { var m = MineOf(t); if (File.Exists(m)) { var l = Lyric.Parse(File.ReadAllText(m, Encoding.UTF8), "mine"); if (l?.Synced == true) return l; } } catch { }
            var c = new List<string>(); if (file != null) c.Add(Path.ChangeExtension(file, ".lrc")); c.Add(Path.Combine(Dir, Safe(t.Artist + " - " + t.Title) + ".lrc")); c.Add(Path.Combine(Dir, Safe(t.Title) + ".lrc"));
            // A language-specific sidecar is an explicit local choice, before any network result.
            var names = c.SelectMany(f => new[] { ".ko.lrc", ".ko-KR.lrc", ".kor.lrc", ".lrc", ".ja.lrc", ".en.lrc", ".zh.lrc" }
                .Select(ext => Path.ChangeExtension(f, ext)));
            foreach (var f in names) try { if (File.Exists(f)) { var l = Lyric.Parse(OldText.Read(f), "file"); if (l != null) return l; } } catch { }
            try { return Cached(t); } catch { return null; }
        }

        // ── 내가 넣은 시각 ── 원래 가사 파일은 건드리지 않고 따로 둠. 지우면 원래 가사로 돌아감
        static string MineOf(Track t) => Path.Combine(Dir, "_mine" + Stem(t) + ".lrc");
        public static bool HasMine(Track t) => File.Exists(MineOf(t));
        public static Lyric SaveMine(Track t, IList<string> lines, IList<double> at)
        {
            var sb = new StringBuilder(); if (t.Dur > 0) sb.Append("[length:" + ((int)t.Dur / 60).ToString("00") + ":" + (t.Dur % 60).ToString("00.00", CultureInfo.InvariantCulture) + "]\n"); double last = 0;
            for (int i = 0; i < Math.Min(lines.Count, at.Count); i++) { last = Math.Max(last, at[i]); sb.Append("[" + ((int)last / 60).ToString("00") + ":" + (last % 60).ToString("00.00", CultureInfo.InvariantCulture) + "]" + lines[i] + "\n"); }
            Store.Write(MineOf(t), sb.ToString()); return Lyric.Parse(sb.ToString(), "mine");
        }
        public static void DropMine(Track t) { try { File.Delete(MineOf(t)); } catch (Exception ex) { Kit.Log("가사 시각 지우기 실패: " + ex.Message); } }

        public sealed class Version
        {
            public string Title = "", Album = "", Artist = "", Text, Script, Source = "LRCLIB";
            public double Dur;
            public bool Synced, Original, ManualOnly;
            public bool Korean => Script == "한국어" || Script == "한국어 포함";
        }

        // Infer writing systems from the body only. A Latin script does not imply English.
        static readonly Regex Tags = new Regex(@"\[[^\]\r\n]*\]|<[^>\r\n]*>", RegexOptions.Compiled);
        public static string ScriptOf(string text)
        {
            int ko = 0, kana = 0, han = 0, latin = 0, cyr = 0, other = 0;
            foreach (char c in Tags.Replace(text ?? "", ""))
            {
                if (!char.IsLetter(c)) continue;
                if (c >= '가' && c <= '힣' || c >= '\u1100' && c <= '\u11ff' || c >= '\u3131' && c <= '\u318e') ko++;
                else if (c >= '\u3040' && c <= '\u30ff') kana++;
                else if (c >= '\u3400' && c <= '\u9fff') han++;
                else if (c <= '\u024f') latin++;
                else if (c >= '\u0400' && c <= '\u052f') cyr++;
                else other++;
            }
            int rest = kana + han + latin + cyr + other;
            if (ko > 0 && ko >= rest) return "한국어";
            if (ko >= 2 && ko * 10 >= rest) return "한국어 포함";
            if (kana > 0 && kana + han >= latin) return "일본어";
            if (han > 0 && han >= latin) return "한자";
            if (cyr > 0 && cyr >= latin) return "키릴 문자";
            return latin > 0 && latin >= other ? "라틴 문자" : "기타 문자";
        }

        static IEnumerable<Version> Candidates(object item)
        {
            string album = Track.S(item, "albumName", 120);
            double seconds = MiniJson.Num(item, 0, "duration");
            string timed = MiniJson.Str(item, "syncedLyrics"), plain = MiniJson.Str(item, "plainLyrics");
            Version Make(string value, bool synced) => new Version {
                Title = Track.S(item, "trackName", 400), Artist = Track.S(item, "artistName", 120), Album = album, Dur = seconds, Text = value, Synced = synced, Script = ScriptOf(value)
            };
            if (string.IsNullOrWhiteSpace(timed))
            {
                if (!string.IsNullOrWhiteSpace(plain)) yield return Make(plain, false);
                yield break;
            }
            var first = Make(timed, true);
            yield return first;
            if (!string.IsNullOrWhiteSpace(plain))
            {
                var second = Make(plain, false);
                if (second.Script != first.Script) yield return second;
            }
        }

        // Recording length first, then Korean, timestamps, and closest duration.
        public static List<Version> Rank(IEnumerable<object> found, double dur) =>
            Ordered(found.SelectMany(Candidates), dur);

        static List<Version> Ordered(IEnumerable<Version> versions, double dur) =>
            versions
                .Where(v => dur <= 0 || Math.Abs(v.Dur - dur) <= Far)
                .OrderBy(v => dur > 0 && Math.Abs(v.Dur - dur) > Near)
                .ThenByDescending(v => v.Korean)
                .ThenByDescending(v => v.Synced)
                .ThenBy(v => dur > 0 ? Math.Abs(v.Dur - dur) : 0)
                .GroupBy(v => v.Text.Trim(), StringComparer.Ordinal).Select(g => g.First()).ToList();

        static string Q(Track t) => "track_name=" + Uri.EscapeDataString(t.Title) +
            (string.IsNullOrWhiteSpace(t.Artist) ? "" : "&artist_name=" + Uri.EscapeDataString(t.Artist));
        // Only remove well-known version suffixes. Parentheses can be part of a song title.
        static readonly Regex Edition = new Regex(
            @"(?:\s*[\[(（【]|\s+[-–—]\s+)(?=[^\[\]()（）【】\r\n]{1,90}[\])）】]?\s*$)[^\[\]()（）【】\r\n]*(?:\b(?:live|remix|remaster(?:ed)?|version|ver|acoustic|cover|edit|sped up|slowed|nightcore|music video|official video|mv|audio|lyrics?|feat|ft)\b|라이브|리믹스|버전|커버|어쿠스틱|ライブ|バージョン)[^\[\]()（）【】\r\n]*[\])）】]?\s*$",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));
        internal static string OriginalTitle(string title)
        {
            string value = title.Trim();
            for (int i = 0; i < 4; i++)
            {
                var shorter = Edition.Replace(value, "").Trim();
                if (shorter.Length == 0 || shorter == value) break;
                value = shorter;
            }
            return value;
        }
        static string Identity(string value) => string.Concat(value.Normalize(NormalizationForm.FormKC).ToLowerInvariant().Where(char.IsLetterOrDigit));
        internal static List<Version> OtherRecordings(Track t, IEnumerable<object> items)
        {
            string artist = Track.Norm(t.Artist), title = Identity(OriginalTitle(t.Title));
            if (artist.Length == 0 || title.Length == 0) return new List<Version>();
            var matches = items.Where(x => Track.Norm(Track.S(x, "artistName", 300)) == artist &&
                Identity(OriginalTitle(Track.S(x, "trackName", 400))) == title);
            var results = Rank(matches, 0);
            foreach (var v in results)
            {
                // Different arrangements can have a different intro and line order.
                var parsed = Lyric.Parse(v.Text, "original");
                v.Text = parsed == null ? "" : string.Join("\n", parsed.Lines.Select(x => x.Value));
                v.Synced = false;
                v.Original = true;
            }
            return results.Where(v => !string.IsNullOrWhiteSpace(v.Text)).ToList();
        }
        static async Task<List<object>> Lookup(Track t)
        {
            var data = await Web.H.GetStringAsync("https://lrclib.net/api/search?" + Q(t)).ConfigureAwait(false);
            return MiniJson.Arr(MiniJson.Parse(data)) ?? new List<object>();
        }
        // Bugs track 6277590. Use only as a search hint, never as proof of identity.
        internal static bool KakeraHint(Track t) => Identity(t.Title) == "kakera" &&
            MissingArtist(t.Artist) && Math.Abs(t.Dur - 147) <= 1;

        internal static bool MissingArtist(string artist) =>
            new[] { "", "release", "unknown", "unknownartist", "variousartists", "알수없음" }.Contains(Identity(artist ?? ""));

        internal static List<Version> TitleMatches(Track t, IEnumerable<object> items)
        {
            // Title alone is not enough. Only one artist at the matching duration may be picked automatically.
            var title = Identity(t.Title);
            if (title.Length == 0) return new List<Version>();
            var exact = items.Where(x => Identity(Track.S(x, "trackName", 400)) == title).ToList();
            var found = Rank(exact, t.Dur);
            var close = found.Where(v => t.Dur > 0 && Math.Abs(v.Dur - t.Dur) <= Near).ToList();
            var artists = exact.Where(x => Math.Abs(MiniJson.Num(x, 0, "duration") - t.Dur) <= Near)
                .Select(x => Identity(Track.S(x, "artistName", 300))).Distinct().ToList();
            foreach (var v in found)
                v.ManualOnly = !close.Contains(v) || MissingArtist(v.Artist) ||
                    (MissingArtist(t.Artist) ? artists.Count != 1 : !SameArtist(v.Artist, t.Artist));
            return found;
        }

        // Only split artist credits on script changes, never split mixed-script song titles blindly.
        internal static IEnumerable<string> Credits(string s)
        {
            s = Regex.Replace((s ?? "").Normalize(NormalizationForm.FormKC), @"\s*[-–—]\s*Topic\s*$", "", RegexOptions.IgnoreCase).Trim();
            if (s.Length == 0) yield break;
            yield return s;
            var parts = Regex.Split(s, @"(?<=[\p{IsCJKUnifiedIdeographs}\p{IsHiragana}\p{IsKatakana}\p{IsHangulSyllables}\p{IsCyrillic}])[\s/()・]+(?=[A-Za-z])|(?<=[a-zA-Z])[\s/()・]+(?=[\p{IsCJKUnifiedIdeographs}\p{IsHiragana}\p{IsKatakana}\p{IsHangulSyllables}\p{IsCyrillic}])");
            if (parts.Length != 2) yield break;
            foreach (string part in parts)
            {
                string name = part.Trim(' ', '(', ')');
                if (Identity(name).Length >= 2 && !MissingArtist(name)) yield return name;
            }
        }
        internal static bool SameArtist(string a, string b) =>
            !MissingArtist(a) && !MissingArtist(b) && Credits(a).Select(Identity).Intersect(Credits(b).Select(Identity)).Any();
        internal static Track QueryTrack(Track input)
        {
            var t = input.Copy();
            t.Artist = Credits(t.Artist).FirstOrDefault() ?? "";
            string title = (t.Title ?? "").Normalize(NormalizationForm.FormKC).Trim();
            var parts = Regex.Split(title, @"\s+[-–—|｜]\s+");
            if (parts.Length == 2 && Regex.IsMatch(parts[1], @"(?i)\s+(feat\.?|ft\.?|featuring)\s+"))
            {
                t.Artist = parts[0].Trim();
                title = Regex.Replace(parts[1], @"(?i)\s+(feat\.?|ft\.?|featuring)\s+.*$", "").Trim();
                parts = new[] { title };
            }
            if ((Identity(title) == "tetoris" || Identity(title) == "テトリス") &&
                (Identity(t.Artist) == "hiiragimagnetite" || Identity(t.Artist) == "柊マグネタイト"))
                t.Artist = "Hiiragi Magnetite 柊マグネタイト";
            bool tagged = Regex.IsMatch(title, @"(?i)[\[【(][^\]】)]*(?:가사|lyrics?|ost|歌詞|字幕|뮤직비디오|official video|中字)");
            if (parts.Length >= 2 && !SameArtist(parts[0],t.Artist) &&
                (tagged || Credits(parts[0]).Count() > 1) && !PortalSong(t))
            {
                string credit = parts[0].Trim();
                t.Artist = Regex.IsMatch(credit, @"(?i)명탐정 코난|detective conan|名探偵コナン") ? "" : credit;
                title = string.Join(" - ",parts.Skip(1));
            }
            else if (parts.Length >= 2 && SameArtist(parts[0], t.Artist))
            {
                if (Credits(parts[0]).Count() > Credits(t.Artist).Count()) t.Artist = parts[0];
                title = string.Join(" - ",parts.Skip(1));
            }
            else if (parts.Length == 2 && SameArtist(parts[1],t.Artist)) title = parts[0];
            title = Regex.Replace(title, @"(?i)\s*[\[(【]?\s*(?:official\s+(?:music\s+)?video|official\s+mv|公式mv|뮤직비디오)\s*[\])】]?\s*$", "").Trim();
            title = Regex.Replace(title, @"(?i)\s*[\[【(][^\]】)]*(?:가사|lyrics?|ost|歌詞|字幕|뮤직비디오|official video|中字)[^\]】)]*[\]】)]", "").Trim();
            t.Title = title.Trim('「','」','『','』','"','“','”');
            if (Identity(t.Title) == "kickback" && (SameArtist(t.Artist,"米津玄師") || SameArtist(t.Artist,"Kenshi Yonezu")))
            {
                t.Title = "KICK BACK";
                t.Artist = "Kenshi Yonezu 米津玄師";
            }
            if (Identity(t.Title) == "시작" && SameArtist(t.Artist, "가호")) t.Artist = "가호 (Gaho)";
            return t;
        }
        internal static string ArtistQuery(Track t) => Credits(t.Artist).Skip(1).OrderByDescending(x => Regex.IsMatch(x,"[a-zA-Z]")).FirstOrDefault() ?? t.Artist;
        // Match bilingual metadata, but do not treat arbitrary subtitles as aliases.
        internal static IEnumerable<string> Names(string s)
        {
            s = (s ?? "").Normalize(NormalizationForm.FormKC).Trim();
            yield return s;
            var m = Regex.Match(s, @"^([^()]+)\(([^()]+)\)$");
            if (!m.Success) yield break;
            string a = m.Groups[1].Value.Trim(), b = m.Groups[2].Value.Trim();
            bool NonLatin(string x) => Regex.IsMatch(x, @"[\p{IsCJKUnifiedIdeographs}\p{IsHiragana}\p{IsKatakana}\p{IsHangulSyllables}\p{IsCyrillic}\p{IsArabic}\p{IsThai}]");
            if (a.Length == 0 || b.Length == 0 || NonLatin(a) == NonLatin(b) || OriginalTitle(s) != s) yield break;
            yield return a;
            yield return b;
        }

        internal static List<Version> Alternatives(Track t, IEnumerable<object> items)
        {
            var titles = Names(OriginalTitle(t.Title)).Select(Identity).ToList();
            var artists = Names(Regex.Replace(t.Artist ?? "", @"\s+-\s+Topic$", "", RegexOptions.IgnoreCase)).Select(Identity).ToList();
            var result = new List<Version>();
            foreach (var item in items)
            {
                string name = Track.S(item, "trackName", 400);
                if (!Names(OriginalTitle(name)).Select(Identity).Any(x => x.Length > 0 && titles.Contains(x))) continue;
                var artist = Track.S(item, "artistName", 300);
                bool same = !MissingArtist(artist) && (SameArtist(t.Artist, artist) || Names(artist).Select(Identity).Any(x => x.Length > 0 && artists.Contains(x)));
                foreach (var v in Candidates(item))
                {
                    v.ManualOnly = !same || t.Dur <= 0 || Math.Abs(t.Dur - v.Dur) > Near ||
                        OriginalTitle(name) != name || OriginalTitle(t.Title) != t.Title;
                    if (t.Dur > 0 && Math.Abs(t.Dur - v.Dur) > Far)
                    {
                        if (!same) continue;
                        v.Original = true; v.ManualOnly = false;
                        var parsed = Lyric.Parse(v.Text, "original");
                        if (parsed == null) continue;
                        v.Text = string.Join("\n", parsed.Lines.Select(x => x.Value));
                        v.Synced = false;
                    }
                    result.Add(v);
                }
            }
            return result.OrderBy(v => v.ManualOnly).ThenByDescending(v => v.Korean).ThenBy(v => Math.Abs(t.Dur - v.Dur)).ToList();
        }

        internal static bool PortalCredit(string artist)
        {
            switch (Track.Norm(artist))
            {
                case "glados": case "ellenmclain": case "jonathancoulton": case "portal2":
                case "aperturesciencepsychoacousticlaboratories": case "valve": return true;
                default: return false;
            }
        }
        internal static bool PortalSong(Track t) =>
            Regex.IsMatch(Identity(t.Title ?? ""), @"^(?:portal2(?:ost|soundtrack)?)?wantyougone(?:portal2|portal2ost|endcredits|lyrics)?$") &&
            (PortalCredit(t.Artist) || MissingArtist(t.Artist) || Identity(t.Album ?? "").Contains("portal2"));
        internal static List<Version> PortalOptions(Track t, IEnumerable<object> items)
        {
            if (!PortalSong(t)) return new List<Version>();
            var options = Rank(items.Where(x => Identity(Track.S(x,"trackName",400)) == "wantyougone" &&
                PortalCredit(Track.S(x,"artistName",300))), t.Dur);
            foreach (var v in options) v.ManualOnly = t.Dur <= 0 || Math.Abs(t.Dur - v.Dur) > Near;
            return options;
        }

        public static bool Multi => Online && Kit.GetBool("lyrics.multi", false);
        internal static List<Version> Karalyr(Track t, IEnumerable<object> rows)
        {
            var items = rows.ToList();
            var list = PortalSong(t) ? PortalOptions(t, items) : TitleMatches(t, items);
            list.AddRange(Alternatives(t, items));
            foreach (var v in list)
            {
                v.Source = "Karalyr";
                v.Text = Regex.Replace(v.Text, @"<\d{1,3}:\d{2}(?:[.:]\d{1,3})?>", "");
            }
            return list;
        }
        internal static List<Version> Plain(Track t, object json)
        {
            string body = MiniJson.Str(json, "lyrics")?.Trim();
            if (MissingArtist(t.Artist) || string.IsNullOrWhiteSpace(body) || body.Length > 200000 ||
                body.StartsWith("<") || MiniJson.Str(json, "error") != null) return new List<Version>();
            return new List<Version> { new Version { Title = t.Title, Artist = t.Artist, Text = body, Script = ScriptOf(body),
                Source = "lyrics.ovh", Original = true } };
        }
        internal static List<Version> ManualRows(IEnumerable<object> rows, string source)
        {
            var list = rows.Take(50).SelectMany(Candidates).ToList();
            foreach (var v in list)
            {
                v.Source = source;
                v.Text = Regex.Replace(v.Text, @"<\d{1,3}:\d{2}(?:[.:]\d{1,3})?>", "");
            }
            return list;
        }
        public static async Task<List<Version>> Manual(Track query, string provider, System.Threading.CancellationToken cancel)
        {
            string title = query.Title.Trim(), artist = query.Artist.Trim();
            if (title.Length == 0) return new List<Version>();
            using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancel))
            {
                timeout.CancelAfter(8500);
                async Task<object> Read(string url)
                {
                    using (var res = await Web.H.GetAsync(url, timeout.Token).ConfigureAwait(false))
                    {
                        if (res.StatusCode == System.Net.HttpStatusCode.NotFound) return null;
                        res.EnsureSuccessStatusCode();
                        return MiniJson.Parse(await res.Content.ReadAsStringAsync().ConfigureAwait(false));
                    }
                }
                if (provider == "lyrics.ovh")
                {
                    if (artist == "")
                    {
                        var meta = await Read("https://api.lyrics.ovh/suggest/" + Uri.EscapeDataString(title));
                        var rows = MiniJson.Arr(MiniJson.Get(meta,"data")) ?? new List<object>();
                        return rows.Take(12).Select(o => new Version { Artist = MiniJson.Str(o,"artist","name") ?? "",
                            Title = MiniJson.Str(o,"title") ?? "", Dur = MiniJson.Num(o,0,"duration"), Source = provider })
                            .Where(v => v.Artist != "" && v.Title != "").ToList();
                    }
                    if (artist == "." || artist == ".." || title == "." || title == "..") return new List<Version>();
                    return Plain(query, await Read("https://api.lyrics.ovh/v1/" + Uri.EscapeDataString(artist) + "/" + Uri.EscapeDataString(title)));
                }
                string root = provider == "Karalyr" ? "https://www.karalyr.com" : "https://lrclib.net";
                var result = await Read(root + "/api/search?" + Q(query));
                return ManualRows(MiniJson.Arr(result) ?? new List<object>(), provider);
            }
        }
        public static Lyric SelectManual(Track song, Version v)
        {
            var parsed = Lyric.Parse(v.Text, "manual");
            if (parsed == null) return null;
            if (parsed.Synced && (song.Dur <= 0 || v.Dur <= 0 || Math.Abs(song.Dur-v.Dur) > Near))
                v.Text = string.Join("\n",parsed.Lines.Select(x => x.Value));
            v.Original = false;
            return Keep(song, v);
        }
        static async Task<List<Version>> Extra(Track t, bool timed)
        {
            if (!Multi) return new List<Version>();
            string artist = ArtistQuery(t);
            string title = PortalSong(t) ? "Want You Gone" : t.Title;
            if (MissingArtist(artist)) artist = KakeraHint(t) ? "CLTH" : "";
            if (!timed && (artist == "" || artist == "." || artist == ".." || title == "." || title == "..")) return new List<Version>();
            string url = timed ? "https://www.karalyr.com/api/search?" + Q(new Track { Title = title, Artist = PortalSong(t) || Credits(t.Artist).Count() > 1 ? "" : artist })
                : "https://api.lyrics.ovh/v1/" + Uri.EscapeDataString(artist) + "/" + Uri.EscapeDataString(title);
            using (var timeout = new CancellationTokenSource(5500))
            using (var res = await Web.H.GetAsync(url, timeout.Token).ConfigureAwait(false))
            {
                if (res.StatusCode == System.Net.HttpStatusCode.NotFound || !Multi) return new List<Version>();
                res.EnsureSuccessStatusCode();
                var json = MiniJson.Parse(await res.Content.ReadAsStringAsync().ConfigureAwait(false));
                return timed ? Karalyr(t, MiniJson.Arr(json) ?? new List<object>()) : Plain(t, json);
            }
        }
        internal static async Task<List<Version>> Combine(double dur, params Task<List<Version>>[] requests)
        {
            var lists = await Task.WhenAll(requests.Select(async job =>
            {
                try { return await job.ConfigureAwait(false); }
                catch (Exception ex) { Kit.Log("가사 제공처 응답 실패: " + ex.GetType().Name); return null; }
            })).ConfigureAwait(false);
            if (lists.All(l => l == null)) throw new HttpRequestException();
            var all = lists.Where(l => l != null).SelectMany(l => l).ToList();
            return Ordered(all.Where(v => !v.ManualOnly && !v.Original), dur)
                .Concat(all.Where(v => v.Original || v.ManualOnly).OrderBy(v => v.ManualOnly).ThenByDescending(v => v.Korean))
                .GroupBy(v => v.Text.Trim()).Select(g => g.First()).ToList();
        }
        public static async Task<List<Version>> Search(Track t)
        {
            if (!Online || string.IsNullOrWhiteSpace(t.Title)) return new List<Version>();
            t = QueryTrack(t);
            if (!Multi) return await Primary(t).ConfigureAwait(false);
            var jobs = new List<Task<List<Version>>> { Primary(t), Extra(t,true), Extra(t,false), Direct(t) };
            if (Identity(t.Title) == "시작" && SameArtist(t.Artist,"Gaho"))
            {
                var alt = t.Copy(); alt.Title = "Start Over"; alt.Artist = "Gaho";
                jobs.Add(Primary(alt)); jobs.Add(Extra(alt,false));
            }
            if (SameArtist(t.Artist,"柊マグネタイト") && (Identity(t.Title) == "tetoris" || Identity(t.Title) == "テトリス"))
            {
                var alternate = t.Copy();
                bool latin = Identity(t.Title) == "tetoris";
                alternate.Title = latin ? "テトリス" : "Tetoris";
                alternate.Artist = latin ? "柊マグネタイト" : "Hiiragi Magnetite";
                jobs.Add(Primary(alternate)); jobs.Add(Extra(alternate,true));
            }
            var list = await Combine(t.Dur, jobs.ToArray()).ConfigureAwait(false);
            return Multi ? list : list.Where(v => v.Source == "LRCLIB" && Online).ToList();
        }
        static async Task<List<Version>> Direct(Track t)
        {
            if (t.Dur <= 0 || MissingArtist(t.Artist)) return new List<Version>();
            var q = t.Copy(); q.Artist = ArtistQuery(t);
            string url = "https://lrclib.net/api/get?" + Q(q) + "&duration=" + (int)Math.Round(t.Dur)
                + (string.IsNullOrWhiteSpace(t.Album) ? "" : "&album_name=" + Uri.EscapeDataString(t.Album));
            using (var timeout = new CancellationTokenSource(5500))
            using (var r = await Web.H.GetAsync(url,timeout.Token).ConfigureAwait(false))
            {
                if (r.StatusCode == System.Net.HttpStatusCode.NotFound) return new List<Version>();
                r.EnsureSuccessStatusCode();
                return TitleMatches(t,new[]{MiniJson.Parse(await r.Content.ReadAsStringAsync().ConfigureAwait(false))});
            }
        }
        static async Task<List<Version>> Primary(Track t)
        {
            if (!Online || string.IsNullOrWhiteSpace(t.Title)) return new List<Version>();
            var original = OriginalTitle(t.Title);
            var artist = ArtistQuery(t);
            bool unknown = MissingArtist(artist);
            bool portal = PortalSong(t);
            var items = await Lookup(new Track { Title = portal ? "Want You Gone" : t.Title, Artist = unknown || portal ? "" : artist }).ConfigureAwait(false);
            if (portal)
            {
                var matches = PortalOptions(t, items);
                if (matches.Count > 0) return matches;
            }
            if (Online && KakeraHint(t))
            {
                try { items.AddRange(await Lookup(new Track { Title = "Kakera", Artist = "CLTH" }).ConfigureAwait(false)); }
                catch (Exception ex) { Kit.Log("가수 확인 실패: " + ex.GetType().Name); }
            }
            var choices = unknown ? TitleMatches(t, items) :
                Rank(items.Where(x => Identity(Track.S(x, "trackName", 400)) == Identity(t.Title) &&
                    SameArtist(Track.S(x, "artistName", 300), t.Artist)), t.Dur);
            if (!unknown && Online && original != t.Title)
            {
                try { items.AddRange(await Lookup(new Track { Title = original, Artist = artist }).ConfigureAwait(false)); }
                catch (Exception ex) { Kit.Log("원곡 확인 실패: " + ex.GetType().Name); }
            }
            if (!unknown && choices.Count == 0 && Online)
            {
                try { items.AddRange(await Lookup(new Track { Title = t.Title }).ConfigureAwait(false)); choices.AddRange(TitleMatches(t, items)); }
                catch (Exception ex) { Kit.Log("제목 검색 실패: " + ex.GetType().Name); }
            }
            if (!unknown)
                choices.AddRange(OtherRecordings(t, items.Where(x => t.Dur > 0 && Math.Abs(MiniJson.Num(x, 0, "duration") - t.Dur) > Far ||
                    Identity(Track.S(x, "trackName", 400)) != Identity(t.Title))));
            if (!choices.Any(v => !v.ManualOnly && !v.Original) && Online)
            {
                string basic = OriginalTitle(t.Title);
                var names = Names(basic).Skip(1).ToList();
                if (basic != t.Title) names.Insert(0, basic);
                foreach (var name in names.Take(2))
                {
                    if (!Online) break;
                    try { items.AddRange(await Lookup(new Track { Title = name }).ConfigureAwait(false)); }
                    catch (Exception ex) { Kit.Log("가사 검색: " + ex.GetType().Name); }
                }
                choices.AddRange(Alternatives(t, items));
            }
            return choices.OrderBy(v => v.ManualOnly).GroupBy(v => v.Text.Trim()).Select(g => g.First()).ToList();
        }
        public static Lyric Keep(Track t, Version v)
        {
            if (v.Original) return Lyric.Parse(v.Text, "original");
            string text = v.Dur > 0 && v.Text.IndexOf("[length:", StringComparison.OrdinalIgnoreCase) < 0 ? "[length:" + ((int)v.Dur / 60).ToString("00") + ":" + (v.Dur % 60).ToString("00.00", CultureInfo.InvariantCulture) + "]\n" + v.Text : v.Text; try { File.WriteAllText(CacheOf(t), text, new UTF8Encoding(false)); } catch { } return Lyric.Parse(text, "lrclib");
        }
        public static async Task<Lyric> Get(Track t, string file = null, bool reportFailure = false, bool refresh = false)
        {
            var l = Local(t, file); if (l != null && (!refresh || l.From != "lrclib") || !Online || string.IsNullOrWhiteSpace(t.Title)) return l;
            var query = QueryTrack(t);
            query.Artist = ArtistQuery(query);
            Version exact = null;
            if (!Multi && t.Dur > 0 && !MissingArtist(t.Artist))
            {
                try
                {
                    using (var r = await Web.H.GetAsync("https://lrclib.net/api/get?" + Q(query) + (t.Album != "" ? "&album_name=" + Uri.EscapeDataString(t.Album) : "") + "&duration=" + (int)Math.Round(t.Dur)).ConfigureAwait(false))
                    {
                        if (r.IsSuccessStatusCode)
                            exact = Rank(new[] { MiniJson.Parse(await r.Content.ReadAsStringAsync().ConfigureAwait(false)) }, t.Dur).FirstOrDefault();
                    }
                }
                catch (Exception ex) { Kit.Log("가사 확인 실패: " + ex.GetType().Name); }
            }
            if (exact == null || !exact.Korean || !exact.Synced || Math.Abs(exact.Dur - t.Dur) > Near)
            {
                try
                {
                    var choices = await Search(t).ConfigureAwait(false);
                    if (exact != null) choices.Insert(0, exact);
                    exact = Ordered(choices.Where(v => !v.Original && !v.ManualOnly), t.Dur).FirstOrDefault() ?? choices.FirstOrDefault(v => v.Original);
                }
                catch (Exception ex) { Kit.Log("가사 찾기 실패: " + ex.GetType().Name); if (reportFailure && exact == null) throw; }
            }
            return exact == null || !Online ? null : Keep(t, exact);
        }
    }
}
