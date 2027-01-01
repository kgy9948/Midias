// 곡 손질 · 구간 되풀이 · 갈피 · 모두 멈춤 · 밤 소리 한도 화면
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using NowKit;
using NowKit.UI;

namespace Midias
{
    public sealed partial class MainForm
    {
        // ── '지금 재생' 위쪽 ──
        static string KeepShape() => Hush.Waiting + "," + Hub.Devs().Any(d => d.Online && d.S.Plays.Any(p => p.Playing));
        TButton HushButton()
        {
            if (Hub.Devs().Any(d => d.Online && d.S.Plays.Any(p => p.Playing))) { var b = new TButton("모두 멈춤", BtnKind.Normal, Ui.Pause); b.Click += async (s, e) => { b.Enabled = false; int n = await Hush.All(); Say(n == 0 ? "멈추지 못했습니다." : I18n.F("{0}곳에서 나오던 음악을 멈췄습니다. 같은 자리에서 다시 재생할 수 있습니다.", n)); }; return b; }
            if (Hush.Waiting == 0) return null; var r = new TButton("멈춘 음악 다시 재생", BtnKind.Normal, Ui.Play); r.Click += async (s, e) => { r.Enabled = false; int n = await Hush.Back(); Say(n == 0 ? "그사이 곡이 바뀌었거나 기기가 꺼져 다시 재생할 것이 없습니다." : I18n.F("{0}곳에서 다시 재생합니다.", n)); }; return r;
        }

        // ── 곡 손질 ──
        static Play Fresh(Dev d, string sid) => Hub.Devs().FirstOrDefault(x => x.Id == d.Id)?.S.Plays.FirstOrDefault(x => x.Sid == sid);
        static double? Sec(string s) { s = (s ?? "").Trim(); if (s == "") return 0; double n = 0; var ps = s.Split(':'); if (ps.Length > 3) return null; foreach (var x in ps) { if (!double.TryParse(x, System.Globalization.NumberStyles.AllowDecimalPoint, System.Globalization.CultureInfo.InvariantCulture, out double v) || v < 0) return null; n = n * 60 + v; } return n; }
        /// <summary>'시각 칸 + 지금 자리' 한 줄. 지금 자리는 누르는 순간 그 기기에서 들리는 곳</summary>
        TInput TimeRow(TCard c, string name, double v, Func<double> now) { var i = new TInput(120) { AccessibleName = I18n.T(name) }; i.Text = v > 0 ? Ui.Time(v) : ""; var b = new TButton("지금 자리"); b.Click += (s, e) => i.Text = Ui.Time(now()); Row(c, name, L.Row(i, b)); return i; }
        void SongBox(Dev d, Play p)
        {
            var n = Keep.Song(p.T); double Now() => (Fresh(d, p.Sid) ?? p).Now; bool fit = n == null || n.Fits(p.T);
            using (var b = new Dialogs.Box("곡 손질", 580))
            {
                var t = L.Text(p.T.Title + (p.T.Artist == "" ? "" : "  —  " + p.T.Artist) + (p.T.Dur > 0 ? "  ·  " + Ui.Time(p.T.Dur) : ""), false, 520); t.UseMnemonic = false; b.Body.Controls.Add(t);
                var c = new TCard("이 곡이 나올 때마다") { MinimumSize = new Size(T.Dpi(520), 0) }; var a = TimeRow(c, "여기부터 시작", fit ? n?.From ?? 0 : 0, Now); var z = TimeRow(c, "여기에서 다음 곡", fit ? n?.To ?? 0 : 0, Now); var sk = new TCheck("이 곡은 나오면 건너뛰기") { Checked = n?.Skip == true }; Full(c, sk); b.Body.Controls.Add(c);
                b.Body.Controls.Add(L.Text(fit ? "비워 두면 원래대로입니다. 어떤 앱에서 나오든 적용되고, 연결한 기기에도 함께 적용됩니다. 앞부분을 듣고 싶으면 재생 위치를 앞으로 옮기면 그대로 들립니다." : "길이가 다른 음원에 해 둔 손질이 있습니다. 여기서 저장하면 이 음원의 것으로 바뀝니다.", true, 520));
                b.AddButton("저장", 1, BtnKind.Primary); if (n != null) b.AddButton("손질 지우기", 2, BtnKind.Normal); b.AddButton("취소", -1, BtnKind.Normal); double f0 = 0, t0 = 0;
                b.CanClose = r => { if (r != 1) return true; var x = Sec(a.Text); var y = Sec(z.Text); if (x == null || y == null) { Dialogs.Info(b, "시각은 1:05 처럼 적어 주세요."); return false; } f0 = x.Value; t0 = y.Value; if (t0 > 0 && t0 < f0 + 1) { Dialogs.Info(b, "끝은 시작보다 1초 넘게 뒤여야 합니다."); return false; } if (p.T.Dur > 0 && Math.Max(f0, t0) > p.T.Dur) { Dialogs.Info(b, I18n.F("이 곡은 {0} 까지입니다.", Ui.Time(p.T.Dur))); return false; } return true; };
                b.FitHeight(); b.ShowDialog(this); if (b.Result < 1 || Demo.On) return; bool skip = sk.Checked; if (b.Result == 2) { f0 = t0 = 0; skip = false; } if (!Keep.Set(p.T, x => { x.From = f0; x.To = t0; x.Skip = skip; })) { Say("제목을 모르는 곡은 손질할 수 없습니다."); return; } Say(b.Result == 2 ? "손질을 지웠습니다." : Keep.Song(p.T)?.Say() is string w ? I18n.T("저장했습니다.") + "  " + w : "저장했습니다.");
            }
        }
        // ── 구간 되풀이 ──
        void LoopBox(Dev d, Play p)
        {
            double Now() => (Fresh(d, p.Sid) ?? p).Now; bool on = p.LoopB > 0;
            using (var b = new Dialogs.Box("구간 되풀이", 580))
            {
                var t = L.Text(I18n.F("{0} 에서 고른 구간만 계속 재생합니다. 곡이 바뀌거나 구간 밖으로 멀리 옮기면 저절로 꺼집니다.", d.Name), false, 520); t.UseMnemonic = false; b.Body.Controls.Add(t); double n0 = p.Now; var c = new TCard("구간") { MinimumSize = new Size(T.Dpi(520), 0) }; var a = TimeRow(c, "처음", on ? p.LoopA : Math.Max(0, n0 - 15), Now); var z = TimeRow(c, "끝", on ? p.LoopB : n0, Now); if (a.Text == "") a.Text = "0:00"; b.Body.Controls.Add(c);
                b.Body.Controls.Add(L.Text("스트리밍 앱은 자리를 옮길 때마다 다시 불러오느라 되풀이되는 사이가 조금 뜰 수 있습니다.", true, 520)); b.AddButton("되풀이", 1, BtnKind.Primary); if (on) b.AddButton("되풀이 끄기", 2, BtnKind.Normal); b.AddButton("취소", -1, BtnKind.Normal); double x0 = 0, y0 = 0;
                b.CanClose = r => { if (r != 1) return true; var x = Sec(a.Text); var y = Sec(z.Text); if (x == null || y == null) { Dialogs.Info(b, "시각은 1:05 처럼 적어 주세요."); return false; } x0 = x.Value; y0 = y.Value; if (y0 < x0 + 1) { Dialogs.Info(b, "끝은 시작보다 1초 넘게 뒤여야 합니다."); return false; } return true; };
                b.FitHeight(); b.ShowDialog(this); if (b.Result < 1 || Demo.On) return; if (b.Result == 2) x0 = y0 = 0; Do(d, p.Sid, "loop", MiniJson.O("a", x0, "b", y0));
            }
        }
        // ── 갈피 ──
        void MarkIt(Dev d, Play p) { var q = Fresh(d, p.Sid) ?? p; double at = q.Now; var s = Dialogs.Input(this, I18n.F("{0} 의 {1} 에 갈피를 꽂습니다. 메모는 비워 두어도 됩니다.", q.T.Title, Ui.Time(at)), ""); if (s == null || Demo.On) return; Say(Keep.Mark(q.T, at, d.Name, s) == null ? "제목도 주소도 모르는 곡에는 꽂을 수 없습니다." : "갈피를 꽂았습니다. '들은 기록' 에서 이어 들을 수 있습니다."); }
        void MarkCard(FlowLayoutPanel f)
        {
            var ms = Keep.Marks; var c = new TCard("갈피", ms.Count == 0 ? "재생 카드의 더 보기(⋯)에서 듣던 자리에 갈피를 꽂아 두면 여기에 모입니다" : "꽂아 둔 자리부터 어느 기기에서든 이어 듣습니다"); f.Controls.Add(c); if (ms.Count == 0) return;
            var l = new TList { Width = T.Dpi(760), Height = T.Dpi(Math.Min(300, 60 + ms.Count * 34)) }; l.Col("곡", 270).Col("자리", 70).Col("메모", 160).Col("꽂은 기기", 110).Col("날짜", 90); DarkScroll.Apply(l); l.SetRows(ms.Select(m => new TRow(m, m.T.Title + (m.T.Artist == "" ? "" : " — " + m.T.Artist), Ui.Time(m.Pos), m.Note, m.Where, m.Time.ToString("MM-dd")).K(m.T.Title, m.Pos, m.Note, m.Where, m.Made))); Full(c, l);
            Bookmark Sel() => l.SelectedRows.FirstOrDefault()?.Tag as Bookmark; var go = new TButton("여기서 이어 듣기", BtnKind.Primary, Ui.Play); var to = new TButton("다른 기기에서…"); var ed = new TButton("메모 고치기…", BtnKind.Ghost); var rm = new TButton("빼기", BtnKind.Ghost); void On() { bool any = Sel() != null; go.Enabled = to.Enabled = ed.Enabled = rm.Enabled = any; }
            void Go(string id) { var m = Sel(); var d = Hub.Devs().FirstOrDefault(x => x.Id == id); if (m == null || d == null || Demo.On) return; Say(I18n.F("{0}에서 여는 중…", d.Name)); Task.Run(async () => { var o = await Keep.Go(m, id, s => { if (s == "choose") Say(I18n.F("{0}에 연 검색 화면에서 이 곡을 누르면 같은 위치로 맞춥니다.", d.Name)); else if (s == "tap") Say(I18n.F("{0} 화면에 뜬 알림을 누르면 이어집니다.", d.Name)); }); Say(o.Ok ? I18n.F("{0}에서 이어서 재생합니다.", d.Name) : Cmds.Why(o.Code)); }); }
            go.Click += (s, e) => Go(Hub.Node.Me.Id); l.RowActivated += r => Go(Hub.Node.Me.Id); to.Click += (s, e) => { var m = new ContextMenuStrip(); foreach (var d in Hub.Devs().Where(d => !d.Me)) m.Items.Add(Item(d.Name + (d.Online ? "" : "  (" + I18n.T("연결 안 됨") + ")"), () => Go(d.Id), d.Online && d.S.Open != "no")); if (m.Items.Count == 0) m.Items.Add(Item("기기 연결하기…", () => ShowPage("devices"))); DropDown(m, to); };
            ed.Click += (s, e) => { var m = Sel(); if (m == null) return; var x = Dialogs.Input(this, "이 갈피의 메모", m.Note); if (x == null || Demo.On) return; Keep.Edit(m.Id, x.Trim()); RefreshPage(); }; rm.Click += (s, e) => { var m = Sel(); if (m == null || Demo.On) return; Keep.Edit(m.Id, null, true); RefreshPage(); }; l.SelectedIndexChanged += (s, e) => On(); On(); Full(c, L.Row(go, to, ed, rm));
        }
        // ── 설정 ──
        void KeepCards(FlowLayoutPanel f)
        {
            var c = new TCard("밤 소리 한도"); Full(c, Bind("cap.on", false, "정한 시간에는 이 PC 의 볼륨이 한도를 넘지 않게", b => Hub.Touch())); var hs = Enumerable.Range(0, 24).Select(h => (object)I18n.F("{0}시", h)).ToArray(); var h1 = new TCombo(110, hs) { SelectedIndex = Cap.From }; var h2 = new TCombo(110, hs) { SelectedIndex = Cap.To }; h1.SelectedIndexChanged += (s, e) => Kit.Set("cap.h1", (double)h1.SelectedIndex); h2.SelectedIndexChanged += (s, e) => Kit.Set("cap.h2", (double)h2.SelectedIndex); Row(c, "시간", L.Row(h1, L.Text("~"), h2));
            var vs = Enumerable.Range(1, 19).Select(x => x * 5).ToList(); var v = new TCombo(110, vs.Select(x => (object)(x + " %")).ToArray()) { SelectedIndex = Math.Max(0, vs.FindIndex(x => x >= Cap.Vol)) }; v.SelectedIndexChanged += (s, e) => Kit.Set("cap.vol", (double)vs[v.SelectedIndex]); Row(c, "가장 큰 볼륨", v); Full(c, Sub("시간이 되면 서서히 낮추고, 다른 기기나 단축키로 올려도 한도까지만 올라갑니다. 한도보다 작은 볼륨은 그대로 둡니다.")); f.Controls.Add(c);
            var k = new TCard("손질한 곡"); var l = Keep.Songs; if (l.Count == 0) Full(k, Sub("노래 앞의 긴 인사말이나 끝의 침묵, 듣고 싶지 않은 곡을 한 번 정해 두면 다음부터 알아서 건너뜁니다. 재생 카드의 더 보기(⋯)에서 '곡 손질' 을 고르세요."));
            foreach (var n0 in l.Take(50)) { var n = n0; string nm = n.Title + (n.Artist == "" ? "" : " — " + n.Artist); var del = new TButton("지우기", BtnKind.Ghost) { AccessibleName = I18n.F("손질 지우기: {0}", nm) }; del.Click += (s, e) => { if (Demo.On) return; Keep.Set(new Track { Title = n.Title, Artist = n.Artist, Dur = n.Dur }, x => { x.From = x.To = 0; x.Skip = false; }); BeginInvoke(new Action(RefreshPage)); }; var t = L.Text(nm.Length > 60 ? nm.Substring(0, 59) + "…" : nm, false, 420); t.UseMnemonic = false; Full(k, L.Row(t, L.Text(n.Say(), true), del)); } if (l.Count > 50) Full(k, Sub(I18n.F("그 밖에 {0}곡", l.Count - 50))); f.Controls.Add(k);
        }
    }
}
