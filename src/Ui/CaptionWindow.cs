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
        Theme theme;
        public Theme Resolve(Track song)
        {
            string mood = LyricMood.Of(song);
            if (mood == "") { Dispose(); return T.Cur; }
            if (theme != null && last == mood) return theme;
            Dispose();
            last = mood;
            theme = T.Cur.Clone();
            theme.Accent = Theme.C(LyricMood.Ink(mood, theme.Dark));
            theme.Window = theme.Surface = Kit.Mix(T.Cur.Window, theme.Accent, .07);
            string[] faces = mood == "game" ? new[] { "Consolas", "D2Coding" } :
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
                if (lyrics != null && !lyrics.Synced && !ModifierKeys.HasFlag(Keys.Control))
                    line = Math.Max(0, Math.Min(lyrics.Lines.Count - 1, line - Math.Sign(e.Delta)));
                else if (mode == 0 || mode == 2) { zoom = Math.Max(0, Math.Min(2, zoom + Math.Sign(e.Delta))); Kit.Set(Pref + "zoom", zoom); }
                Invalidate();
            };
            KeyDown += (s,e) => { if (e.KeyCode == Keys.Escape) Close(); };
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
            if (mode == 0 || mode == 2)
            {
                m.Items.Add(new ToolStripMenuItem(I18n.T("곡에 맞춰 가사 꾸미기"), null, (s,e) => { Kit.Set("lyrics.mood", !LyricMood.Enabled); Invalidate(); }) { Checked = LyricMood.Enabled });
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
            if (mode == 1 || mode == 3)
            {
                var stamp = track == null ? "" : track.T.Title + "|" + track.T.Artist + "|" + track.Playing + "|" + (int)track.Now + "|" + (int)track.T.Dur;
                if (stamp != key) { key = stamp; Invalidate(); }
                return;
            }
            string identity = track == null ? "" : dev.Id + "|" + track.Sid + "|" + track.T.Title + "|" + track.T.Artist + "|" + track.T.Album + "|" + Math.Round(track.T.Dur);
            var colors = style.Resolve(track?.T);
            if (BackColor != colors.Surface) { BackColor = colors.Surface; Invalidate(); }
            if (key != identity)
            {
                key = identity; line = -1; lyrics = null; int n = ++request;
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
                int i = Math.Max(0, lyrics.At(LyricView.Pos(dev, track)));
                if (i != line) { line = i; Invalidate(); }
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; var t = mode == 0 || mode == 2 ? style.Resolve(track?.T) : T.Cur;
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
                int i = line + j - (rows == 5 ? 2 : 0);
                if (i < 0 || i >= lyrics.Lines.Count) continue;
                Font font = i != line ? t.Font : zoom == 0 ? t.Bold : zoom == 1 ? t.Header : t.Huge;
                var body = lyrics.Lines[i].Value;
                var bounds = new Rectangle(T.Dpi(16), T.Dpi(5) + j * h, Width - T.Dpi(32), h);
                const TextFormatFlags flags = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                    TextFormatFlags.NoPrefix | TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis;
                if (TextRenderer.MeasureText(g, body, font, new Size(bounds.Width, int.MaxValue), flags).Height > h)
                    font = t.Font;
                TextRenderer.DrawText(g, body, font, bounds, i == line ? t.Accent : t.SubText, flags);
            }
        }
    }
}
