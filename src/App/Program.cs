// Midias: 모든 기기의 음악을 보고 · 제어하고 · 이어 듣기, 여러 기기에서 동시에 듣기 (MusiConnect)
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using NowKit;
using J = System.Collections.Generic.Dictionary<string, object>;

namespace Midias
{
    internal static partial class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
            Kit.Meta = new AppMeta
            {
                Name = "Midias", Repo = "kgy9948/Midias", Brand = Color.FromArgb(0xD1, 0x36, 0x4A), BrandDark = Color.FromArgb(0xDF, 0x74, 0x82), DescKo = "모든 기기의 음악을 보고 제어하고 이어 듣기", DescEn = "See, control and hand over the music on all your devices",
                UpdateKo = "바꾸는 동안 기기 연결이 잠깐 끊기고, 진행 중인 MusiConnect 는 끝납니다. 이 PC 의 유튜브 뮤직 · 스포티파이 재생은 그대로 이어집니다. 끝나면 폰과 태블릿이 저절로 다시 연결됩니다.",
                UpdateEn = "Your devices disconnect for a moment and a running MusiConnect session ends. YouTube Music or Spotify on this PC keeps playing. Phones and tablets reconnect by themselves afterwards.", NeedsAdmin = false, ExtraThemes = false, Cli = true, TrayArg = "--tray",
            };
            NowBoot.Load = () => Kit.GetBool("boot", true); NowBoot.Save = v => Kit.Set("boot", v); NowBoot.Quiet = () => DevShot.On;
            if (Updater.HandleApplyUpdate(args)) return 0; string a0 = args.Length > 0 ? args[0] : "";
            if (a0 == "--unregister") { try { Autostart.Set(false); Links2.Unregister(); Audio.Devices.Duck.Restore(); } catch { } return 0; }
            if (a0.StartsWith("--shot")) Application.ThreadException += (s, e) => { Kit.Log("오류: " + e.Exception); Environment.Exit(3); };   // 검수용 화면 찍기는 대화 상자에 멈춰 있지 않게
            if (args.Length >= 2 && a0 == "--shot") { DevShot.Run(args, () => { Demo.Start(); return new MainForm(); }); return 0; }
            if (args.Length >= 2 && a0 == "--shot-firstrun") { Demo.Start(); FirstRun.Shot(args[1], args.Contains("--en"), Setup.Steps); return 0; }
            if (a0 == "--help" || a0 == "-h" || a0 == "/?") return CliMain(new[] { "help" });
            bool demo = a0 == "--demo", tray = args.Contains("--tray"); string link = a0.StartsWith("midias://", StringComparison.OrdinalIgnoreCase) ? a0 : null;
            if (a0.Length > 0 && !a0.StartsWith("--") && link == null) return CliMain(args);
            if (!demo && !Instance.First(link != null ? "link:" + link : tray ? "tray" : "")) return 0;
            if (demo) Demo.Start(); else { Hub.Start(); Ipc.Serve(Cmds.Run); Links2.Register(); }
            MainForm.StartInTray = tray; MainForm.StartLink = link; Cmds.Quit = MainForm.QuitApp; Kit.RunGui(() => new MainForm()); Ipc.Stop(); Hub.Stop(); return 0;
        }
        static void StartApp() { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Path.Combine(Kit.ExeDir, "Midias.exe"), "--tray") { UseShellExecute = false }); }
    }
}
