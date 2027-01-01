// 명령 줄 ↔ 켜져 있는 Midias. 이 Windows 사용자만 쓸 수 있는 파이프, 한 줄 JSON 씩. 설정 폴더마다 따로 (포터블을 여러 개 켜도 섞이지 않음)
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Threading;
using NowKit;
using J = System.Collections.Generic.Dictionary<string, object>;

namespace Midias
{
    public static class Ipc
    {
#if LINUX
        static string Name => Path.Combine(Kit.RuntimeDir, "midias-" + Cr.Hex(Cr.Sha(Cr.U(Kit.DataDir)), 6) + ".sock");      // 유닉스 소켓: 이 사용자만
        static NamedPipeServerStream Open() => new NamedPipeServerStream(Name, PipeDirection.InOut, NamedPipeServerStream.MaxAllowedServerInstances, PipeTransmissionMode.Byte, PipeOptions.CurrentUserOnly);
        static NamedPipeClientStream Dial() => new NamedPipeClientStream(".", Name, PipeDirection.InOut, PipeOptions.CurrentUserOnly);
#else
        static string Name => "Midias." + Cr.Hex(Cr.Sha(Cr.U(Kit.DataDir.ToLowerInvariant())), 8);
        static PipeSecurity Mine() { var sec = new PipeSecurity(); sec.AddAccessRule(new PipeAccessRule(WindowsIdentity.GetCurrent().User, PipeAccessRights.FullControl, AccessControlType.Allow)); return sec; }
        static NamedPipeServerStream Open() => new NamedPipeServerStream(Name, PipeDirection.InOut, 8, PipeTransmissionMode.Byte, PipeOptions.None, 65536, 65536, Mine());
        static NamedPipeClientStream Dial() => new NamedPipeClientStream(".", Name, PipeDirection.InOut);
#endif
        static volatile bool _stop;
        public static void Serve(Func<List<string>, J> run)
        {
            for (int i = 0; i < 3; i++) new Thread(() =>
            {
                while (!_stop)
                {
                    try
                    {
                        using (var p = Open())
                        {
                            p.WaitForConnection(); var r = new StreamReader(p, new UTF8Encoding(false)); var line = r.ReadLine(); if (line == null) continue;
                            var a = (MiniJson.Arr(MiniJson.Get(MiniJson.Parse(line), "a")) ?? new List<object>()).OfType<string>().ToList(); var o = Cr.U(MiniJson.Write(run(a)) + "\n"); p.Write(o, 0, o.Length); p.Flush(); Drain(p);
                        }
                    }
                    catch (IOException) { } catch (Exception ex) { Kit.Log("명령 받기 오류: " + ex.Message); Thread.Sleep(500); }
                }
            }) { IsBackground = true, Name = "mn-ipc" }.Start();
        }
        static void Drain(NamedPipeServerStream p) { if (Path.DirectorySeparatorChar == '\\') p.WaitForPipeDrain(); }
        public static void Stop() => _stop = true;
        /// <summary>켜져 있지 않으면 null</summary>
        public static J Call(IEnumerable<string> a, int waitMs = 250)
        {
            try
            {
                using (var p = Dial())
                { p.Connect(waitMs); var b = Cr.U(MiniJson.Write(MiniJson.O("a", a.Cast<object>().ToList())) + "\n"); p.Write(b, 0, b.Length); p.Flush(); var line = new StreamReader(p, new UTF8Encoding(false)).ReadLine(); return line == null ? null : MiniJson.Obj(MiniJson.Parse(line)); }
            }
            catch (TimeoutException) { return null; } catch (IOException) { return null; } catch (UnauthorizedAccessException) { return null; }
        }
    }
}
