// '지금 재생' 위쪽의 자기 전 · 오늘의 줄, 하루를 한 줄로 그린 컨트롤, 이어 듣기 규칙 만들기
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using NowKit;
using NowKit.UI;

namespace Midias
{
    public sealed partial class MainForm
    {
        // ── 자기 전 ──
        /// <summary>'지금 재생' 머리글 아래 줄. 걸어 둔 약속 · 지난 결과 · 규칙이 옮긴 것이 있으면 그 이야기를 보여 줌</summary>
        Control TopRow()
        {
            var col = L.Stack(); col.Margin = new Padding(0, 0, 0, T.Dpi(10)); var ni = new TButton("자기 전…", BtnKind.Normal, Ui.Moon); ni.Click += (s, e) => NightBox(); var td = new TButton("오늘의 줄", BtnKind.Normal, "\uE81C"); td.Click += (s, e) => ShowPage("history"); var hu = HushButton(); col.Controls.Add(hu == null ? L.Row(ni, td) : L.Row(ni, td, hu));
            var g = Night.G; if (g != null)
            {
                int i = 0; foreach (var x in Night.Parts(g)) { var say = L.Text(x.Key, false, 620); say.UseMnemonic = false; say.Margin = new Padding(T.Dpi(2), T.Dpi(i == 0 ? 8 : 1), 0, 0); say.Tag = "night" + i++; if (x.Value) say.ForeColor = T.Cur.Warn; col.Controls.Add(say); }
                if (g.Done) { var ok = new TButton("확인"); ok.Click += (s, e) => Task.Run(Night.Cancel); col.Controls.Add(L.Row(ok)); }
                else { var more = new TButton("10분 더"); more.Click += (s, e) => Task.Run(() => Night.More(10)); var off = new TButton("끄기", BtnKind.Ghost); off.Click += (s, e) => Task.Run(Night.Cancel); col.Controls.Add(L.Row(more, off)); }
            }
            var m = Rules.Fresh; if (m != null) { var why = L.Text(m.Why, false, 520); why.UseMnemonic = false; var un = new TButton("되돌리기"); un.Click += async (s, e) => { un.Enabled = false; var r = await Rules.Undo(); if (!IsDisposed) Say(r.Ok ? "되돌렸습니다." : Cmds.Why(r.Code)); }; var rw = L.Row(why, un); rw.Margin = new Padding(0, T.Dpi(6), 0, 0); col.Controls.Add(rw); }
            return col;
        }
        static string TopShape() { var g = Night.G; return (g == null ? "" : g.Id + g.Done + string.Join(",", g.L.Select(w => w.State))) + "|" + Rules.Fresh?.At + "|" + KeepShape(); }
        static void TopTick(Control top) { var g = Night.G; if (g == null || top == null) return; var l = Night.Parts(g); foreach (Control c in top.Controls) if (c.Tag is string t && t.StartsWith("night")) { int i = int.Parse(t.Substring(5)); if (i < l.Count && c.Text != l[i].Key) c.Text = l[i].Key; } }
        static readonly int[] Mins = { 10, 20, 30, 45, 60, 90 }, Fades = { 0, 60, 180, 600 };
        void NightBox()
        {
            using (var b = new Dialogs.Box("자기 전", 560))
            {
                b.Body.Controls.Add(L.Text("고른 기기의 소리를 서서히 줄이다가 함께 멈춥니다. 시간은 기기마다 스스로 재기 때문에 도중에 연결이 끊겨도 멈춥니다.", false, 500)); int mi = Math.Max(0, Array.IndexOf(Mins, (int)Kit.GetNum("night.min", 30))), fi = Math.Max(0, Array.IndexOf(Fades, (int)Kit.GetNum("night.fade", 180)));
                var c = new TCard("언제") { MinimumSize = new Size(T.Dpi(500), 0) }; var ms = new TCombo(220, Mins.Select(n => (object)I18n.F("{0}분 뒤", n)).ToArray()) { SelectedIndex = mi }; Row(c, "멈추는 때", ms); var fs = new TCombo(220, Fades.Select(n => (object)(n == 0 ? I18n.T("줄이지 않고 멈추기") : I18n.F("{0}분 동안", n / 60))).ToArray()) { SelectedIndex = fi }; Row(c, "소리 줄이기", fs); b.Body.Controls.Add(c);
                var dc = new TCard("어느 기기") { MinimumSize = new Size(T.Dpi(500), 0) }; var skip = new HashSet<string>(Kit.Get("night.skip").Split(',')); var ks = new List<KeyValuePair<Dev, TCheck>>(); foreach (var d in Hub.Devs()) { string t = d.Name + (d.Me ? " (" + I18n.T("이 PC") + ")" : !d.Online ? "  ·  " + I18n.T("연결되면 부탁") : !d.S.Has(Night.Feat) ? "  ·  " + I18n.T("예전 버전: 끝에서 짧게 줄임") : ""); var k = new TCheck(t) { Checked = !skip.Contains(d.Id) }; Full(dc, k); ks.Add(new KeyValuePair<Dev, TCheck>(d, k)); } b.Body.Controls.Add(dc);
                b.Body.Controls.Add(Sub("줄어드는 동안 어느 기기에서든 볼륨을 올리면 아직 안 자는 것으로 보고 모두 10분 미룹니다. 멈춘 뒤 볼륨은 원래대로 돌려 놓습니다."));
                b.AddButton("시작", 1, BtnKind.Primary); b.AddButton("취소", -1, BtnKind.Normal); b.CanClose = r => { if (r == 1 && !ks.Any(k => k.Value.Checked)) { Dialogs.Info(b, "멈출 기기를 하나 이상 골라 주세요."); return false; } return true; }; b.FitHeight(); b.ShowDialog(this); if (b.Result != 1) return;
                int min = Mins[ms.SelectedIndex], fade = Fades[fs.SelectedIndex]; Kit.Set("night.min", min); Kit.Set("night.fade", fade); Kit.Set("night.skip", string.Join(",", ks.Where(k => !k.Value.Checked).Select(k => k.Key.Id))); var ids = ks.Where(k => k.Value.Checked).Select(k => k.Key.Id).ToList(); if (Demo.On) return; Task.Run(() => Night.Start(min, fade, ids));
            }
        }

        // ── 오늘의 줄 ──
        static int _ago;
        void TodayCard(FlowLayoutPanel f)
        {
            var c = new TCard("오늘의 줄", "어디서 무엇을 들었는지 보고, 듣던 자리부터 이어 듣습니다"); var seg = new TSegment("오늘", "어제") { SelectedIndex = _ago }; Full(c, seg); var line = new DayLine { Width = T.Dpi(760) }; var info = L.Text("", false, 740); info.UseMnemonic = false; var here = new TButton("여기서 이어 듣기", BtnKind.Primary, Ui.Play); var other = new TButton("다른 기기에서…"); var start = new TButton("처음부터", BtnKind.Ghost); var row = L.Row(here, other, start);
            void Go(string to, bool st) { var r = line.Sel; if (r == null) return; var d = Hub.Devs().FirstOrDefault(x => x.Id == to); if (d == null) return; Say(I18n.F("{0}에서 여는 중…", d.Name)); Task.Run(async () => { var o = await Today.Resume(r, to, st, s => { if (s == "choose") Say(I18n.F("{0}에 연 검색 화면에서 이 곡을 누르면 같은 위치로 맞춥니다.", d.Name)); else if (s == "tap") Say(I18n.F("{0} 화면에 뜬 알림을 누르면 이어집니다.", d.Name)); }); Say(o.Ok ? I18n.F("{0}에서 이어서 재생합니다.", d.Name) : Cmds.Why(o.Code)); }); }
            here.Click += (s, e) => Go(Hub.Node.Me.Id, false); start.Click += (s, e) => Go(Hub.Node.Me.Id, true); line.Go += () => Go(Hub.Node.Me.Id, false); other.Click += (s, e) => { var m = new ContextMenuStrip(); foreach (var d in Hub.Devs().Where(d => !d.Me)) m.Items.Add(Item(d.Name + (d.Online ? "" : "  (" + I18n.T("연결 안 됨") + ")"), () => Go(d.Id, false), d.Online && d.S.Open != "no")); if (m.Items.Count == 0) m.Items.Add(Item("기기 연결하기…", () => ShowPage("devices"))); DropDown(m, other); };
            void Show() { var r = line.Sel; bool any = r != null; here.Enabled = other.Enabled = start.Enabled = any; info.Text = !any ? I18n.T(line.Count == 0 ? _ago == 0 ? "오늘은 아직 남은 곡이 없습니다. 30초 넘게 들은 곡부터 보입니다." : "어제 남은 곡이 없습니다." : "곡을 하나 골라 주세요. ← → 키로도 옮길 수 있습니다.") : r.Title + (string.IsNullOrEmpty(r.Artist) ? "" : " — " + r.Artist) + "\n" + r.At.ToString("HH:mm") + "  ·  " + r.DevName + "  ·  " + I18n.T(r.App ?? "") + "  ·  " + (r.Live ? I18n.T("지금 듣는 중") : r.Resume > 0 ? I18n.F("{0}까지 들음", Ui.Time(r.Pos)) : I18n.T("처음부터 재생")); }
            void Load() { line.Set(Today.Rows(_ago), _ago); Show(); } line.Picked += Show; seg.SelectedIndexChanged += (s, e) => { _ago = seg.SelectedIndex; Load(); }; Full(c, line); Full(c, info); Full(c, row); f.Controls.Add(c); Load(); if (DevShot.On && line.Count > 0) line.Pick(line.Count - 2);
            Task.Run(Today.Fetch).ContinueWith(t => { if (t.Status == TaskStatus.RanToCompletion && t.Result) try { BeginInvoke(new Action(() => { if (!line.IsDisposed) Load(); })); } catch { } });
        }

        // ── 이어 듣기 규칙 ──
        void RuleCard(FlowLayoutPanel f)
        {
            var c = new TCard("이어 듣기 규칙", "이 PC 의 소리 장치가 바뀔 때 할 일"); var l = Rules.All; foreach (var r0 in l) { var r = r0; var on = new TCheck(r.Say(x => Hub.Node.Find(x)?.Name)) { Checked = r.Use }; on.CheckedChanged += (s, e) => { var a = Rules.All; var x = a.FirstOrDefault(y => y.Id == r.Id); if (x != null) { x.Use = on.Checked; Rules.All = a; } }; var del = new TButton("지우기", BtnKind.Ghost) { AccessibleName = I18n.F("규칙 지우기: {0}", r.Say(x => Hub.Node.Find(x)?.Name)) }; del.Click += (s, e) => { Rules.All = Rules.All.Where(x => x.Id != r.Id).ToList(); BeginInvoke(new Action(RefreshPage)); }; on.Margin = new Padding(0, T.Dpi(6), T.Dpi(6), 0); Full(c, L.Row(on, del)); }
            if (l.Count == 0) Full(c, Sub("예: 무선 헤드폰으로 듣기 시작하면 폰에서 듣던 곡을 이 PC 로 가져오고, 헤드폰을 빼면 거실 태블릿으로 보냅니다. 옮긴 까닭은 '지금 재생' 에 보이고 2분 동안 되돌릴 수 있습니다.")); var add = new TButton("규칙 더하기…", BtnKind.Normal, "\uE710"); add.Click += (s, e) => { if (RuleBox()) RefreshPage(); }; Full(c, add); f.Controls.Add(c);
        }
        bool RuleBox()
        {
            using (var b = new Dialogs.Box("이어 듣기 규칙", 600))
            {
                var c = new TCard("이럴 때") { MinimumSize = new Size(T.Dpi(540), 0) }; var ev = new TCombo(300, "이어폰으로 듣기 시작하면", "이어폰을 빼면"); Row(c, "언제", ev); var outs = (Demo.On ? Hub.Find("this").S.Outs : Audio.Devices.Outputs()).Where(Rules.IsHead).Select(o => o.Kind + "|" + o.Name).Distinct().ToList(); var dev = new TCombo(300, new object[] { I18n.T("아무 이어폰이나") }.Concat(outs.Select(o => (object)o.Substring(o.IndexOf('|') + 1))).ToArray()); Row(c, "어떤 이어폰", dev);
                var hs = Enumerable.Range(0, 25).Select(h => (object)I18n.F("{0}시", h)).ToArray(); var h1 = new TCombo(110, hs) { SelectedIndex = 0 }; var h2 = new TCombo(110, hs) { SelectedIndex = 24 }; Row(c, "시간대", L.Row(h1, L.Text("~"), h2)); b.Body.Controls.Add(c);
                var ds = Hub.Devs().Where(d => !d.Me).ToList(); var c2 = new TCard("이렇게") { MinimumSize = new Size(T.Dpi(540), 0) }; var from = new TCombo(420, new object[] { I18n.T("재생 중인 기기의 음악 가져오기") }.Concat(ds.Select(d => (object)I18n.F("{0}의 음악 가져오기", d.Name))).ToArray()); var to = new TCombo(420, new object[] { I18n.T("이 PC 의 음악 멈추기") }.Concat(ds.Select(d => (object)I18n.F("{0} 보내기", Ui.Ro(d.Name)))).ToArray()); Full(c2, from); Full(c2, to); b.Body.Controls.Add(c2); void Vis() { from.Visible = ev.SelectedIndex == 0; to.Visible = ev.SelectedIndex == 1; } ev.SelectedIndexChanged += (s, e) => Vis(); Vis();
                b.AddButton("더하기", 1, BtnKind.Primary); b.AddButton("취소", -1, BtnKind.Normal); b.FitHeight(); b.ShowDialog(this); if (b.Result != 1) return false; bool plug = ev.SelectedIndex == 0; int i = (plug ? from : to).SelectedIndex;
                var r = new Rule { On = plug ? "plug" : "unplug", Out = dev.SelectedIndex > 0 ? outs[dev.SelectedIndex - 1] : "", Dev = i > 0 ? ds[i - 1].Id : "", Act = plug ? "take" : i > 0 ? "give" : "pause", H1 = h1.SelectedIndex, H2 = h2.SelectedIndex }; var l = Rules.All; l.Add(r); Rules.All = l; return true;
            }
        }
        void VolumeCard(FlowLayoutPanel f)
        {
            var c = new TCard("기기별 소리 기억"); Full(c, Bind("vol.memory", true, "다른 기기에서 이어 들을 때, 이 PC 에서 늘 듣던 볼륨으로 맞추기")); Full(c, Sub("같은 볼륨으로 1분 넘게 들으면 스피커 · 이어폰마다 기억합니다. 밤(22시~7시)에는 따로 기억하고, 크게 할 때는 천천히 올립니다. 폰과 태블릿은 각자 기억합니다."));
            var l = Loud.All(); foreach (var v in l) Row(c, v.Name.Length > 30 ? v.Name.Substring(0, 29) + "…" : v.Name, L.Text(string.Join("  ·  ", new[] { v.Day == null ? null : I18n.T("낮") + " " + v.Day, v.Night == null ? null : I18n.T("밤") + " " + v.Night }.Where(x => x != null)), true)); if (l.Count > 0) { var del = new TButton("기억한 볼륨 지우기", BtnKind.Ghost); del.Click += (s, e) => { Loud.Clear(); RefreshPage(); }; Full(c, del); } f.Controls.Add(c);
        }
    }

    /// <summary>하루를 왼쪽에서 오른쪽으로, 기기마다 한 줄씩. 누르거나 ← → 로 고르고 Enter 로 이어 듣기</summary>
    public sealed class DayLine : Control
    {
        List<History.Row> _r = new List<History.Row>(); List<string> _devs = new List<string>(); double _h0, _h1 = 24; int _sel = -1, _hover = -1, _ago; public event Action Picked, Go; readonly ToolTip _tip = new ToolTip { InitialDelay = 250 };
        public int Count => _r.Count; public History.Row Sel => _sel >= 0 && _sel < _r.Count ? _r[_sel] : null; static int Lane => T.Fh(18) + T.Dpi(30);
        public DayLine() { SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.Selectable | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true); BackColor = Color.Transparent; TabStop = true; AccessibleName = I18n.T("오늘의 줄"); AccessibleRole = AccessibleRole.List; Disposed += (s, e) => _tip.Dispose(); }
        static double Hr(DateTime t) => t.TimeOfDay.TotalHours; static double End(History.Row r) => Math.Min(24, Hr(r.At) + Math.Max(60, r.Heard) / 3600);
        public void Set(List<History.Row> r, int ago)
        {
            var old = Sel; _r = r; _ago = ago; _devs = r.Select(x => x.DevName).Distinct().ToList(); _h0 = r.Count == 0 ? 8 : Math.Floor(r.Min(x => Hr(x.At))); _h1 = r.Count == 0 ? 20 : Math.Ceiling(Math.Max(ago == 0 ? Hr(DateTime.Now) : 0, r.Max(End))); if (_h1 - _h0 < 3) { _h1 = Math.Min(24, _h0 + 3); _h0 = Math.Max(0, _h1 - 3); }
            _sel = old == null ? r.Count - 1 : r.FindIndex(x => x.At == old.At && x.DevName == old.DevName); if (_sel < 0) _sel = r.Count - 1; Height = Math.Max(1, _devs.Count) * Lane + T.Fh(18) + T.Dpi(6); Invalidate();
        }
        RectangleF Box(int i) { var r = _r[i]; float w = Width - 1; double k = w / (_h1 - _h0); float x = (float)((Hr(r.At) - _h0) * k), x2 = (float)((End(r) - _h0) * k); return new RectangleF(x, _devs.IndexOf(r.DevName) * Lane + T.Fh(18) + T.Dpi(2), Math.Max(T.Dpi(6), x2 - x - 1), T.Dpi(20)); }
        int At(Point p) { int best = -1; float bd = T.Dpi(8); for (int i = 0; i < _r.Count; i++) { var b = Box(i); if (p.Y < b.Top - T.Dpi(6) || p.Y > b.Bottom + T.Dpi(6)) continue; float d = p.X < b.Left ? b.Left - p.X : p.X > b.Right ? p.X - b.Right : 0; if (d < bd) { bd = d; best = i; } } return best; }
        public void Pick(int i) { if (_r.Count == 0) return; _sel = Math.Max(0, Math.Min(_r.Count - 1, i)); var r = _r[_sel]; AccessibleDescription = r.Title + ", " + r.DevName + ", " + r.At.ToString("HH:mm"); Invalidate(); Picked?.Invoke(); }
        protected override void OnMouseDown(MouseEventArgs e) { Focus(); int i = At(e.Location); if (i >= 0) Pick(i); base.OnMouseDown(e); }
        protected override void OnMouseDoubleClick(MouseEventArgs e) { if (At(e.Location) >= 0) Go?.Invoke(); base.OnMouseDoubleClick(e); }
        protected override void OnMouseMove(MouseEventArgs e) { int i = At(e.Location); if (i != _hover) { _hover = i; Cursor = i >= 0 ? Cursors.Hand : Cursors.Default; _tip.SetToolTip(this, i < 0 ? null : _r[i].At.ToString("HH:mm") + "  " + _r[i].Title); Invalidate(); } base.OnMouseMove(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = -1; Invalidate(); base.OnMouseLeave(e); } protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); } protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override bool IsInputKey(Keys k) => k == Keys.Left || k == Keys.Right || k == Keys.Home || k == Keys.End || base.IsInputKey(k);
        protected override void OnKeyDown(KeyEventArgs e) { e.Handled = true; if (e.KeyCode == Keys.Left) Pick(_sel - 1); else if (e.KeyCode == Keys.Right) Pick(_sel + 1); else if (e.KeyCode == Keys.Home) Pick(0); else if (e.KeyCode == Keys.End) Pick(_r.Count - 1); else if (e.KeyCode == Keys.Enter) Go?.Invoke(); else e.Handled = false; base.OnKeyDown(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var t = T.Cur; var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; float w = Width - 1; double k = w / (_h1 - _h0); int bottom = Math.Max(1, _devs.Count) * Lane; const TextFormatFlags F = TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine;
            int step = _h1 - _h0 > 14 ? 3 : _h1 - _h0 > 7 ? 2 : 1; using (var pen = new Pen(Kit.Mix(t.Surface, t.Text, .1))) for (double h = _h0; h <= _h1; h += step) { float x = (float)((h - _h0) * k); g.DrawLine(pen, x, 0, x, bottom); string s = ((int)h).ToString("00") + ":00"; int tw = TextRenderer.MeasureText(g, s, t.Small).Width; if (x + tw <= Width) TextRenderer.DrawText(g, s, t.Small, new Rectangle((int)x, bottom + T.Dpi(3), tw, T.Fh(18)), t.SubText, F); }
            for (int i = 0; i < _devs.Count; i++) { TextRenderer.DrawText(g, _devs[i], t.Small, new Rectangle(T.Dpi(4), i * Lane, Width - T.Dpi(8), T.Fh(18)), t.SubText, F); using (var b = new SolidBrush(Kit.Mix(t.Surface, t.Text, .06))) using (var p = Theme.RoundRect(new RectangleF(0, i * Lane + T.Fh(18) + T.Dpi(2), w, T.Dpi(20)), T.Dpi(5))) g.FillPath(b, p); }
            for (int i = 0; i < _r.Count; i++) { var b = Box(i); bool on = i == _sel; var c = on || _r[i].Live ? t.Accent : Kit.Mix(t.Accent, t.Surface, i == _hover ? .35 : .55); using (var br = new SolidBrush(c)) using (var p = Theme.RoundRect(b, Math.Min(b.Width / 2, T.Dpi(5)))) g.FillPath(br, p); if (b.Width > T.Dpi(46)) TextRenderer.DrawText(g, _r[i].Title, t.Small, Rectangle.Round(new RectangleF(b.X + T.Dpi(3), b.Y, b.Width - T.Dpi(6), b.Height)), on || _r[i].Live ? t.AccentText : t.Text, F | TextFormatFlags.VerticalCenter); }
            if (_sel >= 0 && _sel < _r.Count) { var b = Box(_sel); b.Inflate(T.Dpi(2), T.Dpi(2)); using (var pen = new Pen(Focused ? t.Text : t.Accent, T.Dpi(Focused ? 2 : 1))) using (var p = Theme.RoundRect(b, T.Dpi(6))) g.DrawPath(pen, p); }
            if (_ago == 0 && _r.Count > 0) { float x = (float)((Hr(DateTime.Now) - _h0) * k); using (var pen = new Pen(t.Text, T.Dpi(1)) { DashStyle = DashStyle.Dot }) g.DrawLine(pen, x, 0, x, bottom); }
        }
    }
}
