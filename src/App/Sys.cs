// Windows 와 만나는 자잘한 것: 하나만 켜기 · 로그온 때 자동 실행 · midias:// 주소
using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Microsoft.Win32;
using NowKit;

namespace Midias
{
    /// <summary>창은 하나만: 이미 켜져 있으면 data\open.req 에 할 일을 적어 두고 끝냄 → 켜져 있는 쪽이 창을 열고 그 일을 함</summary>
    public static class Instance
    {
        static Mutex _m; static FileSystemWatcher _w; static volatile Action<string> _open; static string Req => Path.Combine(Kit.DataDir, "open.req"); [DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(int pid);
        static string NameOf(string s) => @"Local\NAMU.LABS.Midias." + Cr.Hex(Cr.Sha(Cr.U(Kit.DataDir.ToLowerInvariant())), 6) + s;
        static bool Take() { try { var m = new Mutex(true, NameOf(""), out bool first); if (first) { _m = m; return true; } m.Dispose(); } catch (UnauthorizedAccessException) { } return false; }
        static bool CliBusy { get { try { if (!Mutex.TryOpenExisting(NameOf(".cli"), out var c)) return false; c.Dispose(); return true; } catch { return false; } } }
        static Mutex _cli; public static bool Held => _m != null;
        /// <summary>명령 줄이 앱 없이 스스로 연결점을 여는 동안. 앱(또는 다른 명령)이 켜져 있으면 false.
        /// 둘이 함께 열면 포트가 밀리고 기기 목록 파일을 서로 덮어써 짝지은 기기를 잃음</summary>
        public static bool ForCli() { _cli = _cli ?? new Mutex(false, NameOf(".cli")); if (Take()) return true; _cli.Dispose(); _cli = null; return false; }
        public static bool First(string what)
        {
            bool first = Take(); for (int i = 0; i < 120 && !first && CliBusy; i++) { Thread.Sleep(100); first = Take(); }      // 명령 하나가 잠깐 켜져 있는 것이면 끝나기를 기다림
            if (first) { try { File.Delete(Req); } catch { } return true; } if (what == "tray") return false;
            AllowSetForegroundWindow(-1); try { File.WriteAllText(Req, what ?? "", new UTF8Encoding(false)); } catch (Exception ex) { Kit.Log("창 열기 요청 실패: " + ex.Message); } return false;
        }
        /// <summary>창을 새로 만들 때마다(테마 · 언어 · 배율) 다시 불러야 함: 늘 지금 있는 창이 받음</summary>
        public static void Listen(Action<string> open)
        {
            _open = open; if (_w != null) return; _w = new FileSystemWatcher(Kit.DataDir, "open.req") { NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName };
            FileSystemEventHandler h = (s, e) => { for (int i = 0; i < 10; i++) try { if (!File.Exists(Req)) return; var t = File.ReadAllText(Req, Encoding.UTF8); File.Delete(Req); _open(t.Trim()); return; } catch (IOException) { Thread.Sleep(50); } catch { return; } }; _w.Created += h; _w.Changed += h; _w.EnableRaisingEvents = true; System.Threading.Tasks.Task.Run(() => h(null, null));      // 창을 만드는 동안 온 부탁
        }
    }
    public static class Autostart
    {
        const string Key = @"Software\Microsoft\Windows\CurrentVersion\Run"; static string Cmd => "\"" + Kit.ExePath + "\" --tray";
        public static bool On { get { try { using (var k = Registry.CurrentUser.OpenSubKey(Key)) return (k?.GetValue("Midias") as string)?.IndexOf(Kit.ExePath, StringComparison.OrdinalIgnoreCase) >= 0; } catch { return false; } } }
        public static void Set(bool on) { if (Mono.Test) return; try { using (var k = Registry.CurrentUser.CreateSubKey(Key)) if (on) k.SetValue("Midias", Cmd); else k.DeleteValue("Midias", false); } catch (Exception ex) { Kit.Log("자동 실행 바꾸기 실패: " + ex.Message); } }
    }
    /// <summary>midias:// (연결 QR · 초대 링크) 를 이 앱으로. 설치본에서만 등록</summary>
    public static class Links2
    {
        const string Key = @"Software\Classes\midias";
        public static void Register()
        {
            if (Mono.Test || Kit.Portable) return; try { string cmd = "\"" + Kit.ExePath + "\" \"%1\""; using (var o = Registry.CurrentUser.OpenSubKey(Key + @"\shell\open\command")) if (o?.GetValue("") as string == cmd) return; using (var k = Registry.CurrentUser.CreateSubKey(Key)) { k.SetValue("", "URL:Midias"); k.SetValue("URL Protocol", ""); using (var c = k.CreateSubKey(@"shell\open\command")) c.SetValue("", cmd); } } catch (Exception ex) { Kit.Log("링크 등록 실패: " + ex.Message); }
        }
        public static void Unregister() { try { using (var o = Registry.CurrentUser.OpenSubKey(Key + @"\shell\open\command")) if ((o?.GetValue("") as string)?.IndexOf(Kit.ExePath, StringComparison.OrdinalIgnoreCase) >= 0) { o.Close(); Registry.CurrentUser.DeleteSubKeyTree(Key, false); } } catch { } }
    }
}
