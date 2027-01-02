// 창: 지금 재생 · MusiConnect · 기기 · 들은 기록 · 설정. 틀(메뉴 · 머리글 · 카드)은 모두 KitForm 의 것이라 테마가 바뀌면 같이 바뀜
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;
using NowKit;
using NowKit.UI;

namespace Midias
{
    public sealed partial class MainForm : KitForm
    {
        public static bool StartInTray; public static string StartLink; static MainForm _me; static NotifyIcon _tray; static bool _exit; static readonly Dictionary<string, bool> _said = new Dictionary<string, bool>();
        readonly Timer _tick = new Timer { Interval = 500 }; Action _onTick; Action _onState; Action _onPair; bool _dirty, _trayDirty;

        public MainForm() : base(1120, 760)
        {
            _me = this; var wa = Screen.FromPoint(Cursor.Position).WorkingArea; MinimumSize = new Size(Math.Min(T.Dpi(820), wa.Width - 40), Math.Min(T.Dpi(560), wa.Height - 40)); Content.ControlAdded += (s, e) => DarkScroll.Apply(e.Control);
            AddFillPage("now", "지금 재생", Ui.Note, BuildNow); AddPage("connect", "MusiConnect", "\uE93E", BuildConnect); AddPage("devices", "기기", "\uE772", BuildDevices); AddPage("history", "들은 기록", "\uE81C", BuildHistory); ExtraSettings = BuildMore; AddSettingsPage();
            _tick.Tick += (s, e) => { if (_dirty && Visible) { _dirty = false; Run(_onState); } if (_trayDirty) { _trayDirty = false; Run(TrayText); } if (Visible && WindowState != FormWindowState.Minimized) Run(_onTick); Hub.UiOpen = Visible && WindowState != FormWindowState.Minimized; }; _tick.Start();
            Hub.Changed += OnHub; Hub.Notice += OnNotice; Hub.Invited += OnInvited; Hub.Node.PairingChanged += OnPairing; CaptionWindow.Restyle(); if (MiniForm.IsOpen) { MiniForm.CloseIt(); MiniForm.Toggle(); }      // 새 테마 · 언어로
            FormClosed += (s, e) => { Hub.Changed -= OnHub; Hub.Notice -= OnNotice; Hub.Invited -= OnInvited; Hub.Node.PairingChanged -= OnPairing; _tick.Dispose(); UnHot(); if (Page == "devices" && !Rebuilding) Hub.Node.ClosePairing(); };
            Shown += (s, e) =>
            {
                MakeTray(); Hot(); Instance.Listen(w => { try { BeginInvoke(new Action(() => { if (w.StartsWith("link:")) Link(w.Substring(5)); else ShowMain(); })); } catch { } });
                if (StartInTray) { StartInTray = false; Hide(); return; } if (!FirstRun.Done && !DevShot.On && !Demo.On) BeginInvoke(new Action(() => { FirstRun.Run(this, Setup.Steps); AfterSetup(); })); if (StartLink != null) { var l = StartLink; StartLink = null; Link(l); }
                if (Hub.Node.Error != null && Hub.Node.Port == 0 && !Demo.On) Banner(I18n.F("네트워크 포트를 열지 못해 다른 기기와 연결할 수 없습니다. ({0})", Hub.Node.Error));
            };
        }
        void Run(Action a) { try { a?.Invoke(); } catch (ObjectDisposedException) { } catch (Exception ex) { Kit.Log("화면 갱신 오류: " + ex.Message); } }
        void OnHub() { _dirty = _trayDirty = true; if (!IsHandleCreated || !Visible) return; try { BeginInvoke(new Action(() => { if (!_dirty) return; _dirty = false; Run(_onState); })); } catch { } }
        void OnPairing() { try { if (IsHandleCreated) BeginInvoke(new Action(() => { if (Page == "devices") Run(_onPair); })); } catch { } }
        protected override void OnLeavePage(string key) { _onTick = _onState = _onPair = null; if (key == "devices" && !Rebuilding) BeginInvoke(new Action(() => { if (Page != "devices") Hub.Node.ClosePairing(); })); }   // 같은 화면을 다시 그릴 때도 불리므로, 정말 떠났는지 보고 닫음 (0.9.0: 여기서 닫고 새로 열어 코드가 0.5초마다 바뀌었음)
        public override string UpdateBlock => Hub.Jam != null && Hub.Jam.Members.Any(m => !m.Me && m.State == "on") ? "MusiConnect 가 진행 중입니다. 끝낸 뒤에 업데이트할 수 있습니다." : null;
        public override IEnumerable<KeyValuePair<string, Action>> DevDialogs(string page) { foreach (var x in base.DevDialogs(page)) yield return x; if (page == "now") { yield return new KeyValuePair<string, Action>("address", () => Address(new Track { Title = "새벽 산책", Artist = "나무그늘", Dur = 214 })); yield return new KeyValuePair<string, Action>("night", NightBox); } if (page == "now") { var me = Hub.Devs()[0]; if (me.S.Main != null) { yield return new KeyValuePair<string, Action>("song", () => SongBox(me, me.S.Main)); yield return new KeyValuePair<string, Action>("loop", () => LoopBox(me, me.S.Main)); } } if (page == "settings") yield return new KeyValuePair<string, Action>("rule", () => RuleBox()); }

        // ── 명령 (결과가 나쁘면 한 줄로 알림) ──
        public static async void Do(Dev d, string sid, string c, object v = null) { var r = await Hub.Do(d.Id, sid, c, v); if (!r.Ok && _me != null && !_me.IsDisposed) _me.Say(Cmds.Why(r.Code)); }
        public static bool ShowLyrics(string dev, string sid) { if (_me == null || _me.IsDisposed || !_me.IsHandleCreated) return false; _me.BeginInvoke(new Action(() => LyricsForm.Open(_me, dev, sid))); return true; }
        void Copy(string text, string done) { try { Clipboard.SetText(text); Say(done); } catch (Exception ex) { Kit.Log("복사 실패: " + ex.GetType().Name); Say("다른 프로그램이 클립보드를 쓰고 있어 복사하지 못했습니다. 다시 눌러 주세요."); } }
        Label _toast; Timer _toastT;
        /// <summary>창 아래쪽에 잠깐 보이는 한 줄</summary>
        public void Say(string s)
        {
            if (InvokeRequired) { try { BeginInvoke(new Action(() => Say(s))); } catch { } return; }
            if (_toast == null) { _toast = new Label { AutoSize = false, TextAlign = ContentAlignment.MiddleCenter, BackColor = T.Cur.Text, ForeColor = T.Cur.Window, Font = T.Cur.Font, Visible = false, AccessibleRole = AccessibleRole.Alert }; Controls.Add(_toast); _toastT = new Timer { Interval = 4000 }; _toastT.Tick += (a, b) => { _toastT.Stop(); _toast.Visible = false; }; }
            _toast.Text = I18n.T(s); var z = TextRenderer.MeasureText(_toast.Text, _toast.Font, new Size(T.Dpi(560), 0), TextFormatFlags.WordBreak); _toast.Size = new Size(z.Width + T.Dpi(36), z.Height + T.Dpi(18)); _toast.Location = new Point(Content.Parent.Left + (Content.Parent.Width - _toast.Width) / 2, ClientSize.Height - _toast.Height - T.Dpi(22)); _toast.BringToFront(); _toast.Visible = true; _toastT.Stop(); _toastT.Start();
        }

        // ── 지금 재생 ──
        Control BuildNow()
        {
            var t = T.Cur; var host = new Panel { AutoScroll = true, BackColor = t.Window, Padding = new Padding(T.Dpi(28), T.Dpi(20), T.Dpi(20), T.Dpi(12)) }; var flow = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, BackColor = t.Window, Location = new Point(T.Dpi(28), T.Dpi(20)) }; host.Controls.Add(flow); var cards = new List<PlayerCard>(); string shape = null; Label state = null; Control top = null;
            Action size = () => { int w = Math.Max(T.Dpi(520), host.ClientSize.Width - host.Padding.Horizontal - T.Dpi(4)); flow.SuspendLayout(); foreach (Control c in flow.Controls) if (c is PlayerCard) c.Width = w; else if (c is Label l) l.MaximumSize = new Size(w, 0); flow.ResumeLayout(true); if (host.HorizontalScroll.Visible && host.IsHandleCreated) host.BeginInvoke(new Action(() => { if (!host.IsDisposed) { host.AutoScroll = false; host.AutoScroll = true; } })); }; host.Resize += (s, e) => size(); host.Tag = size;
            Action fill = () =>
            {
                var ds = Hub.Devs(); var rows = ds.SelectMany(d => d.Online && d.S.Plays.Count > 0 ? d.S.Plays.Take(4).Select((p, i) => (d, p, small: i > 0)) : new[] { (d, (Play)null, false) }).ToList(); string k = TopShape() + "|" + string.Join("|", rows.Select(r => r.d.Id + ":" + r.p?.Sid + r.small)); int on = ds.Count(d => d.Online && d.S.Plays.Any(p => p.Playing)); string line = on == 0 ? "지금은 모든 기기가 조용합니다." : on == 1 ? I18n.F("{0}에서 재생 중입니다.", ds.First(d => d.Online && d.S.Plays.Any(p => p.Playing)).Name) : I18n.F("기기 {0}대에서 재생 중입니다.", on);
                if (k != shape)
                {
                    shape = k; NoFlicker.Freeze(host, () =>
                    {
                        flow.SuspendLayout(); foreach (Control c in flow.Controls.Cast<Control>().ToArray()) c.Dispose(); flow.Controls.Clear(); cards.Clear(); Header(flow, "지금 재생", line); state = flow.Controls[flow.Controls.Count - 1] as Label; flow.Controls.Add(top = TopRow());
                        foreach (var r in rows) { var c = new PlayerCard(r.d, r.p, r.small); c.MoreClicked += CardMenu; c.HereClicked += CardMove; cards.Add(c); flow.Controls.Add(c); }
                        if (ds.Count == 1) { var add = new TButton("폰이나 다른 PC 연결하기", BtnKind.Primary, "\uE710"); add.Click += (s, e) => ShowPage("devices"); var tip = Sub("같은 Wi-Fi 에 있는 폰 · 태블릿 · PC 에 Midias 를 설치하고 한 번 연결하면, 여기에서 모두 보고 조작할 수 있습니다."); flow.Controls.Add(tip); flow.Controls.Add(add); }
                        flow.ResumeLayout(true); size();
                    }, this);
                }
                else { if (state != null && state.Text != I18n.T(line)) state.Text = line; for (int i = 0; i < rows.Count; i++) cards[i].Set(rows[i].d, rows[i].p); }
            };
            fill(); _onState = fill; _onTick = () => { if (!shape.StartsWith(TopShape() + "|")) fill(); foreach (var c in cards) c.Tick(); TopTick(top); }; return host;
        }
        /// <summary>곡 · 기기 이름의 & 가 메뉴에서 밑줄로 바뀌지 않게</summary>
        static string Amp(string s) => s.Replace("&", "&&");
        static void DropDown(ContextMenuStrip m, Control at) { m.Renderer = new TMenuRenderer(); m.Font = T.Cur.Font; m.Closed += (s, e) => at.BeginInvoke(new Action(m.Dispose)); m.Show(at, new Point(0, at.Height)); }
        static ToolStripMenuItem Item(string text, Action a, bool on = true, bool check = false) { var i = new ToolStripMenuItem(Amp(I18n.T(text))) { Enabled = on, Checked = check }; if (a != null) i.Click += (s, e) => a(); return i; }
        void CardMove(PlayerCard c)
        {
            if (!c.D.Me) { Move(c.D, c.P, Hub.Node.Me.Id, c.HereButton); return; } var m = new ContextMenuStrip(); foreach (var d in Hub.Devs().Where(d => !d.Me)) m.Items.Add(Item(d.Name + (d.Online ? "" : "  (" + I18n.T("연결 안 됨") + ")"), () => Move(c.D, c.P, d.Id, c.HereButton), d.Online && d.S.Open != "no")); if (m.Items.Count == 0) m.Items.Add(Item("기기 연결하기…", () => ShowPage("devices"))); DropDown(m, c.HereButton);
        }
        void CardMenu(PlayerCard c)
        {
            var d = c.D; var p = c.P; var m = new ContextMenuStrip();
            if (!d.Online) { m.Items.Add(Item("다시 연결해 보기", () => Hub.Node.Retry(d.Id))); m.Items.Add(Item("기기 설정", () => ShowPage("devices"))); DropDown(m, c.MoreButton); return; }
            if (p != null)
            {
                var mv = Item("이어 듣기", null); foreach (var x in Hub.Devs().Where(x => x.Id != d.Id)) mv.DropDownItems.Add(Item(x.Me ? x.Name + " (" + I18n.T("이 PC") + ")" : x.Name, () => Move(d, p, x.Id, c.MoreButton), x.Online && x.S.Open != "no")); if (mv.DropDownItems.Count > 0) m.Items.Add(mv);
                if (p.HasQueue) m.Items.Add(Item("대기열", () => QueueBox(d, p))); m.Items.Add(Item("가사", () => LyricsForm.Open(this, d.Id, p.Sid))); m.Items.Add(Item("갈피 꽂기…", () => MarkIt(d, p))); if (p.T.Title != "") m.Items.Add(Item("곡 손질…", () => SongBox(d, p))); m.Items.Add(Item(d.Me || d.S.Has("loop") ? "구간 되풀이…" : "구간 되풀이 (그 기기의 Midias 업데이트 필요)", () => LoopBox(d, p), (d.Me || d.S.Has("loop")) && p.Can.Contains("seek"), p.LoopB > 0)); foreach (var x in p.Extra) m.Items.Add(new ToolStripMenuItem(Amp(x.Value), null, (s, e) => Do(d, p.Sid, "extra", x.Key))); if (Links.Share(p.T) != null) m.Items.Add(Item("곡 링크 복사", () => Copy(Links.Share(p.T, !p.T.Video), "링크를 복사했습니다."))); if (p.T.Title != "") m.Items.Add(Item("곡 주소 직접 넣기…", () => Address(p.T))); m.Items.Add(new ToolStripSeparator());
            }
            var sl = Item("취침 타이머", null); foreach (int n in new[] { 10, 20, 30, 45, 60, 90 }) sl.DropDownItems.Add(Item(I18n.F("{0}분 뒤에 멈춤", n), () => Do(d, null, "sleep", (double)n))); sl.DropDownItems.Add(Item("끄기", () => Do(d, null, "sleep", 0.0), d.S.SleepAt > Mono.Now)); sl.DropDownItems.Add(new ToolStripSeparator()); sl.DropDownItems.Add(Item("여러 기기를 함께 (자기 전)…", NightBox)); m.Items.Add(sl);
            if (c.NoVolume) { var vo = Item("볼륨", null); foreach (int n in new[] { 100, 80, 60, 50, 40, 30, 20, 10 }) vo.DropDownItems.Add(Item(n + " %", () => Do(d, null, "vol", (double)n), true, Math.Abs(d.S.Vol - n) < 5)); vo.DropDownItems.Add(new ToolStripSeparator()); vo.DropDownItems.Add(Item(d.S.Mute ? "소리 켜기" : "음소거", () => Do(d, null, "mute", !d.S.Mute))); m.Items.Add(vo); }
            if (d.S.Outs.Count > 0) { var o = Item("소리 낼 장치", null); foreach (var x in d.S.Outs) { var it = new ToolStripMenuItem(Amp(x.Name), null, (s, e) => Do(d, null, "out", x.Id)) { Checked = x.On, Enabled = d.S.CanOut }; o.DropDownItems.Add(it); } if (!d.S.CanOut) o.DropDownItems.Add(Item("이 기기에서는 앱이 바꿀 수 없어, 고르는 화면만 열 수 있습니다", () => Do(d, null, "out", "panel"), d.Kind != "pc")); m.Items.Add(o); }
            if (p != null) { m.Items.Add(new ToolStripSeparator()); m.Items.Add(Item("이 음악을 여러 기기에서 함께 (MusiConnect)", () => ShowPage("connect"))); } DropDown(m, c.MoreButton);
        }
        async void Move(Dev from, Play p, string to, Control at)
        {
            var td = Hub.Devs().FirstOrDefault(x => x.Id == to); if (td == null || p == null) return; at.Enabled = false; Say(I18n.F("{0}에서 이어서 재생하는 중…", td.Name));
            try
            {
                Action<string> stage = s => { if (s == "choose") Say(I18n.F("{0}에 연 검색 화면에서 이 곡을 누르면 같은 위치로 맞춥니다.", td.Name)); else if (s == "tap") Say(I18n.F("{0} 화면에 뜬 알림을 누르면 이어집니다.", td.Name)); }; var r = await Hub.Transfer(from.Id, p.Sid, to, null, stage);
                if (!IsDisposed) Say(r.Ok ? I18n.F("{0}에서 이어서 재생합니다.", td.Name) : r.Code == "timeout" ? "곡은 열었지만 재생이 시작됐는지 확인하지 못했습니다. 원래 기기는 멈추지 않았습니다." : Cmds.Why(r.Code));
            }
            finally { if (!at.IsDisposed) at.Enabled = true; }
        }
        /// <summary>곡 주소를 직접 넣어 짝을 기억함</summary>
        void Address(Track t)
        {
            using (var b = new Dialogs.Box("곡 주소 넣기", 560))
            {
                b.Body.Controls.Add(L.Text(I18n.F("'{0}' 의 유튜브 뮤직 · 유튜브 · 스포티파이 주소를 붙여 넣으면, 다음부터 이 곡은 고르지 않아도 바로 이어집니다.", t.Title), false, 500)); var paste = new TInput(500) { Margin = new Padding(0, T.Dpi(10), 0, T.Dpi(8)) }; b.Body.Controls.Add(paste); paste.Text = Links.Share(t, !t.Video) ?? "";
                var open = new TButton("유튜브 뮤직에서 찾아보기", BtnKind.Ghost); open.Click += (s, e) => Kit.Open(Links.YtMusicSearch(t)); b.Body.Controls.Add(open);
                b.AddButton("기억하기", 1, BtnKind.Primary); b.AddButton("취소", -1, BtnKind.Normal); b.CanClose = r => { if (r != 1) return true; var x = Links.Parse(paste.Text); if (x?.Yt == null && x?.Spotify == null) { Dialogs.Info(b, "유튜브나 스포티파이의 곡 주소를 붙여 넣어 주세요."); return false; } TrackMap.Learn(t, x.Yt ?? x.Spotify); return true; };
                b.FitHeight(); b.ShowDialog(this); if (b.Result == 1) Say("이 곡의 주소를 기억했습니다.");
            }
        }
        async void QueueBox(Dev d, Play p)
        {
            var q = await Hub.Queue(d.Id, p.Sid); if (IsDisposed) return; if (q.Count == 0) { Say("이 앱은 대기열을 알려 주지 않습니다."); return; }
            using (var b = new Dialogs.Box("대기열", 560)) { var list = new TList { Width = T.Dpi(510), Height = T.Dpi(360), Sortable = false }; list.Col("제목", 290).Col("가수", 200); DarkScroll.Apply(list); list.SetRows(q.Select(x => new TRow(x, (x.Now ? "▶ " : "") + x.Title, x.Artist) { Fore = x.Now ? T.Cur.Accent : (Color?)null })); b.Body.Controls.Add(list); list.RowActivated += r => { if (r?.Tag is QueueItem x && p.Can.Contains("item")) { Do(d, p.Sid, "item", x.Id); b.Close(); } }; b.AddButton("닫기", -1, BtnKind.Normal); b.FitHeight(); b.ShowDialog(this); }
        }

        // ── 알림 영역 · 단축키 · 링크 ──
        void MakeTray()
        {
            if (Demo.On || DevShot.On) return; if (_tray == null)
            {
                _tray = new NotifyIcon { Icon = Icon, Text = "Midias", Visible = true }; NoFlicker.KeepTrayIcon(_tray); _tray.MouseClick += (s, e) => { if (e.Button == MouseButtons.Left) _me.ShowMain(); }; var m = new ContextMenuStrip { Renderer = new TMenuRenderer() };
                m.Opening += (s, e) =>
                {
                    e.Cancel = false; m.Renderer = new TMenuRenderer(); m.Font = T.Cur.Font; m.Items.Clear(); foreach (var d in Hub.Devs().Where(d => d.Online && d.S.Main != null).Take(5)) { var p = d.S.Main; var i = Item((p.Playing ? "▶ " : "❚❚ ") + (p.T.Title.Length > 32 ? p.T.Title.Substring(0, 32) + "…" : p.T.Title) + "  ·  " + d.Name, null); i.DropDownItems.Add(Item(p.Playing ? "일시 정지" : "재생", () => Do(d, p.Sid, p.Playing ? "pause" : "play"))); i.DropDownItems.Add(Item("다음 곡", () => Do(d, p.Sid, "next"), p.Can.Contains("next"))); i.DropDownItems.Add(Item("이전 곡", () => Do(d, p.Sid, "prev"), p.Can.Contains("prev"))); if (!d.Me) i.DropDownItems.Add(Item("이 PC 에서 이어 듣기", () => { _me.ShowMain(); _me.Move(d, p, Hub.Node.Me.Id, _me.Nav); })); m.Items.Add(i); }
                    if (m.Items.Count > 0) m.Items.Add(new ToolStripSeparator()); m.Items.Add(Item("Midias 열기", () => _me.ShowMain())); CaptionWindow.AddModes(m.Items); m.Items.Add(Item("작은 플레이어", MiniForm.Toggle, true, MiniForm.IsOpen)); if (Hub.Jam != null || Hub.Guest != null) m.Items.Add(Item("MusiConnect 끝내기", () => { Hub.StopJam(); Hub.LeaveGuest(); })); m.Items.Add(new ToolStripSeparator()); m.Items.Add(Item("끝내기", QuitApp));
                }; m.Items.Add("…"); _tray.ContextMenuStrip = m;
            }
            TrayText();
        }
        void TrayText() { if (_tray == null) return; var p = Hub.Devs().Where(d => d.Online).Select(d => d.S.Main).FirstOrDefault(x => x != null && x.Playing); string s = p == null ? "Midias" : p.T.Title + (p.T.Artist != "" ? " — " + p.T.Artist : ""); if (s.Length > 62) s = s.Substring(0, 61) + "…"; try { if (_tray.Text != s) _tray.Text = s; } catch { } }
        public void ShowMain() { if (!Visible) Show(); if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal; Activate(); _dirty = true; }
        public static void ShowIt() => _me?.ShowMain();
        public static void QuitApp() { var m = _me; if (m == null) return; if (m.InvokeRequired) { m.BeginInvoke(new Action(QuitApp)); return; } _exit = true; if (_tray != null) _tray.Visible = false; CaptionWindow.End(); MiniForm.CloseIt(); Application.Exit(); }
        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (e.CloseReason == CloseReason.UserClosing && !_exit && !Rebuilding && !Demo.On && !DevShot.On && Kit.GetBool("tray.stay", true)) { e.Cancel = true; Hide(); Hub.UiOpen = false; if (Page == "devices") Hub.Node.ClosePairing(); if (!Kit.GetBool("tray.told", false)) { Kit.Set("tray.told", true); _tray?.ShowBalloonTip(4000, "Midias", I18n.T("다른 기기와 연결을 지키려고 알림 영역에 남아 있습니다. 끝내려면 아이콘을 오른쪽 클릭하세요."), ToolTipIcon.None); } return; }
            base.OnFormClosing(e); if (!e.Cancel && !Rebuilding && _tray != null) _tray.Visible = false;
        }
        void OnNotice(string title, string text) { if (InvokeRequired) { try { BeginInvoke(new Action(() => OnNotice(title, text))); } catch { } return; } if (Visible && WindowState != FormWindowState.Minimized) Say(I18n.T(title) + (string.IsNullOrEmpty(text) ? "" : "  ·  " + text)); else if (_tray != null && Kit.GetBool("notice", true)) _tray.ShowBalloonTip(3500, I18n.T(title), string.IsNullOrEmpty(text) ? "Midias" : text, ToolTipIcon.None); }
        void OnInvited(Link l, string sid, string name) { if (InvokeRequired) { try { BeginInvoke(new Action(() => OnInvited(l, sid, name))); } catch { } return; } if (_said.TryGetValue(sid, out bool yes)) { if (yes) Hub.Accept(l, sid); else Hub.Decline(l, sid); return; } _said[sid] = false; ShowMain(); if (_said[sid] = Dialogs.Confirm(this, I18n.F("{0}에서 MusiConnect 에 초대했습니다. 이 PC 에서도 같은 음악을 함께 재생할까요?", l.Name), "참여하기", "거절")) { Hub.Accept(l, sid); ShowPage("connect"); } else Hub.Decline(l, sid); }
        /// <summary>midias:// 링크: 기기 연결 또는 MusiConnect 초대. 눌렀다고 바로 하지 않고 한 번 물어봄</summary>
        void Link(string uri)
        {
            ShowMain(); bool join = uri.StartsWith("midias://join", StringComparison.OrdinalIgnoreCase); string name; try { var q = Node.Query(uri, join ? "join" : "pair"); name = q.TryGetValue("n", out var n) ? n : ""; if (name.Length > 60) name = name.Substring(0, 60); } catch { Say("열 수 없는 링크입니다."); return; }
            if (!Dialogs.Confirm(this, I18n.F(join ? "{0}의 MusiConnect 에 참여할까요?" : "'{0}' 기기와 연결할까요? 연결하면 서로 재생 중인 음악을 보고 조작할 수 있습니다.", name), join ? "참여하기" : "연결하기")) return;
            Busy(() => { if (join) Hub.JoinUri(uri); else Hub.Node.PairByUri(uri); }, join ? "connect" : "devices");
        }
        async void Busy(Action a, string page) { Say("연결하는 중…"); string err = null; await Task.Run(() => { try { a(); } catch (Exception ex) { err = Cmds.Why(ex); } }); if (IsDisposed) return; if (err != null) Say(err); else { Say("연결했습니다."); ShowPage(page); } }

        [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr h, int id, int mod, int vk); [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr h, int id);
        static readonly (int vk, string c, string name)[] Keys_ = { (0x20, "toggle", "Ctrl + Alt + Space"), (0x27, "next", "Ctrl + Alt + →"), (0x25, "prev", "Ctrl + Alt + ←"), (0x26, "up", "Ctrl + Alt + ↑"), (0x28, "down", "Ctrl + Alt + ↓") }; bool _hot;
        void Hot() { if (_hot || Demo.On || DevShot.On || !Kit.GetBool("hotkeys", false)) return; _hot = true; var bad = new List<string>(); for (int i = 0; i < Keys_.Length; i++) if (!RegisterHotKey(Handle, 100 + i, 0x4003, Keys_[i].vk)) bad.Add(Keys_[i].name); if (bad.Count > 0) Say(I18n.F("다른 프로그램이 쓰고 있어 켜지 못한 단축키: {0}", string.Join(", ", bad))); }
        void UnHot() { if (!_hot) return; _hot = false; for (int i = 0; i < Keys_.Length; i++) UnregisterHotKey(Handle, 100 + i); }
        protected override void WndProc(ref Message m) { if (m.Msg == 0x16 && m.WParam != IntPtr.Zero) Hub.Stop();      // Windows 가 꺼짐: 이 말이 끝나면 언제든 사라질 수 있으므로, 듣던 곡의 기록과 낮춰 둔 볼륨을 지금 정리
            if (m.Msg == 0x312) { int i = (int)m.WParam - 100; if (i >= 0 && i < Keys_.Length) { var d = Target(); if (d != null) { var c = Keys_[i].c; if (c == "up" || c == "down") { int v = d.Me ? Hub.VolGet() : d.S.Vol; if (v >= 0) { v = Math.Max(0, Math.Min(100, v + (c == "up" ? 5 : -5))); if (!d.Me) d.S.Vol = v; Do(d, null, "vol", (double)v); } } else if (d.S.Main != null) Do(d, d.S.Main.Sid, c == "toggle" ? d.S.Main.Playing ? "pause" : "play" : c); } } } base.WndProc(ref m); }
        static string _lastDev;
        /// <summary>단축키 · 작은 플레이어가 다루는 기기: 재생 중인 것 (이 PC 먼저), 없으면 마지막에 다룬 것</summary>
        public static Dev Target() { var l = Hub.Devs().Where(d => d.Online && d.S.Main != null).ToList(); var r = l.FirstOrDefault(d => d.S.Main.Playing && d.Id == _lastDev) ?? l.FirstOrDefault(d => d.S.Main.Playing) ?? l.FirstOrDefault(d => d.Id == _lastDev) ?? l.FirstOrDefault(); if (r != null) _lastDev = r.Id; return r; }
    }
}
