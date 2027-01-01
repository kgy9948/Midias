// 작은 저장 파일들: 쓰는 도중에 꺼져도 옛것이 남게 쓰고, 읽을 수 없는 파일은 버리지 않고 앞의 것(.bak)으로 이어 감
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using NowKit;

namespace Midias
{
    public static class Store
    {
#if LINUX
        static bool MoveFileEx(string from, string to, int flags) { File.SetUnixFileMode(from, UnixFileMode.UserRead | UnixFileMode.UserWrite); File.Move(from, to, true); return true; }
#else
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool MoveFileEx(string from, string to, int flags);
#endif
        /// <summary>다 쓴 뒤 한 번에 바꿔 넣음. keep: 바꾸기 전의 것을 .bak 으로 남김</summary>
        public static void Write(string path, string text, bool keep = false)
        {
            string tmp = path + ".tmp"; var b = new UTF8Encoding(false).GetBytes(text);
            using (var f = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None)) { f.Write(b, 0, b.Length); f.Flush(true); }
            if (keep && File.Exists(path)) try { File.Copy(path, path + ".bak", true); } catch (IOException) { }
            for (int i = 0; ; i++) { if (MoveFileEx(tmp, path, 9)) return; int e = Marshal.GetLastWin32Error(); if (i >= 5) throw new IOException("저장 실패 " + e); System.Threading.Thread.Sleep(40); }      // 백신 · 동기화 프로그램이 잠깐 붙잡고 있을 때
        }
        /// <summary>JSON 읽기. 깨져 있으면 그 파일을 .broken 으로 남겨 두고 .bak 을 읽음. 없으면 null</summary>
        public static object Read(string path)
        {
            foreach (var p in new[] { path, path + ".bak" })
            {
                if (!File.Exists(p)) continue; for (int i = 0; i < 5; i++)
                {
                    try { var o = MiniJson.Parse(File.ReadAllText(p, Encoding.UTF8)); if (o != null) return o; }
                    catch (IOException) when (i < 4) { System.Threading.Thread.Sleep(40); continue; } catch { }
                    break;
                }
                if (p == path) { Kit.Log("저장 파일이 깨져 있음: " + Path.GetFileName(path)); try { File.Copy(p, path + ".broken", true); } catch { } }
            }
            return null;
        }
        public static Dictionary<string, object> Map(string path) => MiniJson.Obj(Read(path)) ?? new Dictionary<string, object>();
        /// <summary>너무 많아지면 먼저 들어온 것부터 줄임</summary>
        public static void Trim(Dictionary<string, object> d, int max) { if (d.Count > max) foreach (var k in d.Keys.Take(d.Count - max * 9 / 10).ToList()) d.Remove(k); }
    }

    /// <summary>어떤 글자표로 적었는지 적혀 있지 않은 옛 글 (가사 파일 · 음악 태그)</summary>
    public static class OldText
    {
        static readonly Encoding Utf = new UTF8Encoding(false, true);
        static Encoding Strict(int cp) => Encoding.GetEncoding(cp, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback);
        static string Try(Encoding e, byte[] b) { try { return e.GetString(b); } catch (ArgumentException) { return null; } }
        public static string Read(string path) => Decode(File.ReadAllBytes(path));
        public static string Decode(byte[] b)
        {
            if (b.Length >= 3 && b[0] == 0xEF && b[1] == 0xBB && b[2] == 0xBF) return Encoding.UTF8.GetString(b, 3, b.Length - 3);
            if (b.Length >= 2 && b[0] == 0xFF && b[1] == 0xFE) return Encoding.Unicode.GetString(b, 2, b.Length - 2); if (b.Length >= 2 && b[0] == 0xFE && b[1] == 0xFF) return Encoding.BigEndianUnicode.GetString(b, 2, b.Length - 2);
            return Try(Utf, b) ?? Legacy(b);
        }
        /// <summary>한국어(949) · 일본어(932) · 서유럽(1252) 가운데 가장 그럴듯한 것</summary>
        public static string Legacy(byte[] b)
        {
            string ko = Try(Strict(949), b), ja = Try(Strict(932), b), la = Encoding.GetEncoding(1252).GetString(b); double k = ko == null ? -1e9 : 0, j = ja == null ? -1e9 : 0, l = 0;
            if (ko != null) foreach (char c in ko) if (c >= 0x80) k += c >= 0xAC00 && c <= 0xD7A3 ? Common(c) ? 2 : -1 : c >= 0x4E00 && c < 0xA000 ? 0 : c >= 0x2000 && c < 0x3130 ? 0 : -1;
            if (ja != null) foreach (char c in ja) if (c >= 0x80) j += c >= 0x3041 && c <= 0x30FC ? 2 : c >= 0x4E00 && c < 0xA000 ? .5 : c >= 0xFF61 && c <= 0xFF9F ? -1 : 0;
            for (int i = 0; i < b.Length; i++) if (b[i] >= 0x80) l += b[i] >= 0xC0 && (i == 0 || b[i - 1] < 0x80) && (i + 1 == b.Length || b[i + 1] < 0x80) ? 1 : -.5;
            return k >= j && k >= l && ko != null ? ko : j >= l && ja != null ? ja : l > -1e8 && ko == null && ja == null || l > 0 ? la : Encoding.GetEncoding(949).GetString(b);
        }
        /// <summary>KS X 1001 에 있는 자주 쓰는 한글인지</summary>
        static bool Common(char c) { var x = Encoding.GetEncoding(949).GetBytes(new[] { c }); return x.Length == 2 && x[0] >= 0xB0 && x[0] <= 0xC8 && x[1] >= 0xA1; }
    }
}
