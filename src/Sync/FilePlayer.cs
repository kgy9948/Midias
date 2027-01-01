// 이 PC 의 음악 파일을 시간줄에 얹는 재생기 (MusiConnect 의 '내 음악 파일'). 들리는 위치는 버퍼만큼 뒤에 있으므로 바뀐 순간들을 적어 두고 계산
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Midias.Audio;
using NowKit;

namespace Midias.Sync
{
    public sealed class FilePlayer : IDisposable
    {
        public sealed class Item { public string Id, Path; public Track T; public string By; internal bool Read, Cover; }
        struct Mark { public long Index; public Item Item; public double Pos; public bool Play; }
        readonly List<Item> _q = new List<Item>(); readonly List<Mark> _marks = new List<Mark>(); readonly object _lock = new object();
        AudioFile _f; int _cur = -1; double _pos; bool _play; long _at; readonly float[] _b = new float[Ring.Block * 2]; int _seq;
        public string Repeat = "off"; readonly Random _rnd = new Random(); public event Action Changed; public string Error;
        /// <summary>재생하지 못한 파일 이름 · 그래서 아예 멈췄는지</summary>
        public event Action<string, bool> Failed;
        /// <summary>목록의 내용(곡 · 차례 · 제목)이 바뀔 때마다 1씩</summary>
        public int Rev { get; private set; }
        public static readonly Func<Track, byte[], string> NoArt = (t, a) => null; public Func<Track, byte[], string> KeepArt = NoArt;

        // ── 섞어 듣기: 모두 한 번씩 나온 뒤에야 다시 나오고, '이전 곡' 은 정말로 바로 전에 들은 곡 ──
        bool _shuffle; readonly HashSet<string> _done = new HashSet<string>(); readonly List<string> _was = new List<string>();
        public bool Shuffle { get => _shuffle; set { lock (_lock) { if (_shuffle == value) return; _shuffle = value; _done.Clear(); _was.Clear(); if (value && _cur >= 0) _done.Add(_q[_cur].Id); } } }

#if LINUX
        static int StrCmpLogicalW(string a, string b) => NowKit.UI.TList.Natural(a, b);
#else
        [System.Runtime.InteropServices.DllImport("shlwapi.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] static extern int StrCmpLogicalW(string a, string b);
#endif
        public const int Most = 20000;                      // 폴더 하나에서 (넘으면 알려 줌)
        /// <summary>열 수 없는 폴더가 섞여 있어도 나머지는 넣음. 차례는 탐색기처럼 (2 다음에 10)</summary>
        static void Walk(string d, List<string> l, int deep = 0)
        {
            if (l.Count > Most || deep > 60) return; string[] fs = new string[0], ds = fs; try { fs = Directory.GetFiles(d); ds = Directory.GetDirectories(d); } catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { Kit.Log("열 수 없는 폴더를 건너뜀"); }
            Array.Sort(fs, StrCmpLogicalW); Array.Sort(ds, StrCmpLogicalW); foreach (var f in fs) if (Ok(f)) l.Add(f); foreach (var x in ds) { try { if ((File.GetAttributes(x) & FileAttributes.ReparsePoint) != 0) continue; } catch { continue; } Walk(x, l, deep + 1); }
        }
        public static IEnumerable<string> Expand(IEnumerable<string> paths)
        {
            foreach (var p in paths)
            {
                if (Directory.Exists(p)) { var fs = new List<string>(); Walk(p, fs); foreach (var f in fs.Take(Most)) yield return f; }
                else if (File.Exists(p) && Ok(p)) yield return p;
            }
        }
        static bool Ok(string f) => AudioFile.Exts.Contains(Path.GetExtension(f).ToLowerInvariant()) && !Path.GetFileName(f).StartsWith("._");
        public int Add(IEnumerable<string> paths, string by = null) => AddAll(paths, by).Count;
        /// <summary>이름만으로 바로 넣고, 제목 · 가수는 뒤에서 읽어 채움 (큰 폴더도 바로 재생되게)</summary>
        public List<Item> AddAll(IEnumerable<string> paths, string by = null)
        {
            var l = Expand(paths).Select(p => new Item { Path = p, T = new Track { Title = Path.GetFileNameWithoutExtension(p) }, By = by }).ToList(); if (l.Count == 0) return l;
            lock (_lock) { foreach (var x in l) { x.Id = (++_seq).ToString(); _q.Add(x); } Rev++; if (_cur < 0) Go(0, _play); }
            Changed?.Invoke(); Look(); return l;
        }
        public void Remove(string id) { lock (_lock) { int i = _q.FindIndex(x => x.Id == id); if (i < 0) return; bool cur = i == _cur; _q.RemoveAt(i); _done.Remove(id); _was.RemoveAll(x => x == id); Rev++; if (i < _cur) _cur--; if (cur) Go(Math.Min(i, _q.Count - 1), _play); } Changed?.Invoke(); }
        /// <summary>목록에서 to 번째 자리로</summary>
        public void Move(string id, int to) { lock (_lock) { int i = _q.FindIndex(x => x.Id == id); if (i < 0) return; to = Math.Max(0, Math.Min(_q.Count - 1, to)); if (to == i) return; var cur = _cur >= 0 ? _q[_cur] : null; var x0 = _q[i]; _q.RemoveAt(i); _q.Insert(to, x0); _cur = cur == null ? -1 : _q.IndexOf(cur); Rev++; } Changed?.Invoke(); }
        public List<Item> Items { get { lock (_lock) return _q.ToList(); } }
        public int Count { get { lock (_lock) return _q.Count; } }

        // ── 제목 · 가수 · 그림 읽기 (뒤에서). 지금 곡과 다음 곡 먼저, 그림은 나올 차례가 된 곡만 ──
        bool _looking, _gone;
        void Look()
        {
            lock (_lock) { if (_looking || _gone) return; _looking = true; }
            var th = new System.Threading.Thread(() =>
            {
                int told = 0, from = 0; long next = 0; while (true)
                {
                    Item x = null; bool cover = false;
                    lock (_lock)
                    {
                        if (!_gone) { for (int k = 0; k < 2 && x == null; k++) if (_cur >= 0 && _cur + k < _q.Count && (!_q[_cur + k].Read || !_q[_cur + k].Cover)) { x = _q[_cur + k]; cover = true; } if (from > _q.Count) from = 0; for (int i = from; x == null && i < _q.Count; i++) if (!_q[i].Read) { x = _q[i]; from = i; } if (x == null) for (int i = 0; x == null && i < Math.Min(from, _q.Count); i++) if (!_q[i].Read) x = _q[i]; }
                        if (x == null) { _looking = false; if (told == 0) return; Rev++; }
                    }
                    if (x == null) { Changed?.Invoke(); return; }
                    var t = Tags.Read(x.Path, out var art, cover); if (art != null) t.Art = KeepArt(t, art);
                    lock (_lock) { if (_len.TryGetValue(x.Id, out double d)) t.Dur = d; if (t.Art == null) t.Art = x.T.Art; x.T = t; x.Read = true; x.Cover |= cover; } told++;
                    if (cover || Mono.True > next) { next = Mono.True + 700_000_000L; lock (_lock) Rev++; Changed?.Invoke(); }
                }
            }) { IsBackground = true, Name = "mn-tags", Priority = System.Threading.ThreadPriority.BelowNormal }; th.Start();
        }
        readonly Dictionary<string, double> _len = new Dictionary<string, double>();        // 풀어 보고 안 진짜 길이 (태그에 적힌 것보다 먼저)
        void Len(Item x, double d) { if (d <= 0 || Math.Abs(x.T.Dur - d) < .5) return; _len[x.Id] = d; var t = x.T.Copy(); t.Dur = d; x.T = t; Rev++; }

        Resample48 _carry; long _given; int _dry;                              // 이 파일에서 나온 샘플 · 아무것도 나오지 않은 파일이 몇 번 이어졌는지
        /// <summary>i 번째 곡을 엶. 열 수 없으면 dir 쪽으로 다음 것. 모두 안 되면 자리는 그대로 두고 멈춤 (드라이브가 돌아오면 이어서 재생)</summary>
        void Go(int i, bool play, double pos = 0, int dir = 1)
        {
            _f?.Dispose(); _f = null; _given = 0; if (i < 0 || i >= _q.Count) { _cur = -1; _pos = 0; _play = false; Fresh(); Note(); return; }
            var order = dir < 0 ? Enumerable.Range(0, i + 1).Reverse().Concat(Enumerable.Range(i + 1, _q.Count - i - 1)) : Enumerable.Range(i, _q.Count - i).Concat(Repeat == "all" ? Enumerable.Range(0, i) : new int[0]); long until = Mono.True + 3_000_000_000L; string bad = null;
            foreach (int k in order)
            {
                try { _f = new AudioFile(_q[k].Path); if (k == i && pos > 0.05) _f.Seek(pos); else { pos = 0; _f.Carry = _carry; } _cur = k; Len(_q[k], _f.Dur); break; }
                catch (Exception ex) { _f?.Dispose(); _f = null; bad = bad ?? Path.GetFileName(_q[k].Path); Kit.Log("음악 파일 열기 실패: " + ex.GetType().Name + " " + ex.HResult.ToString("X8")); if (Mono.True > until) break; }      // 사라진 네트워크 드라이브는 파일마다 오래 걸림
            }
            _carry = null; if (_f == null) { _cur = i; _pos = pos; _play = false; } else { _pos = pos; _play = play; if (_shuffle) _done.Add(_q[_cur].Id); }
            if (bad != null) { Error = bad; bool all = _f == null; System.Threading.ThreadPool.QueueUserWorkItem(_ => Failed?.Invoke(bad, all)); } else Error = null;
            Fresh(); Note(); if (!_q[_cur].Read || !_q[_cur].Cover) System.Threading.ThreadPool.QueueUserWorkItem(_ => Look());
        }
        void Note() { _marks.Add(new Mark { Index = _at, Item = _cur >= 0 && _cur < _q.Count ? _q[_cur] : null, Pos = _pos, Play = _play }); if (_marks.Count > 200) _marks.RemoveRange(0, 100); }
        public void Play(bool on) { lock (_lock) { if (_f == null && on && _q.Count > 0) Go(Math.Max(0, _cur), true, _pos); else if (_f != null && _play != on) { _play = on; Note(); } } Changed?.Invoke(); }
        public void Next(bool auto = false) { lock (_lock) Step(auto); Changed?.Invoke(); }
        void Step(bool auto)
        {
            if (_q.Count == 0) return; if (_given > 0) _dry = 0; else if (auto && ++_dry >= Math.Min(_q.Count, 50)) { _dry = 0; string n = Path.GetFileName(_q[Math.Max(0, _cur)].Path); _play = false; Note(); System.Threading.ThreadPool.QueueUserWorkItem(_ => Failed?.Invoke(n, true)); return; }      // 열리지만 소리가 없는 파일만 있으면 쉬지 않고 도는 대신 멈춤
            bool on = _play || auto; if (auto && Repeat == "one") { Go(_cur, true); return; }
            if (_shuffle && _q.Count > 1)
            {
                var left = Enumerable.Range(0, _q.Count).Where(k => k != _cur && !_done.Contains(_q[k].Id)).ToList(); if (left.Count == 0) { if (auto && Repeat != "all") { _done.Clear(); Go(_cur, false); return; } _done.Clear(); left = Enumerable.Range(0, _q.Count).Where(k => k != _cur).ToList(); }
                if (_cur >= 0) { _was.Add(_q[_cur].Id); if (_was.Count > 500) _was.RemoveAt(0); } Go(left[_rnd.Next(left.Count)], on); return;
            }
            if (_cur + 1 < _q.Count) Go(_cur + 1, on); else if (Repeat == "all" || !auto) Go(0, Repeat == "all" && on); else Go(_cur, false);
        }
        public void Prev()
        {
            lock (_lock)
            {
                if (_q.Count == 0) return; if (_pos > 4) Go(Math.Max(0, _cur), _play);
                else if (_shuffle && _was.Count > 0) { int i = -1; while (i < 0 && _was.Count > 0) { var id = _was[_was.Count - 1]; _was.RemoveAt(_was.Count - 1); i = _q.FindIndex(x => x.Id == id); } Go(i < 0 ? Math.Max(0, _cur) : i, _play, 0, -1); }
                else if (_cur <= 0) Go(Repeat == "all" ? _q.Count - 1 : 0, _play, 0, Repeat == "all" ? -1 : 1); else Go(_cur - 1, _play, 0, -1);
            }
            Changed?.Invoke();
        }
        public void Seek(double s) { if (double.IsNaN(s)) return; lock (_lock) { if (_f == null) return; double end = _cur >= 0 ? _q[_cur].T.Dur : _f.Dur; _pos = Math.Max(0, end > 0 ? Math.Min(s, Math.Max(0, end - 0.5)) : s); try { _f.Seek(_pos); } catch (Exception ex) { Kit.Log("자리 옮기기 실패: " + ex.GetType().Name); Go(_cur, _play, _pos); } Fresh(); Note(); } Changed?.Invoke(); }
        /// <summary>목록의 그 곡부터 재생. 없으면 false</summary>
        public bool Jump(string id) { lock (_lock) { int i = _q.FindIndex(x => x.Id == id); if (i < 0) return false; if (_shuffle && _cur >= 0 && i != _cur) _was.Add(_q[_cur].Id); Go(i, true); } Changed?.Invoke(); return true; }

        // ── 곡 사이 빈틈 없애기 (실험실) ──
        /// <summary>파일 앞뒤에 붙은 무음(-60 dB 아래)을 건너뜀. 끄면 파일에 있는 그대로</summary>
        public bool Tight = Kit.GetBool("lab.gap", false); public const float Quiet = 0.001f; public const double MaxTrim = 10; const int Keep = 480;      // 소리 앞뒤 10 ms 는 남김
        readonly List<float> _pre = new List<float>(); int _pi; bool _head, _tail; public double Trimmed { get; private set; }
        void Fresh() { _pre.Clear(); _pi = 0; _tail = false; _head = _pos < 0.05; }
        static bool Loud(List<float> l, int frame) => Math.Abs(l[frame * 2]) > Quiet || Math.Abs(l[frame * 2 + 1]) > Quiet;
        int More(int frames) { var t = new float[frames * 2]; int n = _f.Read(t, 0, frames); for (int i = 0; i < n * 2; i++) _pre.Add(t[i]); return n; }
        /// <summary>파일에서 n 프레임. 앞의 무음은 한꺼번에 건너뛰고, 끝이 가까우면 미리 읽어 뒤의 무음을 잘라 냄</summary>
        int Pull(int off, int n)
        {
            if (!Tight) return _f.Read(_b, off, n);
            if (_head)
            {
                _head = false; int seen = 0, first = -1; while (first < 0 && seen < MaxTrim * 48000) { int k = More(4800); if (k == 0) break; for (int i = seen; i < seen + k; i++) if (Loud(_pre, i)) { first = i; break; } seen += k; }
                int cut = Math.Max(0, (first < 0 ? 0 : first) - Keep); if (cut > 0) { _pi = cut; _pos += cut / 48000.0; Trimmed += cut / 48000.0; Note(); }
            }
            if (!_tail && _f.Dur > 0 && _f.Dur - _pos < MaxTrim + 2)
                for (int r = 0; r < 4; r++) if (More(4800) == 0) { _tail = true; int end = _pre.Count / 2, e = end; while (e > _pi && end - e < MaxTrim * 48000 && !Loud(_pre, e - 1)) e--; e = Math.Min(end, e + Keep); if (e > _pi && e < end) { Trimmed += (end - e) / 48000.0; _pre.RemoveRange(e * 2, (end - e) * 2); } break; }
            int have = Math.Min(n, _pre.Count / 2 - _pi); if (have > 0) { _pre.CopyTo(_pi * 2, _b, off * 2, have * 2); _pi += have; if (_pi > 48000) { _pre.RemoveRange(0, _pi * 2); _pi = 0; } }
            return have == n || _tail ? have : have + _f.Read(_b, off + have, n - have);
        }

        /// <summary>시간줄의 index 자리에 블록 하나. 곡이 도중에 끝나면 같은 블록에서 다음 곡이 바로 이어짐</summary>
        public float[] Block(long index)
        {
            bool next = false;
            lock (_lock)
            {
                int got = 0; for (int k = 0; k < 3 && got < Ring.Block && _play && _f != null; k++)
                {
                    _at = index + got; int n; try { n = Pull(got, Ring.Block - got); } catch (Exception ex) { Kit.Log("음악 파일 읽기 오류: " + ex.Message); n = 0; } _pos += n / 48000.0; got += n; _given += n; if (_f != null && _f.Dur > 0 && _pos > _q[_cur].T.Dur + 1) Len(_q[_cur], Math.Ceiling(_pos + 1));
                    if (got < Ring.Block) { _at = index + got; if (!Tight && _given > 0 && _pos > 1) Len(_q[_cur], _pos); _carry = Tight ? null : _f?.Carry; Step(true); next = true; }      // 끝까지 나온 길이가 진짜 길이
                }
                _at = index + Ring.Block; Array.Clear(_b, got * 2, (Ring.Block - got) * 2);
            }
            if (next) Changed?.Invoke(); return _b;
        }
        /// <summary>지금 '들리는' 곡과 위치</summary>
        public Item Heard(long index, out double pos, out bool play)
        {
            lock (_lock)
            {
                for (int i = _marks.Count - 1; i >= 0; i--)
                {
                    var m = _marks[i]; if (m.Index > index && i > 0) continue;
                    play = m.Play; pos = m.Pos + (m.Play ? Math.Max(0, index - m.Index) / 48000.0 : 0); return m.Item;
                }
                pos = 0; play = false; return null;
            }
        }
        public void Dispose() { lock (_lock) { _gone = true; _f?.Dispose(); _f = null; _play = false; } }
    }
}
