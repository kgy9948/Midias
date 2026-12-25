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
        static readonly Regex Tm = new Regex(@"\[(\d{1,3}):(\d{1,2})(?:[.:](\d{1,3}))?\]", RegexOptions.Compiled);
        public static Lyric Parse(string s, string from)
        {
            var l = new Lyric { From = from }; double off = 0; var mo = Regex.Match(s, @"\[offset:\s*([+-]?\d+)\]", RegexOptions.IgnoreCase); if (mo.Success) off = double.Parse(mo.Groups[1].Value, CultureInfo.InvariantCulture) / 1000;
            var ml = Regex.Match(s, @"\[length:\s*(\d+):(\d+(?:\.\d+)?)\]", RegexOptions.IgnoreCase); if (ml.Success && double.TryParse(ml.Groups[2].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double sec)) l.Dur = int.Parse(ml.Groups[1].Value) * 60 + sec;
            foreach (var raw in s.Replace("\r", "").Split('\n')) { var ms = Tm.Matches(raw); if (ms.Count == 0) { if (!Regex.IsMatch(raw, @"^\s*\[[a-z]+:", RegexOptions.IgnoreCase)) l.Lines.Add(new KeyValuePair<double, string>(-1, raw.Trim())); continue; } string text = Tm.Replace(raw, "").Trim(); foreach (Match m in ms) { string f = m.Groups[3].Value; l.Lines.Add(new KeyValuePair<double, string>(Math.Max(0, int.Parse(m.Groups[1].Value) * 60 + int.Parse(m.Groups[2].Value) + (f == "" ? 0 : int.Parse(f) / Math.Pow(10, f.Length)) - off), text)); } }
            l.Synced = l.Lines.Count(x => x.Key >= 0) >= 2; if (l.Synced) l.Lines = l.Lines.Where(x => x.Key >= 0).OrderBy(x => x.Key).ToList(); else l.Lines = l.Lines.Select(x => new KeyValuePair<double, string>(-1, x.Value)).ToList(); return l.Lines.Any(x => x.Value != "") ? l : null;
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
        static Dictionary<string, object> D { get { if (_d == null) try { _d = File.Exists(PathOf) ? MiniJson.Obj(MiniJson.Parse(File.ReadAllText(PathOf, Encoding.UTF8))) : null; } catch { } return _d ?? (_d = new Dictionary<string, object>()); } }
        static int? Get(string k) { lock (L) return D.TryGetValue(k, out var v) && v is double d ? (int)d : v is int i ? i : (int?)null; }
        static void Put(string k, int? v) { lock (L) { if (v == null) D.Remove(k); else { if (D.Count > 4000) D.Clear(); D[k] = (double)Math.Max(-Max, Math.Min(Max, v.Value)); } try { File.WriteAllText(PathOf, MiniJson.Write(D), new UTF8Encoding(false)); } catch (Exception ex) { Kit.Log("가사 싱크 저장 실패: " + ex.Message); } } }
        static string SongKey(Track t) => "song|" + t.Key;
        static string OutKey(string dev, OutDev o) => "out|" + dev + "|" + o?.Kind + "|" + o?.Name;
        public static int Song(Track t) => Get(SongKey(t)) ?? 0;
        public static void SetSong(Track t, int? ms) => Put(SongKey(t), ms == 0 ? null : ms);
        /// <summary>kind: 기기 종류. 폰은 앱이 블루투스 지연을 알고 위치에 넣어 주므로 처음 값이 0</summary>
        public static int Out(string dev, string kind, OutDev o) => Get(OutKey(dev, o)) ?? (kind == "pc" && o?.Kind == "bt" ? BtDefault : 0);
        public static void SetOut(string dev, OutDev o, int? ms) => Put(OutKey(dev, o), ms);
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
            foreach (var f in c) try { if (File.Exists(f)) { var l = Lyric.Parse(File.ReadAllText(f, Encoding.UTF8), "file"); if (l != null) return l; } } catch { }
            try { return Cached(t); } catch { return null; }
        }

        // ── 내가 넣은 시각 ── 원래 가사 파일은 건드리지 않고 따로 둠. 지우면 원래 가사로 돌아감
        static string MineOf(Track t) => Path.Combine(Dir, "_mine" + Stem(t) + ".lrc");
        public static bool HasMine(Track t) => File.Exists(MineOf(t));
        public static Lyric SaveMine(Track t, IList<string> lines, IList<double> at)
        {
            var sb = new StringBuilder(); if (t.Dur > 0) sb.Append("[length:" + ((int)t.Dur / 60).ToString("00") + ":" + (t.Dur % 60).ToString("00.00", CultureInfo.InvariantCulture) + "]\n"); double last = 0;
            for (int i = 0; i < Math.Min(lines.Count, at.Count); i++) { last = Math.Max(last, at[i]); sb.Append("[" + ((int)last / 60).ToString("00") + ":" + (last % 60).ToString("00.00", CultureInfo.InvariantCulture) + "]" + lines[i] + "\n"); }
            File.WriteAllText(MineOf(t), sb.ToString(), new UTF8Encoding(false)); return Lyric.Parse(sb.ToString(), "mine");
        }
        public static void DropMine(Track t) { try { File.Delete(MineOf(t)); } catch (Exception ex) { Kit.Log("가사 시각 지우기 실패: " + ex.Message); } }

        public sealed class Version { public string Album = "", Text; public double Dur; public bool Synced; }
        /// <summary>찾은 것들에서 고르는 순서: 길이가 맞고 시각이 있는 것 → 길이가 맞는 것 → 길이가 다르지만 시각이 있는 것 (화면에 '다른 버전' 이라고 알림)</summary>
        public static List<Version> Rank(IEnumerable<object> found, double dur) => found.Select(x => new Version { Album = Track.S(x, "albumName", 120), Dur = MiniJson.Num(x, 0, "duration"), Synced = !string.IsNullOrEmpty(MiniJson.Str(x, "syncedLyrics")), Text = MiniJson.Str(x, "syncedLyrics") is string s && s != "" ? s : MiniJson.Str(x, "plainLyrics") })
            .Where(v => !string.IsNullOrEmpty(v.Text) && (dur <= 0 || Math.Abs(v.Dur - dur) <= Far)).OrderBy(v => dur > 0 && Math.Abs(v.Dur - dur) > Near ? (v.Synced ? 2 : 3) : v.Synced ? 0 : 1).ThenBy(v => dur > 0 ? Math.Abs(v.Dur - dur) : 0).ToList();
        static string Q(Track t) => "track_name=" + Uri.EscapeDataString(t.Title) + "&artist_name=" + Uri.EscapeDataString(t.Artist);
        public static async Task<List<Version>> Search(Track t) => Rank(MiniJson.Arr(MiniJson.Parse(await Web.H.GetStringAsync("https://lrclib.net/api/search?" + Q(t)).ConfigureAwait(false))) ?? new List<object>(), t.Dur);
        public static Lyric Keep(Track t, Version v)
        {
            string text = v.Dur > 0 && v.Text.IndexOf("[length:", StringComparison.OrdinalIgnoreCase) < 0 ? "[length:" + ((int)v.Dur / 60).ToString("00") + ":" + (v.Dur % 60).ToString("00.00", CultureInfo.InvariantCulture) + "]\n" + v.Text : v.Text; try { File.WriteAllText(CacheOf(t), text, new UTF8Encoding(false)); } catch { } return Lyric.Parse(text, "lrclib");
        }
        public static async Task<Lyric> Get(Track t, string file = null)
        {
            var l = Local(t, file); if (l != null || !Online || t.Title == "") return l;
            try
            {
                if (t.Dur > 0)
                {
                    var r = await Web.H.GetAsync("https://lrclib.net/api/get?" + Q(t) + (t.Album != "" ? "&album_name=" + Uri.EscapeDataString(t.Album) : "") + "&duration=" + (int)Math.Round(t.Dur)).ConfigureAwait(false);
                    if (r.IsSuccessStatusCode) { var v = Rank(new[] { MiniJson.Parse(await r.Content.ReadAsStringAsync().ConfigureAwait(false)) }, t.Dur).FirstOrDefault(); if (v?.Synced == true && Math.Abs(v.Dur - t.Dur) <= Near) return Keep(t, v); }
                }
                var b = (await Search(t).ConfigureAwait(false)).FirstOrDefault(); return b == null ? null : Keep(t, b);
            }
            catch (Exception ex) { Kit.Log("가사 찾기 실패: " + ex.GetType().Name); return null; }
        }
    }
}
