// MusiConnect 화면: 시작하기 · 진행 중(주인) · 참여 중(손님)
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using Midias.Audio;
using Midias.Sync;
using NowKit;
using NowKit.UI;
using J = System.Collections.Generic.Dictionary<string, object>;

namespace Midias
{
    public sealed partial class MainForm
    {
        static readonly HashSet<string> _pickDevs = new HashSet<string>(); static bool _pickInit;
        void BuildConnect(FlowLayoutPanel f)
        {
            string mode = Hub.Jam != null ? "host" : Hub.Guest != null ? "guest" : "start"; Action live = null; if (mode == "host") live = JamPage(f, Hub.Jam); else if (mode == "guest") live = GuestPage(f, Hub.Guest); else StartPage(f);
            string shape = ShapeOf(); _onState = () => { string s = ShapeOf(); if (s != shape) { shape = s; RefreshPage(); } else live?.Invoke(); }; _onTick = live;
        }
        static Label Low(Label l) { l.Margin = new Padding(l.Margin.Left, T.Dpi(10), 0, T.Dpi(8)); return l; }
        static string ShapeOf() { var j = Hub.Jam; if (j != null) return "h" + string.Join(",", j.Members.Select(m => m.Id + (m.State == "on") + (m.State == "no"))) + j.WebOk + (j.Speaker != null) + j.Suggest + "|" + string.Join(",", j.Suggestions.Select(s => s.Id)) + "|" + (j.Files == null ? "" : string.Join(",", j.Files.Items.Select(x => x.Id))); if (Hub.Guest != null) return "g" + Hub.Guest.Sid + MiniJson.Bool(Hub.Guest.Info, false, "suggest"); return "s" + string.Join(",", Hub.Devs().Select(d => d.Id + d.Online)); }

        void StartPage(FlowLayoutPanel f)
        {
            Header(f, "MusiConnect", "같은 음악을 여러 기기에서 같은 순간에 재생합니다.");
            var c = new TCard("무엇을 함께 들을까요"); string kind = Kit.Get("mc.kind", "system"); var sys = new TCheck("이 PC 에서 나는 소리 모두", true, "src") { Checked = kind == "system" }; var app = new TCheck("앱 하나의 소리만", true, "src") { Checked = kind == "app" }; var files = new TCheck("내 음악 파일", true, "src") { Checked = kind == "files" }; var own = new TCheck("각자 자기 앱으로 같은 곡 (소리를 보내지 않음)", true, "src") { Checked = kind == "own" };
            var apps = Demo.On ? Demo.Apps : Devices.Apps(); var combo = new TCombo(320, apps.Select(a => (object)(a.Title + (a.Active ? "  ·  " + I18n.T("소리 나는 중") : ""))).DefaultIfEmpty(I18n.T("소리를 내는 앱이 없습니다")).ToArray()); int ai = apps.FindIndex(a => a.Exe == Kit.Get("mc.app")); combo.SelectedIndex = Math.Max(0, ai);
            var list = new List<string>(); var fl = L.Text("", true); void Files() => fl.Text = list.Count == 0 ? I18n.T("아직 고르지 않았습니다") : I18n.F("{0}개 고름", list.Count); Files(); var bf = new TButton("파일 고르기…"); var bd = new TButton("폴더 고르기…"); bf.Click += (s, e) => { using (var d = new OpenFileDialog { Multiselect = true, Filter = I18n.T("음악 파일") + "|" + string.Join(";", AudioFile.Exts.Select(x => "*" + x)) }) if (d.ShowDialog(this) == DialogResult.OK) { list.AddRange(d.FileNames); Files(); } }; bd.Click += (s, e) => { using (var d = new FolderBrowserDialog()) if (d.ShowDialog(this) == DialogResult.OK) { list.Add(d.SelectedPath); Files(); } };
            var ra = L.Row(combo); var rf = L.Row(bf, bd, fl); var note = Sub("각 기기가 자기 앱 · 자기 계정으로 같은 곡을 열고 위치만 맞춥니다. 0.5초쯤 어긋날 수 있어서, 같은 방에서 듣는다면 소리를 보내는 쪽이 좋습니다."); Full(c, sys); Full(c, app); Full(c, ra); Full(c, files); Full(c, rf); Full(c, own); Full(c, note);
            string Kind() => app.Checked ? "app" : files.Checked ? "files" : own.Checked ? "own" : "system"; void Vis() { ra.Visible = app.Checked; rf.Visible = files.Checked; note.Visible = own.Checked; } foreach (var r in new[] { sys, app, files, own }) r.CheckedChanged += (s, e) => { Vis(); }; Vis(); if (!Com.ProcessLoopbackOk) Full(c, Sub("이 Windows 버전에서는 이 PC 의 소리를 늦출 수 없어, 함께 들을 때 이 PC 는 먼저 들립니다.")); f.Controls.Add(c);

            var ds = Hub.Devs().Where(d => !d.Me).ToList(); var dc = new TCard("어느 기기에서"); if (!_pickInit && ds.Any(d => d.Online)) { _pickInit = true; foreach (var d in ds.Where(d => d.Online)) _pickDevs.Add(d.Id); } var here = new TCheck(MyLine("이 PC 에서도")) { Checked = Kit.GetBool("mc.here", true) }; here.CheckedChanged += (s, e) => Kit.Set("mc.here", here.Checked); Full(dc, here);
            foreach (var d in ds) { var k = new TCheck(d.Name + (d.Online ? "" : "  ·  " + I18n.T("연결 안 됨"))) { Checked = d.Online && _pickDevs.Contains(d.Id), Enabled = d.Online }; k.CheckedChanged += (s, e) => { if (k.Checked) _pickDevs.Add(d.Id); else _pickDevs.Remove(d.Id); }; Full(dc, k); } if (ds.Count == 0) { var add = new TButton("기기 연결하기", BtnKind.Normal, "\uE710"); add.Click += (s, e) => ShowPage("devices"); Full(dc, Sub("연결된 기기가 없습니다. 앱이 없는 기기는 시작한 뒤 초대 QR 로 브라우저에서 들을 수도 있습니다.")); Full(dc, add); } f.Controls.Add(dc);

            var go = new TButton("함께 듣기 시작", BtnKind.Primary, Ui.Play); go.Click += (s, e) =>
            {
                string k = Kind(); Kit.Set("mc.kind", k); if (k == "app" && apps.Count == 0) { Say("소리를 내는 앱이 없습니다. 음악을 먼저 켜 주세요."); return; } if (k == "files" && !FilePlayer.Expand(list).Any()) { Say("재생할 음악 파일을 골라 주세요."); return; } var src = new JamSource { Kind = k == "own" ? "system" : k }; if (k == "app") { var a = apps[combo.SelectedIndex]; src.Exe = a.Exe; src.Title = a.Title; Kit.Set("mc.app", a.Exe); } if (Demo.On) return;
                go.Enabled = false; var ids = _pickDevs.Where(i => Hub.Node.LinkOf(i) != null).Take(JamHost.MaxMembers).ToList(); Task.Run(() => { try { var j = Hub.StartJam(k == "own" ? "own" : "share", src, ids, k == "files" ? list : null); if (k == "files") j.Files.Play(true); } catch (Exception ex) { Kit.Log("MusiConnect 시작 실패: " + ex); Say("시작하지 못했습니다. " + Cmds.Why(Cmds.Code(ex))); } });
            };
            var join = new TButton("초대 링크로 참여", BtnKind.Normal); join.Click += (s, e) => { var u = Dialogs.Input(this, "MusiConnect 초대 링크를 붙여 넣어 주세요."); if (!string.IsNullOrWhiteSpace(u)) Link(u.Trim()); }; f.Controls.Add(L.Row(go, join)); f.Controls.Add(Low(Sub("소리는 이 네트워크 안에서만 오가고 암호화됩니다. 화면이 있는 영상은 소리가 버퍼만큼 늦게 들립니다.")));
        }
        static string MyLine(string s) => I18n.T(s) + " (" + Hub.MyName + ")";

        /// <summary>지금 곡 한 줄 + 조작</summary>
        Action NowRow(FlowLayoutPanel f, Func<Play> get, Action<string, object> cmd)
        {
            var c = new TCard("재생 중"); var art = new PictureBox { Size = new Size(T.Dpi(72), T.Dpi(72)), BackColor = T.Cur.Surface }; string ah = "?"; Bitmap ab = null; art.Paint += (s, e) => Ui.DrawArt(e.Graphics, new Rectangle(0, 0, art.Width - 1, art.Height - 1), ab); var title = new Label { AutoSize = true, Font = T.Cur.CardTitle, ForeColor = T.Cur.Text, BackColor = Color.Transparent, UseMnemonic = false }; var sub = L.Text("", true); sub.UseMnemonic = false; var row = new FlowLayoutPanel { AutoSize = true, WrapContents = false, BackColor = Color.Transparent }; IconBtn prev = null, play = null, next = null;
            if (cmd != null) { prev = new IconBtn(Ui.Prev, "이전 곡"); play = new IconBtn(Ui.Play, "재생", 40, true); next = new IconBtn(Ui.Next, "다음 곡"); prev.Click += (s, e) => cmd("prev", null); play.Click += (s, e) => cmd(get()?.Playing == true ? "pause" : "play", null); next.Click += (s, e) => cmd("next", null); row.Controls.AddRange(new Control[] { prev, play, next }); } var col = L.Stack(title, sub, row); Full(c, L.Row(art, col)); f.Controls.Add(c);
            Action live = () => { var p = get(); string tt = p == null || p.T.Empty ? I18n.T("재생 중인 곡이 없습니다") : p.T.Title; if (title.Text != tt) title.Text = tt; string st = p == null ? "" : string.Join("  ·  ", new[] { p.T.Artist, Ui.Time(p.Now) + (p.T.Dur > 0 ? " / " + Ui.Time(p.T.Dur) : "") }.Where(x => x != "")); if (sub.Text != st) sub.Text = st; if (play != null) { play.Set(p?.Playing == true ? Ui.Pause : Ui.Play, false, p != null); prev.Set(Ui.Prev, false, p?.Can.Contains("prev") == true); next.Set(Ui.Next, false, p?.Can.Contains("next") == true); } var h = p?.T.Art; if (h != ah || ab == null && h != null) { var b = Ui.Art(Hub.Guest?.Host.Id ?? Hub.Node.Me.Id, h); if (b != ab || h != ah) { ab = b; ah = h; art.Invalidate(); } } }; live(); return live;
        }
        static string Off(Member m) => m.State == "wait" ? I18n.T("답을 기다리는 중") : m.State == "no" ? I18n.T(m.Note == "busy" ? "다른 MusiConnect 중이라 참여하지 못함" : "참여하지 않음") : m.State == "gone" ? I18n.T("나감") : m.Note != null ? I18n.T("소리 장치를 열지 못함") : m.Rtt < 0 ? I18n.T("박자를 맞추는 중") : I18n.F("{0} ms 어긋남", Math.Abs(m.Err).ToString("0.0")) + (m.Me ? "" : "  ·  " + I18n.F("왕복 {0} ms", m.Rtt.ToString("0"))) + (m.Lost > 0 ? "  ·  " + I18n.F("놓친 소리 {0}", m.Lost) : "");

        Action JamPage(FlowLayoutPanel f, JamHost j)
        {
            var acts = new List<Action>(); Header(f, "MusiConnect", j.Mode == "own" ? "각자 자기 앱으로 같은 곡을 재생하고 있습니다." : j.Files != null ? "내 음악 파일을 함께 듣고 있습니다." : j.Source.Kind == "app" ? I18n.F("{0} 의 소리를 함께 듣고 있습니다.", j.Source.Title) : "이 PC 의 소리를 함께 듣고 있습니다."); if (j.Error != null) f.Controls.Add(L.Color_(Cmds.Why(j.Error), T.Cur.Warn));
            acts.Add(NowRow(f, j.NowPlay, (c, v) => { var p = j.NowPlay(); if (p != null) Do(Hub.Devs()[0], p.Sid, c, v); }));

            var mc = new TCard("함께 듣는 기기"); foreach (var m in j.Members.Where(m => m.State != "gone"))
            {
                if (m.Me && j.Mode == "share" && j.Speaker == null) { var on = new TButton("이 PC 에서도 듣기"); on.Click += (s, e) => j.SetPlayHere(true); on.Enabled = j.Error == null; Row(mc, m.Name, on); continue; }
                var st = L.Text(Off(m), true, 420); var vs = new SeekBar("볼륨") { Max = 100, Width = T.Dpi(170), Value = m.Vol, Can = m.State == "on" }; vs.Commit += v => j.SetMember(m.Id, vol: (int)v); var mute = new IconBtn(m.Mute ? Ui.MuteI : Ui.Vol, "음소거", 32); mute.Click += (s, e) => j.SetMember(m.Id, mute: !m.Mute); var more = new IconBtn(Ui.More, "더 보기", 32); more.Click += (s, e) => { var menu = new ContextMenuStrip(); menu.Items.Add(Item("소리 시간 맞추기…", () => OffsetBox(j, m), j.Mode == "share")); if (m.Me) menu.Items.Add(Item("이 PC 에서는 듣지 않기", () => j.SetPlayHere(false))); else menu.Items.Add(Item("내보내기", () => j.Drop(m.Id))); DropDown(menu, more); }; bool share = j.Mode == "share"; var row = new FlowLayoutPanel { AutoSize = true, WrapContents = false, BackColor = Color.Transparent }; if (share) { row.Controls.Add(mute); row.Controls.Add(vs); } row.Controls.Add(more); st.Margin = new Padding(T.Dpi(4), T.Dpi(9), 0, 0); row.Controls.Add(st); Row(mc, m.Name + (m.Me ? " (" + I18n.T("이 PC") + ")" : m.Guest ? " (" + I18n.T("손님") + ")" : ""), row);
                acts.Add(() => { var s = Off(m); if (st.Text != s) st.Text = s; vs.Value = m.Vol; mute.Set(m.Mute ? Ui.MuteI : Ui.Vol, false, m.State == "on"); });
            }
            var left = Hub.Devs().Where(d => !d.Me && d.Online && j.Members.All(m => m.Id != d.Id || m.State == "no" || m.State == "gone")).ToList(); if (left.Count > 0) { var add = new TButton("기기 더하기", BtnKind.Normal, "\uE710"); add.Click += (s, e) => { var menu = new ContextMenuStrip(); foreach (var d in left) menu.Items.Add(Item(d.Name, () => { var err = j.Invite(d.Link, false); if (err != null) Say(Cmds.Why(err)); })); DropDown(menu, add); }; Full(mc, add); }
            if (j.Mode == "share") { var all = new SeekBar("전체 볼륨") { Max = 100, Width = T.Dpi(220), Value = j.Master }; all.Commit += v => j.SetMaster((int)v); Row(mc, "전체 볼륨", all); if (JamHost.Lab) { f.Controls.Add(mc); acts.Add(SyncCard(f, j)); } else { var cal = new TButton("마이크로 시간 맞추기", BtnKind.Normal, "\uE720"); cal.Click += (s, e) => CalibBox(j, cal); cal.Enabled = j.Members.Count(m => m.State == "on" && m.Kind != "web") >= 2; Full(mc, cal); Full(mc, Sub("블루투스 스피커처럼 소리가 늦는 기기는 짧은 소리를 한 번씩 내 보고 저절로 맞춥니다.")); } }
            if (mc.Parent == null) f.Controls.Add(mc); if (j.Mode == "own") f.Controls.Add(Sub(OwnLimit));

            if (j.Files != null)
            {
                var qc = new TCard("재생 목록"); var list = new TList { Width = T.Dpi(620), Height = T.Dpi(220), Sortable = false }; DarkScroll.Apply(list); list.Col("제목", 300).Col("가수", 180).Col("길이", 80, 2); Action rows = () => { var cur = j.Files.Heard(j.PlayIndex, out _, out _); list.SetRows(j.Files.Items.Select(x => new TRow(x, (x == cur ? "▶ " : "") + x.T.Title, x.T.Artist, Ui.Time(x.T.Dur)) { Fore = x == cur ? T.Cur.Accent : (Color?)null })); }; rows(); list.RowActivated += r => { if (r?.Tag is FilePlayer.Item x) j.Files.Jump(x.Id); }; list.RowMenu = r => { var m = new ContextMenuStrip(); m.Items.Add(Item("목록에서 빼기", () => j.Files.Remove(((FilePlayer.Item)r.Tag).Id))); return m; };
                string last = null; acts.Add(() => { var c = j.Files.Heard(j.PlayIndex, out _, out _)?.Id; if (c != last) { last = c; rows(); } }); Full(qc, list); var add = new TButton("파일 더하기…"); add.Click += (s, e) => { using (var d = new OpenFileDialog { Multiselect = true, Filter = I18n.T("음악 파일") + "|" + string.Join(";", AudioFile.Exts.Select(x => "*" + x)) }) if (d.ShowDialog(this) == DialogResult.OK) { var fs = d.FileNames; Task.Run(() => j.Files.Add(fs)); } }; var sh = new TCheck("섞어 듣기") { Checked = j.Files.Shuffle }; sh.CheckedChanged += (s, e) => j.Files.Shuffle = sh.Checked; var rp = new TCheck("끝나면 처음부터") { Checked = j.Files.Repeat == "all" }; rp.CheckedChanged += (s, e) => j.Files.Repeat = rp.Checked ? "all" : "off"; Full(qc, L.Row(add, sh, rp)); f.Controls.Add(qc);
            }
            if (j.Suggestions.Count > 0) { var sc = new TCard("신청 곡"); foreach (var s0 in j.Suggestions.ToList()) { var s1 = s0; var open = new TButton(s1.Link != null ? "이 PC 에서 열기" : "유튜브 뮤직에서 찾기"); open.Click += (s, e) => { Kit.Open(s1.Link ?? Links.YtMusicSearch(new Track { Title = s1.Text })); j.DropSuggestion(s1.Id); }; var del = new TButton("지우기", BtnKind.Ghost); del.Click += (s, e) => j.DropSuggestion(s1.Id); Row(sc, s1.By, L.Row(L.Text(s1.Text, false, 360), open, del)); } f.Controls.Add(sc); }

            var ic = new TCard("초대"); Full(ic, Sub("Midias 가 있는 친구는 링크를 열거나 QR 을 찍으면 이 세션에만 참여합니다. 내 다른 음악이나 기기는 보이지 않습니다.")); string uri = j.JoinUri(); var copy = new TButton("초대 링크 복사", BtnKind.Normal, "\uE71B"); copy.Click += (s, e) => { try { Clipboard.SetText(uri); Say("초대 링크를 복사했습니다."); } catch { } }; var qr = new TButton("QR 보기", BtnKind.Normal, "\uED14"); qr.Click += (s, e) => QrBox("MusiConnect 초대", uri, "상대 폰의 Midias 에서 '초대 QR 찍기' 로 비춰 주세요."); Full(ic, L.Row(copy, qr)); var sg = new TCheck("손님이 곡을 신청할 수 있게") { Checked = j.Suggest }; sg.CheckedChanged += (s, e) => { j.Suggest = sg.Checked; Kit.Set("mc.suggest", sg.Checked); j.SendInfo(); }; Full(ic, sg);
            if (j.Mode == "share") { var web = new TCheck("앱이 없는 기기는 브라우저로 듣게") { Checked = j.WebOk }; web.CheckedChanged += (s, e) => { j.WebOk = web.Checked; Kit.Set("mc.web", web.Checked); BeginInvoke(new Action(RefreshPage)); }; Full(ic, web); if (j.WebOk) { var ad = Hub.Node.MyAddrs().FirstOrDefault(); var u = j.WebUrl(ad ?? ""); var wc = new TButton("주소 복사"); wc.Click += (s, e) => { try { Clipboard.SetText(u); Say("브라우저 주소를 복사했습니다."); } catch { } }; var wq = new TButton("QR 보기"); wq.Click += (s, e) => QrBox("브라우저로 듣기", u, "같은 Wi-Fi 의 기기에서 카메라로 비추면 열립니다."); Full(ic, L.Row(L.Text("http://" + ad + "/listen", false, 320), wc, wq)); Full(ic, Sub("브라우저로 가는 소리는 암호화되지 않습니다. 믿을 수 있는 네트워크에서만 켜 두세요.")); } } f.Controls.Add(ic);
            if (j.Mode == "share") { var bc = new TCard("버퍼"); var sl = new TSlider(1, 20, 320) { Value = j.BufMs / 100, Format = v => (v / 10.0).ToString("0.0") + I18n.T("초") }; var tm = new Timer { Interval = 500 }; tm.Tick += (s, e) => { tm.Stop(); j.SetBuffer(sl.Value * 100); Kit.Set("mc.buffer", j.BufMs); }; sl.ValueChanged += (s, e) => { tm.Stop(); tm.Start(); }; sl.Disposed += (s, e) => tm.Dispose(); Full(bc, sl); Full(bc, Sub("짧으면 조작이 빨리 들리고, 길면 Wi-Fi 가 흔들려도 끊기지 않습니다. 끊기면 늘려 주세요.")); f.Controls.Add(bc); }
            var end = new TButton("MusiConnect 끝내기", BtnKind.Danger); end.Click += (s, e) => { end.Enabled = false; Task.Run(new Action(Hub.StopJam)); }; f.Controls.Add(L.Row(end)); return () => { foreach (var a in acts) a(); };
        }
        Action GuestPage(FlowLayoutPanel f, JamGuest g)
        {
            Header(f, "MusiConnect", I18n.F("{0}의 음악을 함께 듣고 있습니다.", g.Host.Name)); var acts = new List<Action>(); acts.Add(NowRow(f, () => MiniJson.Get(g.Info, "now") is J n ? Cached(g, n) : null, null)); var c = new TCard("이 PC");
            if (!g.Own) { var vs = new SeekBar("볼륨") { Max = 100, Width = T.Dpi(220), Value = g.Vol }; vs.Commit += v => g.MyVolume((int)v); Row(c, "볼륨", vs); var st = L.Text("", true); Row(c, "상태", st); acts.Add(() => { vs.Value = g.Vol; string s = !g.Stream.Clock.Ready ? I18n.T("박자를 맞추는 중") : I18n.F("{0} ms 어긋남", Math.Abs(g.Speaker.ErrMs).ToString("0.0")) + "  ·  " + I18n.F("왕복 {0} ms", g.Stream.Clock.RttMs.ToString("0.0")) + "  ·  " + I18n.F("모아 둔 소리 {0}초", (g.Stream.BufferedMs / 1000).ToString("0.0")) + (g.Speaker.Error != null ? "  ·  " + I18n.T("소리 장치를 열지 못함") : ""); if (st.Text != s) st.Text = s; }); 
                if (JamHost.Lab) { var less = new TButton("−") { AccessibleName = I18n.F("{0} 1 ms 늦추기", Hub.MyName) }; var more = new TButton("+") { AccessibleName = I18n.F("{0} 1 ms 앞당기기", Hub.MyName) }; less.Click += (s, e) => g.Adjust(-1); more.Click += (s, e) => g.Adjust(1); var v = L.Text("", false); v.Margin = new Padding(T.Dpi(8), T.Dpi(9), T.Dpi(8), 0); var mw = L.Text("", true); Row(c, "소리 앞당기기", L.Row(less, v, more)); Full(c, mw); acts.Add(() => { string a = g.OffsetMs.ToString("0.#") + " ms", b = g.MicOn ? I18n.T("소리가 맞는지 재느라 이 PC 의 마이크를 쓰고 있습니다.") : ""; if (v.Text != a) v.Text = a; if (mw.Text != b) mw.Text = b; }); } } else Full(c, Sub(OwnLimit)); f.Controls.Add(c);
            if (MiniJson.Bool(g.Info, false, "suggest")) { var sc = new TCard("곡 신청"); var inp = new TInput(360); var send = new TButton("신청"); Action go = () => { var t = inp.Text.Trim(); if (t == "") return; g.Suggest(t); inp.Text = ""; Say("신청했습니다."); }; send.Click += (s, e) => go(); inp.Box.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; go(); } }; Full(sc, L.Row(inp, send)); Full(sc, Sub("곡 이름이나 유튜브 · 스포티파이 링크를 적으면 주인에게 보입니다.")); f.Controls.Add(sc); }
            var leave = new TButton("나가기", BtnKind.Normal); leave.Click += (s, e) => { leave.Enabled = false; Task.Run(() => Hub.LeaveGuest()); }; f.Controls.Add(L.Row(leave)); Action all = () => { foreach (var a in acts) a(); }; all(); return all;
        }
        const string OwnLimit = "각자 자기 앱으로 재생하는 방식은 유튜브 뮤직 · 스포티파이가 재생 · 멈춤 · 위치 옮기기만 받아 줘서 20~50 ms 까지만 맞습니다. 더 정확하게 들으려면 이 PC 의 소리를 보내는 방식으로 시작해 주세요.";
        static string _mic;
        static string OutText(string o) { if (string.IsNullOrEmpty(o)) return ""; int i = o.IndexOf('|'); string k = i < 0 ? o : o.Substring(0, i), n = i < 0 ? "" : o.Substring(i + 1); return I18n.T(k == "bt" ? "블루투스" : k == "head" ? "이어폰" : k == "hdmi" ? "HDMI" : k == "usb" ? "USB" : "스피커") + (n == "" || k == "speaker" ? "" : " · " + (n.Length > 26 ? n.Substring(0, 25) + "…" : n)); }
        /// <summary>실험실: 기기마다의 보정과 잰 차이 · ±1 ms · 딸깍 소리 · 듣는 동안 다시 재기</summary>
        Action SyncCard(FlowLayoutPanel f, JamHost j)
        {
            var c = new TCard("완벽한 싱크", "실험실"); var acts = new List<Action>(); var on = j.Members.Where(m => m.State == "on" && m.Kind != "web" && (!m.Me || j.Speaker != null)).ToList(); var idle = new List<Control>();
            Full(c, Sub("숫자는 그 기기가 소리를 앞당겨 내는 만큼입니다. 출력 장치마다 따로 기억해서, 블루투스를 바꿔도 다시 잴 필요가 없습니다."));
            foreach (var m in on)
            {
                var less = new TButton("−", BtnKind.Normal) { AccessibleName = I18n.F("{0} 1 ms 늦추기", m.Name) }; var more = new TButton("+", BtnKind.Normal) { AccessibleName = I18n.F("{0} 1 ms 앞당기기", m.Name) }; var v = L.Text("", false); v.AutoSize = false; v.Size = new Size(T.Dpi(84), T.Dpi(22)); v.TextAlign = ContentAlignment.MiddleCenter; v.Margin = new Padding(0, T.Dpi(5), 0, 0); var st = L.Text("", true, 330); st.UseMnemonic = false; st.Margin = new Padding(T.Dpi(10), T.Dpi(9), 0, 0);
                less.Click += (s, e) => j.SetMember(m.Id, offset: m.OffsetMs - 1); more.Click += (s, e) => j.SetMember(m.Id, offset: m.OffsetMs + 1); var row = new FlowLayoutPanel { AutoSize = true, WrapContents = false, BackColor = Color.Transparent }; row.Controls.AddRange(new Control[] { less, v, more, st }); Row(c, m.Name + (m.Me ? " (" + I18n.T("이 PC") + ")" : ""), row);
                acts.Add(() => { string a = m.OffsetMs.ToString("0.#") + " ms", o = OutText(m.Out), b = (o == "" ? "" : o + "  ·  ") + (m.Left == null ? I18n.T("아직 재지 않음") : I18n.F("잰 차이 {0} ms", m.Left.Value.ToString("0.0"))); if (v.Text != a) v.Text = a; if (st.Text != b) st.Text = b; });
            }
            var mics = on.OrderByDescending(m => m.Kind == "phone").ToList(); if (mics.All(m => m.Id != _mic)) _mic = mics.FirstOrDefault()?.Id; var mb = new TCombo(260, mics.Select(m => (object)(m.Name + (m.Me ? " (" + I18n.T("이 PC") + ")" : ""))).ToArray()); if (mics.Count > 0) mb.SelectedIndex = Math.Max(0, mics.FindIndex(m => m.Id == _mic)); mb.SelectedIndexChanged += (s, e) => { _mic = mics[mb.SelectedIndex].Id; if (j.WatchMic != null) Task.Run(() => j.SetWatch(_mic)); }; Row(c, "들을 마이크", mb);
            var cal = new TButton("마이크로 맞추기", BtnKind.Primary, "\uE720"); cal.Click += (s, e) => CalibBox(j, cal); var ck = new TButton("딸깍 소리로 견주기"); ck.Click += (s, e) => j.Clicks(!j.Clicking); Full(c, L.Row(cal, ck));
            var w = new TCheck("듣는 동안 마이크로 계속 맞추기") { Checked = j.WatchMic != null }; bool mine = false; w.CheckedChanged += (s, e) => { if (mine) return; string id = w.Checked ? _mic : null; Task.Run(() => j.SetWatch(id)); }; Full(c, w); var say = Sub(""); Full(c, say);
            acts.Add(() =>
            {
                bool two = on.Count(m => m.State == "on") >= 2; cal.Enabled = two && !j.Measuring; string t = I18n.T(j.Clicking ? "딸깍 소리 멈추기" : "딸깍 소리로 견주기"); if (ck.Text != t) ck.Text = t; ck.Enabled = two && !j.Measuring; w.Enabled = two; if (w.Checked != (j.WatchMic != null) && !w.Focused) { mine = true; w.Checked = j.WatchMic != null; mine = false; }
                string x = j.Measuring ? I18n.T("재는 중입니다. 20초쯤 조용히 해 주세요.") : j.Clicking ? I18n.T("모든 기기가 1초마다 같은 순간에 딸깍 소리를 냅니다. 하나로 들릴 때까지 − + 로 맞춰 주세요. 음악은 멈추면 다시 나옵니다.")
                    : j.WatchError != null ? I18n.T(Cmds.Why(j.WatchError)) : j.WatchMic != null ? I18n.T(j.WatchAt == 0 ? "마이크가 켜져 있습니다. 첫 결과는 30초쯤 뒤에 나옵니다. 오래 안 나오면 음악 소리를 키우거나 마이크를 가까이 두세요." : Mono.Now - j.WatchAt > 60e9 ? "기기들의 소리가 잘 들리지 않아 지금 값을 그대로 씁니다." : "마이크로 듣고 있습니다. 어긋나면 귀에 띄지 않게 조금씩 옮깁니다.")
                    : I18n.T("소리는 1 m 를 가는 데 3 ms 가 걸립니다. 음악을 들을 자리에 마이크를 두고 재면 그 자리에서 가장 잘 맞습니다. 녹음은 저장하지도 보내지도 않습니다."); if (say.Text != x) say.Text = x;
            });
            f.Controls.Add(c); Action all = () => { foreach (var a in acts) a(); }; all(); return all;
        }
        static J _lastNow; static Play _lastPlay; static Play Cached(JamGuest g, J n) { if (n != _lastNow) { _lastNow = n; _lastPlay = Play.From(n); } return _lastPlay; }

        void OffsetBox(JamHost j, Member m)
        {
            using (var b = new Dialogs.Box("소리 시간 맞추기", 520)) { b.Body.Controls.Add(L.Text(I18n.F("{0}의 소리가 다른 기기보다 늦게 들리면 오른쪽으로 옮겨 주세요. 바로 적용됩니다.", m.Name), false, 460)); var s = new TSlider(-300, 1000, 440) { Value = (int)m.OffsetMs, Format = v => v + " ms" }; s.ValueChanged += (a, e) => j.SetMember(m.Id, offset: s.Value); b.Body.Controls.Add(s); b.AddButton("닫기", 0, BtnKind.Primary); b.AddButton("0 으로", 1, BtnKind.Normal); b.CanClose = r => { if (r == 1) { s.Value = 0; return false; } return true; }; b.FitHeight(); b.ShowDialog(this); }
        }
        async void CalibBox(JamHost j, Control at)
        {
            var mics = j.Members.Where(m => m.State == "on" && m.Kind != "web").OrderByDescending(m => m.Kind == "phone").ToList(); int k = _mic != null && mics.FindIndex(m => m.Id == _mic) is int at0 && at0 >= 0 && JamHost.Lab ? at0 : Dialogs.Pick(this, "어느 기기의 마이크로 들을까요? 그 기기를 스피커들 가운데에 두고, 볼륨을 평소만큼 켜 주세요. 기기마다 '삑' 소리가 몇 번 나고 20초쯤 걸립니다.", mics.Select(m => m.Name + (m.Me ? " (" + I18n.T("이 PC") + ")" : "")).ToList(), 0, "마이크로 시간 맞추기"); if (k < 0) return; at.Enabled = false; Say("소리를 재는 중입니다. 잠시 조용히 해 주세요.");
            try { var r = await j.Calibrate(mics[k].Id); var no = r.Where(x => double.IsNaN(x.Value)).Select(x => x.Key.Name).ToList(); if (IsDisposed) return; Dialogs.Info(this, string.Join("\n", r.Where(x => !double.IsNaN(x.Value)).Select(x => x.Key.Name + "   " + I18n.F("{0} ms 앞당김", x.Key.OffsetMs.ToString("0.#")) + (x.Key.Left == null ? "" : "  ·  " + I18n.F("남은 차이 {0} ms", Math.Abs(x.Key.Left.Value).ToString("0.0"))))) + (no.Count > 0 ? "\n\n" + I18n.F("소리를 듣지 못한 기기: {0}", string.Join(", ", no)) : ""), "시간을 맞췄습니다"); } catch (Exception ex) { Say(Cmds.Why(Cmds.Code(ex))); } finally { if (!at.IsDisposed) at.Enabled = true; }
        }
        static Bitmap Qr(string s, int px) { using (var g = new QRCoder.QRCodeGenerator()) using (var d = g.CreateQrCode(s, QRCoder.QRCodeGenerator.ECCLevel.M)) { int n = d.ModuleMatrix.Count, k = Math.Max(2, px / n); var b = new Bitmap(n * k, n * k); using (var gr = Graphics.FromImage(b)) { gr.Clear(Color.White); for (int y = 0; y < n; y++) for (int x = 0; x < n; x++) if (d.ModuleMatrix[y][x]) gr.FillRectangle(Brushes.Black, x * k, y * k, k, k); } return b; } }
        void QrBox(string title, string text, string how) { using (var b = new Dialogs.Box(title, 460)) using (var im = Qr(text, T.Dpi(320))) { b.Body.Controls.Add(L.Text(how, false, 400)); b.Body.Controls.Add(new PictureBox { Image = im, Size = im.Size, Margin = new Padding(0, T.Dpi(8), 0, 0), AccessibleName = I18n.T("QR 코드") }); b.AddButton("닫기", 0, BtnKind.Primary); b.FitHeight(); b.ShowDialog(this); } }
    }
}
