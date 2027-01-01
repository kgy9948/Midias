// Midias — 리눅스. 명령줄은 ../src/App/Command.cs (Windows 판과 같은 코드)
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using NowKit;
using NowKit.UI;

namespace Midias
{
    static partial class Program
    {
        static readonly HashSet<string> Kit_ = new() { "autostart", "menu", "self-update" };
        [STAThread]
        static int Main(string[] args)
        {
            var meta = new AppMeta
            {
                Name = "Midias", Repo = "kgy9948/Midias", Brand = System.Drawing.Color.FromArgb(0xD1, 0x36, 0x4A), BrandDark = System.Drawing.Color.FromArgb(0xDF, 0x74, 0x82), DescKo = "모든 기기의 음악을 보고 제어하고 이어 듣기", DescEn = "See, control and hand over the music on all your devices",
                UpdateKo = "바꾸는 동안 기기 연결이 잠깐 끊기고, 진행 중인 MusiConnect 는 끝납니다. 이 PC 의 유튜브 뮤직 · 스포티파이 재생은 그대로 이어집니다. 끝나면 폰과 태블릿이 저절로 다시 연결됩니다.", UpdateEn = "Your devices disconnect for a moment and a running MusiConnect session ends. YouTube Music or Spotify on this PC keeps playing. Phones and tablets reconnect by themselves afterwards.",
                Categories = "AudioVideo;Audio;Network;", Mime = "x-scheme-handler/midias;", CanAutostart = true, Boot = () => (BootScene.Light, BootScene.Dark, BootScene.Ms, BootScene.Parts),
            };
            Kit.Meta = meta; string a0 = args.Length > 0 ? args[0] : ""; if (a0 == "--guard" && args.Length == 3) return Audio.Devices.Duck.Watch(args); if (a0 is "--help" or "-h") args = new[] { a0 = "help" };
#if NOWSHOT
            if (a0 == "--measure") return Audio.Measure.Run(args);
#endif
            if (a0.Length > 0 && !a0.StartsWith('-') && !a0.Contains("://") && !Kit_.Contains(a0)) return CliMain(args);
            return NowApp.Run(args, meta, () => { if (Shot.On) Demo.Start(); return new MainWindow(); }, null, Help);
        }
        /// <summary>계속 켜져 있어야 하는 명령: 창 없이 켜 둠 (화면이 없는 곳이면 serve)</summary>
        static void StartApp() { if (Environment.GetEnvironmentVariable("DISPLAY") is { Length: > 0 }) Kit.Spawn(Kit.LaunchPath, "--minimized"); else Kit.Spawn(Kit.LaunchPath, "serve"); }
    }
}
