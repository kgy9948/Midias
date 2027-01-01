// 음악 파일 읽기 (MusiConnect 로 파일을 나눌 때): libsndfile (소리 서버와 함께 늘 깔려 있음: WAV · FLAC · OGG · Opus · 새 판은 MP3) → 안 되면 시스템의 ffmpeg (M4A · AAC · WMA · 옛 판의 MP3)
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using NowKit;

namespace Midias.Audio
{
    static unsafe class Snd
    {
        [StructLayout(LayoutKind.Sequential)] public struct Info { public long Frames; public int Rate, Ch, Format, Sections, Seekable; } const string L = "libsndfile.so.1";
        [DllImport(L)] public static extern IntPtr sf_open([MarshalAs(UnmanagedType.LPUTF8Str)] string p, int mode, Info* i); [DllImport(L)] public static extern int sf_close(IntPtr f); [DllImport(L)] public static extern long sf_readf_float(IntPtr f, float* b, long n); [DllImport(L)] public static extern long sf_seek(IntPtr f, long n, int from); [DllImport(L)] public static extern byte* sf_get_string(IntPtr f, int what);
    }
    public sealed unsafe class AudioFile : IDisposable
    {
        public static readonly string[] Exts = { ".mp3", ".m4a", ".aac", ".flac", ".wav", ".wma", ".opus", ".ogg", ".mka", ".mp4" }; public int Rate, Ch; public double Dur; public bool Eof;
        readonly string _path; IntPtr _f; Process _p; Stream _o; Resample48 _rs; readonly List<float> _q = new(); int _qi; float[] _t = new float[0]; byte[] _by = new byte[0];
        public static string Ffmpeg => Kit.Which("ffmpeg");
        public AudioFile(string path)
        {
            _path = path; var i = new Snd.Info(); try { _f = Snd.sf_open(path, 0x10, &i); } catch (DllNotFoundException) { } if (_f != IntPtr.Zero && i.Ch is > 0 and <= 16) { Rate = i.Rate; Ch = i.Ch; Dur = i.Frames > 0 && i.Frames < long.MaxValue / 2 ? i.Frames / (double)i.Rate : 0; if (Rate != 48000) _rs = new Resample48(Rate); return; }
            if (_f != IntPtr.Zero) { Snd.sf_close(_f); _f = IntPtr.Zero; } if (!File.Exists(path)) throw new FileNotFoundException(path); if (Ffmpeg == null) throw new NotSupportedException(I18n.T("이 형식을 읽으려면 ffmpeg 꾸러미가 필요합니다.")); Rate = 48000; Ch = 2; Dur = Tags.Probe(path).dur; Launch(0);
        }
        /// <summary>곡이 끊김 없이 이어질 때 앞 파일의 샘플률 바꾸개를 이어받음 (Windows 판 AudioFile 과 같음)</summary>
        public Resample48 Carry { get => Eof ? _rs : null; set { if (value != null && _rs != null && value.Rate == Rate && _q.Count == 0) _rs = value; } }
        void Launch(double at)
        {
            Kill(); var a = new List<string> { "-nostdin", "-v", "error" }; if (at > 0) { a.Add("-ss"); a.Add(at.ToString("0.###", CultureInfo.InvariantCulture)); } a.AddRange(new[] { "-i", _path, "-map", "0:a:0", "-f", "f32le", "-ar", "48000", "-ac", "2", "pipe:1" }); var s = Kit.Psi(Ffmpeg, a); s.RedirectStandardOutput = s.RedirectStandardError = true; _p = Process.Start(s); _p.ErrorDataReceived += (x, e) => { }; _p.BeginErrorReadLine(); _o = _p.StandardOutput.BaseStream;
        }
        void Kill() { if (_p == null) return; try { _p.Kill(); } catch (InvalidOperationException) { } _p.Dispose(); _p = null; }
        public void Seek(double sec) { _q.Clear(); _qi = 0; Eof = false; _rs?.Reset(); if (_f != IntPtr.Zero) Snd.sf_seek(_f, (long)(Math.Max(0, sec) * Rate), 0); else Launch(Math.Max(0, sec)); }
        bool More()
        {
            if (_qi > 0) { _q.RemoveRange(0, _qi); _qi = 0; } const int N = 4096; if (_f != IntPtr.Zero)
            {
                if (_t.Length < N * Ch) _t = new float[N * Ch]; long n; fixed (float* p = _t) n = Snd.sf_readf_float(_f, p, N); if (n <= 0) return false;
                for (int i = 0; i < n; i++) { float l, r; if (Ch == 1) l = r = _t[i]; else { l = _t[i * Ch]; r = _t[i * Ch + 1]; if (Ch >= 6) { float c = _t[i * Ch + 2] * .7f; l = (l + c + _t[i * Ch + 4] * .7f) * .42f; r = (r + c + _t[i * Ch + 5] * .7f) * .42f; } } if (_rs != null) _rs.Push(l, r, _q); else { _q.Add(l); _q.Add(r); } } return true;
            }
            if (_by.Length == 0) _by = new byte[N * 8]; int have = 0, k; while (have < _by.Length && (k = _o.Read(_by, have, _by.Length - have)) > 0) have += k; have -= have % 8; if (have == 0) return false; _q.AddRange(MemoryMarshal.Cast<byte, float>(_by.AsSpan(0, have))); return true;
        }
        /// <summary>48 kHz 스테레오 n 프레임. 돌려준 수가 모자라면 끝</summary>
        public int Read(float[] dst, int off, int n) { int o = 0; while (o < n) { if (_qi >= _q.Count && (Eof || !More())) { Eof = true; break; } int c = Math.Min(n - o, (_q.Count - _qi) / 2); if (c == 0) continue; _q.CopyTo(_qi, dst, off * 2 + o * 2, c * 2); _qi += c * 2; o += c; } return o; }
        public void Dispose() { if (_f != IntPtr.Zero) { Snd.sf_close(_f); _f = IntPtr.Zero; } Kill(); }
    }
    public static class Tags
    {
        public static (double dur, string title, string artist, string album) Probe(string path)
        {
            string f = Kit.Which("ffprobe"); if (f == null || Kit.Run(f, new[] { "-v", "error", "-of", "json", "-show_entries", "format=duration:format_tags=title,artist,album", path }, out var o, 8000) != 0) return default; try { var j = MiniJson.Get(MiniJson.Parse(o), "format"); double.TryParse(MiniJson.Str(j, "duration"), NumberStyles.Any, CultureInfo.InvariantCulture, out var d); string T(string k) => (MiniJson.Obj(MiniJson.Get(j, "tags"))?.FirstOrDefault(x => x.Key.Equals(k, StringComparison.OrdinalIgnoreCase)))?.Value as string; return (d, T("title"), T("artist"), T("album")); } catch (Exception) { return default; }
        }
        public static unsafe Track Read(string path, out byte[] art, bool cover = true)
        {
            var t = new Track { Title = Path.GetFileNameWithoutExtension(path) }; art = null; var i = new Snd.Info(); IntPtr f = IntPtr.Zero; try { f = Snd.sf_open(path, 0x10, &i); } catch (DllNotFoundException) { } string ti = null, ar = null, al = null;
            if (f != IntPtr.Zero) { string S(int k) { var p = Snd.sf_get_string(f, k); return p == null ? null : Marshal.PtrToStringUTF8((IntPtr)p)?.Trim(); } ti = S(1); ar = S(4); al = S(7); if (i.Frames > 0 && i.Rate > 0) t.Dur = i.Frames / (double)i.Rate; Snd.sf_close(f); }
            if (ti == null || t.Dur <= 0) { var p = Probe(path); ti ??= p.title; ar ??= p.artist; al ??= p.album; if (t.Dur <= 0) t.Dur = p.dur; } if (!string.IsNullOrWhiteSpace(ti)) t.Title = ti; t.Artist = ar ?? ""; t.Album = al ?? ""; if (cover) art = Inside(path) ?? Beside(path); return t;
        }
        /// <summary>폴더에 둔 표지 (cover · folder · front)</summary>
        public static byte[] Beside(string song) { try { string d = Path.GetDirectoryName(song); if (d == null) return null; var f = Directory.EnumerateFiles(d).FirstOrDefault(x => Path.GetFileNameWithoutExtension(x).ToLowerInvariant() is "cover" or "folder" or "front" && Path.GetExtension(x).ToLowerInvariant() is ".jpg" or ".jpeg" or ".png"); return f == null || new FileInfo(f).Length > 24 << 20 ? null : File.ReadAllBytes(f); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; } }
        /// <summary>MP3(ID3v2) · FLAC 안의 표지</summary>
        static byte[] Inside(string path)
        {
            try
            {
                using var f = File.OpenRead(path); var h = new byte[10]; if (f.Read(h, 0, 10) < 10) return null; if (h[0] == 'f' && h[1] == 'L' && h[2] == 'a' && h[3] == 'C') { f.Position = 4; while (true) { var b = new byte[4]; if (f.Read(b, 0, 4) < 4) return null; int n = b[1] << 16 | b[2] << 8 | b[3]; if ((b[0] & 127) == 6) { var d = new byte[n]; f.ReadExactly(d); int p = 4; int I() { int v = d[p] << 24 | d[p + 1] << 16 | d[p + 2] << 8 | d[p + 3]; p += 4; return v; } p += I(); p += I(); p += 16; int k = I(); return d.AsSpan(p, k).ToArray(); } if ((b[0] & 128) != 0) return null; f.Position += n; } }
                if (h[0] != 'I' || h[1] != 'D' || h[2] != '3' || h[3] < 3) return null; int all = h[6] << 21 | h[7] << 14 | h[8] << 7 | h[9]; if (all > 24 << 20) return null; var t = new byte[all]; f.ReadExactly(t); int o = 0;
                while (o + 10 < all && t[o] != 0) { string id = Encoding.ASCII.GetString(t, o, 4); int n = h[3] == 4 ? t[o + 4] << 21 | t[o + 5] << 14 | t[o + 6] << 7 | t[o + 7] : t[o + 4] << 24 | t[o + 5] << 16 | t[o + 6] << 8 | t[o + 7]; o += 10; if (n <= 0 || o + n > all) return null; if (id == "APIC") { int e = t[o], p = o + 1; while (t[p] != 0) p++; p += 2; if (e is 1 or 2) { while (t[p] != 0 || t[p + 1] != 0) p += 2; p += 2; } else { while (t[p] != 0) p++; p++; } return t.AsSpan(p, o + n - p).ToArray(); } o += n; }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or IndexOutOfRangeException or ArgumentException or OverflowException) { }
            return null;
        }
    }
}
