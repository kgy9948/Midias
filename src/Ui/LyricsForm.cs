// 가사 창: 지금 들리는 줄을 제때 크게 보여 주고, 어긋나면 아래 단추로 곡마다 · 듣는 장치마다 맞춤
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using Midias.Audio;
using NowKit;
using NowKit.UI;

namespace Midias
{
    /// <summary>가사가 볼 위치 = 앱이 말하는 위치 − 듣는 장치의 지연 − 이 곡의 보정 (창과 명령줄이 같이 씀)</summary>
    public static class LyricView
    {
        /// <summary>소리를 실제로 내는 쪽: 다른 기기의 MusiConnect 에 참여 중이면 이 PC</summary>
        public static Dev Ear(Dev d) => Hub.Guest != null && !Hub.Guest.Own && d.Id == Hub.Guest.Host.Id ? Hub.Find("this") : d;
        public static int OutMs(Dev d)
        {
            var e = Ear(d); double fixedMs = e.Me ? (Hub.Guest != null && !Hub.Guest.Own ? Hub.Guest.OffsetMs : Hub.Jam?.Speaker != null ? Hub.Jam.Me.OffsetMs : 0) : 0;
            return fixedMs != 0 ? 0 : LyricSync.Out(e.Id, e.Kind, e.S.Out);    // MusiConnect 가 이미 장치 지연을 맞추고 있으면 두 번 빼지 않음
        }
        public static double Pos(Dev d, Play p) => Math.Max(0, p.Now - (OutMs(d) + LyricSync.Song(p.T)) / 1000.0 * p.Rate);
        public static string Say(int ms) => ms == 0 ? I18n.T("그대로") : I18n.F(ms > 0 ? "{0}초 늦게" : "{0}초 빠르게", (Math.Abs(ms) / 1000.0).ToString("0.0#"));
    }

    public sealed class LyricsForm : ThemedForm
    {
        static LyricsForm _i; public static void Open(Form owner, string dev, string sid) { if (_i != null && !_i.IsDisposed) _i.Close(); _i = new LyricsForm(dev, sid); _i.Show(owner); }
        readonly string _dev, _sid; string _key; volatile string _want; double _loadDur, _dur; Lyric _l; bool _busy; readonly Timer _t = new Timer { Interval = 100 }; readonly Canvas _c, _bar; float _y; int _at = -2, _seen = -2; readonly List<KeyValuePair<Rectangle, int>> _hit = new List<KeyValuePair<Rectangle, int>>(); string _barKey; int[] _hs; Lyric _hsOf; int _hsW;
        readonly IconBtn _less = new IconBtn("\uE738", "가사를 0.1초 빠르게", 38), _more = new IconBtn("\uE710", "가사를 0.1초 늦게", 38), _menu = new IconBtn("\uE712", "가사 더 보기", 38);
        static readonly string Trace = Mono.Env("MIDIAS_TEST_LYRLOG");       // 시험: 줄이 화면에 그려진 때
        sealed class Canvas : Control { public Action<Graphics> Draw; public Canvas() { SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true); } protected override void OnPaint(PaintEventArgs e) => Draw(e.Graphics); }
        static bool ForOut { get => Kit.Get("lyrics.scope") == "out"; set => Kit.Set("lyrics.scope", value ? "out" : "song"); }

        LyricsForm(string dev, string sid)
        {
            T.DpiScale = T.FormScale(this); _dev = dev; _sid = sid; Text = I18n.T("가사"); try { Icon = Icon.ExtractAssociatedIcon(Kit.ExePath); } catch { }
            ClientSize = new Size(T.Dpi(460), T.Dpi(640)); MinimumSize = new Size(T.Dpi(340), T.Dpi(360)); StartPosition = FormStartPosition.CenterParent; ShowInTaskbar = false; KeyPreview = true;
            _c = new Canvas { BackColor = T.Cur.Window, Draw = Draw, Dock = DockStyle.Fill }; _bar = new Canvas { BackColor = T.Cur.Surface, Draw = DrawBar, Dock = DockStyle.Bottom, Height = Math.Max(T.Dpi(62), T.Fh(22) + T.Fh(18) + T.Dpi(20)) };
            _c.MouseWheel += (s, e) => { if (_l != null && !_l.Synced) { _y = Math.Max(0, _y - e.Delta / 2f); _c.Invalidate(); } };
            _c.MouseClick += (s, e) => { if (_l?.Synced != true) return; int k = _hit.FindIndex(h => e.Y >= h.Key.Top && e.Y < h.Key.Bottom); var p = P(out var d); if (k >= 0 && p != null && p.Can.Contains("seek")) MainForm.Do(d, p.Sid, "seek", Math.Max(0, _l.Lines[_hit[k].Value].Key)); };
            _bar.Controls.AddRange(new Control[] { _less, _more, _menu }); _bar.Resize += (s, e) => Place(); Controls.Add(_c); Controls.Add(_bar); Place(); _less.Click += (s, e) => Shift(-LyricSync.Step); _more.Click += (s, e) => Shift(LyricSync.Step); _menu.Click += (s, e) => Menu();
            _t.Tick += (s, e) => { try { Sync(); } catch (Exception ex) { Kit.Log("가사 오류: " + ex.Message); } }; _t.Start(); FormClosed += (s, e) => _t.Dispose(); Sync();
        }
        void Place() { int y = (_bar.Height - _less.Height) / 2, g = T.Dpi(10); _menu.Location = new Point(_bar.Width - g - _menu.Width, y); _more.Location = new Point(_menu.Left - _more.Width - T.Dpi(2), y); _less.Location = new Point(g, y); }
        protected override bool ProcessCmdKey(ref Message m, Keys k)
        {
            if (k == Keys.Escape) { Close(); return true; } bool can = _l?.Synced == true;
            if (can && (k == Keys.Left || k == Keys.OemMinus || k == Keys.Subtract)) { Shift(-LyricSync.Step); return true; } if (can && (k == Keys.Right || k == Keys.Oemplus || k == Keys.Add)) { Shift(LyricSync.Step); return true; } return base.ProcessCmdKey(ref m, k);
        }
        Play P(out Dev d) { d = Hub.Devs().FirstOrDefault(x => x.Id == _dev); return d?.S.Plays.FirstOrDefault(x => x.Sid == _sid) ?? d?.S.Main; }

        // ── 싱크 보정 ──
        void Shift(int ms)
        {
            var p = P(out var d); if (p == null || _l?.Synced != true) return;
            if (ForOut) { var e = LyricView.Ear(d); LyricSync.SetOut(e.Id, e.S.Out, LyricSync.Out(e.Id, e.Kind, e.S.Out) + ms); } else LyricSync.SetSong(p.T, LyricSync.Song(p.T) + ms); _at = -2; Sync();
        }
        void Menu()
        {
            var p = P(out var d); if (p == null) return; var e = LyricView.Ear(d); string on = e.S.Out?.Name ?? e.Name; var m = new ContextMenuStrip(); bool synced = _l?.Synced == true;
            ToolStripMenuItem I(string text, Action a, bool en = true, bool ck = false) { var i = new ToolStripMenuItem(text) { Enabled = en, Checked = ck }; if (a != null) i.Click += (s, x) => a(); return i; }
            m.Items.Add(I(I18n.T("이 곡에만 맞추기"), () => { ForOut = false; Sync(); }, synced, !ForOut)); m.Items.Add(I(I18n.F("‘{0}’ 로 들을 때 모든 곡 맞추기", on), () => { ForOut = true; Sync(); }, synced, ForOut)); m.Items.Add(new ToolStripSeparator());
            m.Items.Add(I(I18n.T("맞춘 값 지우기"), () => { LyricSync.SetSong(p.T, null); LyricSync.SetOut(e.Id, e.S.Out, null); _at = -2; Sync(); }, synced)); m.Items.Add(new ToolStripSeparator());
            var other = I(I18n.T(Lyrics.Online ? "다른 버전의 가사 고르기" : "다른 버전의 가사 고르기 (설정 › 가사에서 인터넷 찾기를 켜 주세요)"), null, Lyrics.Online && _l?.From != "file"); if (other.Enabled) { other.DropDownItems.Add(I(I18n.T("가사를 찾는 중…"), null, false)); bool asked = false; other.DropDownOpening += (s, x) => { if (asked) return; asked = true; Versions(other, p.T.Copy()); }; } m.Items.Add(other);
            m.Items.Add(I(I18n.T("가사 폴더 열기"), () => Kit.Open(Lyrics.Dir))); m.Renderer = new TMenuRenderer(); m.Font = T.Cur.Font; m.Closed += (s, x) => BeginInvoke(new Action(m.Dispose)); m.Show(_menu, new Point(_menu.Width, 0), ToolStripDropDownDirection.AboveLeft);
        }
        async void Versions(ToolStripMenuItem m, Track t)
        {
            List<Lyrics.Version> l = null; try { l = await Task.Run(() => Lyrics.Search(t)); } catch (Exception ex) { Kit.Log("가사 찾기 실패: " + ex.GetType().Name); } if (IsDisposed || m.IsDisposed) return; m.DropDownItems.Clear();
            foreach (var v in (l ?? new List<Lyrics.Version>()).Take(12)) { double off = t.Dur > 0 ? v.Dur - t.Dur : 0; string text = Ui.Time(v.Dur) + (v.Album == "" ? "" : "  ·  " + v.Album) + "  ·  " + (!v.Synced ? I18n.T("시각 없음") : Math.Abs(off) <= Lyrics.Near ? I18n.T("길이가 같음") : I18n.F("{0}초 다름", Math.Round(Math.Abs(off)))); var i = new ToolStripMenuItem(text.Replace("&", "&&")); i.Click += (s, e) => { var x = Lyrics.Keep(t, v); LyricSync.SetSong(t, null); if (_key == t.Key) { _l = x; _at = -2; _barKey = null; _c.Invalidate(); Sync(); } }; m.DropDownItems.Add(i); }
            if (m.DropDownItems.Count == 0) m.DropDownItems.Add(new ToolStripMenuItem(I18n.T(l == null ? "인터넷에서 찾지 못했습니다. 잠시 뒤 다시 해 주세요." : "다른 버전이 없습니다")) { Enabled = false });
        }
        void DrawBar(Graphics g)
        {
            var t = T.Cur; using (var pen = new Pen(t.Border)) g.DrawLine(pen, 0, 0, _bar.Width, 0); var p = P(out var d); if (p == null || _l?.Synced != true) return; var e = LyricView.Ear(d); int song = LyricSync.Song(p.T), dev = LyricView.OutMs(d); string on = e.S.Out?.Name ?? e.Name; const TextFormatFlags F = TextFormatFlags.HorizontalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;
            int x = _less.Right + T.Dpi(6), w = _more.Left - x - T.Dpi(6), h = T.Fh(22) + T.Fh(18), y = (_bar.Height - h) / 2; double off = _l.Off(p.T.Dur);
            TextRenderer.DrawText(g, I18n.T("가사 싱크") + "  " + LyricView.Say(ForOut ? dev : song), t.Bold, new Rectangle(x, y, w, T.Fh(22)), t.Text, F);
            string sub = off != 0 && song == 0 ? I18n.F("음원 길이가 {0}초 다른 버전의 가사입니다", Math.Round(Math.Abs(off))) : ForOut ? I18n.F("‘{0}’ 로 들을 때", on) + (song != 0 ? " · " + I18n.T("이 곡") + " " + LyricView.Say(song) : "") : I18n.T("이 곡에만") + (dev != 0 ? " · " + on + " " + LyricView.Say(dev) : "");
            TextRenderer.DrawText(g, sub, t.Small, new Rectangle(x, y + T.Fh(22), w, T.Fh(18)), t.SubText, F);
        }

        // ── 줄 맞추기 ──
        void Sync()
        {
            var p = P(out var d); if (p == null) return; _dur = p.T.Dur;
            if (p.T.Key != _key) { _key = p.T.Key; _l = null; _y = 0; _at = -2; Load(p); }
            else if (!_busy && Math.Abs(p.T.Dur - _loadDur) > Lyrics.Near && _l?.From != "file") Load(p);           // 곡 길이를 늦게 알려 주는 앱: 그 길이에 맞는 가사로
            string b = _l?.Synced + "|" + LyricSync.Song(p.T) + "|" + LyricView.OutMs(d) + "|" + ForOut + "|" + LyricView.Ear(d).S.Out?.Name + "|" + _l?.Off(p.T.Dur); if (b != _barKey) { bool on = _l?.Synced == true; if (_less.Enabled != on) { _less.Enabled = _more.Enabled = on; } _less.Visible = _more.Visible = on; _barKey = b; _bar.Invalidate(); }
            if (_l?.Synced != true) { _t.Interval = 100; return; }
            double pos = LyricView.Pos(d, p); int a = _l.At(pos, _at); if (a != _at) { _at = a; _c.Invalidate(); if (Trace != null) _c.Update(); }
            _t.Interval = p.Playing && !p.Hold ? (int)Math.Max(10, Math.Min(100, _l.Next(pos) / p.Rate * 1000)) : 100;        // 다음 줄이 시작하는 그때 깨어남
        }
        void Load(Play p)
        {
            string k = _want = p.T.Key; _busy = true; _loadDur = p.T.Dur; var t = p.T.Copy(); string file = p.Sid == "musiconnect" ? Hub.Jam?.Files?.Heard(Hub.Jam.PlayIndex, out _, out _)?.Path : null; _c.Invalidate();
            Task.Run(async () =>
            {
                Lyric l = null; try { l = Lyrics.Local(t, file); if (l == null && Lyrics.Online) { await Task.Delay(700); if (_want != k) return; t.Dur = _dur; l = await Lyrics.Get(t, file); } } catch (Exception ex) { Kit.Log("가사 읽기 실패: " + ex.Message); }
                try { BeginInvoke(new Action(() => { if (_want != k) return; _l = l; _loadDur = t.Dur; _busy = false; _at = -2; _c.Invalidate(); Sync(); })); } catch { }
            });
        }
        void Draw(Graphics g)
        {
            var t = T.Cur; Theme.HQ(g); int pad = T.Dpi(28), w = _c.Width - pad * 2; _hit.Clear(); const TextFormatFlags F = TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix;
            if (_l == null) { TextRenderer.DrawText(g, I18n.T(_busy ? "가사를 찾는 중…" : Lyrics.Online ? "이 곡의 가사를 찾지 못했습니다." : "가사 파일이 없습니다. 설정 › 가사에서 인터넷 찾기를 켤 수 있습니다."), t.Font, new Rectangle(pad, 0, w, _c.Height), t.SubText, F | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter); return; }
            int gap = T.Dpi(12); if (!_l.Synced) { int y = T.Dpi(24) - (int)_y; foreach (var l in _l.Lines) { int h = Math.Max(T.Dpi(12), TextRenderer.MeasureText(g, l.Value, t.Font, new Size(w, 0), F).Height); if (y + h > 0 && y < _c.Height) TextRenderer.DrawText(g, l.Value, t.Font, new Rectangle(pad, y, w, h), t.Text, F); y += h + gap / 2; } return; }
            int High(int i, Font f) => Math.Max(T.Dpi(14), TextRenderer.MeasureText(g, _l.Lines[i].Value == "" ? "♪" : _l.Lines[i].Value, f, new Size(w, 0), F).Height) + gap;
            if (_hs == null || _hsOf != _l || _hsW != w) { _hsOf = _l; _hsW = w; _hs = _l.Lines.Select((x, i) => High(i, t.Font)).ToArray(); } var hs = (int[])_hs.Clone(); if (_at >= 0 && _at < hs.Length) hs[_at] = High(_at, t.CardTitle);
            int a = Math.Max(0, _at), top = _c.Height * 2 / 5 - hs.Take(a).Sum(); for (int i = 0; i < hs.Length; i++) { if (top + hs[i] > 0 && top < _c.Height) { var r = new Rectangle(pad, top, w, hs[i]); TextRenderer.DrawText(g, _l.Lines[i].Value == "" ? "♪" : _l.Lines[i].Value, i == _at ? t.CardTitle : t.Font, r, i == _at ? t.Accent : i < _at ? Kit.Mix(t.SubText, t.Window, .35) : t.SubText, F); _hit.Add(new KeyValuePair<Rectangle, int>(r, i)); } top += hs[i]; }
            if (Trace != null && _seen != _at) { _seen = _at; try { File.AppendAllText(Trace, Mono.True + "\t" + (_at < 0 ? -1 : _l.Lines[_at].Key).ToString(System.Globalization.CultureInfo.InvariantCulture) + "\t" + _key + "\n"); } catch { } }
        }
    }
}
