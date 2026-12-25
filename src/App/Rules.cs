// 이어 듣기 규칙: '이 이어폰으로 듣기 시작하면 저 기기의 음악을 가져온다' 처럼 사람이 정해 둔 것. 무엇 때문에 옮겼는지 보여 주고 되돌릴 수 있음
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using NowKit;
using J = System.Collections.Generic.Dictionary<string, object>;

namespace Midias
{
    public sealed class Rule
    {
        public string Id = Cr.Hex(Cr.Rand(3)), On = "plug", Out = "", Dev = ""; public string Act = "take"; public int H1, H2 = 24; public bool Use = true;
        // On: plug(이어폰으로 듣기 시작) · unplug(이어폰을 뺌).  Out: "" = 아무 이어폰, 아니면 "종류|이름".  Act: take(Dev 에서 가져오기, "" = 재생 중인 기기) · give(Dev 로 보내기) · pause
        public J ToJson() => MiniJson.O("id", Id, "on", On, "out", Out, "dev", Dev, "act", Act, "h1", H1, "h2", H2, "use", Use);
        public static Rule From(object j) { var r = new Rule { Id = MiniJson.Str(j, "id") ?? "", On = MiniJson.Str(j, "on") == "unplug" ? "unplug" : "plug", Out = MiniJson.Str(j, "out") ?? "", Dev = MiniJson.Str(j, "dev") ?? "", Act = MiniJson.Str(j, "act") ?? "", H1 = Hour(MiniJson.Num(j, 0, "h1")), H2 = Hour(MiniJson.Num(j, 24, "h2")), Use = MiniJson.Bool(j, true, "use") }; return r.Act == "take" && r.On == "plug" || (r.Act == "give" && r.Dev != "" || r.Act == "pause") && r.On == "unplug" ? r : null; }
        static int Hour(double d) => double.IsNaN(d) ? 0 : (int)Math.Max(0, Math.Min(24, d));
        /// <summary>22~7 처럼 자정을 넘는 시간대도 됨. 0~24 와 같은 시각끼리는 하루 종일</summary>
        public bool At(int hour) => H1 % 24 == H2 % 24 || (H1 < H2 ? hour >= H1 && hour < H2 : hour >= H1 || hour < H2);
        public bool Fits(string ev, OutDev o, int hour) => Use && On == ev && At(hour) && (Out == "" || Out == o?.Kind + "|" + o?.Name);
        public string Say(Func<string, string> name)
        {
            string o = Out == "" ? I18n.T("이어폰") : "‘" + Out.Substring(Out.IndexOf('|') + 1) + "’", d = Dev == "" ? "" : name(Dev) ?? I18n.T("지운 기기"); string s = On == "plug" ? Dev == "" ? I18n.F("{0} 듣기 시작하면 재생 중인 기기의 음악 가져오기", Ui.Ro(o)) : I18n.F("{0} 듣기 시작하면 {1}의 음악 가져오기", Ui.Ro(o), d) : Act == "give" ? I18n.F("{0} 빼면 {1} 보내기", Ui.Jo(o, "을", "를"), Ui.Ro(d)) : I18n.F("{0} 빼면 멈추기", Ui.Jo(o, "을", "를"));
            return s + (H1 % 24 == H2 % 24 ? "" : "  ·  " + I18n.F("{0}시~{1}시", H1, H2));
        }
    }

    public static class Rules
    {
        public static List<Rule> All { get { try { return (MiniJson.Arr(MiniJson.Parse(Kit.Get("rules", "[]"))) ?? new List<object>()).Select(Rule.From).Where(r => r != null).Take(20).ToList(); } catch { return new List<Rule>(); } } set => Kit.Set("rules", MiniJson.Write(value.Select(r => (object)r.ToJson()).ToList())); }
        public static bool Any => All.Any(r => r.Use);
        public static bool IsHead(OutDev o) => o != null && (o.Kind == "head" || o.Kind == "bt");
        /// <summary>맞는 규칙 가운데 장치 이름을 콕 집은 것 먼저</summary>
        public static Rule Pick(IEnumerable<Rule> l, string ev, OutDev o, int hour) => l.Where(r => r.Fits(ev, o, hour)).OrderByDescending(r => r.Out != "").ThenByDescending(r => r.Dev != "").FirstOrDefault();

        public sealed class Move { public string From, To, Why, Title; public long At; }
        /// <summary>규칙이 옮긴 마지막 것 (화면의 '되돌리기')</summary>
        public static Move Last; static bool _busy;
        public static async Task Changed(OutDev was, OutDev now)
        {
            if (was == null || now == null || was.Id == now.Id || _busy) return; int h = DateTime.Now.Hour; Rule r = null; string ev = null; if (IsHead(now)) r = Pick(All, ev = "plug", now, h); if (r == null && IsHead(was)) r = Pick(All, ev = "unplug", was, h); if (r == null) return; _busy = true;
            try
            {
                string me = Hub.Node.Me.Id; var ds = Hub.Devs(); var here = ds[0].S.Main;
                if (r.Act == "take")
                {
                    if (here?.Playing == true || Hub.Guest != null) return; var d = ds.Where(x => !x.Me && x.Online && (r.Dev == "" || r.Dev == x.Id)).FirstOrDefault(x => x.S.Plays.Any(p => p.Playing)); if (d == null) return; var p0 = d.S.Main; string why = I18n.F("{0} 듣기 시작해서 {1}의 음악을 가져왔습니다", Ui.Ro(now.Name), d.Name);
                    var o = await Hub.Transfer(d.Id, p0.Sid, me).ConfigureAwait(false); if (o.Ok) Mark(d.Id, me, p0.T.Title, why); else Hub.Tell("이어 듣기 규칙", Cmds.Why(o.Code));
                }
                else
                {
                    if (here == null || !here.Playing) return; var to = r.Act == "give" ? ds.FirstOrDefault(x => x.Id == r.Dev && x.Online) : null; if (to == null) { await Hub.Do(me, here.Sid, "pause").ConfigureAwait(false); Hub.Tell("이어 듣기 규칙", I18n.F(r.Act == "give" ? "{0} 뺐지만 보낼 기기가 연결돼 있지 않아 멈췄습니다" : "{0} 빼서 멈췄습니다", Ui.Jo(was.Name, "을", "를"))); return; }
                    var t = here.T.Title; var o = await Hub.Transfer(me, here.Sid, to.Id).ConfigureAwait(false); if (o.Ok) Mark(me, to.Id, t, I18n.F("{0} 빼서 {1} 보냈습니다", Ui.Jo(was.Name, "을", "를"), Ui.Ro(to.Name))); else { await Hub.Do(me, here.Sid, "pause").ConfigureAwait(false); Hub.Tell("이어 듣기 규칙", Cmds.Why(o.Code)); }
                }
            }
            catch (Exception ex) { Kit.Log("이어 듣기 규칙 오류: " + ex.Message); }
            finally { _busy = false; }
        }
        static void Mark(string from, string to, string title, string why) { Last = new Move { From = from, To = to, Title = title, Why = why, At = Mono.Now }; Hub.Tell(why, title); Hub.Touch(); }
        /// <summary>2분 동안만 되돌릴 수 있게 보여 줌</summary>
        public static Move Fresh => Last != null && Mono.Now - Last.At < 120_000_000_000L ? Last : null;
        public static async Task<Outcome> Undo() { var m = Fresh; Last = null; if (m == null) return Outcome.Bad("nothing"); var r = await Hub.Transfer(m.To, null, m.From).ConfigureAwait(false); Hub.Touch(); return r; }
        internal static void Demo(Move m) => Last = m;
    }
}
