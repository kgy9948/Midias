// 이 앱만의 컨트롤. 색 · 글꼴 · 모서리는 모두 T.Cur(테마)에서만 가져옴 → 새 테마가 와도 그대로 따라감
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using NowKit;
using NowKit.UI;

namespace Midias
{
    public static partial class Ui
    {
        public const string Play = "\uE768", Pause = "\uE769", Prev = "\uE892", Next = "\uE893", Shuffle = "\uE8B1", RepeatAll = "\uE8EE", RepeatOne = "\uE8ED", Heart = "\uEB51", HeartOn = "\uEB52", Vol = "\uE767", MuteI = "\uE74F", More = "\uE712", Note = "\uE8D6", Moon = "\uE708";
        public static string DevIcon(string kind) => kind == "phone" ? "\uE8EA" : kind == "tablet" ? "\uE70A" : kind == "web" ? "\uE774" : "\uE977";
        public static string OutIcon(string kind) => kind == "head" ? "\uE7F6" : kind == "bt" ? "\uE702" : kind == "hdmi" ? "\uE7F4" : "\uE7F5";
        public static string KindName(string kind) => kind == "phone" ? "폰" : kind == "tablet" ? "태블릿" : kind == "web" ? "브라우저" : "PC";
        static readonly Dictionary<string, Bitmap> _art = new Dictionary<string, Bitmap>();
        /// <summary>앨범 그림 (가운데를 정사각형으로). 아직 없으면 null</summary>
        public static Bitmap Art(string dev, string hash)
        {
            if (hash == null) return null; if (_art.TryGetValue(hash, out var b)) return b; var d = Hub.ArtOf(dev, hash); if (d == null) return null;
            try { using (var im = Image.FromStream(new MemoryStream(d), false, false)) { int s = Math.Min(im.Width, im.Height); if (im.Width > 2000 || im.Height > 2000) return null; b = new Bitmap(s, s, PixelFormat.Format32bppPArgb); using (var g = Graphics.FromImage(b)) g.DrawImage(im, new Rectangle(0, 0, s, s), (im.Width - s) / 2, (im.Height - s) / 2, s, s, GraphicsUnit.Pixel); } if (_art.Count > 60) _art.Clear(); return _art[hash] = b; } catch { return null; }
        }
        static Font _glyph; static float _gs;
        public static Font Glyph(float px) { if (_glyph == null || Math.Abs(_gs - px) > .1) { _gs = px; _glyph = new Font(IconFont, px, GraphicsUnit.Pixel); } return _glyph; }
        static string IconFont => _if ?? (_if = FontFamily.Families.Any(f => f.Name == "Segoe Fluent Icons") ? "Segoe Fluent Icons" : "Segoe MDL2 Assets"); static string _if;
        public static void DrawGlyph(Graphics g, string s, RectangleF r, Color c, float px) { var old = g.TextRenderingHint; g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit; using (var b = new SolidBrush(c)) using (var f = new StringFormat(StringFormat.GenericTypographic) { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoClip }) g.DrawString(s, Glyph(px), b, r, f); g.TextRenderingHint = old; }
        public static void DrawArt(Graphics g, Rectangle r, Bitmap art)
        {
            var t = T.Cur; g.SmoothingMode = SmoothingMode.AntiAlias; using (var p = Theme.RoundRect(r, Math.Min(T.Dpi(10), T.Dpi(Math.Max(3, t.CardRadius)))))
            {
                if (art == null) { using (var b = new SolidBrush(t.Surface2)) g.FillPath(b, p); DrawGlyph(g, Note, r, t.SubText, r.Width * .34f); return; }
                using (var b = new TextureBrush(art, WrapMode.Clamp)) { b.TranslateTransform(r.X, r.Y); b.ScaleTransform(r.Width / (float)art.Width, r.Height / (float)art.Height); g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.HighQuality; g.FillPath(b, p); }
            }
        }
        /// <summary>한 줄 설명: 앱 · 출력 장치 · 음질</summary>
        public static string Sub(Play p) => string.Join(" · ", new[] { p.T.Artist, p.T.Album }.Where(x => !string.IsNullOrWhiteSpace(x)));
    }

    /// <summary>둥근 아이콘 단추 (키보드 · 화면 읽기 프로그램 지원)</summary>
    public class IconBtn : Control
    {
        internal Theme CaptionTheme;
        public string Icon; public bool Solid, On; bool _h, _d; public float Px = 16;
        public IconBtn(string icon, string name, int size = 36, bool solid = false) { SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.Selectable | ControlStyles.SupportsTransparentBackColor, true); BackColor = Color.Transparent; Icon = icon; Solid = solid; Size = new Size(T.Dpi(size), T.Dpi(size)); AccessibleName = I18n.T(name); AccessibleRole = AccessibleRole.PushButton; TabStop = true; Cursor = Cursors.Hand; Tip.Set(this, I18n.T(name)); }
        public void Set(string icon, bool on, bool enabled, string name = null) { if (Icon == icon && On == on && Enabled == enabled) return; Icon = icon; On = on; Enabled = enabled; if (name != null) { AccessibleName = I18n.T(name); Tip.Set(this, I18n.T(name)); } Invalidate(); }
        protected override void OnMouseEnter(EventArgs e) { _h = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _h = _d = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { _d = true; Focus(); Invalidate(); } base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { _d = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); } protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); } protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
        protected override void OnKeyDown(KeyEventArgs e) { if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter) { e.Handled = true; OnClick(EventArgs.Empty); } base.OnKeyDown(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var t = CaptionTheme ?? T.Cur; var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; var r = new RectangleF(1, 1, Width - 3, Height - 3); var bg = Solid ? (_h ? t.AccentHover : t.Accent) : _d ? t.Pressed : _h ? t.Hover : Color.Transparent; if (!Enabled) bg = Solid ? t.Surface2 : Color.Transparent;
            if (bg.A > 0) using (var b = new SolidBrush(bg)) g.FillEllipse(b, r); if (Focused && ShowFocusCues) using (var p = new Pen(t.Accent, T.Dpi(2))) g.DrawEllipse(p, r.X + 1, r.Y + 1, r.Width - 2, r.Height - 2);
            Ui.DrawGlyph(g, Icon, new RectangleF(0, 0, Width, Height), !Enabled ? Kit.Mix(t.SubText, t.Surface, .55) : Solid ? t.AccentText : On ? t.Accent : t.Text, T.Dpi((int)Px));
            if (On && !Solid) using (var b = new SolidBrush(t.Accent)) g.FillEllipse(b, Width / 2f - T.Dpi(2), Height - T.Dpi(6), T.Dpi(4), T.Dpi(4));
        }
    }
    static class Tip { static ToolTip _t; public static void Set(Control c, string s) { if (_t == null) _t = new ToolTip { InitialDelay = 500 }; _t.SetToolTip(c, s); } }

    /// <summary>끌어서 옮기는 얇은 막대: 재생 위치 · 볼륨. 놓을 때 한 번만 알림(Commit), 끄는 중에는 Moving</summary>
    public class SeekBar : Control
    {
        internal Theme CaptionTheme;
        double _v, _drag; bool _on, _h; public double Max = 1, Step = 5; public event Action<double> Commit, Moving; public bool Can = true;
        public SeekBar(string name) { SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.Selectable | ControlStyles.SupportsTransparentBackColor | ControlStyles.ResizeRedraw, true); BackColor = Color.Transparent; Height = T.Dpi(22); AccessibleName = I18n.T(name); AccessibleRole = AccessibleRole.Slider; TabStop = true; }
        public double Value { get => _on ? _drag : _v; set { if (_on || Math.Abs(_v - value) < Max / 4000) return; _v = value; Invalidate(); } } public bool Dragging => _on;
        double At(int x) => Math.Max(0, Math.Min(1, (x - T.Dpi(7)) / (double)Math.Max(1, Width - T.Dpi(14)))) * Max;
        protected override void OnMouseDown(MouseEventArgs e) { if (Can && e.Button == MouseButtons.Left) { Focus(); _on = true; _drag = At(e.X); Moving?.Invoke(_drag); Invalidate(); } base.OnMouseDown(e); }
        protected override void OnMouseMove(MouseEventArgs e) { if (_on) { _drag = At(e.X); Moving?.Invoke(_drag); Invalidate(); } base.OnMouseMove(e); }
        protected override void OnMouseUp(MouseEventArgs e) { if (_on) { _on = false; _v = At(e.X); Commit?.Invoke(_v); Invalidate(); } base.OnMouseUp(e); }
        protected override void OnMouseEnter(EventArgs e) { _h = true; Invalidate(); base.OnMouseEnter(e); } protected override void OnMouseLeave(EventArgs e) { _h = false; Invalidate(); base.OnMouseLeave(e); } protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); } protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override bool IsInputKey(Keys k) => k == Keys.Left || k == Keys.Right || base.IsInputKey(k);
        protected override void OnKeyDown(KeyEventArgs e) { if (Can && (e.KeyCode == Keys.Left || e.KeyCode == Keys.Right)) { _v = Math.Max(0, Math.Min(Max, _v + (e.KeyCode == Keys.Left ? -Step : Step))); Commit?.Invoke(_v); Invalidate(); e.Handled = true; } base.OnKeyDown(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var t = CaptionTheme ?? T.Cur; var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; float x0 = T.Dpi(7), w = Width - T.Dpi(14), y = Height / 2f, h = T.Dpi(4), k = (float)(Max > 0 ? Math.Max(0, Math.Min(1, Value / Max)) : 0);
            using (var p = Theme.RoundRect(new RectangleF(x0, y - h / 2, w, h), h / 2)) using (var b = new SolidBrush(Kit.Mix(t.Surface, t.Text, .16))) g.FillPath(b, p); if (k > 0) using (var p = Theme.RoundRect(new RectangleF(x0, y - h / 2, Math.Max(h, w * k), h), h / 2)) using (var b = new SolidBrush(Can || Max == 100 ? t.Accent : t.SubText)) g.FillPath(b, p);
            if (Can && (_h || _on || Focused)) { float d = T.Dpi(12); using (var b = new SolidBrush(t.Accent)) g.FillEllipse(b, x0 + w * k - d / 2, y - d / 2, d, d); if (Focused && ShowFocusCues) using (var p = new Pen(t.Accent, T.Dpi(1))) g.DrawEllipse(p, x0 + w * k - d / 2 - T.Dpi(3), y - d / 2 - T.Dpi(3), d + T.Dpi(6), d + T.Dpi(6)); }
        }
    }

    /// <summary>기기 하나의 재생 카드</summary>
    public sealed class PlayerCard : Panel
    {
        public Dev D; public Play P; public readonly string Sid; readonly bool _small; public event Action<PlayerCard> MoreClicked, HereClicked;
        readonly IconBtn _play = new IconBtn(Ui.Play, "재생", 44, true) { Px = 18 }, _prev = new IconBtn(Ui.Prev, "이전 곡"), _next = new IconBtn(Ui.Next, "다음 곡"), _sh = new IconBtn(Ui.Shuffle, "섞어 듣기"), _rp = new IconBtn(Ui.RepeatAll, "반복"), _like = new IconBtn(Ui.Heart, "좋아요"), _vol = new IconBtn(Ui.Vol, "음소거"), _more = new IconBtn(Ui.More, "더 보기"); readonly SeekBar _seek = new SeekBar("재생 위치"), _vs = new SeekBar("볼륨") { Max = 100 }; readonly TButton _here;
        public PlayerCard(Dev d, Play p, bool small)
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true); D = d; P = p; Sid = p?.Sid; _small = small; Height = T.Fh(p == null ? 84 : small ? 112 : 172); BackColor = T.Cur.Window; Margin = new Padding(0, 0, 0, T.Dpi(12)); Tag = "full";
            _here = new TButton(d.Me ? "다른 기기로" : "여기서 이어 듣기", d.Me ? BtnKind.Normal : BtnKind.Primary); if (p != null) Controls.AddRange(new Control[] { _sh, _prev, _play, _next, _rp, _like, _seek, _vol, _vs, _here }); Controls.Add(_more); if (small) { _vol.Visible = _vs.Visible = false; }
            void C(string c, object v = null) => MainForm.Do(D, Sid, c, v); _play.Click += (s, e) => { bool on = P.Playing; P.Pos = P.Now; P.At = Mono.Now; P.Playing = !on; Set(D, P); C(on ? "pause" : "play"); }; _prev.Click += (s, e) => C("prev"); _next.Click += (s, e) => C("next"); _sh.Click += (s, e) => C("shuffle", !(P.Shuffle ?? false)); _rp.Click += (s, e) => C("repeat", P.Repeat == "all" ? "one" : P.Repeat == "one" ? "off" : "all"); _like.Click += (s, e) => C("like", P.Like != 1);
            _seek.Commit += v => { P.Pos = v; P.At = Mono.Now; C("seek", v); }; _seek.Moving += v => Invalidate(); _vs.Commit += v => MainForm.Do(D, null, "vol", Math.Round(v)); _vol.Click += (s, e) => MainForm.Do(D, null, "mute", !D.S.Mute); _more.Click += (s, e) => MoreClicked?.Invoke(this); _here.Click += (s, e) => HereClicked?.Invoke(this); ContextMenuStrip = null; Set(d, p);
        }
        /// <summary>창이 좁아 볼륨 막대를 숨겼는지 (그때는 ⋯ 메뉴에서)</summary>
        public bool NoVolume => P != null && !_small && D.S.Vol >= 0 && !_vs.Visible; public Control MoreButton => _more; public Control HereButton => _here;
        public void Set(Dev d, Play p)
        {
            D = d; P = p; if (p != null) { _play.Set(p.Playing ? Ui.Pause : Ui.Play, false, p.Can.Contains(p.Playing ? "pause" : "play"), p.Playing ? "일시 정지" : "재생"); _prev.Set(Ui.Prev, false, p.Can.Contains("prev")); _next.Set(Ui.Next, false, p.Can.Contains("next")); _sh.Set(Ui.Shuffle, p.Shuffle == true, p.Can.Contains("shuffle")); _rp.Set(p.Repeat == "one" ? Ui.RepeatOne : Ui.RepeatAll, p.Repeat == "one" || p.Repeat == "all", p.Can.Contains("repeat")); _like.Set(p.Like == 1 ? Ui.HeartOn : Ui.Heart, p.Like == 1, p.Can.Contains("like")); _like.Visible = p.Can.Contains("like"); _seek.Max = Math.Max(1, p.T.Dur); _seek.Can = p.Can.Contains("seek") && p.T.Dur > 0; _vol.Set(d.S.Mute ? Ui.MuteI : Ui.Vol, false, d.S.Vol >= 0, d.S.Mute ? "소리 켜기" : "음소거"); _vs.Value = Math.Max(0, d.S.Vol); _vs.Can = d.S.Vol >= 0; Tick(); }
            Invalidate(); PerformLayout();
        }
        public void Tick() { if (P == null) return; double v = P.T.Dur > 0 ? P.Now : 0; _seek.Value = v; int s = (int)v; if (s != _sec) { _sec = s; Invalidate(TimeRect()); } } int _sec = -1;
        int ArtS => Height - T.Dpi(32); int X0 => T.Dpi(16) + (P == null ? T.Dpi(32) : ArtS) + T.Dpi(18); Rectangle TimeRect() => new Rectangle(X0 - T.Dpi(4), _seek.Top - T.Dpi(2), Width, _seek.Height + T.Dpi(4));
        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e); if (_here == null) return; int r = Width - T.Dpi(16); _more.Location = new Point(r - _more.Width + T.Dpi(6), T.Dpi(10)); if (P == null) { _more.Top = (Height - _more.Height) / 2; return; } int tw = T.Dpi(48), y = Height - T.Dpi(14) - _play.Height, x = X0 - T.Dpi(6); _seek.SetBounds(X0 + tw - T.Dpi(4), y - T.Dpi(26), Math.Max(T.Dpi(60), r - X0 - tw * 2 + T.Dpi(8)), T.Dpi(22));
            foreach (var b in new[] { _sh, _prev, _play, _next, _rp, _like }) { if (b == _like && !P.Can.Contains("like")) continue; b.Location = new Point(x, y + (_play.Height - b.Height) / 2); x += b.Width + T.Dpi(2); }
            _here.Location = new Point(r - _here.Width, y + (_play.Height - _here.Height) / 2); int room = _here.Left - T.Dpi(14) - x - T.Dpi(8); bool vol = !_small && room >= T.Dpi(110); _vol.Visible = _vs.Visible = vol; if (vol) { int vw = Math.Min(T.Dpi(150), room - _vol.Width); _vs.SetBounds(_here.Left - T.Dpi(14) - vw, y + (_play.Height - T.Dpi(22)) / 2, vw, T.Dpi(22)); _vol.Location = new Point(_vs.Left - _vol.Width, y + (_play.Height - _vol.Height) / 2); }
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var t = T.Cur; var g = e.Graphics; Theme.HQ(g); using (var b = new SolidBrush(T.BackOf(Parent))) g.FillRectangle(b, ClientRectangle); using (var p = Theme.RoundRect(new RectangleF(.5f, .5f, Width - 1.5f, Height - 1.5f), T.Dpi(t.CardRadius))) { using (var b = new SolidBrush(t.Surface)) g.FillPath(b, p); using (var pen = new Pen(P != null && P.Playing ? Kit.Mix(t.Border, t.Accent, .55) : t.Border)) g.DrawPath(pen, p); }
            const TextFormatFlags F = TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter; int pad = T.Dpi(16), w = _more.Left - T.Dpi(8) - X0; string name = D.Name + (D.Me ? "  ·  " + I18n.T("이 PC") : "");
            if (P == null)
            {
                Ui.DrawGlyph(g, Ui.DevIcon(D.Kind), new RectangleF(pad, 0, T.Dpi(32), Height), D.Online ? t.Text : t.SubText, T.Dpi(20)); int h1 = T.Fh(22); TextRenderer.DrawText(g, name, t.Bold, new Rectangle(X0, Height / 2 - h1, w, h1), t.Text, F); TextRenderer.DrawText(g, I18n.T(!D.Online ? Why(D) : D.S.NeedAccess ? "이 폰의 Midias 에서 '알림 접근' 을 허용하면 재생 중인 음악이 보입니다" : "재생 중인 음악 없음"), t.Font, new Rectangle(X0, Height / 2, w, h1), t.SubText, F); return;
            }
            Ui.DrawArt(g, new Rectangle(pad, pad, ArtS, ArtS), Ui.Art(D.Id, P.T.Art)); int y = T.Dpi(12), lh = T.Fh(20);
            if (!_small)
            {
                float gx = T.Dpi(18); Ui.DrawGlyph(g, Ui.DevIcon(D.Kind), new RectangleF(X0 - T.Dpi(2), y, gx, lh), t.SubText, T.Dpi(13)); int x = X0 + (int)gx + T.Dpi(4); var sz = TextRenderer.MeasureText(g, name, t.Bold, Size.Empty, TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine); int nw = Math.Min(sz.Width, w - T.Dpi(24)); TextRenderer.DrawText(g, name, t.Bold, new Rectangle(x, y, nw, lh), t.Text, F); x += nw + T.Dpi(6);
                var o = D.S.Out; string sub = string.Join("  ·  ", new[] { I18n.T(P.AppName), o?.Name, P.Quality, P.LoopB > 0 ? I18n.F("{0}~{1} 되풀이", Ui.Time(P.LoopA), Ui.Time(P.LoopB)) : null, SleepText() }.Where(s => !string.IsNullOrEmpty(s))); if (X0 + w - x > T.Dpi(40)) TextRenderer.DrawText(g, sub, t.Small, new Rectangle(x, y, X0 + w - x, lh), t.SubText, F); y += lh + T.Dpi(6);
            }
            int th = T.Fh(24); TextRenderer.DrawText(g, P.T.Title == "" ? I18n.T("제목 없음") : P.T.Title, _small ? t.Bold : t.CardTitle, new Rectangle(X0 - T.Dpi(1), y, w, th), t.Text, F); y += th; TextRenderer.DrawText(g, _small ? string.Join(" · ", new[] { P.T.Artist, I18n.T(P.AppName) }.Where(s => s != "")) : Ui.Sub(P), t.Font, new Rectangle(X0, y, w, T.Fh(20)), t.SubText, F);
            double pos = _seek.Dragging ? _seek.Value : P.Now; TextRenderer.DrawText(g, Ui.Time(pos), t.Small, new Rectangle(X0 - T.Dpi(2), _seek.Top, T.Dpi(48), _seek.Height), t.SubText, TextFormatFlags.VerticalCenter | TextFormatFlags.Left); if (P.T.Dur > 0) TextRenderer.DrawText(g, Ui.Time(P.T.Dur), t.Small, new Rectangle(_seek.Right - T.Dpi(2), _seek.Top, T.Dpi(48), _seek.Height), t.SubText, TextFormatFlags.VerticalCenter | TextFormatFlags.Right);
        }
        string SleepText() => D.S.SleepAt > Mono.Now ? I18n.F("{0}분 뒤 멈춤", (int)Math.Ceiling((D.S.SleepAt - Mono.Now) / 60e9)) : null;
        static string Why(Dev d) => d.Peer?.LastError == "unknown" ? "상대 기기가 이 PC 를 잊었습니다 — 다시 연결해 주세요" : d.Peer?.LastError == "version" ? "두 기기의 Midias 버전이 달라 연결할 수 없습니다" : "꺼져 있거나 다른 네트워크에 있습니다";
    }
}
