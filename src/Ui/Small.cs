// 작은 플레이어(항상 위) · 가사 창 · 처음 설정 단계 · 예시 화면
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using Midias.Audio;
using NowKit;
using NowKit.UI;

namespace Midias
{
    public sealed class MiniForm : Form
    {
        static MiniForm _i; public static bool IsOpen => _i != null && !_i.IsDisposed; public static void Toggle() { if (IsOpen) { CloseIt(); return; } _i = new MiniForm(); _i.Show(); } public static void CloseIt() { if (IsOpen) _i.Close(); _i = null; }
        readonly IconBtn _p = new IconBtn(Ui.Prev, "이전 곡", 32), _pl = new IconBtn(Ui.Play, "재생", 38, true), _n = new IconBtn(Ui.Next, "다음 곡", 32), _x = new IconBtn("\uE711", "닫기", 24) { Px = 10 }; readonly SeekBar _s = new SeekBar("재생 위치"); readonly Timer _t = new Timer { Interval = 500 }; Dev _d; Play _q; Point _from; bool _move;
        protected override bool ShowWithoutActivation => true;
        MiniForm()
        {
            FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; TopMost = true; StartPosition = FormStartPosition.Manual; DoubleBuffered = true; AutoScaleMode = AutoScaleMode.None; Text = "Midias"; Size = new Size(T.Dpi(360), T.Dpi(104)); BackColor = T.Cur.Surface; var wa = Screen.PrimaryScreen.WorkingArea; int x = (int)Kit.GetNum("mini.x", wa.Right - Width - T.Dpi(20)), y = (int)Kit.GetNum("mini.y", wa.Bottom - Height - T.Dpi(20)); var r = new Rectangle(x, y, Width, Height); if (!Screen.AllScreens.Any(s => s.WorkingArea.IntersectsWith(r))) r.Location = new Point(wa.Right - Width - 20, wa.Bottom - Height - 20); Location = r.Location;
            using (var p = Theme.RoundRect(new RectangleF(0, 0, Width, Height), T.Dpi(T.Cur.CardRadius))) Region = new Region(p); Controls.AddRange(new Control[] { _p, _pl, _n, _s, _x }); int bx = Width - T.Dpi(12) - _n.Width; _n.Location = new Point(bx, T.Dpi(40)); _pl.Location = new Point(bx - _pl.Width, T.Dpi(37)); _p.Location = new Point(_pl.Left - _p.Width, T.Dpi(40)); _s.SetBounds(T.Dpi(92), T.Dpi(78), Width - T.Dpi(100), T.Dpi(20)); _x.Location = new Point(Width - _x.Width - T.Dpi(4), T.Dpi(4));
            void C(string c, object v = null) { if (_d != null && _q != null) MainForm.Do(_d, _q.Sid, c, v); } _p.Click += (s, e) => C("prev"); _n.Click += (s, e) => C("next"); _pl.Click += (s, e) => C(_q?.Playing == true ? "pause" : "play"); _s.Commit += v => C("seek", v); _x.Click += (s, e) => CloseIt(); MouseDown += (s, e) => { _move = true; _from = e.Location; }; MouseMove += (s, e) => { if (_move) Location = new Point(Left + e.X - _from.X, Top + e.Y - _from.Y); }; MouseUp += (s, e) => { _move = false; Kit.Set("mini.x", Left); Kit.Set("mini.y", Top); }; DoubleClick += (s, e) => MainForm.ShowIt(); _t.Tick += (s, e) => Sync(); _t.Start(); FormClosed += (s, e) => _t.Dispose(); Sync();
        }
        void Sync() { _d = MainForm.Target(); _q = _d?.S.Main; bool h = _q != null; _pl.Set(h && _q.Playing ? Ui.Pause : Ui.Play, false, h); _p.Set(Ui.Prev, false, h && _q.Can.Contains("prev")); _n.Set(Ui.Next, false, h && _q.Can.Contains("next")); if (h) { _s.Max = Math.Max(1, _q.T.Dur); _s.Can = _q.Can.Contains("seek") && _q.T.Dur > 0; _s.Value = _q.T.Dur > 0 ? _q.Now : 0; } string k = _d?.Id + _q?.T.Key + _q?.T.Art + _q?.Playing + (Ui.Art(_d?.Id, _q?.T.Art) != null); if (k != _k) { _k = k; Invalidate(); } } string _k;
        protected override void OnPaint(PaintEventArgs e) { var t = T.Cur; var g = e.Graphics; Theme.HQ(g); using (var p = Theme.RoundRect(new RectangleF(.5f, .5f, Width - 1.5f, Height - 1.5f), T.Dpi(t.CardRadius))) using (var pen = new Pen(t.Border)) g.DrawPath(pen, p); int a = T.Dpi(72); Ui.DrawArt(g, new Rectangle(T.Dpi(14), T.Dpi(16), a, a), Ui.Art(_d?.Id, _q?.T.Art)); const TextFormatFlags F = TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine; int x = T.Dpi(98); TextRenderer.DrawText(g, _q == null ? I18n.T("재생 중인 음악 없음") : _q.T.Title, t.Bold, new Rectangle(x, T.Dpi(14), Width - x - T.Dpi(32), T.Fh(20)), t.Text, F); if (_q != null) { TextRenderer.DrawText(g, _q.T.Artist, t.Small, new Rectangle(x, T.Dpi(36), _p.Left - x - T.Dpi(4), T.Fh(18)), t.SubText, F); TextRenderer.DrawText(g, _d.Name, t.Small, new Rectangle(x, T.Dpi(55), _p.Left - x - T.Dpi(4), T.Fh(18)), t.SubText, F); } }
    }

    public static class Setup
    {
        public static bool GoPair;
        public static List<FirstRun.Step> Steps() => new List<FirstRun.Step>
        {
            FirstRun.LookStep(),
            new FirstRun.Step { Title = "이 PC 이름", Desc = "폰이나 다른 PC 에 이 이름으로 보입니다.", Build = (w, f) => { var c = w.Card(f, "이름과 시작"); var n = new TInput(300); n.Text = Hub.MyName; KitForm.Row(c, "이름", n); var a = new TCheck("Windows 를 켜면 함께 시작 (알림 영역)") { Checked = Autostart.On, Enabled = !Kit.Portable }; KitForm.Full(c, a); KitForm.Full(c, KitForm.Sub("켜 두면 폰에서 언제든 이 PC 의 음악을 보고 조작할 수 있습니다.")); return () => { var s = n.Text.Trim(); if (s != "" && s != Hub.MyName) { Kit.Set("device.name", s); Hub.Node.Me.Name = s; FirstRun.Changes.Add(I18n.T("이름") + ": " + s); } if (a.Enabled && a.Checked != Autostart.On) { Autostart.Set(a.Checked); FirstRun.Changes.Add(I18n.T(a.Checked ? "Windows 와 함께 시작" : "함께 시작하지 않음")); } return true; }; } },
            new FirstRun.Step { Title = "편한 기능", Desc = "필요한 것만 켜세요. 나중에 설정에서 바꿀 수 있습니다.", Build = (w, f) => { var c = w.Card(f, "자동으로"); var x = new[] { ("auto.call", true, "폰에 전화가 오면 이 PC 의 음악 멈추기"), ("auto.single", false, "다른 기기에서 재생을 시작하면 이 PC 는 멈추기"), ("hotkeys", false, "어디서나 단축키로 조작 (Ctrl + Alt + Space)"), ("lyrics.online", false, "가사가 없으면 인터넷(LRCLIB)에서 찾기 — 곡 제목과 가수 이름만 보냄") }.Select(i => (i.Item1, i.Item2, box: new TCheck(i.Item3) { Checked = Kit.GetBool(i.Item1, i.Item2) }, i.Item3)).ToList(); foreach (var i in x) KitForm.Full(c, i.box); return () => { foreach (var i in x) if (i.box.Checked != Kit.GetBool(i.Item1, i.Item2)) { Kit.Set(i.Item1, i.box.Checked); FirstRun.Changes.Add(I18n.T(i.box.Checked ? "켬" : "끔") + ": " + I18n.T(i.Item4)); } return true; }; } },
            new FirstRun.Step { Title = "기기 연결", Desc = "폰 · 태블릿 · 다른 PC 를 연결하면 음악을 서로 이어 들을 수 있습니다.", Build = (w, f) => { var c = w.Card(f, "어떻게 하나요"); foreach (var s in new[] { "1. 폰이나 다른 PC 에도 Midias 를 설치합니다.", "2. 두 기기를 같은 Wi-Fi 에 연결합니다. (Tailscale 같은 VPN 도 됩니다)", "3. '기기' 화면의 QR 을 폰으로 찍거나 6자리 코드를 넣습니다." }) KitForm.Full(c, L.Text(s, false, 640)); KitForm.Full(c, KitForm.Sub("Windows 가 네트워크 허용을 물으면 '개인 네트워크' 를 허용해 주세요. 허용하지 않으면 다른 기기가 이 PC 를 찾지 못합니다.")); var g = new TCheck("이 설정이 끝나면 '기기' 화면 열기") { Checked = true }; KitForm.Full(c, g); return () => { GoPair = g.Checked; return true; }; } },
            FirstRun.EndStep(),
        };
    }

    /// <summary>화면 찍기 · 예시용 (지어낸 곡과 이름, 네트워크를 켜지 않음)</summary>
    public static class Demo
    {
        public static bool On; public static List<AppAudio> Apps = new List<AppAudio> { new AppAudio { Exe = "chrome.exe", Title = "Google Chrome", Active = true }, new AppAudio { Exe = "player.exe", Title = "미디어 플레이어" } };
        static byte[] Cover(Color a, Color b, int kind) { using (var m = new Bitmap(300, 300)) { using (var g = Graphics.FromImage(m)) { g.SmoothingMode = SmoothingMode.AntiAlias; using (var br = new LinearGradientBrush(new Rectangle(0, 0, 300, 300), a, b, 60f)) g.FillRectangle(br, 0, 0, 300, 300); using (var w = new SolidBrush(Color.FromArgb(220, 255, 255, 255))) using (var s = new SolidBrush(Color.FromArgb(70, 0, 0, 0))) { if (kind == 0) { g.FillEllipse(w, 190, 46, 62, 62); g.FillPolygon(s, new[] { new Point(0, 300), new Point(110, 150), new Point(200, 300) }); g.FillPolygon(s, new[] { new Point(120, 300), new Point(220, 190), new Point(320, 300) }); } else if (kind == 1) { for (int i = 0; i < 9; i++) { int h = 40 + (i * 53 % 130); g.FillRectangle(i % 2 == 0 ? w : s, 34 + i * 27, 150 - h / 2, 15, h); } } else { for (int i = 4; i > 0; i--) using (var p = new Pen(Color.FromArgb(200, 255, 255, 255), 6)) g.DrawEllipse(p, 150 - i * 30, 150 - i * 30, i * 60, i * 60); } } } var ms = new MemoryStream(); m.Save(ms, System.Drawing.Imaging.ImageFormat.Png); return ms.ToArray(); } }
        static Play P(string sid, string app, string name, string t, string a, string al, double dur, double pos, bool on, string art, params string[] can) { var p = new Play { Sid = sid, App = app, AppName = name, T = new Track { Title = t, Artist = a, Album = al, Dur = dur, Art = art }, Pos = pos, Playing = false }; p.Playing = on; foreach (var c in can) p.Can.Add(c); return p; }
        public static void Start()
        {
            if (On) return; On = true; Kit.Set("device.name", I18n.En ? "Study PC" : "서재 PC"); Kit.Set(FirstRun.DoneKey, true); Hub.Start(true); var art = Hub.Art; string a0 = art.Put(Cover(Color.FromArgb(245, 158, 110), Color.FromArgb(96, 66, 140), 0)), a1 = art.Put(Cover(Color.FromArgb(46, 180, 150), Color.FromArgb(24, 60, 120), 1)), a2 = art.Put(Cover(Color.FromArgb(240, 120, 150), Color.FromArgb(120, 60, 200), 2)); var all = new[] { "play", "pause", "next", "prev", "seek", "shuffle", "repeat", "like" };
            var fm = (FakeMedia)Hub.Media; var p0 = P("a", "chrome", "YouTube Music (Chrome)", "새벽 산책", "나무그늘", "느린 계절", 214, 73, true, a0, all); p0.Like = 1; p0.Shuffle = true; p0.Repeat = "all"; p0.HasQueue = true; p0.T.Yt = "aaaaaaaaaaa"; fm.List.Add(p0); Hub.DemoState(62, new[] { new OutDev { Id = "a", Name = "책상 스피커", On = true }, new OutDev { Id = "b", Name = "무선 헤드폰", Kind = "bt" } });
            var ph = new Peer { Id = "demo-phone", Name = "내 폰", Kind = "phone", Key = new byte[32] }; var tb = new Peer { Id = "demo-tab", Name = "거실 태블릿", Kind = "tablet", Key = new byte[32] }; var sp = P("s", "com.spotify.music", "Spotify", "유리 바다", "파도수집가", "여름의 끝", 187, 41, false, a1, "play", "pause", "next", "prev", "seek"); var s1 = new DevState { Vol = 45, Outs = new List<OutDev> { new OutDev { Id = "x", Name = "이어폰", Kind = "bt", On = true } } }; s1.Plays.Add(sp); Hub.Node.DemoPeer(ph, s1); Hub.Node.DemoPeer(tb, null);
            var r = new Random(4); var songs = new[] { ("새벽 산책", "나무그늘"), ("유리 바다", "파도수집가"), ("고양이 자리", "창가의 오후"), ("느린 우체통", "나무그늘"), ("반짝임", "소리공방"), ("비 갠 골목", "창가의 오후"), ("달빛 정류장", "파도수집가") }; History.Demo(Enumerable.Range(0, 64).Select(i => { var s = songs[Math.Min(6, (int)(r.NextDouble() * r.NextDouble() * 7))]; return new History.Row { At = DateTime.Now.AddMinutes(-i * 97 - 20), Dev = "x", DevName = i % 3 == 0 ? "내 폰" : "서재 PC", App = i % 4 == 0 ? "Spotify" : "YouTube Music", Title = s.Item1, Artist = s.Item2, Album = "", Dur = 200, Heard = 90 + r.Next(110) }; }).Reverse());
        }
    }
}
