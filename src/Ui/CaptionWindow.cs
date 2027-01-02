using System;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using NowKit;
using NowKit.UI;

namespace Midias
{
    internal sealed class CaptionStyle : IDisposable
    {
        string last;
        public string Mood => theme == null ? "" : last;
        Theme source;
        string songKey, pref, lastChoice;
        static readonly string[] Labels = { "AUTO", "MEME / IMPACT", "MEME / PIXEL", "MEME / MONO", "CINEMA", "ARCADE", "ACOUSTIC", "AMPLIFY", "JAZZ", "POP", "MIDNIGHT", "P3 / LUNAR", "P4 / SIGNAL", "P5 / CUTOUT", "OFF" };
        public static void Menu(ContextMenuStrip m, Track song, Action refresh)
        {
            if (song == null) return;
            var key = LyricMood.Pref(song);
            var choice = Kit.Get(key, "auto");
            var sub = new ToolStripMenuItem(I18n.T("이 곡의 디자인"));
            for (int i = 0; i < Labels.Length; i++)
            {
                var value = LyricMood.Styles[i];
                var label = Labels[i];
                if (i == 0) label += "  ·  " + Labels[Array.IndexOf(LyricMood.Styles, LyricMood.Auto(song))];
                sub.DropDownItems.Add(new ToolStripMenuItem(label, null, (s,e) =>
                {
                    Kit.Set(key, value);
                    if (value != "off") Kit.Set("lyrics.mood", true);
                    refresh();
                }) { Checked = choice == value });
            }
            m.Items.Add(sub);
        }
        public void Stage(Graphics g, Rectangle r, int line)
        {
            if (theme == null || r.Width < 2 || r.Height < 2) return;
            var a = theme.Accent;
            int u = Math.Max(2,T.Dpi(4));
            using (var fill = new System.Drawing.Drawing2D.LinearGradientBrush(r, theme.Window,
                Kit.Mix(theme.Window, a, last == "mono" ? .02 : .16), last == "energy" ? 26f : 110f))
                g.FillRectangle(fill, r);
            using (var b = new SolidBrush(a))
            using (var pen = new Pen(Kit.Mix(theme.Window,a,.45f), Math.Max(1,u/3)))
            {
                if (last == "p3")
                {
                    int x = r.Width - 12*u, y = 10*u;
                    for (int i = 1; i <= 6; i++) g.DrawEllipse(pen,x-i*4*u,y-i*4*u,i*8*u,i*8*u);
                    g.FillEllipse(b,x-6*u,y-6*u,12*u,12*u);
                    b.Color = theme.Window;
                    g.FillEllipse(b,x-4*u,y-7*u,11*u,11*u);
                    b.Color = a;
                    for (int i=0; i<28; i++) g.FillEllipse(b,u*2+i*2*u,r.Height-u*4+(int)(u*Math.Sin(i*.4)),u,u);
                }
                else if (last == "p4")
                {
                    Color[] signal = { Color.FromArgb(255,210,0), Color.FromArgb(250,75,50), Color.FromArgb(102,48,169), Color.FromArgb(14,174,192), Color.FromArgb(255,213,0) };
                    for (int i=0;i<signal.Length;i++)
                    {
                        b.Color = signal[i];
                        g.FillRectangle(b,0,i*u,r.Width,u);
                        g.FillRectangle(b,r.Width-(i+1)*u,0,u,r.Height);
                    }
                    for(int x=u;x<r.Width;x+=3*u) g.FillRectangle(b,x,r.Height-2*u,2*u,u);
                }
                else if (last == "p5")
                {
                    b.Color = Color.FromArgb(229,9,46);
                    g.FillPolygon(b,new[] {new Point(0,0),new Point(r.Width*2/3,0),new Point(8*u,5*u),new Point(0,r.Height/2)});
                    g.FillPolygon(b,new[] {new Point(r.Width,r.Height),new Point(r.Width/3,r.Height),new Point(r.Width-6*u,r.Height-4*u),new Point(r.Width,r.Height/2)});
                    b.Color = theme.Dark ? Color.White : Color.Black;
                    for(int i=0;i<4;i++) g.FillPolygon(b,new[] {new Point(r.Width-18*u+i*4*u,0),new Point(r.Width-15*u+i*4*u,0),new Point(r.Width-21*u+i*4*u,4*u)});
                }
                else if (last == "cinema" || last == "jazz")
                {
                    g.DrawRectangle(pen, u*2, u*2, r.Width-u*4, r.Height-u*4);
                    for (int x=4*u; x<r.Width-3*u; x+=u*4)
                        if (last == "cinema") { g.FillRectangle(b,x,u/2,u*2,u); g.FillRectangle(b,x,r.Height-2*u,u*2,u); }
                }
                else if (last == "pixel" || last == "game")
                {
                    for (int x=2*u; x<r.Width-2*u; x+=3*u)
                    {
                        b.Color = last == "pixel" ? new[] { Color.HotPink, Color.Gold, Color.Turquoise, Color.MediumPurple }[(x/(3*u))%4] : a;
                        g.FillRectangle(b,x,u,u*2,u); g.FillRectangle(b,x,r.Height-2*u,u*2,u);
                    }
                }
                else if (last == "energy" || last == "meme" || last == "mono")
                {
                    g.FillRectangle(b,0,0,r.Width,u);
                    g.FillRectangle(b,0,r.Height-u,r.Width,u);
                    for (int y=3*u; y<r.Height-3*u; y+=4*u) g.DrawLine(pen,0,y+u*2,u*2,y);
                }
                else
                {
                    for (int i=0;i<5;i++)
                        g.DrawEllipse(pen,r.Width-r.Height/2+i*u,-r.Height/2+i*u,r.Height,r.Height);
                }
            }
        }
        public void Band(Graphics g, Rectangle r, int line, string body)
        {
            if (theme == null) return;
            int u = Math.Max(2,T.Dpi(4));
            var a = theme.Accent;
            if (last == "pixel" || last == "pop")
                a = new[] { a, theme.Dark ? Color.Turquoise : Color.Teal, theme.Dark ? Color.Gold : Color.Maroon }[Math.Max(0,line)%3];
            string text = (body ?? "").TrimEnd();
            bool punch = text.EndsWith("!") || text.EndsWith("！") || text.EndsWith("?");
            if (punch && last != "mono") a = Kit.Mix(a,theme.Dark ? Color.Gold : Color.Maroon,.5);
            using (var fill = new SolidBrush(Kit.Mix(theme.Window,a,punch ? .29 : .16)))
            using (var edge = new SolidBrush(a))
            {
                if (last == "p5")
                {
                    fill.Color = theme.Dark ? Color.FromArgb(88,0,19) : Color.FromArgb(255,217,221);
                    g.FillPolygon(fill,new[] { new Point(r.Left,r.Top+u), new Point(r.Right,r.Top), new Point(r.Right-2*u,r.Bottom-u), new Point(r.Left+u,r.Bottom) });
                    return;
                }
                if (last == "p4")
                {
                    fill.Color = theme.Dark ? Color.FromArgb(74,49,4) : Color.FromArgb(255,211,24);
                    g.FillRectangle(fill,r);
                    g.FillEllipse(edge,r.Left-u,r.Top+r.Height/2-u,2*u,2*u);
                    return;
                }
                g.FillRectangle(fill,r);
                if (last == "game" || last == "energy" || last == "pixel")
                {
                    int count = Math.Min(Math.Min(32, r.Width/(u*3)),Math.Max(1,text.Length));
                    for (int j=0; j<count; j++)
                        g.FillRectangle(edge,r.Left+u*2+j*u*3,r.Bottom-2,u*2,2);
                }
                if (last == "cinema" || last == "soft" || last == "jazz")
                    g.FillRectangle(edge,r.Left+r.Width/3,r.Bottom-2,r.Width/3,2);
                else
                {
                    g.FillRectangle(edge,r.Left,r.Top,u,r.Height);
                    g.FillRectangle(edge,r.Right-u,r.Top,u,r.Height);
                }
            }
        }
        public TextFormatFlags Align => Mood == "p5" || Mood == "game" || Mood == "energy" || Mood == "jazz" ? TextFormatFlags.Left : TextFormatFlags.HorizontalCenter;
        public bool Special => Mood == "meme" || Mood == "pixel" || Mood == "mono" ||
            Mood == "p3" || Mood == "p4" || Mood == "p5";
        public Font Lead(Theme t, string body) => !Special ? t.Font : body.Length <= 12 ? t.Huge : t.Header;
        Theme theme;
        public Theme Resolve(Track song)
        {
            if (!LyricMood.Enabled || song == null) { Dispose(); return T.Cur; }
            string key = song.Title + "|" + song.Artist + "|" + song.Album + "|" + song.Dur;
            if (key != songKey) { pref = LyricMood.Pref(song); songKey = key; last = null; }
            string choice = Kit.Get(pref, "auto");
            if (theme != null && last != null && source == T.Cur && choice == lastChoice) return theme;
            lastChoice = choice;
            string mood = LyricMood.Of(song);
            if (mood == "") { Dispose(); return T.Cur; }
            source = T.Cur;
            Dispose();
            last = mood;
            theme = T.Cur.Clone();
            theme.Accent = Theme.C(LyricMood.Ink(mood, theme.Dark));
            theme.AccentHover = Kit.Mix(theme.Accent, theme.Dark ? Color.White : Color.Black, .18);
            int bg = mood == "p3" ? 0x031A48 : mood == "p4" ? 0x251834 : mood == "p5" ? 0x0A080C : mood == "cinema" ? 0x20170E : mood == "meme" ? 0x281439 : mood == "pixel" ? 0x211647 :
                mood == "game" ? 0x05232D : mood == "soft" ? 0x202039 : mood == "jazz" ? 0x331815 :
                mood == "pop" ? 0x35152E : mood == "energy" ? 0x290B19 : mood == "mono" ? 0x080808 : 0x0C1C38;
            theme.Window = theme.Surface = theme.Dark ? Theme.C(bg) : Kit.Mix(Color.White, theme.Accent, .09);
            if (Special) theme.FontSize += mood == "meme" || mood == "mono" ? 3 : 1;
            string[] faces = mood == "p3" ? new[] { "Segoe UI Light", "Malgun Gothic" } :
                mood == "p4" ? new[] { "Trebuchet MS", "Arial Rounded MT Bold" } :
                mood == "p5" ? new[] { "Arial Black", "Impact" } :
                mood == "meme" ? new[] { "Impact", "Arial Black" } :
                mood == "mono" ? new[] { "Arial Black", "Segoe UI Black" } :
                mood == "pop" ? new[] { "Trebuchet MS", "Malgun Gothic" } :
                mood == "night" ? new[] { "Segoe UI Semibold", "Malgun Gothic" } :
                mood == "pixel" ? new[] { "Lucida Console", "Consolas" } :
                mood == "game" ? new[] { "Consolas", "D2Coding" } :
                mood == "energy" ? new[] { "Arial", "Malgun Gothic" } :
                new[] { "Batang", "바탕", "Georgia" };
            theme.FontName = faces.FirstOrDefault(f => Theme.InstalledFamilies.Contains(f)) ?? T.Cur.FontName;
            theme.LyricFace = true;
            return theme;
        }
        public void Dispose() { theme?.ReleaseLyricFonts(); theme = null; }
    }

    public sealed class CaptionWindow : Form
    {
        public static readonly string[] Modes = { "가사만 보기", "최소 정보", "데스크톱 자막", "컨트롤러" };
        static CaptionWindow active;
        public static void End() { active?.Close(); }
        public static void Restyle()
        {
            if (active == null) return;
            var old = active;
            Open(old.mode, old.device, old.session);
        }
        public static void Open(int mode, string device = null, string session = null)
        {
            End();
            active = new CaptionWindow(mode, device, session);
            active.Show();
        }
        public static void AddModes(ToolStripItemCollection items, string device = null, string session = null)
        {
            var sub = new ToolStripMenuItem(I18n.T("가사와 컨트롤러"));
            for (int i = 0; i < Modes.Length; i++)
            {
                int m = i;
                sub.DropDownItems.Add(new ToolStripMenuItem(I18n.T(Modes[i]), null, (s,e) => Open(m, device, session)) { Checked = active?.mode == i });
            }
            if (active != null) sub.DropDownItems.Add(I18n.T("보기 닫기"), null, (s,e) => End());
            items.Add(sub);
        }

        readonly CaptionStyle style = new CaptionStyle();
        readonly int mode;
        readonly string device, session;
        readonly Timer clock = new Timer { Interval = 180 };
        readonly IconBtn prev = new IconBtn(Ui.Prev, "이전 곡", 48), next = new IconBtn(Ui.Next, "다음 곡", 48),
            play = new IconBtn(Ui.Play, "재생", 56, true);
        readonly SeekBar seek = new SeekBar("재생 위치");
        Dev dev;
        Play track;
        Lyric lyrics;
        string key;
        int line = -1, request, zoom, rows;
        int browse = -1, wheelDelta;
        DateTime resumeAt;
        bool searchFailed, loading, dragging, locked;
        Point start;
        string Pref => "caption." + mode + ".";
        protected override bool ShowWithoutActivation => true;

        CaptionWindow(int view, string id, string sid)
        {
            mode = view; device = id; session = sid;
            Text = "Midias · " + I18n.T(Modes[mode]);
            FormBorderStyle = FormBorderStyle.None; StartPosition = FormStartPosition.Manual;
            DoubleBuffered = true; AutoScaleMode = AutoScaleMode.None; TopMost = true;
            ShowInTaskbar = false; KeyPreview = true; BackColor = T.Cur.Surface;
            zoom = Math.Max(0, Math.Min(2, (int)Kit.GetNum(Pref + "zoom", 1)));
            rows = mode == 0 ? 5 : mode == 2 ? 2 : 1;
            var area = Screen.PrimaryScreen.WorkingArea;
            Size = new Size(Math.Min(area.Width, T.Dpi(new[] { 600, 370, 820, 430 }[mode])),
                Math.Min(area.Height, T.Dpi(new[] { 310, 84, 144, 192 }[mode])));
            Opacity = mode == 2 ? Math.Max(.4, Math.Min(1, Kit.GetNum(Pref + "alpha", .88))) : 1;
            int x = area.Left + (area.Width - Width) / 2, y = area.Bottom - Height - T.Dpi(44);
            Location = new Point((int)Kit.GetNum(Pref + "x", x), (int)Kit.GetNum(Pref + "y", y));
            if (!Screen.AllScreens.Any(s => s.WorkingArea.Contains(new Point(Left + Width / 2, Top + Height / 2)))) Location = new Point(x,y);
            if (mode == 3)
            {
                Controls.AddRange(new Control[] { prev, play, next, seek });
                play.Location = new Point((Width - play.Width) / 2, T.Dpi(83));
                prev.Location = new Point(play.Left - prev.Width - T.Dpi(28), play.Top + T.Dpi(4));
                next.Location = new Point(play.Right + T.Dpi(28), prev.Top);
                seek.SetBounds(T.Dpi(24), T.Dpi(151), Width - T.Dpi(48), T.Dpi(25));
                prev.Click += (s,e) => Send("prev"); next.Click += (s,e) => Send("next");
                play.Click += (s,e) => Send(track?.Playing == true ? "pause" : "play");
                seek.Commit += v => Send("seek", v);
            }
            MouseDown += (s,e) => {
                if (e.Button == MouseButtons.Right) { Options(e.Location); return; }
                if (e.Button == MouseButtons.Left && !locked) { dragging = true; start = e.Location; Capture = true; }
            };
            MouseMove += (s,e) => { if (dragging) Location = new Point(Left + e.X - start.X, Top + e.Y - start.Y); };
            MouseUp += (s,e) => { if (!dragging) return; dragging = false; Capture = false; Kit.Set(Pref + "x", Left); Kit.Set(Pref + "y", Top); };
            MouseCaptureChanged += (s,e) => { if (!Capture) dragging = false; };
            MouseWheel += (s,e) => {
                if (mode != 0 && mode != 2) return;
                if (ModifierKeys.HasFlag(Keys.Control))
                {
                    zoom = Math.Max(0, Math.Min(2, zoom + Math.Sign(e.Delta)));
                    Kit.Set(Pref + "zoom", zoom);
                }
                else if (lyrics != null && lyrics.Lines.Count > 0)
                {
                    wheelDelta += e.Delta;
                    int steps = wheelDelta / 120;
                    wheelDelta %= 120;
                    if (steps == 0) return;
                    int target = Math.Max(0, Math.Min(lyrics.Lines.Count-1, (browse >= 0 ? browse : line) - steps));
                    if (lyrics.Synced) { browse = target; resumeAt = DateTime.UtcNow.AddSeconds(7); }
                    else line = target;
                }
                Invalidate();
            };
            KeyDown += (s,e) => {
                if (e.KeyCode == Keys.Escape) Close();
                else if (e.KeyCode == Keys.Home) { browse = -1; wheelDelta = 0; if (lyrics?.Synced == false) line = 0; Invalidate(); }
            };
            clock.Tick += (s,e) => RefreshState();
            FormClosed += (s,e) => { ++request; clock.Dispose(); style.Dispose(); if (active == this) active = null; };
            Shown += (s,e) => { clock.Start(); RefreshState(); };
        }

        void Send(string command, object value = null)
        {
            if (dev != null && track != null && track.Can.Contains(command)) MainForm.Do(dev, track.Sid, command, value);
        }

        void Options(Point p)
        {
            var m = new ContextMenuStrip { Renderer = new TMenuRenderer(), Font = T.Cur.Font };
            AddModes(m.Items, device, session);
            m.Items.Add(new ToolStripMenuItem(I18n.T("위치 고정"), null, (s,e) => locked = !locked) { Checked = locked });
            CaptionStyle.Menu(m, track?.T, RefreshState);
            m.Items.Add(new ToolStripMenuItem(I18n.T("곡에 맞춰 가사 꾸미기"), null, (s,e) => { Kit.Set("lyrics.mood", !LyricMood.Enabled); RefreshState(); }) { Checked = LyricMood.Enabled });
            if (mode == 0 || mode == 2)
            {
                m.Items.Add(I18n.T("한 줄 보기 전환"), null, (s,e) => { rows = rows == 1 ? (mode == 0 ? 5 : 2) : 1; Invalidate(); });
                if (track != null) LyricsForm.AddSearch(m, track.T.Copy());
                m.Items.Add(I18n.T("가사 다시 찾기"), null, (s,e) => { key = null; RefreshState(); });
                if (mode == 2)
                    foreach (int percent in new[] { 60, 80, 100 })
                        m.Items.Add(new ToolStripMenuItem(I18n.T("불투명도") + " " + percent + "%", null,
                            (s,e) => { Opacity = percent / 100.0; Kit.Set(Pref + "alpha", Opacity); }) { Checked = Math.Abs(Opacity * 100 - percent) < 1 });
            }
            m.Items.Add(I18n.T("닫기"), null, (s,e) => Close());
            // Complete WinForms click and close dispatch before disposing the menu.
            var ui = System.Threading.SynchronizationContext.Current ?? new WindowsFormsSynchronizationContext();
            m.Closed += (s,e) => ui.Post(_ => { if (!m.IsDisposed) m.Dispose(); }, null);
            m.Show(this, p);
        }

        async void RefreshState()
        {
            dev = device == null ? MainForm.Target() : Hub.Find(device);
            track = dev?.Online != true ? null : session == null ? dev.S.Main : dev.S.Plays.FirstOrDefault(p => p.Sid == session);
            if (mode == 3)
            {
                string action = track?.Playing == true ? "pause" : "play";
                play.Set(action == "pause" ? Ui.Pause : Ui.Play, false, track?.Can.Contains(action) == true, action == "pause" ? "일시 정지" : "재생");
                prev.Set(Ui.Prev, false, track?.Can.Contains("prev") == true);
                next.Set(Ui.Next, false, track?.Can.Contains("next") == true);
                seek.Can = track?.Can.Contains("seek") == true && track.T.Dur > 0;
                seek.Max = Math.Max(1, track?.T.Dur ?? 0); seek.Value = track?.Now ?? 0;
            }
            var colors = style.Resolve(track?.T);
            if (mode == 3 && play.CaptionTheme != colors)
            {
                prev.CaptionTheme = next.CaptionTheme = play.CaptionTheme = seek.CaptionTheme = colors;
                Invalidate(true);
            }
            if (BackColor != colors.Surface) { BackColor = colors.Surface; Invalidate(); }
            if (mode == 1 || mode == 3)
            {
                var stamp = track == null ? "" : track.T.Title + "|" + track.T.Artist + "|" + track.Playing + "|" + (int)track.Now + "|" + (int)track.T.Dur;
                if (stamp != key) { key = stamp; Invalidate(); }
                return;
            }
            string identity = track == null ? "" : dev.Id + "|" + track.Sid + "|" + track.T.Title + "|" + track.T.Artist + "|" + track.T.Album + "|" + Math.Round(track.T.Dur);
            if (key != identity)
            {
                key = identity; browse = -1; wheelDelta = 0; line = -1; lyrics = null; int n = ++request;
                loading = track != null; Invalidate();
                if (track == null) return;
                Track song = track.T.Copy();
                string file = track.Sid == "musiconnect" ? Hub.Jam?.Files?.Heard(Hub.Jam.PlayIndex, out _, out _)?.Path : null;
                await Task.Delay(450);
                if (n != request) return;
                bool failed = false; Lyric result = null;
                try { result = await Task.Run(() => Lyrics.Get(song, file, true)); } catch (Exception ex) { failed = true; Kit.Log(ex.GetType().Name); }
                if (n != request || IsDisposed) return;
                searchFailed = failed; lyrics = result; loading = false; line = 0; Invalidate();
            }
            if (lyrics?.Synced == true && track != null)
            {
                if (browse >= 0 && DateTime.UtcNow >= resumeAt) { browse = -1; Invalidate(); }
                int i = Math.Max(0, lyrics.At(LyricView.Pos(dev, track)));
                if (i != line) { line = i; Invalidate(); }
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; var t = style.Resolve(track?.T); style.Stage(g, ClientRectangle, line);
            using (var pen = new Pen(t.Border)) g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
            void Label(string text, Font font, Color color, int y, int h) =>
                TextRenderer.DrawText(g, text, font, new Rectangle(T.Dpi(12),y,Width-T.Dpi(24),h), color,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
            if (mode == 1 || mode == 3)
            {
                Label(track?.T.Title ?? I18n.T("재생 중인 음악 없음"), t.TitleFont, t.Text, T.Dpi(9), T.Dpi(33));
                if (track != null) Label((track.Playing ? "▶  " : "Ⅱ  ") + track.T.Artist + "   ·   " + Ui.Time(track.Now) + " / " + Ui.Time(track.T.Dur), t.Font, t.SubText, T.Dpi(42), T.Dpi(28));
                return;
            }
            if (lyrics == null)
            {
                Label(I18n.T(track == null ? "재생 중인 음악 없음" : loading ? "가사를 찾는 중…" : searchFailed ? "가사 검색에 실패했습니다. 오른쪽 클릭으로 다시 시도하세요." : "이 곡의 가사를 찾지 못했습니다."), t.Font, t.SubText, 0, Height);
                return;
            }
            int h = (Height - T.Dpi(10)) / rows;
            for (int j = 0; j < rows; j++)
            {
                int i = (browse >= 0 ? browse : line) + j - (rows == 5 ? 2 : 0);
                if (i < 0 || i >= lyrics.Lines.Count) continue;
                Font font = style.Special && i != line ? t.Font : zoom == 0 ? t.Font : zoom == 1 ? t.Header : t.Huge;
                var body = lyrics.Lines[i].Value;
                var bounds = new Rectangle(T.Dpi(16), T.Dpi(5) + j * h, Width - T.Dpi(32), h);
                if (style.Mood != "")
                {
                    bounds.Inflate(-T.Dpi(8), -T.Dpi(3));
                    if (style.Mood == "p3") bounds.Inflate(-Math.Min(T.Dpi(58),bounds.Width/5),0);
                    if (i == line) style.Band(g, Rectangle.Inflate(bounds, T.Dpi(8), 0), line, body);
                }
                TextFormatFlags flags = style.Align | TextFormatFlags.VerticalCenter |
                    TextFormatFlags.NoPrefix | TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis;
                if (i == line && zoom == 1 && style.Special && body.Length <= 12) font = t.Huge;
                if (style.Special && TextRenderer.MeasureText(g, body, font, new Size(bounds.Width, int.MaxValue), flags).Height > h)
                    font = t.Font;
                TextRenderer.DrawText(g, body, font, bounds, i == line ? t.Accent : t.SubText, flags);
            }
        }
    }
}
