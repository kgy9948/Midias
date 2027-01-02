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
        readonly TButton findSong = new TButton(I18n.T("곡 수동 검색"), BtnKind.Normal);
        float? browseY;
        float followY, maxY;
        DateTime resumeAt;
        void Follow()
        {
            browseY = null; _y = 0; _c.Invalidate();
        }
        void ScrollLyrics(object sender, MouseEventArgs e)
        {
            if (_l == null || _tap != null || e.Delta == 0) return;
            if (e is HandledMouseEventArgs handled) { if (handled.Handled) return; handled.Handled = true; }
            float delta = e.Delta * T.Dpi(60) / 120f;
            if (_l.Synced)
            {
                browseY = Math.Max(0, Math.Min(maxY, (browseY ?? followY) - delta));
                resumeAt = DateTime.UtcNow.AddSeconds(7);
            }
            else _y = Math.Max(0, Math.Min(maxY, _y - delta));
            _c.Invalidate();
        }
        readonly CaptionStyle style = new CaptionStyle();
        Theme lyricTheme;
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
            _c.MouseWheel += ScrollLyrics; MouseWheel += ScrollLyrics;
            _c.MouseClick += (s, e) => { if (_tap != null) { if (e.Button == MouseButtons.Left) Tap(); return; } if (e.Button == MouseButtons.Right) { LineMenu(e.Location); return; } if (_l?.Synced != true) return; int k = _hit.FindIndex(h => e.Y >= h.Key.Top && e.Y < h.Key.Bottom); var p = P(out var d); if (k >= 0 && p != null && p.Can.Contains("seek")) MainForm.Do(d, p.Sid, "seek", Math.Max(0, _l.Lines[_hit[k].Value].Key)); };
            findSong.Click += (s,e) => Manual();
            _bar.Controls.Add(findSong);
            _bar.Controls.AddRange(new Control[] { _less, _more, _menu, _tapGo, _tapBack, _tapEnd }); _tapGo.Click += (s, e) => TapStart(); _tapBack.Click += (s, e) => TapBack(); _tapEnd.Click += (s, e) => TapEnd(); _bar.Resize += (s, e) => { Place(); TapBar(); }; Controls.Add(_c); Controls.Add(_bar); Place(); _less.Click += (s, e) => Shift(-LyricSync.Step); _more.Click += (s, e) => Shift(LyricSync.Step); _menu.Click += (s, e) => Menu();
            _t.Tick += (s, e) => { try { Sync(); } catch (Exception ex) { Kit.Log("가사 오류: " + ex.Message); } }; _t.Start(); FormClosed += (s, e) => { _t.Dispose(); style.Dispose(); }; Sync();
        }
        void Place() { int y = (_bar.Height - _less.Height) / 2, g = T.Dpi(10); _menu.Location = new Point(_bar.Width - g - _menu.Width, y); _more.Location = new Point(_menu.Left - _more.Width - T.Dpi(2), y); _less.Location = new Point(g, y); }
        protected override bool ProcessCmdKey(ref Message m, Keys k)
        {
            if (_tap != null) { if (k == Keys.Space || k == Keys.Enter) { Tap(); return true; } if (k == Keys.Back) { TapBack(); return true; } if (k == Keys.Escape) { TapEnd(); return true; } }
            if (k == Keys.Home && _tap == null) { Follow(); return true; }
            if (k == Keys.Escape) { Close(); return true; } bool can = _l?.Synced == true;
            if (can && (k == Keys.Left || k == Keys.OemMinus || k == Keys.Subtract)) { Shift(-LyricSync.Step); return true; } if (can && (k == Keys.Right || k == Keys.Oemplus || k == Keys.Add)) { Shift(LyricSync.Step); return true; } return base.ProcessCmdKey(ref m, k);
        }
        Play P(out Dev d) { d = Hub.Devs().FirstOrDefault(x => x.Id == _dev); return d?.S.Plays.FirstOrDefault(x => x.Sid == _sid) ?? d?.S.Main; }

        // ── 가사 자리 맞추기 ── 줄을 골라 '지금 들린다' 고 알려 주거나, 시각이 없는 가사에 들리는 때마다 눌러 시각을 넣음
        const double Slow = 0.2;                                    // 듣고 누르기까지 걸리는 시간
        sealed class TapDraft { public string Key; public List<string> Lines; public List<double> At = new List<double>(); }
        // 넣던 시각은 누를 때마다 적어 둠 (도중에 앱이나 PC 가 꺼져도 이어서 할 수 있게)
        static string DraftPath => Path.Combine(Lyrics.Dir, "_draft.json");
        static void Keep() { try { if (_draft == null || _draft.At.Count == 0) File.Delete(DraftPath); else Store.Write(DraftPath, MiniJson.Write(MiniJson.O("key", _draft.Key, "lines", _draft.Lines.Cast<object>().ToList(), "at", _draft.At.Cast<object>().ToList()))); } catch (Exception ex) { Kit.Log("넣던 시각을 적어 두지 못함: " + ex.Message); } }
        static TapDraft Kept(string key) { if (_draft != null) return _draft.Key == key ? _draft : null; var j = File.Exists(DraftPath) ? Store.Read(DraftPath) : null; if (MiniJson.Str(j, "key") != key) return null; var l = (MiniJson.Arr(MiniJson.Get(j, "lines")) ?? new List<object>()).OfType<string>().ToList(); var at = (MiniJson.Arr(MiniJson.Get(j, "at")) ?? new List<object>()).OfType<double>().ToList(); return at.Count < l.Count ? new TapDraft { Key = key, Lines = l, At = at } : null; }
        TapDraft _tap; static TapDraft _draft;
        readonly TButton _tapGo = new TButton("가사에 시각 넣기", BtnKind.Normal, "\uE916") { Visible = false }, _tapBack = new TButton("한 줄 뒤로") { Visible = false }, _tapEnd = new TButton("그만", BtnKind.Ghost) { Visible = false };
        /// <summary>듣는 장치의 지연만 뺀 위치 (이 곡의 보정은 빼지 않음)</summary>
        static double Heard(Dev d, Play p) => Math.Max(0, p.Now - LyricView.OutMs(d) / 1000.0 * p.Rate);
        /// <summary>at 초에 들리는 줄이 원래 line 초의 줄일 때 이 곡의 보정(ms). 10초 넘게 다르면 null (다른 줄을 고른 것)</summary>
        public static int? OffsetFor(double at, double line, double rate) { double ms = (at - Slow * rate - line) * 1000 / rate; return Math.Abs(ms) > LyricSync.Max ? (int?)null : (int)Math.Round(ms / 10) * 10; }
        void LineMenu(Point at)
        {
            var p = P(out var d); if (p == null || _l?.Synced != true) return; int k = _hit.FindIndex(h => at.Y >= h.Key.Top && at.Y < h.Key.Bottom); if (k < 0) return; double line = _l.Lines[_hit[k].Value].Key; double heard = Heard(d, p); var m = new ContextMenuStrip { Renderer = new TMenuRenderer(), Font = T.Cur.Font };
            var a = new ToolStripMenuItem(I18n.T("이 줄이 지금 들립니다 (싱크 맞추기)")) { Enabled = p.Playing }; a.Click += (s, e) => { var o = OffsetFor(heard, line, p.Rate); if (o == null) { Dialogs.Info(this, "지금 들리는 곳과 10초 넘게 떨어진 줄입니다. 들리는 줄이 맞는지 봐 주세요. 가사가 다른 버전이면 ⋯ 에서 바꿀 수 있습니다."); return; } LyricSync.SetSong(p.T, o); _at = -2; Sync(); }; m.Items.Add(a);
            var b = new ToolStripMenuItem(I18n.T("이 줄부터 듣기")) { Enabled = p.Can.Contains("seek") }; b.Click += (s, e) => MainForm.Do(d, p.Sid, "seek", Math.Max(0, line)); m.Items.Add(b); m.Closed += (s, e) => BeginInvoke(new Action(m.Dispose)); m.Show(_c, at);
        }
        void TapStart()
        {
            var p = P(out var d); if (p == null || _l == null) return; var ls = _l.Lines.Select(x => x.Value.Trim()).Where(x => x != "").ToList(); if (ls.Count == 0) return; var kept = Kept(p.T.Key); _draft = _tap = kept != null && kept.Lines.SequenceEqual(ls) ? kept : new TapDraft { Key = p.T.Key, Lines = ls };
            if (_tap.At.Count == 0) { if (p.Can.Contains("seek")) MainForm.Do(d, p.Sid, "seek", 0.0); if (!p.Playing) MainForm.Do(d, p.Sid, "play"); } _barKey = null; TapBar(); _c.Invalidate(); _c.Focus();
        }
        void Tap()
        {
            var p = P(out var d); if (p == null || _tap == null || p.T.Key != _tap.Key) return; double at = Math.Max(0, Heard(d, p) - Slow * p.Rate); if (_tap.At.Count > 0 && at < _tap.At[_tap.At.Count - 1]) at = _tap.At[_tap.At.Count - 1]; _tap.At.Add(Math.Round(at, 2));
            if (_tap.At.Count >= _tap.Lines.Count) { try { _l = Lyrics.SaveMine(p.T, _tap.Lines, _tap.At); LyricSync.SetSong(p.T, null); } catch (Exception ex) { Kit.Log("가사 시각 저장 실패: " + ex.Message); Dialogs.Error(this, "가사 폴더에 저장하지 못했습니다."); _tap.At.RemoveAt(_tap.At.Count - 1); return; } _tap = _draft = null; _at = -2; _barKey = null; TapBar(); Sync(); }
            Keep(); _c.Invalidate();
        }
        /// <summary>마지막 줄을 지우고 조금 앞에서 다시 들려줌</summary>
        void TapBack() { if (_tap == null || _tap.At.Count == 0) return; double t = _tap.At[_tap.At.Count - 1]; _tap.At.RemoveAt(_tap.At.Count - 1); Keep(); var p = P(out var d); if (p != null && p.Can.Contains("seek")) MainForm.Do(d, p.Sid, "seek", Math.Max(0, t - 3)); _c.Invalidate(); _c.Focus(); }
        void TapEnd() { _tap = null; _barKey = null; TapBar(); _c.Invalidate(); Sync(); }      // 넣던 시각은 남아 이어서 할 수 있음
        void TapBar()
        {
            bool tap = _tap != null, plain = !tap && _l != null && !_l.Synced; _tapGo.Visible = plain; _tapBack.Visible = _tapEnd.Visible = tap; int x = T.Dpi(12); foreach (var b in new Control[] { _tapGo, _tapBack, _tapEnd }) if (b.Visible) { b.Location = new Point(x, (_bar.Height - b.Height) / 2); x = b.Right + T.Dpi(8); }
        }
        void DrawTap(Graphics g)
        {
            var t = T.Cur; int pad = T.Dpi(28), w = _c.Width - pad * 2, n = _tap.At.Count; const TextFormatFlags F = TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix; string how = I18n.T("이 줄이 들리기 시작할 때 Space 나 클릭") + "   " + (n + 1) + " / " + _tap.Lines.Count; TextRenderer.DrawText(g, how, t.Small, new Rectangle(pad, T.Dpi(14), w, T.Fh(18) * 2), t.SubText, F);
            int mid = _c.Height * 2 / 5, y = mid; for (int i = n; i < _tap.Lines.Count && y < _c.Height; i++) { var f = i == n ? t.CardTitle : t.Font; int h = TextRenderer.MeasureText(g, _tap.Lines[i], f, new Size(w, 0), F).Height; TextRenderer.DrawText(g, _tap.Lines[i], f, new Rectangle(pad, y, w, h), i == n ? t.Accent : t.SubText, F); y += h + T.Dpi(12); }
            y = mid; for (int i = n - 1; i >= 0 && y > T.Dpi(60); i--) { int tw = T.Dpi(54), h = TextRenderer.MeasureText(g, _tap.Lines[i], t.Font, new Size(w - tw, 0), F).Height; y -= h + T.Dpi(12); if (y < T.Dpi(50)) break; TextRenderer.DrawText(g, Ui.Time(_tap.At[i]), t.Small, new Rectangle(pad, y + T.Dpi(2), tw, h), t.SubText, F); TextRenderer.DrawText(g, _tap.Lines[i], t.Font, new Rectangle(pad + tw, y, w - tw, h), t.Text, F); }
        }

        // ── 싱크 보정 ──
        void Shift(int ms)
        {
            var p = P(out var d); if (p == null || _l?.Synced != true) return;
            if (ForOut) { var e = LyricView.Ear(d); LyricSync.SetOut(e.Id, e.S.Out, LyricSync.Out(e.Id, e.Kind, e.S.Out) + ms); } else LyricSync.SetSong(p.T, LyricSync.Song(p.T) + ms); _at = -2; Sync();
        }
        void Manual()
        {
            var p = P(out var d);
            if (p == null) return;
            var song = p.T.Copy();
            using (var dialog = new SongSearch(song))
            {
                if (dialog.ShowDialog(this) != DialogResult.OK || dialog.Pick == null || IsDisposed || _key != song.Key) return;
                var current = P(out var device);
                if (current == null || current.T.Key != song.Key || Math.Abs(current.T.Dur-song.Dur) > Lyrics.Near) return;
                var selected = Lyrics.SelectManual(song, dialog.Pick);
                if (selected == null) return;
                _want = null; _busy = false; _l = selected; Follow(); _at = -2; _barKey = null;
                _loadDur = song.Dur; _c.Invalidate(); Sync();
            }
        }
        bool searchFailed;
        internal static void AddSearch(ContextMenuStrip menu, Track song)
        {
            if (string.IsNullOrWhiteSpace(song.Title)) return;
            if (Lyrics.PortalSong(song))
                menu.Items.Add("Want You Gone · Apple Music ↗", null, (s,e) => Kit.Open("https://music.apple.com/us/song/1891394578"));
            if (Lyrics.KakeraHint(song))
                menu.Items.Add("Kakera · CLTH (Bugs ↗)", null, (s,e) => Kit.Open("https://music.bugs.co.kr/track/6277590"));
            menu.Items.Add(I18n.T("벅스에서 곡 찾기 (브라우저)"), null, (s,e) =>
            {
                string q = Lyrics.OriginalTitle(song.Title);
                if (!Lyrics.MissingArtist(song.Artist)) q += " " + song.Artist;
                Kit.Open("https://music.bugs.co.kr/search/track?q=" + Uri.EscapeDataString(q));
            });
        }
        void Menu()
        {
            var p = P(out var d); if (p == null) return; var e = LyricView.Ear(d); string on = e.S.Out?.Name ?? e.Name; var m = new ContextMenuStrip(); on = on.Replace("&", "&&"); bool synced = _l?.Synced == true;
            ToolStripMenuItem I(string text, Action a, bool en = true, bool ck = false) { var i = new ToolStripMenuItem(text) { Enabled = en, Checked = ck }; if (a != null) i.Click += (s, x) => a(); return i; }
            m.Items.Add(I(I18n.T("이 곡에만 맞추기"), () => { ForOut = false; Sync(); }, synced, !ForOut)); m.Items.Add(I(I18n.F("‘{0}’ 로 들을 때 모든 곡 맞추기", on), () => { ForOut = true; Sync(); }, synced, ForOut)); m.Items.Add(new ToolStripSeparator());
            m.Items.Add(I(I18n.T("맞춘 값 지우기"), () => { LyricSync.SetSong(p.T, null); LyricSync.SetOut(e.Id, e.S.Out, null); _at = -2; Sync(); }, synced)); m.Items.Add(new ToolStripSeparator());
            m.Items.Add(I(I18n.T("곡에 맞춰 가사 꾸미기"), () => { Kit.Set("lyrics.mood", !LyricMood.Enabled); Sync(); }, true, LyricMood.Enabled));
            CaptionWindow.AddModes(m.Items, d.Id, p.Sid);
            if (Lyrics.Online)
            {
                m.Items.Add(I(I18n.T("다중 검색 · Karalyr와 lyrics.ovh에도 곡명과 가수 전송"), () =>
                {
                    Kit.Set("lyrics.multi", !Lyrics.Multi);
                    Load(p, true);
                }, true, Lyrics.Multi));
                if (_l?.From != "file" && _l?.From != "mine")
                    m.Items.Add(I(I18n.T("가사 다시 찾기"), () => Load(p, true), !_busy));
            }
            m.Items.Add(I(I18n.T("곡 수동 검색"), () => BeginInvoke(new Action(Manual)), _tap == null));
            CaptionStyle.Menu(m, p.T.Copy(), Sync);
            AddSearch(m, p.T.Copy());
            var other = I(I18n.T(Lyrics.Online ? "다른 버전의 가사 고르기" : "다른 버전의 가사 고르기 (설정 › 가사에서 인터넷 찾기를 켜 주세요)"), null, Lyrics.Online && _l?.From != "file" && _l?.From != "mine"); if (other.Enabled) { other.DropDownItems.Add(I(I18n.T("가사를 찾는 중…"), null, false)); bool asked = false; other.DropDownOpening += (s, x) => { if (asked) return; asked = true; Versions(other, p.T.Copy()); }; } m.Items.Add(other);
            if (_l != null && _l.From != "mine") m.Items.Add(I(I18n.T("줄마다 시각 새로 넣기"), TapStart, _tap == null)); if (_l?.From == "mine") m.Items.Add(I(I18n.T("내가 넣은 시각 지우기"), () => { Lyrics.DropMine(p.T); _key = null; Sync(); }));
            m.Items.Add(I(I18n.T("가사 폴더 열기"), () => Kit.Open(Lyrics.Dir))); m.Renderer = new TMenuRenderer(); m.Font = T.Cur.Font; m.Closed += (s, x) => BeginInvoke(new Action(m.Dispose)); m.Show(_menu, new Point(_menu.Width, 0), ToolStripDropDownDirection.AboveLeft);
        }
        async void Versions(ToolStripMenuItem m, Track t)
        {
            List<Lyrics.Version> l = null; try { l = await Task.Run(() => Lyrics.Search(t)); } catch (Exception ex) { Kit.Log("가사 찾기 실패: " + ex.GetType().Name); } if (IsDisposed || Disposing || m.IsDisposed || m.Owner == null || m.Owner.IsDisposed || !m.Owner.Visible || t.Key != _key) return; m.DropDownItems.Clear();
            foreach (var v in (l ?? new List<Lyrics.Version>()).Take(12)) { double off = t.Dur > 0 ? v.Dur - t.Dur : 0; string text = v.Source + "  ·  " + (v.Original ? I18n.T("원곡 참고용") + "  ·  " : "") + I18n.T(v.Script) + "  ·  " + v.Artist + (v.Dur > 0 ? "  ·  " + Ui.Time(v.Dur) : "") + (v.Album == "" ? "" : "  ·  " + v.Album) + "  ·  " + (!v.Synced ? I18n.T("시각 없음") : Math.Abs(off) <= Lyrics.Near ? I18n.T("길이가 같음") : I18n.F("{0}초 다름", Math.Round(Math.Abs(off)))); var i = new ToolStripMenuItem(text.Replace("&", "&&")); i.Click += (s, e) => { var x = Lyrics.Keep(t, v); LyricSync.SetSong(t, null); if (_key == t.Key) { _want = null; _busy = false; _l = x; Follow(); _at = -2; _barKey = null; _c.Invalidate(); Sync(); } }; m.DropDownItems.Add(i); }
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
            if (browseY.HasValue && DateTime.UtcNow >= resumeAt) Follow();
            findSong.Visible = _l == null && _tap == null;
            findSong.Location = new Point(T.Dpi(12), Math.Max(0,(_bar.Height-findSong.Height)/2));
            var look = style.Resolve(p.T);
            if (lyricTheme != look) { lyricTheme = look; _c.BackColor = look.Window; _hs = null; _c.Invalidate(); }
            if (_tap != null && p.T.Key != _tap.Key) TapEnd(); if (_tap != null) return;
            if (p.T.Key != _key) { _key = p.T.Key; _l = null; Follow(); _at = -2; Load(p); }
            else if (!_busy && Math.Abs(p.T.Dur - _loadDur) > Lyrics.Near && _l?.From != "file") Load(p);           // 곡 길이를 늦게 알려 주는 앱: 그 길이에 맞는 가사로
            string b = _l?.Synced + "|" + LyricSync.Song(p.T) + "|" + LyricView.OutMs(d) + "|" + ForOut + "|" + LyricView.Ear(d).S.Out?.Name + "|" + _l?.Off(p.T.Dur); if (b != _barKey) { bool on = _l?.Synced == true; if (_less.Enabled != on) { _less.Enabled = _more.Enabled = on; } _less.Visible = _more.Visible = on; _barKey = b; TapBar(); _bar.Invalidate(); }
            if (_l?.Synced != true) { _t.Interval = 100; return; }
            double pos = LyricView.Pos(d, p); int a = _l.At(pos, _at); if (a != _at) { _at = a; _c.Invalidate(); if (Trace != null) _c.Update(); }
            _t.Interval = p.Playing && !p.Hold ? (int)Math.Max(10, Math.Min(100, _l.Next(pos) / p.Rate * 1000)) : 100;        // 다음 줄이 시작하는 그때 깨어남
        }
        void Load(Play p, bool refresh = false)
        {
            string k = _want = Guid.NewGuid().ToString(); _busy = true; _loadDur = p.T.Dur; var t = p.T.Copy(); string file = p.Sid == "musiconnect" ? Hub.Jam?.Files?.Heard(Hub.Jam.PlayIndex, out _, out _)?.Path : null; _c.Invalidate();
            Task.Run(async () =>
            {
                bool failed = false; Lyric l = null; try { l = Lyrics.Local(t, file); if ((l == null || refresh && l.From == "lrclib") && Lyrics.Online) { await Task.Delay(700); if (_want != k) return; t.Dur = _dur; l = await Lyrics.Get(t, file, true, refresh) ?? l; } } catch (Exception ex) { failed = true; Kit.Log("가사 읽기 실패: " + ex.GetType().Name); }
                try { BeginInvoke(new Action(() => { if (_want != k) return; searchFailed = failed; _l = l; Follow(); _loadDur = t.Dur; _busy = false; _at = -2; _c.Invalidate(); Sync(); })); } catch { }
            });
        }
        void Draw(Graphics g)
        {
            var t = lyricTheme ?? T.Cur; Theme.HQ(g); int pad = T.Dpi(28), w = _c.Width - pad * 2; _hit.Clear(); if (_tap != null) { DrawTap(g); return; }
            style.Stage(g, _c.ClientRectangle, _at);
            TextFormatFlags F = TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix;
            if (style.Mood != "") F |= style.Align;
            if (_l == null) { TextRenderer.DrawText(g, I18n.T(_busy ? "가사를 찾는 중…" : Lyrics.Online ? searchFailed ? "가사 검색에 실패했습니다. ⋯에서 다시 시도하세요." : "일치하는 가사가 없습니다. 아래에서 곡을 직접 검색해 주세요." : "가사 파일이 없습니다. 설정 › 가사에서 인터넷 찾기를 켤 수 있습니다."), t.Font, new Rectangle(pad, 0, w, _c.Height), t.SubText, F | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter); return; }
            int edge = style.Mood == "" ? 0 : T.Dpi(style.Mood == "p4" ? 22 : 12);
            if (edge > 0)
            {
                F |= TextFormatFlags.PreserveGraphicsClipping;
                g.SetClip(new Rectangle(0, edge, _c.Width, Math.Max(0, _c.Height - 2 * edge)), System.Drawing.Drawing2D.CombineMode.Intersect);
            }
            int gap = T.Dpi(12);
            if (!_l.Synced)
            {
                int margin = T.Dpi(24), spacing = gap / 2;
                int note = _l.From == "original" ? T.Fh(32) : 0;
                if (_hs == null || _hsOf != _l || _hsW != w)
                {
                    _hsOf = _l; _hsW = w;
                    _hs = _l.Lines.Select(x => Math.Max(T.Dpi(12),
                        TextRenderer.MeasureText(g, x.Value, t.Font, new Size(w, 0), F).Height)).ToArray();
                }
                // Bound scrolling before drawing, independently of the last wheel position.
                int content = note + _hs.Sum() + Math.Max(0, _hs.Length - 1) * spacing;
                maxY = Math.Max(0, content + 2 * margin - _c.Height);
                _y = Math.Min(maxY, Math.Max(0, _y));
                int y = margin - (int)_y;
                if (note > 0)
                {
                    TextRenderer.DrawText(g, I18n.T("원곡 참고용 · 자동 넘김 꺼짐"), t.Small,
                        new Rectangle(pad,y,w,T.Fh(24)), t.Accent,F);
                    y += note;
                }
                for (int i = 0; i < _hs.Length && y < _c.Height; i++)
                {
                    int h = _hs[i];
                    if (y + h > 0) TextRenderer.DrawText(g, _l.Lines[i].Value, t.Font,
                        new Rectangle(pad,y,w,h), t.Text,F);
                    y += h + spacing;
                }
                return;
            }
            int High(int i, Font f) => Math.Max(T.Dpi(14), TextRenderer.MeasureText(g, _l.Lines[i].Value == "" ? "♪" : _l.Lines[i].Value, f, new Size(w, 0), F).Height) + gap;
            if (_hs == null || _hsOf != _l || _hsW != w) { _hsOf = _l; _hsW = w; _hs = _l.Lines.Select((x, i) => High(i, t.Font)).ToArray(); } var hs = style.Special ? (int[])_hs.Clone() : _hs; if (style.Special && _at >= 0 && _at < hs.Length) hs[_at] = High(_at, style.Lead(t, _l.Lines[_at].Value));
            followY = hs.Take(Math.Max(0, _at)).Sum();
            maxY = hs.Sum() - hs.LastOrDefault();
            int top = _c.Height * 2 / 5 - (int)Math.Min(maxY, browseY ?? followY); for (int i = 0; i < hs.Length; i++) { if (top + hs[i] > edge && top < _c.Height - edge && (hs[i] > _c.Height - 2 * edge || top >= edge && top + hs[i] <= _c.Height - edge)) { var r = new Rectangle(pad, top, w, hs[i]); if (i == _at) style.Band(g, Rectangle.Inflate(r, T.Dpi(10), 0), i, _l.Lines[i].Value); TextRenderer.DrawText(g, _l.Lines[i].Value == "" ? "♪" : _l.Lines[i].Value, i == _at ? style.Lead(t, _l.Lines[i].Value) : t.Font, new Rectangle(r.X,r.Y + gap / 2,r.Width,r.Height - gap), i == _at ? t.Accent : i < _at ? Kit.Mix(t.SubText, t.Window, .35) : t.SubText, F); _hit.Add(new KeyValuePair<Rectangle, int>(r, i)); } top += hs[i]; }
            if (Trace != null && _seen != _at) { _seen = _at; try { File.AppendAllText(Trace, Mono.True + "\t" + (_at < 0 ? -1 : _l.Lines[_at].Key).ToString(System.Globalization.CultureInfo.InvariantCulture) + "\t" + _key + "\n"); } catch { } }
        }
    }
}
