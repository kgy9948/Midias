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
        public sealed class Item { public string Id, Path; public Track T; public string By; public byte[] Art; }
        struct Mark { public long Index; public int Item; public double Pos; public bool Play; }
        readonly List<Item> _q = new List<Item>(); readonly List<Mark> _marks = new List<Mark>(); readonly object _lock = new object();
        AudioFile _f; int _cur = -1; double _pos; bool _play; long _at; readonly float[] _b = new float[Ring.Block * 2]; int _seq;
        public string Repeat = "off"; public bool Shuffle; readonly Random _rnd = new Random(); public event Action Changed; public string Error;
        public static readonly Func<Track, byte[], string> NoArt = (t, a) => null; public Func<Track, byte[], string> KeepArt = NoArt;

        public static IEnumerable<string> Expand(IEnumerable<string> paths)
        {
            foreach (var p in paths)
            {
                if (Directory.Exists(p)) { IEnumerable<string> fs; try { fs = Directory.EnumerateFiles(p, "*", SearchOption.AllDirectories).Where(Ok).OrderBy(x => x, StringComparer.CurrentCultureIgnoreCase).Take(2000).ToList(); } catch { continue; } foreach (var f in fs) yield return f; }
                else if (File.Exists(p) && Ok(p)) yield return p;
            }
        }
        static bool Ok(string f) => AudioFile.Exts.Contains(Path.GetExtension(f).ToLowerInvariant());
        public int Add(IEnumerable<string> paths, string by = null)
        {
            int n = 0; foreach (var p in Expand(paths)) { var t = Tags.Read(p, out var art); if (art != null) t.Art = KeepArt(t, art); lock (_lock) _q.Add(new Item { Id = (++_seq).ToString(), Path = p, T = t, By = by }); n++; }
            if (n > 0) { lock (_lock) if (_cur < 0) Go(0, _play); Changed?.Invoke(); }
            return n;
        }
        public void Remove(string id) { lock (_lock) { int i = _q.FindIndex(x => x.Id == id); if (i < 0) return; bool cur = i == _cur; _q.RemoveAt(i); if (i < _cur) _cur--; for (int k = 0; k < _marks.Count; k++) { var m = _marks[k]; if (m.Item > i) m.Item--; else if (m.Item == i) m.Item = -1; _marks[k] = m; } if (cur) Go(Math.Min(i, _q.Count - 1), _play); } Changed?.Invoke(); }
        public List<Item> Items { get { lock (_lock) return _q.ToList(); } }
        public int Count { get { lock (_lock) return _q.Count; } }

        void Go(int i, bool play, double pos = 0)
        {
            _f?.Dispose(); _f = null; _cur = i; _pos = pos; _play = play && i >= 0;
            for (int tries = 0; tries < _q.Count && _cur >= 0; tries++)
            {
                try { _f = new AudioFile(_q[_cur].Path); if (_q[_cur].T.Dur <= 0) _q[_cur].T.Dur = _f.Dur; if (pos > 0.05) _f.Seek(pos); break; }
                catch (Exception ex) { Error = Path.GetFileName(_q[_cur].Path); Kit.Log("음악 파일 열기 실패: " + ex.Message); _pos = pos = 0; _cur = _cur + 1 < _q.Count ? _cur + 1 : -1; }
            }
            if (_f == null) _play = false; Note();
        }
        void Note() { _marks.Add(new Mark { Index = _at, Item = _cur, Pos = _pos, Play = _play }); if (_marks.Count > 200) _marks.RemoveRange(0, 100); }
        public void Play(bool on) { lock (_lock) { if (_cur < 0 && on && _q.Count > 0) Go(0, true); else if (_f != null && _play != on) { _play = on; Note(); } } Changed?.Invoke(); }
        public void Next(bool auto = false)
        {
            lock (_lock)
            {
                if (_q.Count == 0) return; if (auto && Repeat == "one") Go(_cur, true);
                else if (Shuffle && _q.Count > 1) { int n; do n = _rnd.Next(_q.Count); while (n == _cur); Go(n, _play || auto); }
                else if (_cur + 1 < _q.Count) Go(_cur + 1, _play || auto); else if (Repeat == "all" || !auto) Go(0, Repeat == "all" && (_play || auto)); else { Go(_cur, false); }
            }
            Changed?.Invoke();
        }
        public void Prev() { lock (_lock) { if (_q.Count == 0) return; if (_pos > 4 || _cur <= 0) Go(Math.Max(0, _cur), _play); else Go(_cur - 1, _play); } Changed?.Invoke(); }
        public void Seek(double s) { lock (_lock) { if (_f == null) return; _pos = Math.Max(0, Math.Min(s, Math.Max(0, _f.Dur - 0.5))); try { _f.Seek(_pos); } catch { } Note(); } Changed?.Invoke(); }
        public void Jump(string id) { lock (_lock) { int i = _q.FindIndex(x => x.Id == id); if (i >= 0) Go(i, true); } Changed?.Invoke(); }

        /// <summary>시간줄의 index 자리에 블록 하나</summary>
        public float[] Block(long index)
        {
            bool next = false;
            lock (_lock)
            {
                _at = index + Ring.Block; int got = 0;
                if (_play && _f != null) { try { got = _f.Read(_b, 0, Ring.Block); } catch (Exception ex) { Kit.Log("음악 파일 읽기 오류: " + ex.Message); got = 0; } _pos += got / 48000.0; next = got < Ring.Block; }
                Array.Clear(_b, got * 2, (Ring.Block - got) * 2);
            }
            if (next) Next(true); return _b;
        }
        /// <summary>지금 '들리는' 곡과 위치</summary>
        public Item Heard(long index, out double pos, out bool play)
        {
            lock (_lock)
            {
                for (int i = _marks.Count - 1; i >= 0; i--)
                {
                    var m = _marks[i]; if (m.Index > index && i > 0) continue;
                    play = m.Play; pos = m.Pos + (m.Play ? Math.Max(0, index - m.Index) / 48000.0 : 0); return m.Item >= 0 && m.Item < _q.Count ? _q[m.Item] : null;
                }
                pos = 0; play = false; return null;
            }
        }
        public void Dispose() { lock (_lock) { _f?.Dispose(); _f = null; _play = false; } }
    }
}
