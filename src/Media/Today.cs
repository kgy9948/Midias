// 오늘의 줄: 하루 동안 어느 기기에서 무엇을 들었는지 한 줄로. 이 PC 의 기록에, 연결된 기기가 스스로 남긴 오늘 기록(밖에서 폰으로 들은 것 등)을 합침
//  다른 기기의 기록은 화면에 보이는 동안만 들고 있고 저장하지 않음
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using NowKit;
using J = System.Collections.Generic.Dictionary<string, object>;

namespace Midias
{
    public static class Today
    {
        public const string Feat = "today"; const int Max = 200;
        static readonly DateTime Epoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        static double Ep(DateTime t) => Math.Round((t.ToUniversalTime() - Epoch).TotalSeconds); static DateTime Dt(double s) => Epoch.AddSeconds(Math.Max(0, Math.Min(4e9, s))).ToLocalTime();
        static readonly Dictionary<string, List<History.Row>> _peer = new Dictionary<string, List<History.Row>>(); static readonly object L = new object(); static List<History.Row> _demo;

        /// <summary>다른 기기가 물었을 때 주는 것: 이 PC 에서 들은 지난 24시간뿐 (기록을 꺼 두었으면 빈 목록)</summary>
        public static J Mine(double id)
        {
            var from = DateTime.Now.AddHours(-24); var rows = !History.On ? new List<History.Row>() : History.All().Concat(History.Open()).Where(r => r.Dev == "me" && r.At > from).OrderByDescending(r => r.At).Take(Max).ToList();
            return MiniJson.O("t", "res", "id", id, "ok", true, "now", Ep(DateTime.Now), "rows", rows.Select(r => { var j = MiniJson.O("at", Ep(r.At), "app", r.App, "pkg", r.Pkg, "tr", r.Track().ToJson(), "heard", r.Heard, "pos", r.Pos); if (r.Live) j["live"] = true; return (object)j; }).ToList());
        }
        public static List<History.Row> Parse(J m, string dev, string name)
        {
            double skew = Ep(DateTime.Now) - MiniJson.Num(m, Ep(DateTime.Now), "now"); if (Math.Abs(skew) < 3) skew = 0; var r = new List<History.Row>();
            foreach (var o in (MiniJson.Arr(MiniJson.Get(m, "rows")) ?? new List<object>()).Take(Max)) { var t = Track.From(MiniJson.Get(o, "tr")); if (t.Title == "") continue; r.Add(new History.Row { At = Dt(MiniJson.Num(o, 0, "at") + skew), Dev = dev, DevName = name, App = Track.S(o, "app", 80), Pkg = Track.S(o, "pkg", 160), Title = t.Title, Artist = t.Artist, Album = t.Album, Dur = t.Dur, Heard = Track.Num(o, "heard", 0, 864000), Pos = Track.Num(o, "pos", 0, 864000), Link = t.Yt ?? t.Spotify ?? t.Url, Video = t.Video, Live = MiniJson.Bool(o, false, "live") }); }
            return r;
        }
        /// <summary>연결된 기기들에게 물어봄. 하나라도 새로 오면 true</summary>
        public static async Task<bool> Fetch()
        {
            if (Demo.On) return false; var ls = Hub.Node.Links.Where(l => !l.Guest && l.State.Has(Feat)).ToList(); bool any = false;
            await Task.WhenAll(ls.Select(async l => { var m = await Hub.Query(l, MiniJson.O("t", "today?"), 5000).ConfigureAwait(false); if (m == null || !MiniJson.Bool(m, false, "ok")) return; var rows = Parse(m, l.Id, l.Name); lock (L) { any |= !_peer.TryGetValue(l.Id, out var o) || o.Count != rows.Count; _peer[l.Id] = rows; } })).ConfigureAwait(false); return any;
        }
        /// <summary>하루치 (daysAgo 0 = 오늘). 같은 것을 두 기기가 함께 적었으면 그 기기 스스로 적은 것을 씀</summary>
        public static List<History.Row> Rows(int daysAgo)
        {
            var from = DateTime.Today.AddDays(-daysAgo); var to = from.AddDays(1); var mine = _demo ?? History.All().Concat(History.Open()).ToList(); List<History.Row> theirs; lock (L) theirs = _peer.Where(k => Hub.Node.Find(k.Key) != null).SelectMany(k => k.Value).ToList();
            return Merge(mine, theirs).Where(r => r.At >= from && r.At < to).OrderBy(r => r.At).ToList();
        }
        public static List<History.Row> Merge(List<History.Row> mine, List<History.Row> theirs)
        {
            string K(History.Row r) => r.Dev + "|" + new Track { Title = r.Title ?? "", Artist = r.Artist ?? "" }.Key; var by = theirs.ToLookup(K);
            return mine.Where(r => !by[K(r)].Any(o => o.At < r.At.AddSeconds(r.Heard + 90) && r.At < o.At.AddSeconds(o.Heard + 90))).Concat(theirs).ToList();
        }
        /// <summary>그 곡을 to 기기에서 들은 자리부터 (또는 처음부터)</summary>
        public static Task<Outcome> Resume(History.Row r, string to, bool fromStart, Action<string> stage = null) { var t = r.Track(); TrackMap.Fill(t); return Hub.OpenOn(to, t, fromStart ? 0 : r.Resume, false, r.Pkg ?? "", stage); }
        internal static void SetDemo(List<History.Row> l) => _demo = l;
    }
}
