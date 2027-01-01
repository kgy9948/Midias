// .opus · .ogg(Opus) 읽기: Windows 에 코덱이 없어도 됨 (풀기는 이미 들어 있는 Concentus). 자리 찾기는 묶음(page)에 적힌 샘플 번호로 해서 정확함
//  여러 채널(3개 이상)과 Vorbis 는 여기서 하지 않고 Windows 에 맡김
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Concentus;

namespace Midias.Audio
{
    sealed class OpusFile : IDisposable
    {
        struct Page { public long At, Gran; public bool Cont; }      // 파일 자리 · 이 묶음까지의 샘플 번호(-1 = 끝나는 꾸러미 없음) · 앞 묶음의 꾸러미가 이어짐
        readonly FileStream _f; readonly List<Page> _p = new List<Page>(); readonly IOpusDecoder _d; readonly int _skip; readonly float _gain; int _serial, _page; long _gran, _drop, _end; readonly Queue<byte[]> _q = new Queue<byte[]>(); byte[] _rest; readonly float[] _o = new float[5760 * 2];
        public readonly double Dur; public string Title, Artist, Album; public byte[] Cover; const int MaxPages = 2_000_000, MaxPacket = 1 << 17;

        /// <summary>Opus 가 아니거나 다루지 않는 모양이면 null</summary>
        public static OpusFile Open(string path) { FileStream f = null; try { f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16); var r = new OpusFile(f, out bool ok); if (ok) return r; f.Dispose(); return null; } catch (Exception ex) when (ex is InvalidDataException || ex is EndOfStreamException || ex is ArgumentException || ex is IndexOutOfRangeException || ex is OpusException) { f?.Dispose(); return null; } catch { f?.Dispose(); throw; } }
        OpusFile(FileStream f, out bool ok)
        {
            ok = false; _f = f; var h = new byte[27]; long at = 0; bool first = true; int found = 0;
            while (_p.Count < MaxPages)
            {
                f.Position = at; if (!Full(h, 27)) break; if (h[0] != 'O' || h[1] != 'g' || h[2] != 'g' || h[3] != 'S') { if (first) return; if (++found > 64 || !Find(ref at)) break; continue; }
                var l = new byte[h[26]]; if (!Full(l, l.Length)) break; int n = l.Sum(x => x), serial = BitConverter.ToInt32(h, 14); long next = at + 27 + l.Length + n;
                if (first) { var b = new byte[Math.Min(n, 19)]; if (!Full(b, b.Length) || n < 19 || Encoding.ASCII.GetString(b, 0, 8) != "OpusHead" || b[8] > 15 || b[18] != 0 || b[9] < 1 || b[9] > 2) return; _skip = BitConverter.ToUInt16(b, 10); _gain = (float)Math.Pow(10, BitConverter.ToInt16(b, 16) / 5120.0); _serial = serial; first = false; }
                else if (serial != _serial && (h[5] & 2) != 0) break;      // 이어 붙인 다른 곡: 첫 곡만
                if (serial == _serial) { long g = BitConverter.ToInt64(h, 6); _p.Add(new Page { At = at, Gran = l.Length == 0 || l.All(x => x == 255) ? -1 : g, Cont = (h[5] & 1) != 0 }); if (g > _end && g < 48000L * 864000) _end = g; }
                at = next;
            }
            if (_p.Count < 3) return; _d = OpusCodecFactory.CreateDecoder(48000, 2); _page = 1; var tags = Packet(1 << 24); if (tags == null || tags.Length < 16 || Encoding.ASCII.GetString(tags, 0, 8) != "OpusTags") return; try { Read(tags); } catch (Exception ex) when (ex is ArgumentException || ex is FormatException || ex is IndexOutOfRangeException) { }
            _first = _page; if (_q.Count > 0) return; _drop = _skip; _gran = 0; if (_first < _p.Count && _p[_first].Gran > 0) { var q = Peek(); if (q >= 0 && _p[_first].Gran > q + 960) _base = _p[_first].Gran - q; }      // 방송을 잘라 낸 파일: 0 에서 시작하지 않음
            _gran = _base; _drop = _base + _skip; Dur = Math.Max(0, _end - _base - _skip) / 48000.0; ok = true;
        }
        readonly int _first; readonly long _base;
        bool Full(byte[] b, int n) { int o = 0, k; while (o < n && (k = _f.Read(b, o, n - o)) > 0) o += k; return o == n; }
        bool Find(ref long at) { var b = new byte[65536]; _f.Position = at + 1; int n = _f.Read(b, 0, b.Length); for (int i = 0; i + 4 < n; i++) if (b[i] == 'O' && b[i + 1] == 'g' && b[i + 2] == 'g' && b[i + 3] == 'S') { at += 1 + i; return true; } return false; }
        /// <summary>_page 번째 묶음의 꾸러미들을 줄에 넣음</summary>
        bool Load(int max)
        {
            if (_page >= _p.Count) return false; var pg = _p[_page++]; var h = new byte[27]; _f.Position = pg.At; if (!Full(h, 27)) return false; var l = new byte[h[26]]; if (!Full(l, l.Length)) return false; var d = new byte[l.Sum(x => x)]; if (!Full(d, d.Length)) return false;
            if (!pg.Cont) _rest = null; int o = 0, n = 0; bool lost = pg.Cont && _rest == null; foreach (var x in l) { n += x; if (x == 255) continue; if (lost) lost = false; else { var k = new byte[(_rest?.Length ?? 0) + n]; if (_rest != null) Buffer.BlockCopy(_rest, 0, k, 0, _rest.Length); Buffer.BlockCopy(d, o, k, k.Length - n, n); _q.Enqueue(k); } _rest = null; o += n; n = 0; }
            if (n > 0 && !lost) { int had = _rest?.Length ?? 0; if (had + n > max) { _rest = null; return true; } var k = new byte[had + n]; if (had > 0) Buffer.BlockCopy(_rest, 0, k, 0, had); Buffer.BlockCopy(d, o, k, had, n); _rest = k; } return true;
        }
        byte[] Packet(int max = MaxPacket) { while (_q.Count == 0) if (!Load(max)) return null; return _q.Dequeue(); }
        /// <summary>첫 소리 묶음에 든 샘플 수 (되감아 둠)</summary>
        long Peek() { long n = 0; _page = _first; if (!Load(MaxPacket)) { _page = _first; return -1; } foreach (var x in _q) n += Len(x); _q.Clear(); _rest = null; _page = _first; return n; }
        static int Len(byte[] p)
        {
            if (p.Length == 0) return 0; int c = p[0] >> 3, f = c < 12 ? new[] { 480, 960, 1920, 2880 }[c & 3] : c < 16 ? new[] { 480, 960 }[c & 1] : new[] { 120, 240, 480, 960 }[c & 3]; int n = (p[0] & 3) == 0 ? 1 : (p[0] & 3) < 3 ? 2 : p.Length > 1 ? p[1] & 63 : 0; return Math.Min(5760, f * n);
        }
        void Read(byte[] t)
        {
            int p = 8; string S() { int n = BitConverter.ToInt32(t, p); p += 4; if (n < 0 || n > t.Length - p) throw new FormatException(); var s = Encoding.UTF8.GetString(t, p, n); p += n; return s; } S(); int c = BitConverter.ToInt32(t, p); p += 4; string Cut(string s) => s.Length > 300 ? s.Substring(0, 300) : s;
            for (int i = 0; i < Math.Min(c, 500); i++)
            {
                var s = S(); int e = s.IndexOf('='); if (e <= 0) continue; string v = s.Substring(e + 1).Trim(); if (v == "") continue;
                switch (s.Substring(0, e).ToUpperInvariant())
                {
                    case "TITLE": Title = Title ?? Cut(v); break; case "ARTIST": Artist = Artist == null ? Cut(v) : Cut(Artist + ", " + v); break; case "ALBUM": Album = Album ?? Cut(v); break;
                    case "METADATA_BLOCK_PICTURE": if (Cover == null) { var b = Convert.FromBase64String(v); int q = 4; int I() { int x = b[q] << 24 | b[q + 1] << 16 | b[q + 2] << 8 | b[q + 3]; q += 4; if (x < 0 || x > b.Length) throw new FormatException(); return x; } q += I(); q += I(); q += 16; int n = I(); if (n <= b.Length - q) Cover = b.Skip(q).Take(n).ToArray(); } break;
                }
            }
        }
        public void Seek(double sec)
        {
            long to = _base + _skip + (long)Math.Round(Math.Max(0, Math.Min(sec, 864000)) * 48000); _q.Clear(); _rest = null; _d.ResetState(); int k = _first; long g = _base;
            int lo = _first, hi = _p.Count - 1; while (lo <= hi) { int m = (lo + hi) / 2, x = m; while (x > _first && _p[x].Gran < 0) x--; if (_p[x].Gran >= 0 && _p[x].Gran <= to - 3840) { if (x + 1 > k) { k = x + 1; g = _p[x].Gran; } lo = m + 1; } else hi = m - 1; }      // 80 ms 앞에서부터 풀어야 소리가 제대로 섬
            if (k < _p.Count && _p[k].Cont && k > _first) { k--; while (k > _first && (_p[k].Gran < 0 || _p[k].Cont)) k--; long b = _base; for (int i = k - 1; i >= _first; i--) if (_p[i].Gran >= 0) { b = _p[i].Gran; break; } g = b; }
            _page = k; _gran = g; _drop = to;
        }
        /// <summary>다음 소리를 q 에 더함 (48 kHz 스테레오). 끝이면 false</summary>
        public bool More(List<float> q)
        {
            var p = Packet(); if (p == null || _gran >= _end) return false; int n; try { n = _d.Decode(new ReadOnlySpan<byte>(p), _o.AsSpan(), 5760, false); } catch (Exception ex) when (ex is OpusException || ex is ArgumentException || ex is IndexOutOfRangeException) { n = Len(p); Array.Clear(_o, 0, n * 2); }      // 깨진 조각은 그만큼 조용히
            long a = Math.Max(_gran, _drop), b = Math.Min(_gran + n, _end); for (long i = a; i < b; i++) { int k = (int)(i - _gran) * 2; q.Add(_o[k] * _gain); q.Add(_o[k + 1] * _gain); } _gran += n; return true;
        }
        public void Dispose() { _f.Dispose(); _d?.Dispose(); }
    }
}
