// 창: 지금 재생 · MusiConnect · 기기 · 들은 기록 · 가사 · 설정. Windows 판(../src/Ui/MainForm*.cs)과 같은 일 · 같은 말
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Midias.Audio;
using Midias.Sync;
using NowKit;
using NowKit.UI;
using Pick = NowKit.UI.Files;
using J = System.Collections.Generic.Dictionary<string, object>;

namespace Midias
{
    /// <summary>QR (어두운 테마에서도 흰 바탕에 검정: 카메라가 읽게)</summary>
    sealed class QrView : Control
    {
        List<System.Collections.BitArray> _m; public QrView(string s, double size) { Width = Height = size; HorizontalAlignment = HorizontalAlignment.Left; Set(s); }
        public void Set(string s) { using var g = new QRCoder.QRCodeGenerator(); _m = g.CreateQrCode(s, QRCoder.QRCodeGenerator.ECCLevel.M).ModuleMatrix; InvalidateVisual(); }
        public override void Render(DrawingContext c) { c.DrawRectangle(Brushes.White, null, new Rect(Bounds.Size), 10, 10); int n = _m.Count; double s = Bounds.Width / n; using (c.PushRenderOptions(new RenderOptions { EdgeMode = EdgeMode.Aliased })) for (int y = 0; y < n; y++) for (int x = 0; x < n; x++) if (_m[y][x]) c.FillRectangle(Brushes.Black, new Rect(x * s, y * s, s + .3, s + .3)); }
    }

    sealed partial class MainWindow : KitWindow
    {
        readonly bool _tray; readonly OwnMpris _own = new(); readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromSeconds(1) }; readonly List<Action> _live = new(); string _shape; Func<string> _of; bool _soon, _down; static string K(string s) => I18n.Keep(s ?? "");
        public MainWindow() : base(1080, 740)
        {
            _tray = Shot.On || Tray.Available; if (!Shot.On) Begin();
            AddPage("now", "지금 재생", "music", Now); AddPage("connect", "MusiConnect", "wifi", Connect); AddPage("devices", "기기", "phone", DevicesPage); AddPage("history", "들은 기록", "history", HistoryPage); AddFillPage("lyrics", "가사", "text", LyricsPage); ExtraSettings = More; Labs = LabCard; AddSettingsPage();
            Hub.Changed += Soon; if (Shot.On) return; Hub.Notice += (t, x) => Dispatcher.UIThread.Post(() => { string s = I18n.T(t) + (string.IsNullOrEmpty(x) ? "" : "  ·  " + x); if (IsVisible && WindowState != WindowState.Minimized) Toast(K(s)); else if (Kit.GetBool("notice", true)) _ = Task.Run(() => Notify.Send(K(I18n.T(t)), K(x ?? ""))); });
            Hub.Invited += (l, sid, name) => Dispatcher.UIThread.Post(async () => { NowApp.ShowMain(); if (await Dialogs.Confirm(this, I18n.F("{0}에서 MusiConnect 에 초대했습니다. 함께 들을까요?", l.Name), "함께 듣기", "나중에")) Hub.Accept(l, sid); else Hub.Decline(l, sid); });
            Hub.Node.PairingChanged += Soon; _tick.Tick += (s, e) => { if (!Seen) { _tick.Stop(); return; } Live(); }; OwnMpris.Raise = () => Dispatcher.UIThread.Post(NowApp.ShowMain); Cmds.Quit = () => Dispatcher.UIThread.Post(Quit); Cmds.ShowLyrics = (d, s) => { Dispatcher.UIThread.Post(() => { _lyr = (d, s); NowApp.ShowMain(); ShowPage("lyrics"); }); return true; };
            Closing += (s, e) => { if (e.Cancel) return; if (HideOnClose && e.CloseReason is WindowCloseReason.WindowClosing) { Hub.UiOpen = false; Hub.Node.ClosePairing(); } else End(); }; Devices.Changed += () => { if (Hub.UiOpen) Hub.Touch(); };
        }
        bool Seen => IsVisible && WindowState != WindowState.Minimized;
        /// <summary>기기 연결점을 엶. 명령 하나가 잠깐 쓰고 있으면 기다리고, 'midias serve' 가 켜져 있으면 넘겨받음</summary>
        static void Begin() { if (!Instance.First("", 500)) { Ipc.Call(new[] { "quit" }, 500); Instance.First("", 6000); } Hub.Start(); Ipc.Serve(Cmds.Run); Awake.Watch(); }
        void End() { if (_down) return; _down = true; _own.Dispose(); Ipc.Stop(); Hub.Stop(); }
        public override bool HideOnClose => _tray && !Shot.On && Kit.GetBool("tray.stay", true);
        protected override bool MustAsk => Hub.Jam != null && Hub.Jam.Members.Any(m => !m.Me && m.State == "on"); protected override Task<bool> AskLeave() { NowApp.ShowMain(); return Dialogs.Confirm(this, "MusiConnect 가 진행 중입니다. 끝내면 함께 듣던 기기도 멈춥니다.", "끝내기", "계속 듣기"); }
        public override string UpdateBlock => MustAsk ? "MusiConnect 가 진행 중입니다. 끝낸 뒤에 업데이트할 수 있습니다." : null;
        protected override void OnRebuild() => MakeTray();
        protected override async Task OnReady()
        {
            MakeTray(); _own.Update(); if (Hub.Node.Error != null && Hub.Node.Port == 0) Banner(I18n.F("네트워크 포트를 열지 못해 다른 기기와 연결할 수 없습니다. ({0})", Hub.Node.Error)); else if (!Devices.Ok) Banner("소리 서버(PipeWire 또는 PulseAudio)를 찾지 못했습니다. 재생 조작과 이어 듣기는 되지만, 볼륨 조절과 이 컴퓨터의 소리 나누기는 할 수 없습니다.", ("닫기", () => Banner(null), false));
            else if (Mpris.Down != null) Banner("세션 버스(D-Bus)에 연결하지 못해 이 컴퓨터의 재생 정보를 볼 수 없습니다. 다른 기기의 음악은 볼 수 있습니다.", ("닫기", () => Banner(null), false)); Take(NowApp.Args); await Task.CompletedTask;
        }
        public override void OnSecondInstance(string cwd, string[] a) => Take(a);
        void Take(string[] a) { var u = a.FirstOrDefault(x => x.StartsWith("midias://", StringComparison.OrdinalIgnoreCase)); if (u != null) _ = Link(u); }
        void MakeTray() { if (Shot.On) return; if (HideOnClose) Tray.Show("Midias", NowApp.ShowMain, ("Midias 열기", NowApp.ShowMain), ("재생 / 멈춤", () => Key("toggle")), ("다음 곡", () => Key("next")), (null, null), ("끝내기", Quit)); else Tray.Hide(); }
        static void Key(string c) { var l = Hub.Devs().Where(d => d.Online && d.S.Main != null).ToList(); var d = l.FirstOrDefault(x => x.S.Main.Playing) ?? l.FirstOrDefault(); if (d != null) _ = Hub.Do(d.Id, d.S.Main.Sid, c); }

        // ── 갱신: 바뀌었다고 할 때만. 재생 중인 위치는 창이 보이는 동안 1초마다 ──
        void Soon() { if (_soon) return; _soon = true; Dispatcher.UIThread.Post(async () => { await Task.Delay(120); _soon = false; if (!Shot.On) _own.Update(); if (!Seen) return; if (_of != null && _of() != _shape) { RefreshPage(); return; } Live(); Pace(); }); }
        void Live() { foreach (var a in _live.ToArray()) a(); }
        void Pace() { bool on = Seen && !Shot.On && Page is "now" or "connect" or "lyrics" && (Hub.Jam != null || Hub.Guest != null || Hub.Devs().Any(d => d.Online && d.S.Plays.Any(p => p.Playing))); if (on != _tick.IsEnabled) _tick.IsEnabled = on; }
        protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs e) { base.OnPropertyChanged(e); if (e.Property == IsVisibleProperty || e.Property == WindowStateProperty) { bool was = Hub.UiOpen; Hub.UiOpen = Seen; if (Seen && !was) { (Hub.Media as Mpris)?.Look(); Soon(); } } }
        void Begin(Func<string> of) { _live.Clear(); _of = of; _shape = of(); Dispatcher.UIThread.Post(Pace); }
        protected override void OnLeavePage(string key) { _live.Clear(); _of = null; if (key == "devices" && !Shot.On) Dispatcher.UIThread.Post(() => { if (Page != "devices") Hub.Node.ClosePairing(); }); }
        static TextBlock Raw(string s, bool sub = false) { var t = L.Text("", sub); t.Text = s; return t; }
        async void Do(Dev d, string sid, string c, object v = null) { var r = await Hub.Do(d.Id, sid, c, v); if (!r.Ok) Toast(Cmds.Why(r.Code)); }
        TCheck Bind(string key, bool def, string text, Action<bool> after = null) { var c = new TCheck(text) { Checked = Kit.GetBool(key, def) }; c.CheckedChanged += (s, e) => { Kit.Set(key, c.Checked); after?.Invoke(c.Checked); }; return c; }
        static TSlider Slide(int v, double w, Action<int> set) { var s = new TSlider(0, 100, Math.Max(0, v), w); bool mine = false; DispatcherTimer t = null; s.ValueChanged += (a, b) => { if (mine) return; t ??= new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) }; t.Stop(); t.Tick -= Go; t.Tick += Go; t.Start(); }; void Go(object a, EventArgs b) { t.Stop(); set(s.Int); } s.Tag = (Action<int>)(x => { if (s.IsPointerOver || t?.IsEnabled == true || s.Int == x) return; mine = true; s.Value = x; mine = false; }); return s; }

        // ───────────── 지금 재생 ─────────────
        static readonly Dictionary<string, Bitmap> _pics = new();
        static Control Art(Func<(string dev, string hash)> of, double size, List<Action> live)
        {
            var im = new Image { Stretch = Stretch.UniformToFill }; var ic = new TIcon("music", size * .42, T.SubText) { HorizontalAlignment = HorizontalAlignment.Center }; string at = "?"; void Go() { var (d, h) = of(); if (h == at && (h == null || im.Source != null)) return; at = h; Bitmap b = null; if (h != null && !_pics.TryGetValue(h, out b)) { var raw = Hub.ArtOf(d, h); if (raw != null) try { b = Bitmap.DecodeToWidth(new MemoryStream(raw), 320); if (_pics.Count > 60) _pics.Clear(); _pics[h] = b; } catch (Exception) { } } im.Source = b; ic.IsVisible = b == null; } Go(); live.Add(Go);
            return new Border { Width = size, Height = size, CornerRadius = new CornerRadius(8), ClipToBounds = true, Background = T.Surface2, Child = new Panel { Children = { ic, im } }, VerticalAlignment = VerticalAlignment.Top };
        }
        static string ShapeNow() { var g = Night.G; return string.Join("|", Hub.Devs().Select(d => d.Id + d.Online + d.Name + string.Join(",", d.S.Plays.Take(4).Select(p => p.Sid + p.Playing + (p.Shuffle != null) + p.Shuffle + p.Repeat + p.Like + p.HasQueue + string.Join("", p.Can.OrderBy(x => x)))) + (d.S.Vol < 0) + d.S.Mute + d.S.CanOut + string.Join(",", d.S.Outs.Select(o => o.Id + o.On)))) + "#" + (g == null ? "" : g.Id + g.Done + string.Join(",", g.L.Select(w => w.State)) + (int)g.Left) + "|" + Rules.Fresh?.At + ShapeKeep(); }
        void Now(StackPanel f)
        {
            Begin(ShapeNow); var ds = Hub.Devs(); int on = ds.Count(d => d.Online && d.S.Plays.Any(p => p.Playing)); Header(f, "지금 재생", ds.Count == 1 ? "이 컴퓨터에서 재생 중인 음악입니다." : I18n.F("기기 {0}대 가운데 {1}대에서 음악이 나오고 있습니다.", ds.Count, on));
            f.Children.Add(L.Row(new TButton("자기 전…", BtnKind.Normal, "moon", () => _ = NightBox()), new TButton("오늘의 줄", BtnKind.Normal, "clock", () => ShowPage("history")), HushButton())); if (Night.G is { } g)
            {
                var c = new TCard("자기 전"); foreach (var x in Night.Parts(g)) { var t = Raw(x.Key); if (x.Value) t.Foreground = T.Warn; c.Full(t); } if (g.Done) c.Full(new TButton("확인", BtnKind.Normal, null, () => Task.Run(Night.Cancel))); else c.Full(L.Row(new TButton("10분 더", BtnKind.Normal, null, () => Task.Run(() => Night.More(10))), new TButton("끄기", BtnKind.Ghost, null, () => Task.Run(Night.Cancel)))); f.Children.Add(c);
            }
            if (Rules.Fresh is { } mv) f.Children.Add(new TCard().Full(L.Split(Raw(mv.Why), new TButton("되돌리기", BtnKind.Normal, "back", async () => { var r = await Rules.Undo(); Toast(r.Ok ? "되돌렸습니다." : Cmds.Why(r.Code)); }))));
            foreach (var d in ds) f.Children.Add(DevCard(d)); if (ds.Count == 1) f.Children.Add(new TCard().Full(L.Text("같은 Wi-Fi 에 있는 폰 · 태블릿 · PC 에 Midias 를 설치하고 한 번 연결하면, 여기에서 모두 보고 조작할 수 있습니다.", true), new TButton("폰이나 다른 PC 연결하기", BtnKind.Primary, "plus", () => ShowPage("devices"))));
        }
        Dev Cur(string id) => Hub.Devs().FirstOrDefault(x => x.Id == id);
        Control DevCard(Dev d)
        {
            var c = new TCard(); string id = d.Id; var head = L.Row(new TIcon(d.Kind == "pc" ? "monitor" : "phone", 18, d.Online ? T.Accent : T.SubText), Bold(d.Name + (d.Me ? "  (" + I18n.T("이 PC") + ")" : "")), d.Online ? null : L.Text("연결 안 됨", true)); c.Full(head);
            if (!d.Online) { c.Full(new TButton("다시 연결해 보기", BtnKind.Ghost, "refresh", () => { Hub.Node.Retry(id); Toast("연결해 보는 중…"); })); return c; } if (d.S.NeedAccess) c.Full(L.Text("이 폰에서 알림 접근을 허용해야 재생 중인 음악이 보입니다.", true)); if (d.S.Plays.Count == 0) c.Full(L.Text("재생 중인 음악이 없습니다", true));
            foreach (var p in d.S.Plays.Take(4)) c.Full(PlayRow(d, p)); if (d.S.Vol >= 0)
            {
                var s = Slide(d.S.Vol, 220, v => Do(Cur(id) ?? d, null, "vol", (double)v)); _live.Add(() => { if (Cur(id) is { } x) ((Action<int>)s.Tag)(x.S.Vol); }); var row = new List<Control> { new TButton(d.S.Mute ? "소리 켜기" : "음소거", BtnKind.Ghost, null, () => Do(d, null, "mute", !(Cur(id)?.S.Mute ?? false))), s };
                if (d.S.Outs.Count > 1 && d.S.CanOut) { var o = new TCombo(240, d.S.Outs.Select(x => (object)K(x.Name)).ToArray()) { SelectedIndex = Math.Max(0, d.S.Outs.FindIndex(x => x.On)) }; o.SelectedIndexChanged += (a, b) => { if (o.SelectedIndex >= 0) Do(d, null, "out", d.S.Outs[o.SelectedIndex].Id); }; row.Add(o); } else if (d.S.Out != null) row.Add(Raw(d.S.Out.Name, true)); if (d.S.SleepAt > Mono.Now) row.Add(L.Chip(I18n.F("{0}분 뒤에 멈춤", Math.Max(1, (int)((d.S.SleepAt - Mono.Now) / 60e9))), T.Warn)); c.Full(L.Row(row.ToArray()));
            }
            return c;
        }
        static TextBlock Bold(string s) { var t = L.Bold(""); t.Text = s; return t; }
        Control PlayRow(Dev d, Play p0)
        {
            string id = d.Id, sid = p0.Sid; Play P() => Cur(id)?.S.Plays.FirstOrDefault(x => x.Sid == sid) ?? p0; var title = Bold(p0.T.Title); title.TextWrapping = TextWrapping.NoWrap; title.TextTrimming = TextTrimming.CharacterEllipsis; var sub = Raw("", true); var time = Raw("", true); var bar = new TProgress(); bool can = p0.Can.Contains("seek");
            void Up() { var p = P(); title.Text = p.T.Title.Length > 0 ? p.T.Title : I18n.T("제목 모름"); sub.Text = string.Join("  ·  ", new[] { p.T.Artist, p.T.Album, p.AppName, p.LoopB > 0 ? I18n.F("{0}~{1} 되풀이", Ui.Time(p.LoopA), Ui.Time(p.LoopB)) : null }.Where(x => !string.IsNullOrEmpty(x))); time.Text = Ui.Time(p.Now) + (p.T.Dur > 0 ? " / " + Ui.Time(p.T.Dur) : ""); bar.Value = p.T.Dur > 0 ? p.Now / p.T.Dur : 0; } Up(); _live.Add(Up);
            if (can) { bar.Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Hand); bar.Height = 9; bar.PointerPressed += (s, e) => { var p = P(); if (p.T.Dur > 0) Do(d, sid, "seek", Math.Clamp(e.GetPosition(bar).X / bar.Bounds.Width, 0, 1) * p.T.Dur); }; }
            TButton B(string icon, string tip, string need, Action a, BtnKind k = BtnKind.Ghost) => new("", k, icon, a, tip) { IsEnabled = need == null || p0.Can.Contains(need) }; var btn = L.Row(B("left", "이전 곡", "prev", () => Do(d, sid, "prev")), p0.Playing ? B("pause", "멈춤", "pause", () => Do(d, sid, "pause"), BtnKind.Primary) : B("play", "재생", "play", () => Do(d, sid, "play"), BtnKind.Primary), B("right", "다음 곡", "next", () => Do(d, sid, "next")), time);
            if (p0.Like >= 0) btn.Children.Add(B("heart", p0.Like == 1 ? "좋아요 취소" : "좋아요", "like", () => Do(d, sid, "like", P().Like != 1), p0.Like == 1 ? BtnKind.Primary : BtnKind.Ghost)); btn.Children.Add(d.Me ? new TButton("다른 기기에서 이어 듣기", BtnKind.Normal, "share", null) : new TButton("여기서 이어 듣기", BtnKind.Normal, "download", () => _ = Move(d, P(), Hub.Node.Me.Id))); var mv = (TButton)btn.Children[^1];
            if (d.Me) mv.Click += (s, e) => { var l = Hub.Devs().Where(x => !x.Me).ToList(); if (l.Count == 0) { ShowPage("devices"); return; } Menus.Show(mv, l.Select(x => (K(x.Name + (x.Online ? "" : "  (" + I18n.T("연결 안 됨") + ")")), x.Kind == "pc" ? "monitor" : "phone", (Action)(() => _ = Move(d, P(), x.Id)))).ToArray()); }; var more = B("more", "더 보기", null, null); more.Click += (s, e) => Menus.Show(more, Menu(d, P())); btn.Children.Add(more);
            var r = new DockPanel(); var art = Art(() => (id, P().T.Art), 76, _live); art.Margin = new Thickness(0, 2, 14, 0); DockPanel.SetDock(art, Dock.Left); r.Children.Add(art); r.Children.Add(new StackPanel { Spacing = 5, Children = { title, sub, bar, btn } }); return r;
        }
        (string, string, Action)[] Menu(Dev d, Play p)
        {
            var m = new List<(string, string, Action)> { ("가사", "text", () => { _lyr = (d.Id, p.Sid); ShowPage("lyrics"); }) }; m.AddRange(KeepMenu(d, p)); if (p.HasQueue) m.Add(("대기열", "list", () => _ = QueueBox(d, p))); if (p.Shuffle != null) m.Add((p.Shuffle == true ? "섞어 듣기 끄기" : "섞어 듣기", "sort", () => Do(d, p.Sid, "shuffle", p.Shuffle != true))); if (p.Repeat != null) m.Add((p.Repeat == "off" ? "모두 반복" : p.Repeat == "all" ? "한 곡 반복" : "반복 끄기", "refresh", () => Do(d, p.Sid, "repeat", p.Repeat == "off" ? "all" : p.Repeat == "all" ? "one" : "off")));
            if (Links.Share(p.T) is { } u) m.Add(("곡 링크 복사", "copy", () => { _ = NowApp.Copy(u); Toast("복사했습니다."); })); else m.Add(("곡 주소 넣기…", "link", () => _ = Address(p.T))); foreach (int n in new[] { 15, 30, 60 }) m.Add((I18n.F("{0}분 뒤에 멈춤", n), "clock", () => Do(d, null, "sleep", (double)n))); if (d.S.SleepAt > Mono.Now) m.Add(("취침 타이머 끄기", "close", () => Do(d, null, "sleep", 0.0))); m.Add(("이 음악을 여러 기기에서 함께 (MusiConnect)", "wifi", () => ShowPage("connect"))); return m.ToArray();
        }
        async Task Move(Dev from, Play p, string to)
        {
            var td = Cur(to); if (td == null) return; Toast(I18n.F("{0}에서 이어서 재생하는 중…", td.Name)); void Stage(string s) => Dispatcher.UIThread.Post(() => Toast(s == "choose" ? I18n.F("{0}에 연 검색 화면에서 이 곡을 누르면 같은 위치로 맞춥니다.", td.Name) : I18n.F("{0} 화면에 뜬 알림을 누르면 이어집니다.", td.Name)));
            var r = await Hub.Transfer(from.Id, p.Sid, to, null, Stage); Toast(r.Ok ? I18n.F("{0}에서 이어서 재생합니다.", td.Name) : r.Code == "timeout" ? "곡은 열었지만 재생이 시작됐는지 확인하지 못했습니다. 원래 기기는 멈추지 않았습니다." : Cmds.Why(r.Code));
        }
        async Task Address(Track t) { string s = await Dialogs.Input(this, I18n.F("'{0}' 의 유튜브 뮤직 · 유튜브 · 스포티파이 주소를 붙여 넣으면, 다음부터 이 곡은 고르지 않아도 바로 이어집니다.", t.Title), "", "곡 주소 넣기"); if (string.IsNullOrWhiteSpace(s)) return; var x = Links.Parse(s); if (x?.Yt == null && x?.Spotify == null) { await Dialogs.Info(this, "유튜브나 스포티파이의 곡 주소를 붙여 넣어 주세요."); return; } TrackMap.Learn(t, x.Yt ?? x.Spotify); Toast("이 곡의 주소를 기억했습니다."); }
        async Task QueueBox(Dev d, Play p) { var q = await Hub.Queue(d.Id, p.Sid); if (q.Count == 0) { Toast("이 앱은 대기열을 알려 주지 않습니다."); return; } var l = new TList { Sortable = false, Height = 340 }; l.Col("제목", 280).Col("가수", 190); l.SetRows(q.Select(x => new TRow(x, K((x.Now ? "▶ " : "") + x.Title), K(x.Artist)) { Fore = x.Now ? T.Accent : null })); l.RowActivated += r => Do(d, p.Sid, "item", ((QueueItem)r.Tag).Id); await Dialogs.Custom(this, "대기열", "두 번 누르면 그 곡으로 갑니다.", new[] { "닫기" }, b => b.Body.Children.Add(l), 560); }
        static readonly int[] Mins = { 10, 15, 20, 30, 45, 60, 90, 120 }, Fades = { 0, 1, 3, 5, 10, 20 };
        async Task NightBox()
        {
            var skip = Kit.Get("night.skip").Split(',').ToHashSet(); var ks = Hub.Devs().Where(d => d.Online).Select(d => new TCheck(K(d.Name + (d.Me || d.S.Has(Night.Feat) ? "" : "  ·  " + I18n.T("이 기기의 Midias 는 옛 버전이라 함께할 수 없습니다")))) { Checked = !skip.Contains(d.Id) && (d.Me || d.S.Has(Night.Feat)), IsEnabled = d.Me || d.S.Has(Night.Feat), Tag = d.Id }).ToList();
            var m = new TCombo(150, Mins.Select(x => (object)I18n.F("{0}분", x)).ToArray()) { SelectedIndex = Math.Max(0, Array.IndexOf(Mins, (int)Kit.GetNum("night.min", 30))) }; var fd = new TCombo(150, Fades.Select(x => (object)(x == 0 ? I18n.T("바로 멈춤") : I18n.F("{0}분", x))).ToArray()) { SelectedIndex = Math.Max(0, Array.IndexOf(Fades, (int)Kit.GetNum("night.fade", 5))) };
            if (await Dialogs.Custom(this, "자기 전", "고른 기기들의 소리를 서서히 줄이다가 함께 멈춥니다. 연결이 끊겨도 기기마다 스스로 멈춥니다.", new[] { "걸어 두기", "취소" }, b => { b.Body.Children.Add(new TRowPanel("몇 분 뒤에", m)); b.Body.Children.Add(new TRowPanel("마지막에 줄이는 시간", fd)); foreach (var k in ks) b.Body.Children.Add(k); }, 520) != 0) return;
            int min = Mins[m.SelectedIndex], fade = Fades[fd.SelectedIndex]; Kit.Set("night.min", (double)min); Kit.Set("night.fade", (double)fade); Kit.Set("night.skip", string.Join(",", ks.Where(k => !k.Checked && k.IsEnabled).Select(k => (string)k.Tag))); var ids = ks.Where(k => k.Checked).Select(k => (string)k.Tag).ToList(); if (ids.Count > 0) await Task.Run(() => Night.Start(min, fade * 60, ids));
        }

        // ───────────── MusiConnect ─────────────
        static readonly HashSet<string> _pickDevs = new(); static bool _pickInit; static readonly List<string> _files = new(); static string _kind;
        static string ShapeJam() { var j = Hub.Jam; if (j != null) return "h" + string.Join(",", j.Members.Select(m => m.Id + m.State + m.Mute)) + j.WebOk + j.Dj + (j.Speaker != null) + j.Files?.Rev + j.Clicking + j.Measuring + "|" + string.Join(",", j.Suggestions.Select(s => s.Id)); if (Hub.Guest is { } g) return "g" + g.Sid + g.IsDj(Hub.Node.Me.Id) + MiniJson.Bool(g.Info, false, "suggest"); return "s" + string.Join(",", Hub.Devs().Select(d => d.Id + d.Online)); }
        void Connect(StackPanel f) { Begin(ShapeJam); if (Hub.Jam is { } j) Host(f, j); else if (Hub.Guest is { } g) Guest(f, g); else StartPage(f); }
        void StartPage(StackPanel f)
        {
            Header(f, "MusiConnect", "같은 음악을 여러 기기에서 같은 순간에 재생합니다."); var c = new TCard("무엇을 함께 들을까요"); string kind = _kind ?? Kit.Get("mc.kind", "system"); var apps = Shot.On ? Demo.Apps : Devices.Apps(); bool ok = Shot.On || Devices.Ok; if (!ok && kind is "system" or "app") kind = "files";
            var rs = new[] { ("system", "이 PC 에서 나는 소리 모두"), ("app", "앱 하나의 소리만"), ("files", "내 음악 파일"), ("own", "소리는 보내지 않고 각자 자기 앱으로") }.Select(x => new TCheck(x.Item2, true, "src") { Checked = kind == x.Item1, Tag = x.Item1, IsEnabled = ok || x.Item1 is "files" or "own" }).ToList(); foreach (var r in rs) r.CheckedChanged += (s, e) => { if (r.Checked && _kind != (string)r.Tag) { _kind = (string)r.Tag; Dispatcher.UIThread.Post(RefreshPage); } };
            var combo = new TCombo(320, apps.Select(a => (object)K(a.Title + (a.Active ? "  ·  " + I18n.T("소리 나는 중") : ""))).DefaultIfEmpty(I18n.T("소리를 내는 앱이 없습니다")).ToArray()) { SelectedIndex = Math.Max(0, apps.FindIndex(a => a.Exe == Kit.Get("mc.app"))) }; c.Full(rs[0], rs[1]); if (kind == "app") c.Full(combo); c.Full(rs[2]);
            if (kind == "files") c.Full(L.Row(new TButton("파일 고르기…", BtnKind.Normal, "file", async () => { if (await Pick.Open(this, "함께 들을 음악 파일", true, null, ("음악", AudioFile.Exts.SelectMany(x => new[] { "*" + x, "*" + x.ToUpperInvariant() }).ToArray())) is { Length: > 0 } l) { _files.Clear(); _files.AddRange(l); RefreshPage(); } }), new TButton("폴더 고르기…", BtnKind.Normal, "folder", async () => { if (await Pick.Folder(this, "음악 폴더") is { } d) { _files.Clear(); _files.Add(d); RefreshPage(); } }), L.Text(_files.Count == 0 ? I18n.T("아직 고르지 않았습니다") : I18n.F("{0}개 고름", _files.Count), true)), AudioFile.Ffmpeg == null ? L.Text("M4A · AAC · WMA 를 읽으려면 시스템에 ffmpeg 꾸러미가 있어야 합니다.", true) : null);
            c.Full(rs[3]); if (kind == "own") c.Full(L.Text("각 기기가 자기 앱 · 자기 계정으로 같은 곡을 열고 위치만 맞춥니다. 0.5초쯤 어긋날 수 있어서, 같은 방에서 듣는다면 소리를 보내는 쪽이 좋습니다.", true)); if (!ok) c.Full(L.Note(Cmds.Why("no-sound"), true)); f.Children.Add(c);
            var ds = Hub.Devs().Where(d => !d.Me).ToList(); if (!_pickInit && ds.Any(d => d.Online)) { _pickInit = true; foreach (var d in ds.Where(d => d.Online)) _pickDevs.Add(d.Id); } var dc = new TCard("어느 기기에서").Full(Bind("mc.here", true, "이 PC 에서도")); foreach (var d in ds) { var k = new TCheck(K(d.Name + (d.Online ? "" : "  ·  " + I18n.T("연결 안 됨")))) { Checked = d.Online && _pickDevs.Contains(d.Id), IsEnabled = d.Online }; k.CheckedChanged += (s, e) => { if (k.Checked) _pickDevs.Add(d.Id); else _pickDevs.Remove(d.Id); }; dc.Full(k); } if (ds.Count == 0) dc.Full(L.Text("연결한 기기가 없어도 시작한 뒤 초대 링크나 브라우저로 함께 들을 수 있습니다.", true)); f.Children.Add(dc);
            f.Children.Add(L.Row(new TButton("함께 듣기 시작", BtnKind.Primary, "play", async () =>
            {
                string k = (string)rs.First(r => r.Checked).Tag; Kit.Set("mc.kind", k); if (k == "app" && apps.Count == 0) { Toast("소리를 내는 앱이 없습니다. 음악을 먼저 켜 주세요."); return; } if (k == "files" && _files.Count == 0) { Toast("재생할 음악 파일을 골라 주세요."); return; } var src = new JamSource { Kind = k == "own" ? "system" : k }; if (k == "app") { var a = apps[Math.Max(0, combo.SelectedIndex)]; Kit.Set("mc.app", a.Exe); src.Exe = a.Exe; src.Title = a.Title; }
                var ids = _pickDevs.Where(i => Hub.Node.LinkOf(i) != null).Take(JamHost.MaxMembers).ToList(); var fs = _files.ToList(); string err = null; await Task.Run(() => { try { if (k == "files" && !FilePlayer.Expand(fs).Any()) throw new WireException("no-files"); var j = Hub.StartJam(k == "own" ? "own" : "share", src, ids, k == "files" ? fs : null); if (k == "files") j.Files.Play(true); } catch (Exception ex) { Kit.Log("MusiConnect 시작 실패: " + ex); err = Cmds.Why(ex); } }); if (err != null) Toast(err); RefreshPage();
            }), new TButton("초대 링크로 참여", BtnKind.Normal, "link", async () => { var u = await Dialogs.Input(this, "MusiConnect 초대 링크를 붙여 넣어 주세요."); if (!string.IsNullOrWhiteSpace(u)) await Link(u.Trim()); }))); f.Children.Add(L.Text("소리는 이 네트워크 안에서만 오가고 암호화됩니다. 함께 듣는 동안 이 PC 의 원래 소리는 다른 기기와 같은 박자로 늦춰 냅니다.", true));
        }
        void NowRow(StackPanel f, Func<Play> get, string dev, Action<string, object> cmd)
        {
            var c = new TCard("재생 중"); var t = Bold(""); var s = Raw("", true); void Up() { var p = get(); t.Text = p == null || p.T.Empty ? I18n.T("재생 중인 곡이 없습니다") : p.T.Title; s.Text = p == null ? "" : string.Join("  ·  ", new[] { p.T.Artist, Ui.Time(p.Now) + (p.T.Dur > 0 ? " / " + Ui.Time(p.T.Dur) : "") }.Where(x => !string.IsNullOrEmpty(x))); } Up(); _live.Add(Up); var col = new StackPanel { Spacing = 5, Children = { t, s } }; if (cmd != null) col.Children.Add(L.Row(new TButton("", BtnKind.Ghost, "left", () => cmd("prev", null), "이전 곡"), new TButton("재생 / 멈춤", BtnKind.Primary, "play", () => cmd(get()?.Playing == true ? "pause" : "play", null)), new TButton("", BtnKind.Ghost, "right", () => cmd("next", null), "다음 곡")));
            var r = new DockPanel(); var a = Art(() => (dev, get()?.T.Art), 72, _live); a.Margin = new Thickness(0, 0, 14, 0); DockPanel.SetDock(a, Dock.Left); r.Children.Add(a); r.Children.Add(col); f.Children.Add(c.Full(r));
        }
        static string Off(Member m) => m.State == "wait" ? I18n.T("답을 기다리는 중") : m.State == "no" ? I18n.T(m.Note == "busy" ? "다른 MusiConnect 중이라 참여하지 못함" : "참여하지 않음") : m.State == "gone" ? I18n.T("나감") : m.Note != null ? I18n.T("소리 장치를 열지 못함") : m.Rtt < 0 ? I18n.T("박자를 맞추는 중") : I18n.F("차이 {0} ms", Math.Abs(m.Err).ToString("0.0")) + (m.Lost > 0 ? "  ·  " + I18n.F("못 받은 조각 {0}", m.Lost) : "");
        void Host(StackPanel f, JamHost j)
        {
            Header(f, "MusiConnect", j.Mode == "own" ? "각자 자기 앱으로 같은 곡을 재생하고 있습니다." : j.Files != null ? "내 음악 파일을 함께 듣고 있습니다." : j.Source.Kind == "app" ? I18n.F("{0} 의 소리를 함께 듣고 있습니다.", j.Source.Title) : "이 PC 에서 나는 소리를 함께 듣고 있습니다."); NowRow(f, j.NowPlay, Hub.Node.Me.Id, (c, v) => { var p = j.NowPlay(); if (p != null) Do(Hub.Devs()[0], p.Sid, c, v); });
            var mc = new TCard("함께 듣는 기기"); foreach (var m in j.Members.Where(m => m.State != "gone"))
            {
                if (m.Me && j.Mode == "share" && j.Speaker == null) { mc.Full(L.Split(Raw(m.Name), new TButton("이 PC 에서도 듣기", BtnKind.Normal, null, () => { j.SetPlayHere(true); RefreshPage(); }) { IsEnabled = j.Error == null })); continue; }
                var st = Raw(Off(m), true); _live.Add(() => st.Text = Off(m)); var vs = Slide(m.Vol, 150, v => j.SetMember(m.Id, vol: v)); _live.Add(() => ((Action<int>)vs.Tag)(m.Vol)); var r = new List<Control>(); if (j.Mode == "share") { r.Add(vs); r.Add(new TButton(m.Mute ? "소리 켜기" : "음소거", BtnKind.Ghost, null, () => { j.SetMember(m.Id, mute: !m.Mute); RefreshPage(); })); if (m.State == "on") r.Add(new TButton("시간 맞추기…", BtnKind.Ghost, "clock", () => _ = OffsetBox(j, m))); } if (!m.Me) { if (m.CanDj && m.State == "on") r.Add(new TButton(j.Dj == m.Id ? "방장 되찾기" : "방장 맡기기", BtnKind.Ghost, null, () => { j.SetDj(j.Dj == m.Id ? null : m.Id); RefreshPage(); })); r.Add(new TButton("", BtnKind.Ghost, "close", () => j.Drop(m.Id), "빼기")); } mc.Full(L.Stack(L.Split(L.Stack(Raw(m.Name + (m.Me ? "  (" + I18n.T("이 PC") + ")" : "")), st)), L.Row(r.ToArray())));
            }
            foreach (var d in Hub.Devs().Where(d => !d.Me && d.Online && j.Members.All(m => m.Id != d.Id || m.State is "no" or "gone"))) mc.Full(new TButton(K(I18n.F("{0} 더하기", d.Name)), BtnKind.Ghost, "plus", () => j.Invite(d.Link, false))); if (j.Mode == "share") { var all = Slide(j.Master, 220, j.SetMaster); mc.Row("전체 볼륨", all); if (j.Members.Count(m => m.State == "on" && m.Kind != "web") >= 2) mc.Full(L.Row(new TButton(j.Measuring ? "재는 중…" : "마이크로 시간 맞추기", BtnKind.Normal, "clock", () => _ = Calib(j)) { IsEnabled = !j.Measuring }, new TButton(j.Clicking ? "딸깍 소리 멈추기" : "딸깍 소리로 견주기", BtnKind.Ghost, null, () => { j.Clicks(!j.Clicking); RefreshPage(); }))); } f.Children.Add(mc);
            if (j.Files != null) { var l = new TList { Sortable = false, Height = 220 }; l.Col("제목", 300).Col("가수", 180).Col("길이", 80, 1); var cur = j.Files.Heard(j.PlayIndex, out _, out _); l.SetRows(j.Files.Items.Select(x => new TRow(x.Id, K((x == cur ? "▶ " : "") + x.T.Title), K(x.T.Artist), x.T.Dur > 0 ? Ui.Time(x.T.Dur) : "") { Fore = x == cur ? T.Accent : null })); l.RowActivated += r => j.Files.Jump((string)r.Tag); f.Children.Add(new TCard("재생 목록").Full(l)); }
            if (j.Suggestions.Count > 0) { var sc = new TCard("신청 곡"); foreach (var s in j.Suggestions.ToList()) sc.Full(L.Split(Raw(s.Text + "  —  " + s.By), new TButton(s.Link != null ? "이 PC 에서 열기" : "유튜브 뮤직에서 찾기", BtnKind.Normal, "external", () => { Kit.Open(s.Link ?? Links.YtMusicSearch(new Track { Title = s.Text })); j.DropSuggestion(s.Id); }), new TButton("지우기", BtnKind.Ghost, "trash", () => j.DropSuggestion(s.Id)))); f.Children.Add(sc); }
            var ic = new TCard("초대", "Midias 가 있는 친구는 링크를 열거나 QR 을 찍으면 이 세션에만 참여합니다. 내 다른 음악이나 기기는 보이지 않습니다."); string uri = Shot.On ? "midias://join?demo" : j.JoinUri(); ic.Full(L.Row(new QrView(uri, 130), new TButton("초대 링크 복사", BtnKind.Normal, "link", () => { _ = NowApp.Copy(uri); Toast("복사했습니다."); }))); if (j.Mode == "share") { var w = new TCheck("앱이 없는 기기는 브라우저로 듣게") { Checked = j.WebOk }; w.CheckedChanged += (s, e) => { j.WebOk = w.Checked; Kit.Set("mc.web", w.Checked); Dispatcher.UIThread.Post(RefreshPage); }; ic.Full(w); if (j.WebOk && Hub.Node.MyAddrs().FirstOrDefault() is { } ad) ic.Full(L.Mono("http://" + ad + "/")); } f.Children.Add(ic);
            if (j.Mode == "share") { var sl = new TSlider(1, 20, j.BufMs / 100, 280); var v = Raw(""); void Say() => v.Text = (sl.Int / 10.0).ToString("0.0") + I18n.T("초"); Say(); sl.ValueChanged += (s, e) => { Say(); j.SetBuffer(sl.Int * 100); Kit.Set("mc.buffer", (double)j.BufMs); }; f.Children.Add(new TCard("버퍼", "크게 하면 Wi-Fi 가 흔들려도 끊기지 않고, 작게 하면 멈춤 · 재생이 빨리 들립니다.").Full(L.Row(sl, v))); } f.Children.Add(new TButton("MusiConnect 끝내기", BtnKind.Danger, "stop", async () => { await Task.Run(Hub.StopJam); RefreshPage(); }));
        }
        async Task OffsetBox(JamHost j, Member m) { var s = new TSlider(-300, 1000, (int)m.OffsetMs, 400); var v = Raw(m.OffsetMs.ToString("0") + " ms"); s.ValueChanged += (a, b) => { v.Text = s.Int + " ms"; j.SetMember(m.Id, offset: s.Int); }; await Dialogs.Custom(this, "소리 시간 맞추기", I18n.F("{0}의 소리가 다른 기기보다 늦게 들리면 오른쪽으로 옮겨 주세요. 바로 적용됩니다.", m.Name), new[] { "닫기" }, b => b.Body.Children.Add(L.Row(s, v)), 520); }
        async Task Calib(JamHost j)
        {
            var mics = j.Members.Where(m => m.State == "on" && m.Kind != "web").OrderByDescending(m => m.Kind == "phone").ToList(); int k = await Dialogs.Pick(this, "어느 기기의 마이크로 들을까요? 그 기기를 스피커들 가운데에 두세요. 기기마다 '삑' 소리가 나고, 녹음은 저장하지도 보내지도 않습니다.", mics.Select(m => K(m.Name)).ToList()); if (k < 0) return;
            try { var r = await j.Calibrate(mics[k].Id); await Dialogs.Info(this, K(string.Join("\n", r.Select(x => x.Key.Name + "   " + (double.IsNaN(x.Value) ? I18n.T("소리를 듣지 못함") : I18n.F("{0} ms 앞당김", x.Key.OffsetMs.ToString("0.#"))))))); } catch (Exception ex) { Toast(Cmds.Why(ex)); }
        }
        void Guest(StackPanel f, JamGuest g)
        {
            Header(f, "MusiConnect", I18n.F("{0}의 음악을 함께 듣고 있습니다.", g.Host.Name)); J was = null; Play p = null; NowRow(f, () => { var n = MiniJson.Get(g.Info, "now") as J; if (n != was) { was = n; p = n == null ? null : Play.From(n); } return p; }, g.Host.Id, g.IsDj(Hub.Node.Me.Id) ? (c, v) => g.Ctl(c, v) : null); var k = new TCard("이 PC");
            if (!g.Own) { var vs = Slide(g.Vol, 220, g.MyVolume); _live.Add(() => ((Action<int>)vs.Tag)(g.Vol)); var st = Raw("", true); void Up() => st.Text = g.Speaker?.Error is { } e ? Cmds.Why(e) : !g.Stream.Clock.Ready ? I18n.T("박자를 맞추는 중") : I18n.F("차이 {0} ms", Math.Abs(g.Speaker?.ErrMs ?? 0).ToString("0.0")) + "  ·  " + I18n.F("왕복 {0} ms", g.Stream.Clock.RttMs.ToString("0")); Up(); _live.Add(Up); k.Row("볼륨", vs).Row("상태", st).Row("소리 시간", L.Row(new TButton("−1 ms", BtnKind.Normal, null, () => g.Adjust(-1)), new TButton("+1 ms", BtnKind.Normal, null, () => g.Adjust(1)))); } else k.Full(L.Text("각자 자기 앱으로 같은 곡을 재생하고 있습니다.", true)); f.Children.Add(k);
            if (MiniJson.Bool(g.Info, false, "suggest")) { var i = new TInput(360, "곡 제목이나 링크"); void Go() { var t = (i.Text ?? "").Trim(); if (t == "") return; g.Suggest(t); i.Text = ""; Toast("신청했습니다."); } i.Enter += Go; f.Children.Add(new TCard("곡 신청").Full(L.Row(i, new TButton("신청", BtnKind.Normal, "send", Go)))); } f.Children.Add(new TButton("나가기", BtnKind.Normal, "close", async () => { await Task.Run(() => Hub.LeaveGuest()); RefreshPage(); }));
        }
        async Task Link(string uri)
        {
            NowApp.ShowMain(); bool join = uri.StartsWith("midias://join", StringComparison.OrdinalIgnoreCase); string name; try { var q = Node.Query(uri, join ? "join" : "pair"); name = q.TryGetValue("n", out var n) ? n : ""; if (name.Length > 60) name = name[..60]; } catch (Exception) { Toast("열 수 없는 링크입니다."); return; }
            if (!await Dialogs.Confirm(this, I18n.F(join ? "{0}의 MusiConnect 에 참여할까요?" : "'{0}' 기기와 연결할까요? 연결하면 서로 재생 중인 음악을 보고 조작할 수 있습니다.", name), join ? "참여하기" : "연결하기")) return; await Busy(() => { if (join) Hub.JoinUri(uri); else Hub.Node.PairByUri(uri); }, join ? "connect" : "devices");
        }
        async Task Busy(Action a, string page) { Toast("연결하는 중…"); string err = null; await Task.Run(() => { try { a(); } catch (Exception ex) { err = Cmds.Why(ex); } }); Toast(err ?? "연결했습니다."); if (err == null) ShowPage(page); }

        // ───────────── 기기 ─────────────
        (string name, string cmd)? _fw; bool _fwDone;
        void DevicesPage(StackPanel f)
        {
            var node = Hub.Node; if (!Shot.On) node.OpenPairing(); var ds = Hub.Devs().Where(d => !d.Me).ToList(); string Sh() => string.Join(",", Hub.Devs().Where(d => !d.Me).Select(d => d.Id + d.Online)) + "|" + (Shot.On ? "" : string.Join(",", node.Nearby.Select(x => x.Id))) + _fw + node.PairLock / 30; Begin(Sh);
            Header(f, "기기", ds.Count == 0 ? "아직 연결한 기기가 없습니다." : I18n.F("연결한 기기 {0}대 가운데 {1}대가 켜져 있습니다.", ds.Count, ds.Count(d => d.Online))); if (!_fwDone && !Shot.On) { _fwDone = true; Task.Run(() => { _fw = Firewall(node.Port); if (_fw != null) Soon(); }); }
            if (_fw is { } fw && Kit.Get("fw.ok") != fw.name + node.Port) f.Children.Add(new TCard("방화벽", I18n.F("이 컴퓨터는 {0} 방화벽을 씁니다. 다른 기기가 이 컴퓨터를 찾지 못하면 아래 명령을 터미널에서 직접 실행해 포트를 여세요. Midias 는 방화벽을 바꾸지 않습니다.", fw.name)).Full(L.Mono(fw.cmd), L.Row(new TButton("명령 복사", BtnKind.Normal, "copy", () => { _ = NowApp.Copy(fw.cmd); Toast("복사했습니다."); }), new TButton("이미 열었습니다", BtnKind.Ghost, "check", () => { Kit.Set("fw.ok", fw.name + node.Port); RefreshPage(); }))));
            string uri = Shot.On ? "midias://pair?demo" : node.PairUri ?? "midias://", code = Shot.On ? "482913" : node.PairCode ?? "000000"; var qr = new QrView(uri, 190); var num = Bold(code.Insert(3, " ")); num.FontSize = 34; num.Foreground = T.Accent; int wait = Shot.On ? 0 : node.PairLock; string shown = uri; _live.Add(() => { if (Shot.On) return; if (node.PairUri is { } u && u != shown) { shown = u; qr.Set(u); num.Text = node.PairCode?.Insert(3, " "); } });
            f.Children.Add(new TCard("새 기기 연결", "한 번만 연결하면 다음부터는 저절로 이어집니다").Full(L.Row(qr, new StackPanel { Spacing = 8, MaxWidth = 380, Margin = new Thickness(10, 0, 0, 0), Children = { L.Text("폰의 Midias 에서 'QR 찍기' 로 비추거나, 이 코드를 넣어 주세요."), num, Raw(I18n.T("이 PC 주소") + "  " + (Shot.On ? "192.168.0.10:47640" : string.Join("  ·  ", node.MyAddrs().Take(3))), true), wait > 0 ? L.Note(I18n.F("틀린 코드가 다섯 번 들어와 막아 두었습니다. {0} 뒤부터 이 코드를 받습니다. QR 은 지금도 됩니다.", Ui.Wait(wait)), true) : L.Text("기기를 연결하거나 이 화면을 떠나면 새 코드로 바뀝니다.", true), new TButton("새 코드", BtnKind.Ghost, "refresh", () => { if (!Shot.On) node.NewCode(); RefreshPage(); }) } })));
            var near = new TCard("근처에서 찾은 기기"); foreach (var x in Shot.On ? new List<Found>() : node.Nearby) near.Full(L.Split(Raw(x.Name + "  (" + I18n.T(Ui.KindName(x.Kind)) + ")"), new TButton("연결", BtnKind.Primary, null, () => _ = ByCode(x.Addr, x.Name)))); if (near.Body.Children.Count < 2) near.Full(L.Text("찾는 중입니다. 상대 기기에서 Midias 를 켜 두세요.", true)); var addr = new TInput(240, "주소 (예: 192.168.0.12:47640)"); near.Full(L.Row(addr, new TButton("주소로 연결…", BtnKind.Normal, "link", () => { var a = (addr.Text ?? "").Trim(); if (a.Length > 0) _ = ByCode(a, a); }))); f.Children.Add(near);
            foreach (var d in ds)
            {
                var p = d.Peer; var c = new TCard(null, null, true); c.Full(L.Split(L.Stack(Bold(d.Name), Raw(I18n.T(Ui.KindName(d.Kind)) + "  ·  " + (d.Online ? I18n.T("연결됨") + (d.Link?.Rtt >= 0 ? "  ·  " + d.Link.Rtt.ToString("0") + " ms" : "") : I18n.T("연결 안 됨")), true)), d.Online ? null : new TButton("다시 연결해 보기", BtnKind.Normal, "refresh", () => { node.Retry(d.Id); Toast("연결해 보는 중…"); }), new TButton("연결 지우기", BtnKind.Ghost, "trash", async () => { if (await Dialogs.Confirm(this, I18n.F("{0} 연결을 지울까요? 다시 쓰려면 새로 연결해야 합니다.", d.Name), "지우기", danger: true)) { node.Forget(d.Id); RefreshPage(); } })));
                var a = new TCheck("이 기기가 내 PC 의 음악을 조작할 수 있게") { Checked = p?.MayControl ?? true }; a.CheckedChanged += (s, e) => { if (p != null) { p.MayControl = a.Checked; node.Save(); } }; var o = new TCheck("이 기기가 내 PC 에서 곡을 열 수 있게 (이어 듣기)") { Checked = p?.MayOpen ?? true }; o.CheckedChanged += (s, e) => { if (p != null) { p.MayOpen = o.Checked; node.Save(); } }; f.Children.Add(c.Full(a, o));
            }
        }
        async Task ByCode(string addr, string name) { var c = await Dialogs.Input(this, I18n.F("{0} 화면에 보이는 6자리 코드를 넣어 주세요. 상대 기기에서 '기기' 화면을 열면 나옵니다.", name)); if (!string.IsNullOrWhiteSpace(c)) await Busy(() => Hub.Node.PairByCode(addr, c), "devices"); }
        /// <summary>켜져 있는 방화벽에서 포트를 여는 명령 (없거나 이미 열려 있으면 null). 보여 주기만 함</summary>
        static (string, string)? Firewall(int p)
        {
            try { if (File.Exists("/etc/ufw/ufw.conf") && File.ReadAllLines("/etc/ufw/ufw.conf").Any(l => l.Trim().Equals("ENABLED=yes", StringComparison.OrdinalIgnoreCase))) return ("ufw", $"sudo ufw allow {p}/tcp comment Midias && sudo ufw allow {p}:{p + 1}/udp comment Midias"); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            if (Kit.Which("firewall-cmd") is { } f && Kit.Run(f, new[] { "--state" }, out _, 4000) == 0 && Kit.Run(f, new[] { $"--query-port={p}/tcp" }, out _, 4000) != 0) return ("firewalld", $"sudo firewall-cmd --permanent --add-port={p}/tcp --add-port={p}-{p + 1}/udp && sudo firewall-cmd --reload"); return null;
        }

        // ───────────── 들은 기록 · 오늘의 줄 ─────────────
        static int _ago;
        void HistoryPage(StackPanel f)
        {
            Begin(() => "h"); Header(f, "들은 기록", "어디서 무엇을 들었는지 보고, 듣던 자리부터 이어 듣습니다"); if (!Shot.On) Task.Run(async () => { if (await Today.Fetch()) Dispatcher.UIThread.Post(() => { if (Page == "history") RefreshPage(); }); }); var rows = Today.Rows(_ago).OrderByDescending(r => r.At).ToList(); var seg = new TSegment("오늘", "어제") { SelectedIndex = _ago }; seg.SelectedIndexChanged += (s, e) => { _ago = seg.SelectedIndex; Dispatcher.UIThread.Post(RefreshPage); };
            var l = new TList { Height = 300, EmptyText = "아직 남은 곡이 없습니다. 30초 넘게 들은 곡이 여기에 쌓입니다." }; l.Col("시각", 80).Col("제목", 260).Col("가수", 150).Col("기기", 120).Col("어디까지", 90, 1); l.SetRows(rows.Select(r => new TRow(r, r.At.ToString("HH:mm") + (r.Live ? " ▶" : ""), K(r.Title), K(r.Artist), K(r.DevName), Ui.Time(r.Pos)).K(r.At, r.Title, r.Artist, r.DevName, r.Pos)));
            async Task Go(string to, bool start) { if (l.SelectedRow?.Tag is not History.Row r) { Toast("이어 들을 곡을 먼저 고르세요."); return; } var d = Cur(to); if (d == null) return; Toast(I18n.F("{0}에서 여는 중…", d.Name)); var o = await Task.Run(() => Today.Resume(r, to, start, s => Dispatcher.UIThread.Post(() => Toast(I18n.F("{0}에 연 검색 화면에서 이 곡을 누르면 같은 위치로 맞춥니다.", d.Name))))); Toast(o.Ok ? I18n.F("{0}에서 이어서 재생합니다.", d.Name) : Cmds.Why(o.Code)); } l.RowActivated += _x => _ = Go(Hub.Node.Me.Id, false);
            var other = new TButton("다른 기기에서…", BtnKind.Normal, "share"); other.Click += (s, e) => { var ds = Hub.Devs().Where(d => !d.Me && d.Online).ToList(); if (ds.Count == 0) Toast("연결된 기기가 없습니다."); else Menus.Show(other, ds.Select(d => (K(d.Name), "phone", (Action)(() => _ = Go(d.Id, false)))).ToArray()); }; f.Children.Add(new TCard("오늘의 줄").Full(seg, l, L.Row(new TButton("듣던 자리부터 여기서", BtnKind.Primary, "play", () => _ = Go(Hub.Node.Me.Id, false)), new TButton("처음부터", BtnKind.Normal, null, () => _ = Go(Hub.Node.Me.Id, true)), other))); MarkCard(f);
            var all = History.All().Where(r => r.At > DateTime.Now.AddDays(-30)).ToList(); if (all.Count > 0) { void Top(string t, Func<History.Row, string> by) { var c = new TCard(t, "지난 30일"); var b = History.Best(all, by, 5); double max = b.Count > 0 ? b[0].Sec : 1; foreach (var x in b) c.Full(L.Split(Raw(x.Name), L.Row(new TProgress(140) { Value = x.Sec / max, Width = 140 }, Raw(x.Sec < 3600 ? I18n.F("{0}분", Math.Max(1, (int)(x.Sec / 60))) : I18n.F("{0}시간 {1}분", (int)(x.Sec / 3600), (int)(x.Sec / 60 % 60)), true)))); f.Children.Add(c); } Top("많이 들은 가수", r => r.Artist); Top("많이 들은 곡", r => r.Title); }
            f.Children.Add(new TCard("기록 관리").Full(Bind("history", true, "들은 곡을 이 PC 에 남기기"), L.Text("30초 넘게 들은 곡만 남습니다. 기록은 이 PC 에만 있고, 짝지은 기기가 '오늘의 줄' 을 열 때만 지난 하루치를 보여 줍니다.", true), new TButton("기록 모두 지우기", BtnKind.Normal, "trash", async () => { if (await Dialogs.Confirm(this, "이 PC 에 남은 들은 기록을 모두 지울까요? 되돌릴 수 없습니다.", "지우기", danger: true)) { History.Clear(); RefreshPage(); } })));
        }

        // ───────────── 가사 ─────────────
        (string dev, string sid) _lyr; string _lyKey; Lyric _ly; bool _lyBusy; DispatcherTimer _lt;
        Control LyricsPage()
        {
            Begin(() => "l"); var box = new StackPanel { Spacing = 10, Margin = new Thickness(0, 0, 12, 60) }; var sc = new ScrollViewer { Content = box }; var head = Raw("", true); IBrush ink = T.Accent; string mood = ""; int at = -2; var lines = new List<TextBlock>(); string shown = null; _lt?.Stop(); var tm = _lt = new DispatcherTimer();
            (Dev d, Play p) Now_() { var ds = Hub.Devs().Where(d => d.Online).ToList(); var d = ds.FirstOrDefault(x => x.Id == _lyr.dev && x.S.Plays.Any(p => p.Sid == _lyr.sid)); if (d != null) return (d, d.S.Plays.First(p => p.Sid == _lyr.sid)); d = ds.FirstOrDefault(x => x.S.Main?.Playing == true) ?? ds.FirstOrDefault(x => x.S.Main != null); return (d, d?.S.Main); }
            void Fill(string say) { box.Children.Clear(); lines.Clear(); at = -2; if (_ly == null) { box.Children.Add(L.Text(say, true)); if (!Lyrics.Online) box.Children.Add(new TCard().Full(L.Text("같은 음원은 한국어 가사를 먼저 찾습니다. 내 .ko.lrc와 .lrc 파일을 우선합니다. 인터넷 검색 시 곡명, 가수, 앨범, 재생 길이를 LRCLIB에 보냅니다.", true), Bind("lyrics.online", false, "없으면 인터넷(LRCLIB)에서 찾기", _b => { _lyKey = null; Up(); }))); return; } if (_ly.From == "original") box.Children.Add(L.Text("원곡 참고용 · 자동 넘김 꺼짐", true)); foreach (var x in _ly.Lines) { var t = Raw(x.Value.Length > 0 ? x.Value : "♪"); t.FontSize = 18; t.Foreground = _ly.Synced ? T.SubText : mood == "" ? T.Text : ink;
                    if (mood != "") t.FontFamily = new FontFamily(mood == "game" || mood == "pixel" || mood == "p4" ? "monospace" : mood == "soft" || mood == "cinema" || mood == "jazz" ? "serif" : "sans-serif"); if (mood != "") { t.TextAlignment = mood == "game" || mood == "energy" || mood == "p5" ? TextAlignment.Left : TextAlignment.Center; t.FontSize = mood == "meme" ? 23 : 19; }
                    lines.Add(t); box.Children.Add(t); } }
            async void Up()
            {
                if (Page != "lyrics" && Page != null) { tm.Stop(); return; } var (d, p) = Now_(); if (p == null) { head.Text = ""; if (shown != "") { shown = ""; _ly = null; _lyKey = null; Fill("재생 중인 음악이 없습니다"); } tm.Stop(); return; } mood = LyricMood.Of(p.T);
                ink = mood == "" ? T.Accent : new SolidColorBrush(Color.FromUInt32(0xff000000u | (uint)LyricMood.Ink(mood, T.Cur.Dark)));
                string k = p.T.Key + "|" + (int)p.T.Dur + "|" + mood; head.Text = p.T.Title + (p.T.Artist != "" ? " — " + p.T.Artist : "") + "  ·  " + d.Name;
                if (k != _lyKey) { if (_lyBusy) return; _lyBusy = true; _lyKey = k; _ly = null; shown = k; Fill("가사를 찾는 중…"); try { var g = await Task.Run(() => Lyrics.Get(p.T)); _ly = g; } catch (Exception ex) { Kit.Log("가사: " + ex.Message); } _lyBusy = false; Fill("이 곡의 가사를 찾지 못했습니다."); } else if (shown != k) { shown = k; Fill("이 곡의 가사를 찾지 못했습니다."); }
                if (_ly?.Synced != true) { tm.Stop(); return; } double pos = LyricView.Pos(d, p) + _ly.Off(p.T.Dur); int i = _ly.At(pos, at); if (i != at) { if (at >= 0 && at < lines.Count) { lines[at].Background = null; lines[at].Foreground = T.SubText; lines[at].FontWeight = FontWeight.Normal; } at = i; if (i >= 0 && i < lines.Count) { lines[i].Background = mood == "" ? null : new SolidColorBrush(Color.FromUInt32(0x24000000u | (uint)LyricMood.Ink(mood, T.Cur.Dark))); lines[i].Foreground = ink; lines[i].FontWeight = FontWeight.SemiBold; var y = lines[i].Bounds.Y - sc.Viewport.Height * .4; sc.Offset = new Vector(0, Math.Max(0, y)); } } if (!p.Playing || !Seen) { tm.Stop(); return; } tm.Interval = TimeSpan.FromSeconds(Math.Clamp(_ly.Next(pos) / Math.Max(.1, p.Rate), .03, 1)); tm.Start();      // 다음 줄이 시작될 때 깨어남
            }
            tm.Tick += (s, e) => Up(); _live.Add(Up); Dispatcher.UIThread.Post(Up); void Shift(int ms) { var (_, p) = Now_(); if (p == null) return; LyricSync.SetSong(p.T, LyricSync.Song(p.T) + ms); Toast(LyricView.Say(LyricSync.Song(p.T))); at = -2; Up(); }
            return FillPage("가사", null, sc, L.Row(head, new TButton("0.1초 빠르게", BtnKind.Ghost, "minus", () => Shift(-100)), new TButton("0.1초 늦게", BtnKind.Ghost, "plus", () => Shift(100)), new TButton("가사 폴더 열기", BtnKind.Ghost, "folder", () => Kit.Open(Lyrics.Dir))));
        }

        // ───────────── 처음 설정 · 설정 ─────────────
        public override IEnumerable<WizardStep> WizardSteps() => new[]
        {
            Wizard.Look(), new WizardStep("이 컴퓨터의 이름", "다른 기기에 이 이름으로 보입니다.", p => p.Children.Add(new TCard().Row("보이는 이름", NameBox()))),
            new WizardStep("무엇을 보나", "음악 앱과 브라우저가 데스크톱에 스스로 알리는 곡 정보(MPRIS)만 봅니다. 화면이나 파일을 살피지 않습니다.", p => p.Children.Add(new TCard().Full(Bind("mpris.own", true, "다른 기기의 음악을 이 컴퓨터의 미디어 키 · 잠금 화면에서도 다루기"), Bind("art.web", false, "앱이 인터넷 주소로 알려 준 표지 그림도 받기"), L.Text("스포티파이처럼 그림을 주소로만 알려 주는 앱이 있습니다. 켜면 그 그림을 인터넷에서 받습니다.", true)))), Wizard.System_(),
        };
        TInput NameBox() { var i = new TInput(260, null, Hub.MyName); i.TextChanged += (s, e) => { var n = (i.Text ?? "").Trim(); if (n.Length is > 0 and <= 40 && !Shot.On) { Kit.Set("device.name", n); Hub.Node.Me.Name = n; } }; return i; }
        Window _caption;
        void ShowCaption(int mode)
        {
            _caption?.Close();
            var labels = new[] { "가사만 보기", "최소 정보", "데스크톱 자막", "컨트롤러" };
            var body = new StackPanel { Margin = new Thickness(18), Spacing = 10 };
            var text = Raw(""); text.TextAlignment = TextAlignment.Center; text.FontSize = 24;
            text.TextWrapping = TextWrapping.Wrap; body.Children.Add(text);
            var info = Raw("", true); info.TextAlignment = TextAlignment.Center; body.Children.Add(info);
            var win = _caption = new Window {
                Title = "Midias · " + I18n.T(labels[mode]), Topmost = true, Background = T.Surface,
                Width = mode == 2 ? 740 : 470, Height = mode == 3 ? 235 : mode == 0 ? 410 : 160,
                MinWidth = 320, MinHeight = 120, Opacity = mode == 2 ? .88 : 1,
                Content = new ScrollViewer { Content = body }, FontFamily = NowApp.Font
            };
            Dev device = null; Play current = null; Lyric lyric = null; string key = null;
            void Send(string action)
            {
                if (current?.Can.Contains(action) == true) Do(device, current.Sid, action);
            }
            var prev = new TButton("이전 곡", click: () => Send("prev"));
            var play = new TButton("재생", BtnKind.Primary, null, () => Send(current?.Playing == true ? "pause" : "play"));
            var next = new TButton("다음 곡", click: () => Send("next"));
            if (mode == 3) body.Children.Add(L.Row(prev, play, next));
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(220) };
            async void Update()
            {
                var playing = Hub.Devs().Where(d => d.Online && d.S.Main != null).ToList();
                device = playing.FirstOrDefault(d => d.S.Main.Playing) ?? playing.FirstOrDefault();
                current = device?.S.Main;
                if (current == null)
                {
                    prev.IsEnabled = play.IsEnabled = next.IsEnabled = false;
                    key = null; text.Text = I18n.T("재생 중인 음악 없음"); info.Text = ""; return;
                }
                var song = current.T;
                string mood = LyricMood.Of(song);
                text.Foreground = mood == "" ? T.Accent : new SolidColorBrush(Color.FromUInt32(0xff000000u | (uint)LyricMood.Ink(mood, T.Cur.Dark)));
                text.FontFamily = mood == "" ? NowApp.Font : new FontFamily(mood == "game" || mood == "pixel" || mood == "p4" ? "monospace" : mood == "soft" || mood == "cinema" || mood == "jazz" ? "serif" : "sans-serif");
                text.FontWeight = mood == "meme" || mood == "mono" || mood == "p5" ? FontWeight.Black : FontWeight.SemiBold;
                text.TextAlignment = mood == "game" || mood == "energy" || mood == "p5" ? TextAlignment.Left : TextAlignment.Center;
                win.Background = mood == "" ? T.Surface : new SolidColorBrush(Color.FromUInt32((T.Cur.Dark ? 0xff000000u : 0xffdededeu) + (((uint)LyricMood.Ink(mood,T.Cur.Dark) & 0xf8f8f8u) >> 3)));
                if (mode == 1 || mode == 3)
                {
                    text.Text = song.Title;
                    info.Text = song.Artist + "  ·  " + TimeSpan.FromSeconds(Math.Max(0,current.Now)).ToString(@"mm\:ss");
                    prev.IsEnabled = current.Can.Contains("prev"); next.IsEnabled = current.Can.Contains("next");
                    play.IsEnabled = current.Can.Contains(current.Playing ? "pause" : "play");
                    play.Text = I18n.T(current.Playing ? "일시 정지" : "재생");
                    return;
                }
                var id = song.Title + "|" + song.Artist + "|" + (int)song.Dur;
                if (key != id)
                {
                    key = id; lyric = null; text.Text = I18n.T("가사를 찾는 중…"); info.Text = "";
                    var copy = song.Copy();
                    Lyric result = null;
                    try { result = await Task.Run(() => Lyrics.Get(copy)); } catch (Exception ex) { Kit.Log(ex.GetType().Name); }
                    if (key != id || _caption != win) return;
                    lyric = result;
                    if (lyric == null) text.Text = I18n.T("이 곡의 가사를 찾지 못했습니다.");
                }
                if (lyric == null) return;
                if (!lyric.Synced) { text.Text = string.Join("\n", lyric.Lines.Select(x => x.Value)); return; }
                var index = Math.Max(0, lyric.At(LyricView.Pos(device, current)));
                text.Text = lyric.Lines[index].Value;
                info.Text = string.Join("\n", lyric.Lines.Skip(index + 1).Take(mode == 2 ? 1 : 5).Select(x => x.Value));
            }
            timer.Tick += (_, _) => Update();
            win.Closed += (_, _) => { timer.Stop(); if (_caption == win) _caption = null; };
            win.Show(); timer.Start(); Update();
        }

        void More(StackPanel f)
        {
            var modes = new TCombo(260, "가사만 보기", "최소 정보", "데스크톱 자막", "컨트롤러") { SelectedIndex = 0 };
            f.Children.Add(new TCard("가사와 컨트롤러").Full(L.Row(modes, new TButton("열기", click: () => ShowCaption(Math.Max(0, modes.SelectedIndex))))));
            f.Children.Add(new TCard("이 PC").Row("보이는 이름", NameBox()).Full(_tray ? Bind("tray.stay", true, "창을 닫아도 알림 영역에서 계속 켜 두기", _b => MakeTray()) : L.Text("이 데스크톱에는 알림 영역이 없습니다. 다른 기기에서 조작하려면 창을 켜 두거나 최소화해 두세요. 창 없이 늘 켜 두려면 터미널에서 'midias serve' 를 쓰세요.", true), Bind("notice", true, "창이 닫혀 있을 때 알림 보이기"), Bind("mpris.own", true, "다른 기기의 음악을 이 컴퓨터의 미디어 키 · 잠금 화면에서도 다루기", _b => _own.Update()), Bind("net.visible", true, "근처 기기에 보이기"), Bind("vol.memory", true, "장치마다 늘 듣는 볼륨을 기억했다가 이어 들을 때 맞추기"), Bind("art.web", false, "앱이 인터넷 주소로 알려 준 표지 그림도 받기")));
            f.Children.Add(new TCard("자동으로").Full(Bind("auto.call", true, "연결된 폰에 전화가 오면 이 PC 의 음악 멈추기"), Bind("auto.resume", true, "통화가 끝나면 다시 재생"), Bind("auto.single", false, "다른 기기에서 재생을 시작하면 이 PC 는 멈추기"), Bind("auto.headphones", false, "폰에 이어폰을 연결하면 이 PC 에서 듣던 곡을 폰으로 보내기"))); RulesCard(f); KeepCards(f);
            f.Children.Add(new TCard("브라우저").Full(L.Text(Hub.Ext.On ? "확장 프로그램이 연결돼 있습니다. 유튜브 탭의 곡 주소를 바로 압니다." : "확장 프로그램을 넣으면 유튜브 · 유튜브 뮤직 탭의 곡 주소와 대기열을 바로 알아서, 곡을 고르지 않아도 이어집니다."), new TButton("확장 프로그램 준비", BtnKind.Normal, "package", () => _ = ExtSetup())));
            var outs = Shot.On ? new List<OutDev>() : Devices.Outputs(); var ids = new[] { "" }.Concat(outs.Select(o => o.Id)).ToList(); var dv = new TCombo(320, new object[] { I18n.T("시스템 기본 장치") }.Concat(outs.Select(o => (object)K(o.Name))).ToArray()) { SelectedIndex = Math.Max(0, ids.IndexOf(Kit.Get("mc.device"))) }; dv.SelectedIndexChanged += (s, e) => { if (dv.SelectedIndex >= 0) Kit.Set("mc.device", ids[dv.SelectedIndex]); }; var cs = new TCombo(220, "Opus (가벼움)", "PCM (원본 그대로, 유선용)") { SelectedIndex = Kit.Get("mc.codec", "opus") == "pcm" ? 1 : 0 }; cs.SelectedIndexChanged += (s, e) => Kit.Set("mc.codec", cs.SelectedIndex == 1 ? "pcm" : "opus");
            f.Children.Add(new TCard("MusiConnect").Full(Bind("mc.auto", true, "연결한 기기가 부르면 묻지 않고 바로 함께 재생")).Row("함께 들을 때 소리 낼 장치", dv).Row("보내는 소리", cs)); f.Children.Add(new TCard("가사").Full(Bind("lyrics.mood", false, "곡에 맞춰 가사 꾸미기"), Bind("lyrics.online", false, "없으면 인터넷(LRCLIB)에서 찾기"), Bind("lyrics.multi", false, "다중 검색 · Karalyr와 lyrics.ovh에도 곡명과 가수 전송"), L.Text("같은 음원은 한국어 가사를 먼저 찾습니다. 내 .ko.lrc와 .lrc 파일을 우선합니다. 인터넷 검색 시 곡명, 가수, 앨범, 재생 길이를 LRCLIB에 보냅니다.", true)));
            f.Children.Add(new TCard("리눅스 판에 없는 것").Full(L.Text("작은 플레이어 창, 전역 단축키(데스크톱의 단축키 설정에 'midias toggle' 같은 명령을 넣으세요), 가사에 시각을 직접 넣는 화면, 하루를 그림으로 그린 줄, 방 소리 맞추기 단추(명령줄 'midias connect even' 으로는 됩니다).", true)));
        }
        void RulesCard(StackPanel f)
        {
            var c = new TCard("이어 듣기 규칙", "이어폰을 끼거나 뺄 때 음악을 어디로 옮길지 정합니다."); string Name(string id) => Hub.Devs().FirstOrDefault(d => d.Id == id)?.Name; foreach (var r in Rules.All) { var on = new TCheck(K(r.Say(Name))) { Checked = r.Use }; on.CheckedChanged += (s, e) => { var l = Rules.All; var x = l.FirstOrDefault(z => z.Id == r.Id); if (x != null) { x.Use = on.Checked; Rules.All = l; } }; c.Full(L.Split(on, new TButton("", BtnKind.Ghost, "trash", () => { Rules.All = Rules.All.Where(z => z.Id != r.Id).ToList(); RefreshPage(); }, "지우기"))); }
            f.Children.Add(c.Full(new TButton("규칙 더하기…", BtnKind.Normal, "plus", async () =>
            {
                var ds = Hub.Devs().Where(d => !d.Me).ToList(); var w = new TCombo(260, "이어폰을 끼면", "이어폰을 빼면"); var o = new TCombo(260, new object[] { I18n.T("아무 이어폰이나") }.Concat(Devices.Outputs().Where(Rules.IsHead).Select(x => (object)K(x.Name))).ToArray()); var heads = Devices.Outputs().Where(Rules.IsHead).ToList(); var a = new TCombo(320, "듣던 기기에서 여기로 가져오기", "다른 기기로 보내기", "멈추기"); var d2 = new TCombo(260, new object[] { I18n.T("재생 중인 기기") }.Concat(ds.Select(d => (object)K(d.Name))).ToArray());
                if (await Dialogs.Custom(this, "이어 듣기 규칙", null, new[] { "더하기", "취소" }, b => { b.Body.Children.Add(new TRowPanel("언제", w)); b.Body.Children.Add(new TRowPanel("어떤 이어폰", o)); b.Body.Children.Add(new TRowPanel("무엇을", a)); b.Body.Children.Add(new TRowPanel("기기", d2)); }, 520) != 0) return; var r = new Rule { On = w.SelectedIndex == 1 ? "unplug" : "plug", Out = o.SelectedIndex > 0 ? heads[o.SelectedIndex - 1].Kind + "|" + heads[o.SelectedIndex - 1].Name : "", Act = a.SelectedIndex == 1 ? "give" : a.SelectedIndex == 2 ? "pause" : "take", Dev = d2.SelectedIndex > 0 ? ds[d2.SelectedIndex - 1].Id : "" }; if (r.Act == "give" && r.Dev == "") { await Dialogs.Info(this, "보낼 기기를 고르세요."); return; } Rules.All = Rules.All.Append(r).ToList(); RefreshPage();
            })));
        }
        void LabCard(TCard c) => c.Full(Bind("lab.latency", false, "MusiConnect 버퍼를 0.1초까지 줄이기 (유선 네트워크용)", b => Kit.Set("mc.buffer", b ? 100.0 : 500.0)), Bind("lab.sync", false, "MusiConnect 완벽한 싱크"), L.Text("마이크로 기기와 출력 장치마다 늦는 만큼을 재서 맞추고 기억합니다.", true), Bind("lab.room", false, "방 소리 맞추기"), Bind("lab.gap", false, "곡 사이 빈틈 없애기"));
        /// <summary>확장 프로그램 폴더를 이 PC 전용 열쇠와 함께 만들어 두고, 넣는 방법을 보여 줌 (누를 때만 만듦)</summary>
        async Task ExtSetup()
        {
            string dst = Path.Combine(Kit.Home, "Midias-extension"); try { Directory.CreateDirectory(dst); var asm = typeof(MainWindow).Assembly; foreach (var n in asm.GetManifestResourceNames().Where(n => n.StartsWith("ext/"))) { using var s = asm.GetManifestResourceStream(n); using var o = File.Create(Path.Combine(dst, n[4..])); s.CopyTo(o); } string tk = Path.Combine(dst, "token.json"); File.WriteAllText(tk, MiniJson.Write(MiniJson.O("port", Hub.Node.Port, "token", ExtBridge.Token)), new UTF8Encoding(false)); File.SetUnixFileMode(tk, UnixFileMode.UserRead | UnixFileMode.UserWrite); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { await Dialogs.Error(this, Kit.Why(ex)); return; }
            if (await Dialogs.Custom(this, "확장 프로그램 넣기", I18n.T("Chrome · Chromium · Edge · Brave: 주소 창에 chrome://extensions 를 열고, '개발자 모드' 를 켠 뒤 '압축해제된 확장 프로그램을 로드합니다' 로 아래 폴더를 고릅니다. 그다음 열려 있던 유튜브 탭을 새로 고칩니다."), new[] { "폴더 열기", "닫기" }, b => { b.Body.Children.Add(L.Mono(dst)); b.Body.Children.Add(L.Text("Firefox: 서명하지 않은 확장 프로그램이라 about:debugging › 이 Firefox › 임시 부가 기능 로드로만 넣을 수 있고, Firefox 를 끄면 사라집니다. Firefox 는 곡 주소를 스스로 알려 줄 때가 많아 없어도 대개 이어집니다.", true)); b.Body.Children.Add(L.Text("Snap · Flatpak 브라우저: 홈의 숨긴 폴더를 볼 수 없어 보이는 폴더에 만들었습니다. 그래도 폴더가 안 보이면 그 브라우저에 홈 폴더 권한을 주어야 합니다.", true)); }, 600) == 0) Kit.Open(dst);
        }
    }
}
