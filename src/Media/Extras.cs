// 기억한 짝 · 들은 기록과 통계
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
    /// <summary>한 번 확인한 '곡 → 주소' 짝을 기억 (이 PC 에만)</summary>
    public static class TrackMap
    {
        static Dictionary<string, object> _d; static readonly object L = new object(); static string PathOf => Path.Combine(Kit.DataDir, "tracks.json");
        static Dictionary<string, object> D => _d ?? (_d = Store.Map(PathOf));
        public static bool Fill(Track t) { if (t.Yt != null || t.Spotify != null || t.Key.Length < 3) return t.Yt != null || t.Spotify != null; lock (L) { if (!(D.TryGetValue(t.Key, out var v) && v is string s)) return false; t.Yt = Links.YtId(s); t.Spotify = Links.SpotifyUri(s); return t.Yt != null || t.Spotify != null; } }
        public static void Learn(Track t, string id) { if (t.Key.Length < 3) return; lock (L) { if (id == null) D.Remove(t.Key); else { Store.Trim(D, 5000); D[t.Key] = id; } Write(); } }
        /// <summary>주소까지 아는 곡을 보면 저절로 기억 (다음에 주소를 안 알려 주는 앱에서 듣던 같은 곡을 바로 이어 주려고)</summary>
        public static void See(Track t) { string id = t.Yt ?? t.Spotify; if (id == null || t.Key.Length < 3) return; lock (L) if (D.ContainsKey(t.Key)) return; Learn(t, id); }
        public static int Count { get { lock (L) return D.Count; } } public static void Clear() { lock (L) { D.Clear(); Write(); } }
        static void Write() { try { Store.Write(PathOf, MiniJson.Write(D)); } catch (Exception ex) { Kit.Log("곡 기억 저장 실패: " + ex.Message); } }
    }

    /// <summary>어떤 기기에서 무엇을 들었는지 (이 PC 에만 저장, 끄고 지울 수 있음)</summary>
    public static class History
    {
        public sealed class Row
        {
            public DateTime At; public string Dev, DevName, App, Title, Artist, Album; public double Dur, Heard;
            public double Pos; public string Link, Pkg; public bool Video, Live;      // 0.10: 어디까지 들었나 · 곡 주소 · 앱 이름표 · 지금 듣는 중 (예전 기록에는 없음)
            public Track Track() { var t = new Track { Title = Title ?? "", Artist = Artist ?? "", Album = Album ?? "", Dur = Dur, Yt = Links.YtId(Link), Spotify = Links.SpotifyUri(Link), Video = Video }; if (t.Yt == null && t.Spotify == null) t.Url = Links.Web(Link); return t; }
            /// <summary>이어 들을 자리. 거의 끝까지 들었거나 모르면 처음부터</summary>
            public double Resume => Pos > 5 && (Dur <= 0 || Pos < Dur - 15) ? Pos : 0;
        }
        sealed class Cur { public string Key; public Track T; public string App, DevName, Pkg; public DateTime Start; public double Heard, Pos, Rate = 1; public long Last; public bool Playing; }
        static readonly Dictionary<string, Cur> Now = new Dictionary<string, Cur>(); static readonly object L = new object(); static List<Row> _rows; static string PathOf => Path.Combine(Kit.DataDir, "history.jsonl"); public static event Action Changed;
        public static bool On => Kit.GetBool("history", true);
        /// <summary>기기의 재생 상태가 바뀔 때마다. 30초 이상(짧은 곡은 절반) 들은 것만 남김</summary>
        public static void See(string dev, string devName, Play p)
        {
            lock (L)
            {
                long t = Mono.True; Now.TryGetValue(dev, out var c); if (c != null && c.Playing) { double s = Math.Min(dev == "me" && !Mono.Test ? 60 : 3600, (t - c.Last) / 1e9); c.Heard += s; c.Pos += s * c.Rate; }      // 이 PC 의 것은 15초마다 오므로, 그보다 훨씬 길면 PC 가 잠들어 있던 시간 if (c != null) { c.Last = t; }
                string k = p == null ? null : p.T.Key + "@" + p.App; if (c != null && c.Key != k) { Close(dev, c); Now.Remove(dev); c = null; }
                if (p == null || !On) return; if (c == null) { if (!p.Playing) return; Now[dev] = c = new Cur { Key = k, T = p.T, App = p.AppName, Pkg = p.App, DevName = devName, Start = DateTime.Now, Last = t }; }
                c.Playing = p.Playing; c.Pos = p.Now; c.Rate = p.Hold ? 0 : p.Rate; if (p.T.Dur > 0 || p.T.Yt != null || p.T.Spotify != null) c.T = p.T;
            }
        }
        static void Close(string dev, Cur c)
        {
            double need = c.T.Dur > 0 ? Math.Min(30, c.T.Dur / 2) : 30; if (c.Heard < need || !On) return; var r = Make(dev, c);
            Rows.Add(r); try { File.AppendAllText(PathOf, (Torn() ? "\n" : "") + Js(r) + "\n", new UTF8Encoding(false)); } catch (Exception ex) { Kit.Log("기록 저장 실패: " + ex.Message); } ThreadPool.QueueUserWorkItem(_ => Changed?.Invoke());
        }
        /// <summary>적다가 꺼져 마지막 줄이 끊겨 있는지 (이어 붙이면 두 줄 다 못 읽게 됨)</summary>
        static bool Torn() { try { using (var f = new FileStream(PathOf, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)) { if (f.Length == 0) return false; f.Seek(-1, SeekOrigin.End); return f.ReadByte() != 10; } } catch { return false; } }
        static Row Make(string dev, Cur c) => new Row { At = c.Start, Dev = dev, DevName = c.DevName, App = c.App, Pkg = c.Pkg, Title = c.T.Title, Artist = c.T.Artist, Album = c.T.Album, Dur = c.T.Dur, Heard = Math.Round(c.Heard), Pos = Math.Round(c.T.Dur > 0 ? Math.Min(c.T.Dur, c.Pos) : c.Pos), Link = c.T.Yt ?? c.T.Spotify ?? c.T.Url, Video = c.T.Video };
        /// <summary>아직 끝나지 않은, 지금 듣는 곡들</summary>
        public static List<Row> Open() { lock (L) return Now.Where(kv => kv.Value.Playing).Select(kv => { var c = kv.Value; double s = Math.Min(3600, (Mono.True - c.Last) / 1e9); var r = Make(kv.Key, c); r.Heard = Math.Round(c.Heard + s); r.Pos = Math.Round(c.T.Dur > 0 ? Math.Min(c.T.Dur, c.Pos + s * c.Rate) : c.Pos + s * c.Rate); r.Live = true; return r; }).ToList(); }
        static string Js(Row r) { var j = MiniJson.O("at", r.At.ToString("s"), "dev", r.Dev, "name", r.DevName, "app", r.App, "title", r.Title, "artist", r.Artist, "album", r.Album, "dur", Math.Round(r.Dur), "heard", r.Heard, "pos", r.Pos, "pkg", r.Pkg); if (r.Link != null) j["link"] = r.Link; if (r.Video) j["video"] = true; return MiniJson.Write(j); }
        public static void Flush() { lock (L) { foreach (var kv in Now.ToList()) { if (kv.Value.Playing) { double s = Math.Min(60, (Mono.True - kv.Value.Last) / 1e9); kv.Value.Heard += s; kv.Value.Pos += s * kv.Value.Rate; } Close(kv.Key, kv.Value); } Now.Clear(); } }
        static List<Row> Rows
        {
            get
            {
                if (_rows != null) return _rows; var l = new List<Row>();
                try { if (File.Exists(PathOf)) foreach (var s in File.ReadLines(PathOf, Encoding.UTF8).Reverse().Take(20000).Reverse()) { try { var o = MiniJson.Parse(s); l.Add(new Row { At = DateTime.Parse(MiniJson.Str(o, "at"), CultureInfo.InvariantCulture), Dev = MiniJson.Str(o, "dev"), DevName = MiniJson.Str(o, "name"), App = MiniJson.Str(o, "app"), Title = MiniJson.Str(o, "title"), Artist = MiniJson.Str(o, "artist"), Album = MiniJson.Str(o, "album"), Dur = MiniJson.Num(o, 0, "dur"), Heard = MiniJson.Num(o, 0, "heard"), Pos = MiniJson.Num(o, 0, "pos"), Pkg = MiniJson.Str(o, "pkg"), Link = MiniJson.Str(o, "link"), Video = MiniJson.Bool(o, false, "video") }); } catch { } } } catch { }
                return _rows = l;
            }
        }
        public static List<Row> All() { lock (L) return Rows.ToList(); }
        public static void Clear() { lock (L) { _rows = new List<Row>(); Now.Clear(); try { File.Delete(PathOf); } catch { } } Changed?.Invoke(); }
        public static void Demo(IEnumerable<Row> r) { lock (L) _rows = r.ToList(); }
        public sealed class Top { public string Name; public int Count; public double Sec; }
        public static List<Top> Best(IEnumerable<Row> rows, Func<Row, string> by, int n) => rows.Where(r => !string.IsNullOrWhiteSpace(by(r))).GroupBy(by).Select(g => new Top { Name = g.Key, Count = g.Count(), Sec = g.Sum(x => x.Heard) }).OrderByDescending(x => x.Sec).Take(n).ToList();
    }
}
