// 정확한 자리 찾기. Windows 는 mp3 와 자리표 없는 flac 에서 자리를 어림해서 1~4초 빗나감(적힌 시각도 틀림) → 가사가 어긋남.
//   mp3  : 프레임이 시작하는 곳을 모두 세어 두고, 찾는 자리의 프레임부터 시작하는 파일인 것처럼 엶
//   flac : 프레임을 세어 만든 자리표(SEEKTABLE)를 끼워 넣은 파일인 것처럼 엶. 사용자의 파일은 읽기만 함
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;

namespace Midias.Audio
{
    /// <summary>앞에 붙일 바이트 + 파일의 한 도막을 이어 하나로 보이게 (읽기만)</summary>
    sealed class Spliced : IStream, IDisposable
    {
        readonly byte[] _head; readonly FileStream _f; readonly long _from, _len; long _pos;
        public Spliced(string path, byte[] head, long from) { _f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16); _head = head; _from = from; _len = head.Length + Math.Max(0, _f.Length - from); }
        public void Read(byte[] b, int n, IntPtr got)
        {
            lock (_f)
            {
                int o = 0; while (o < n && _pos < _len) { int k; if (_pos < _head.Length) { k = (int)Math.Min(n - o, _head.Length - _pos); Buffer.BlockCopy(_head, (int)_pos, b, o, k); } else { _f.Position = _from + _pos - _head.Length; k = _f.Read(b, o, n - o); if (k <= 0) break; } o += k; _pos += k; }
                if (got != IntPtr.Zero) Marshal.WriteInt32(got, o);
            }
        }
        public void Seek(long d, int from, IntPtr at) { lock (_f) { _pos = Math.Max(0, from == 0 ? d : from == 1 ? _pos + d : _len + d); if (at != IntPtr.Zero) Marshal.WriteInt64(at, _pos); } }
        public void Stat(out System.Runtime.InteropServices.ComTypes.STATSTG s, int flag) => s = new System.Runtime.InteropServices.ComTypes.STATSTG { type = 2, cbSize = _len };
        public void Write(byte[] b, int n, IntPtr p) => throw new COMException("", unchecked((int)0x80030005)); public void SetSize(long n) => throw new COMException("", unchecked((int)0x80030005));
        public void CopyTo(IStream s, long n, IntPtr r, IntPtr w) => throw new NotImplementedException(); public void Commit(int f) { } public void Revert() { } public void LockRegion(long o, long n, int t) { } public void UnlockRegion(long o, long n, int t) { } public void Clone(out IStream s) => throw new NotImplementedException();
        public void Dispose() => _f.Dispose();
    }

    /// <summary>부호기가 앞뒤에 덧붙인 빈 소리 (앨범이 끊김 없이 이어지게 잘라 낼 몫). mp3 = LAME · Info 머리, m4a = 편집 목록(elst)</summary>
    static class Padded
    {
        /// <summary>lead: 앞에서 버릴 샘플, len: 그 뒤의 진짜 샘플 수. 모르면 false</summary>
        public static bool Of(string path, string ext, out double lead, out double len)
        {
            lead = len = 0; try { using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 14)) return ext == ".mp3" ? FrameMap.Lame(f, out lead, out len) : ext == ".m4a" && Mp4(f, out lead, out len); } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is IndexOutOfRangeException) { return false; }
        }
        static uint U(byte[] b, int o) => (uint)(b[o] << 24 | b[o + 1] << 16 | b[o + 2] << 8 | b[o + 3]);
        static bool Mp4(FileStream f, out double lead, out double len)
        {
            lead = len = 0; var h = new byte[16]; long at = 0; byte[] m = null; for (int i = 0; i < 200 && at + 8 <= f.Length; i++) { f.Position = at; if (f.Read(h, 0, 16) < 8) return false; long n = U(h, 0); if (n == 1) n = (long)U(h, 8) << 32 | U(h, 12); if (n == 0) n = f.Length - at; if (n < 8) return false; if (U(h, 4) == 0x6D6F6F76) { if (n > 64 << 20 || at + n > f.Length) return false; m = new byte[n]; f.Position = at; int o = 0, k; while (o < m.Length && (k = f.Read(m, o, m.Length - o)) > 0) o += k; break; } at += n; }
            if (m == null) return false; double scale = 0, media = 0, all = 0, seg = 0, from = 0; int edits = 0, tracks = 0;
            void Walk(int a, int b) { while (a + 8 <= b) { long n = U(m, a); uint t = U(m, a + 4); if (n < 8 || a + n > b) return; int e = a + (int)n, p = a + 8; if (t == 0x7472616B) tracks++; if (t == 0x7472616B || t == 0x65647473 || t == 0x6D646961) Walk(p, e); else if (t == 0x6D766864 && e - p >= 24) scale = U(m, p + (m[p] == 1 ? 20 : 12)); else if (t == 0x6D646864 && e - p >= 24) { media = U(m, p + (m[p] == 1 ? 20 : 12)); all = m[p] == 1 ? U(m, p + 28) : U(m, p + 16); } else if (t == 0x656C7374 && e - p >= 20) { edits = (int)U(m, p + 4); if (m[p] == 0) { seg = U(m, p + 8); from = (int)U(m, p + 12); } else if (e - p >= 24) { seg = ((double)U(m, p + 8) * 4294967296.0) + U(m, p + 12); from = ((double)(int)U(m, p + 16) * 4294967296.0) + U(m, p + 20); } } a = e; } }
            Walk(8, m.Length); if (tracks != 1 || edits != 1 || scale <= 0 || media <= 0 || from < 0 || from > media || seg <= 0) return false; lead = from / media; len = seg / scale; double exact = (all - from) / media; if (Math.Abs(exact - len) < .003) len = exact; return true;      // 초로 돌려줌
        }
    }

    sealed class FrameMap
    {
        /// <summary>Info · Xing 머리에 적힌 덧붙인 샘플 수 (초로 돌려줌). Windows 의 푸는 쪽이 처음에 한 프레임(1152)을 더 내놓음 (재어 봄)</summary>
        public static bool Lame(FileStream f, out double lead, out double len)
        {
            lead = len = 0; var h = new byte[10]; if (f.Read(h, 0, 10) < 10) return false; f.Position = AfterId3(Pad(h), 0); var b = new byte[8192]; int n = f.Read(b, 0, b.Length); Array.Resize(ref b, n); long i = First(b, out int rate, out int samples); if (i < 0) return false; int x = -1; foreach (int o in new[] { 36, 21, 13 }) if (i + o + 120 < n && (b[i + o] == 'X' && b[i + o + 1] == 'i' || b[i + o] == 'I' && b[i + o + 1] == 'n') && b[i + o + 3] == (b[i + o] == 'X' ? 'g' : 'o')) x = (int)i + o; if (x < 0 || (b[x + 7] & 1) == 0) return false;
            int fl = b[x + 7]; long frames = (long)b[x + 8] << 24 | (uint)(b[x + 9] << 16 | b[x + 10] << 8 | b[x + 11]); int q = x + 12 + ((fl & 2) != 0 ? 4 : 0) + ((fl & 4) != 0 ? 100 : 0) + ((fl & 8) != 0 ? 4 : 0); if (q + 24 > n || b[q] < 'A') return false; int d = b[q + 21] << 4 | b[q + 22] >> 4, p = (b[q + 22] & 15) << 8 | b[q + 23]; if (d == 0 && p == 0 || d > 3000 || frames < 2) return false; lead = (d + 1152.0) / rate; len = (frames * samples - d - p) / (double)rate; return len > 0;
        }
        public long[] Off; public int Samples, Rate; public bool Told; public double Dur => Off.Length * (double)Samples / Rate;      // Told: 길이를 적어 둔 머리 프레임이 있음
        const long Most = 400L << 20;
        static byte[] All(string path) { using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16)) { if (f.Length > Most) return null; var b = new byte[f.Length]; int o = 0, k; while (o < b.Length && (k = f.Read(b, o, b.Length - o)) > 0) o += k; return b; } }

        // ── mp3 ──
        static readonly int[] B1 = { 0, 32, 40, 48, 56, 64, 80, 96, 112, 128, 160, 192, 224, 256, 320 }, B2 = { 0, 8, 16, 24, 32, 40, 48, 56, 64, 80, 96, 112, 128, 144, 160 }, Hz = { 44100, 48000, 32000 };
        /// <summary>프레임 길이 (0 = 프레임이 아님)</summary>
        static int Frame(byte[] b, long i, out int rate, out int samples, out int kbps)
        {
            rate = samples = kbps = 0; if (i + 4 > b.Length || b[i] != 0xFF || (b[i + 1] & 0xE6) != 0xE2) return 0; int v = b[i + 1] >> 3 & 3, br = b[i + 2] >> 4, sr = b[i + 2] >> 2 & 3; if (v == 1 || br == 0 || br == 15 || sr == 3) return 0;
            bool one = v == 3; kbps = (one ? B1 : B2)[br]; rate = Hz[sr] / (one ? 1 : v == 2 ? 2 : 4); samples = one ? 1152 : 576; return samples / 8 * kbps * 1000 / rate + (b[i + 2] >> 1 & 1);
        }
        static long AfterId3(byte[] b, long i) { while (i + 10 < b.Length && b[i] == 'I' && b[i + 1] == 'D' && b[i + 2] == '3') i += 10 + ((b[i + 6] & 127) << 21 | (b[i + 7] & 127) << 14 | (b[i + 8] & 127) << 7 | b[i + 9] & 127) + ((b[i + 5] & 16) != 0 ? 10 : 0); return i; }
        static long First(byte[] b, out int rate, out int samples)
        {
            for (long i = AfterId3(b, 0); i + 4 < b.Length; i++) { int n = Frame(b, i, out rate, out samples, out _); if (n == 0) continue; int m = Frame(b, i + n, out int r2, out _, out _); if (m > 0 && r2 == rate && (i + n + m + 4 > b.Length || Frame(b, i + n + m, out int r3, out _, out _) > 0 && r3 == rate)) return i; }
            rate = samples = 0; return -1;
        }
        static bool Tagged(byte[] b, long i) { bool At(long o, string s) { if (o + 4 > b.Length) return false; for (int k = 0; k < 4; k++) if (b[o + k] != s[k]) return false; return true; } foreach (int o in new[] { 13, 21, 36 }) if (At(i + o, "Xing") || At(i + o, "Info")) return true; return At(i + 36, "VBRI"); }
        /// <summary>길이를 적어 두지 않은 mp3 인지 (앞부분만 봄)</summary>
        public static bool Untold(string path) { try { using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) { var h = new byte[10]; if (f.Read(h, 0, 10) < 10) return false; f.Position = AfterId3(Pad(h), 0); var b = new byte[16384]; int n = f.Read(b, 0, b.Length); Array.Resize(ref b, n); long i = First(b, out _, out _); return i >= 0 && !Tagged(b, i); } } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { return false; } }
        static byte[] Pad(byte[] h) { Array.Resize(ref h, 12); return h; }
        public static FrameMap Mp3(string path)
        {
            var b = All(path); if (b == null) return null; long i = First(b, out int rate, out int samples); if (i < 0) return null; var l = new List<long>(); bool told = Tagged(b, i); if (told) i += Frame(b, i, out _, out _, out _);
            while (i + 4 < b.Length)
            {
                int n = Frame(b, i, out int r, out _, out _); if (n == 0 || r != rate || i + n > b.Length) { if (i + 3 < b.Length && b[i] == 'T' && b[i + 1] == 'A' && b[i + 2] == 'G') break; i++; while (i + 4 < b.Length && !(Frame(b, i, out r, out _, out _) is int x && x > 0 && r == rate && (i + x + 4 > b.Length || Frame(b, i + x, out r, out _, out _) > 0))) i++; continue; }
                l.Add(i); i += n;
            }
            return l.Count == 0 ? null : new FrameMap { Off = l.ToArray(), Samples = samples, Rate = rate, Told = told };
        }

        // ── flac ──
        static readonly byte[] C8 = Crc(); static byte[] Crc() { var t = new byte[256]; for (int i = 0; i < 256; i++) { int c = i; for (int k = 0; k < 8; k++) c = (c & 128) != 0 ? c << 1 ^ 7 : c << 1; t[i] = (byte)c; } return t; }
        /// <summary>자리표가 없는 flac 이면 자리표를 넣은 머리와 소리가 시작하는 곳. 필요 없거나 모르는 모양이면 false</summary>
        public static bool Flac(string path, out byte[] head, out long from, out double[] starts)
        {
            head = null; from = 0; starts = null; var st = new List<double>(); var b = All(path); if (b == null) return false; long p = AfterId3(b, 0); if (p + 42 > b.Length || b[p] != 'f' || b[p + 1] != 'L' || b[p + 2] != 'a' || b[p + 3] != 'C') return false; p += 4; long info = p + 4; bool last = false;
            while (!last) { if (p + 4 > b.Length) return false; int t = b[p] & 127, n = b[p + 1] << 16 | b[p + 2] << 8 | b[p + 3]; last = b[p] >> 7 == 1; if (t == 3 && n > 0) return false; p += 4 + n; }
            if (p >= b.Length || b[info - 4] != 0 && b[info - 4] != 128) return false; int block = b[info] << 8 | b[info + 1], max = b[info + 2] << 8 | b[info + 3], rate = b[info + 10] << 12 | b[info + 11] << 4 | b[info + 12] >> 4; if (rate == 0 || block < 16) return false;
            from = p; var pts = new MemoryStream(); long due = 0, i = p; ulong want = 0; bool any = false;
            while (i + 16 < b.Length)
            {
                if (b[i] != 0xFF || (b[i + 1] & 0xFE) != 0xF8) { i++; continue; } bool vary = (b[i + 1] & 1) == 1; long q = i + 4; int f = b[q], more = 0; ulong num; if (f < 128) { num = (ulong)f; q++; } else { while ((f & 0x80 >> more) != 0) more++; if (more < 2 || more > 7 || q + more + 4 > b.Length) { i++; continue; } num = (ulong)(f & 0x7F >> more); for (int z = 1; z < more; z++) num = num << 6 | (uint)(b[q + z] & 63); q += more; }
                int bs = b[i + 2] >> 4, sr = b[i + 2] & 15; q += bs == 6 ? 1 : bs == 7 ? 2 : 0; q += sr == 12 ? 1 : sr == 13 || sr == 14 ? 2 : 0; byte c = 0; for (long z = i; z < q; z++) c = C8[c ^ b[z]]; if (q >= b.Length || c != b[q]) { i++; continue; }
                ulong at = vary ? num : num * (ulong)block; if (any && at < want) { i++; continue; } any = true; want = at + 1;
                if ((long)at >= due) { due = (long)at + rate; st.Add(at / (double)rate); void W(ulong x, int n) { for (int z = n - 1; z >= 0; z--) pts.WriteByte((byte)(x >> z * 8)); } W(at, 8); W((ulong)(i - p), 8); W((ulong)Math.Min(65535, max), 2); }
                i = q + 1;
            }
            if (pts.Length == 0 || pts.Length > 0xFFFFFF) return false; var o = new MemoryStream(); void Put(string s) { foreach (char ch in s) o.WriteByte((byte)ch); } Put("fLaC"); o.WriteByte(0); o.WriteByte(0); o.WriteByte(0); o.WriteByte(34); o.Write(b, (int)info, 34); o.WriteByte(128 | 3); o.WriteByte((byte)(pts.Length >> 16)); o.WriteByte((byte)(pts.Length >> 8)); o.WriteByte((byte)pts.Length); pts.WriteTo(o); head = o.ToArray(); starts = st.ToArray(); return true;
        }
    }
}
