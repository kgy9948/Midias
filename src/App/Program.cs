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
    internal static class Program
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

        static readonly string[] NeedApp = { "connect", "pair" };
        static int CliMain(string[] argv)
        {
            Cli.Begin(); I18n.Init(Kit.Get("lang", "auto")); var a = Cli.Parse(argv); string cmd = a.Count > 0 ? a[0].ToLowerInvariant() : "help";
            if (cmd == "help") { Help(); return 0; } if (cmd == "version") { Cli.Out("Midias " + Kit.Version); return 0; } if (cmd == "serve") return Serve();
            if (cmd == "play" || cmd == "open" || cmd == "connect") for (int i = 1; i < a.Count; i++) if (File.Exists(a[i]) || Directory.Exists(a[i])) a[i] = Path.GetFullPath(a[i]);      // 지금 폴더에 우연히 같은 이름의 파일이 있어도 기기 이름 · 숫자가 바뀌지 않게
            var r = Ipc.Call(a, 400);
            if (r == null)
            {
                bool play = a.Count > 1 && (cmd == "play" || cmd == "open") && (File.Exists(a[1]) || Directory.Exists(a[1]));
                if ((NeedApp.Contains(cmd) || play) && !(cmd == "connect" && a.Count > 1 && a[1] == "status"))
                {
                    // 계속 켜져 있어야 하는 일 → 알림 영역으로 켜고 다시 부탁
                    if (!Mono.Test) try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Path.Combine(Kit.ExeDir, "Midias.exe"), "--tray") { UseShellExecute = false }); } catch { }
                    for (int i = 0; i < 20 && r == null; i++) { Thread.Sleep(400); r = Ipc.Call(a, 200); } if (r == null) r = MiniJson.O("ok", false, "error", "not-running", "message", Cmds.Why("not-running")); else if (cmd == "connect") Thread.Sleep(100);
                }
                else for (int w = 0; w < 40 && r == null && !Instance.ForCli(); w++) { Thread.Sleep(250); r = Ipc.Call(a, 200); }      // 앱이 막 켜지는 중
                if (r == null && !Instance.Held) r = MiniJson.O("ok", false, "error", "not-running", "message", Cmds.Why("not-running"));
                else if (r == null) { Hub.Start(); string dev = null; int di = a.FindIndex(x => x == "--device" || x == "-d" || x == "--to"); bool remote = di >= 0 || cmd == "devices" || cmd == "status" || cmd == "transfer"; if (di >= 0 && di + 1 < a.Count) dev = a[di + 1]; for (int i = 0; i < (remote && Hub.Node.Peers.Count > 0 ? 40 : 6); i++) { Thread.Sleep(150); if (remote && Hub.Node.Peers.All(p => Hub.Node.LinkOf(p.Id)?.HasState == true || p.Fails > 0) && i > 5) break; } r = Cmds.Run(a); Hub.Stop(); }
            }
            bool ok = MiniJson.Bool(r, false, "ok"); if (Cli.Json) { Cli.JsonOut(r); return ok ? 0 : 1; } if (!ok) { Cli.Err(MiniJson.Str(r, "message") ?? "?"); return 1; } Print(cmd, r); return 0;
        }
        /// <summary>창 없이 켜 두기 (Ctrl+C 로 끝)</summary>
        static int Serve()
        {
            if (!Instance.First("")) { Cli.Err("Midias 가 이미 켜져 있습니다."); return 1; } var end = new ManualResetEvent(false); Hub.Start(); Cmds.Quit = () => end.Set(); Ipc.Serve(Cmds.Run); Console.CancelKeyPress += (s, e) => { e.Cancel = true; end.Set(); };
            Cli.Out("Midias " + Kit.Version + " · " + (Hub.Node.Port > 0 ? string.Join(", ", Hub.Node.MyAddrs()) : Hub.Node.Error)); end.WaitOne(); Ipc.Stop(); Hub.Stop(); return 0;
        }
        static string T(double s) => Ui.Time(s);
        static void Print(string cmd, J r)
        {
            if (MiniJson.Arr(MiniJson.Get(r, "devices")) is List<object> ds)
            {
                foreach (var o in ds)
                {
                    bool on = MiniJson.Bool(o, false, "online"); var s = DevState.From(MiniJson.Get(o, "state") ?? new J()); Cli.Out((on ? "● " : "○ ") + MiniJson.Str(o, "name") + (MiniJson.Bool(o, false, "me") ? "  (" + I18n.T("이 PC") + ")" : "") + (on ? s.Vol >= 0 ? "  " + I18n.T("볼륨") + " " + s.Vol + (s.Out != null ? " · " + s.Out.Name : "") : "" : "  " + I18n.T("꺼져 있거나 다른 네트워크")));
                    foreach (var p in s.Plays) Cli.Out("    " + (p.Playing ? "▶ " : "❚❚ ") + p.T.Title + (p.T.Artist != "" ? " — " + p.T.Artist : "") + "   " + T(p.Now) + (p.T.Dur > 0 ? " / " + T(p.T.Dur) : "") + "   [" + p.AppName + "]");
                }
            }
            else if (cmd == "pair" && MiniJson.Str(r, "code") is string c) { Cli.Out(I18n.T("코드") + ": " + c + "   (" + I18n.T("10분 동안, 연결 한 번") + ")"); Cli.Out(I18n.T("주소") + ": " + string.Join(", ", MiniJson.Arr(MiniJson.Get(r, "addresses")))); Cli.Out(I18n.T("링크") + ": " + MiniJson.Str(r, "link")); }
            else if (cmd == "volume" || cmd == "vol") { if (r.ContainsKey("volume")) Cli.Out(MiniJson.Num(r, 0, "volume") + (MiniJson.Bool(r, false, "mute") ? " (" + I18n.T("음소거") + ")" : "")); }
            else if (cmd == "night") { Cli.Out(MiniJson.Str(r, "text") ?? (r.ContainsKey("night") && MiniJson.Get(r, "night") == null ? I18n.T("걸어 둔 '자기 전' 이 없습니다.") : "OK")); }
            else if (MiniJson.Arr(MiniJson.Get(r, "today")) is List<object> ts) Cli.Table(new[] { "번호", "시각", "기기", "곡", "들은 곳" }, ts.Select(h => (IList<string>)new[] { MiniJson.Num(h, 0, "n").ToString(), (MiniJson.Str(h, "at") ?? "").Split('T').Last(), MiniJson.Str(h, "device"), MiniJson.Str(h, "title") + " — " + MiniJson.Str(h, "artist"), T(MiniJson.Num(h, 0, "resume")) }));
            else if (cmd == "rules") { foreach (var o in MiniJson.Arr(MiniJson.Get(r, "text")) ?? new List<object>()) Cli.Out((string)o); if (MiniJson.Str(r, "last") is string lw) Cli.Out("→ " + lw); }
            else if (MiniJson.Arr(MiniJson.Get(r, "volumes")) is List<object> vs) foreach (var o in vs) Cli.Out(MiniJson.Str(o, "name") + "   " + I18n.T("낮") + " " + (MiniJson.Get(o, "day") ?? "-") + " · " + I18n.T("밤") + " " + (MiniJson.Get(o, "night") ?? "-"));
            else if (MiniJson.Arr(MiniJson.Get(r, "levels")) is List<object> es) foreach (var o in es) Cli.Out(MiniJson.Str(o, "device") + "   " + (MiniJson.Get(o, "db") == null ? I18n.T("소리를 듣지 못함") : MiniJson.Num(o, 0, "db") + " dB · " + I18n.T("볼륨") + " " + MiniJson.Num(o, 0, "vol")));
            else if (MiniJson.Arr(MiniJson.Get(r, "history")) is List<object> hs) Cli.Table(new[] { "시각", "기기", "앱", "곡" }, hs.Select(h => (IList<string>)new[] { MiniJson.Str(h, "at").Replace('T', ' '), MiniJson.Str(h, "device"), MiniJson.Str(h, "app"), MiniJson.Str(h, "title") + " — " + MiniJson.Str(h, "artist") }));
            else if (MiniJson.Arr(MiniJson.Get(r, "outputs")) is List<object> os) foreach (var o in os) Cli.Out((MiniJson.Bool(o, false, "on") ? "● " : "○ ") + MiniJson.Str(o, "name"));
            else if (MiniJson.Arr(MiniJson.Get(r, "found")) is List<object> fs) foreach (var o in fs) Cli.Out(MiniJson.Str(o, "name") + "   " + MiniJson.Str(o, "address"));
            else if (MiniJson.Arr(MiniJson.Get(r, "queue")) is List<object> qs) foreach (var o in qs) Cli.Out((MiniJson.Bool(o, false, "now") ? "▶ " : "  ") + MiniJson.Str(o, "title") + " — " + MiniJson.Str(o, "artist"));
            else if (MiniJson.Get(r, "connect") is J cn) { Cli.Out("MusiConnect: " + (MiniJson.Str(cn, "role") == "host" ? I18n.T("주인") : I18n.T("참여 중") + " · " + MiniJson.Str(cn, "host"))); foreach (var m in MiniJson.Arr(MiniJson.Get(cn, "members")) ?? new List<object>()) Cli.Out("  " + MiniJson.Str(m, "name") + "  " + MiniJson.Str(m, "state") + "  " + I18n.T("어긋남") + " " + MiniJson.Num(m, 0, "err") + " ms · " + I18n.T("볼륨") + " " + MiniJson.Num(m, 0, "vol")); if (MiniJson.Str(r, "link") is string l) Cli.Out(I18n.T("초대 링크") + ": " + l); }
            else if (cmd == "lyrics" && r.ContainsKey("found")) { Cli.Out(MiniJson.Bool(r, false, "found") ? MiniJson.Bool(r, false, "synced") ? "♪ " + MiniJson.Str(r, "line") : I18n.T("시각이 없는 가사") : I18n.T("이 곡의 가사를 찾지 못했습니다.")); int sm = (int)MiniJson.Num(r, 0, "song_ms"), om = (int)MiniJson.Num(r, 0, "output_ms"); Cli.Out(I18n.T("가사 싱크") + ": " + I18n.T("이 곡") + " " + LyricView.Say(sm) + " · " + (MiniJson.Str(r, "output") ?? I18n.T("출력 장치")) + " " + LyricView.Say(om)); }
            else if (MiniJson.Str(r, "link") is string k) { Cli.Out(k); foreach (var w in MiniJson.Arr(MiniJson.Get(r, "web")) ?? new List<object>()) Cli.Out((string)w); }
            else if (MiniJson.Arr(MiniJson.Get(r, "result")) is List<object> cr) foreach (var o in cr) Cli.Out(MiniJson.Str(o, "device") + "  " + (MiniJson.Get(o, "late") == null ? I18n.T("소리를 듣지 못함") : I18n.T("보정") + " " + MiniJson.Num(o, 0, "offset") + " ms" + (MiniJson.Get(o, "left") == null ? "" : "  ·  " + I18n.T("남은 차이") + " " + MiniJson.Num(o, 0, "left") + " ms")));
            else Cli.Out("OK");
        }
        static void Help()
        {
            void H(string c, string d) => Cli.Out("  " + c.PadRight(50) + I18n.T(d)); Cli.Out("Midias " + Kit.Version + " — " + I18n.T(Kit.Meta.DescKo)); Cli.Out("");
            H("status | devices", "기기마다 재생 중인 음악"); H("play | pause | toggle | next | prev", "재생 조작"); H("play <링크 | 파일 | 폴더>", "유튜브 뮤직 · 스포티파이 링크나 음악 파일 재생"); H("seek <1:23 | +10 | -10>", "위치 옮기기"); H("volume [0-100 | +5 | -5] | mute | unmute", "볼륨"); H("shuffle on|off | repeat off|one|all | like", "섞기 · 반복 · 좋아요"); H("sleep <분 | off>", "취침 타이머"); H("night <분> [--to all|<기기,기기>] [--fade 180]", "자기 전: 여러 기기를 함께 줄이고 멈추기 (--fade 초)"); H("night status | more [10] | off", "누가 답했는지 · 미루기 · 끄기"); H("output [list | <이름>]", "소리 낼 장치"); H("queue | history [-n 20 | clear]", "대기열 · 들은 기록"); H("today [--ago 1] | today continue <번호> [--start]", "오늘의 줄 · 듣던 자리부터 이어 듣기"); H("rules [undo] | volumes [clear]", "이어 듣기 규칙 · 기억한 볼륨");
            H("transfer <어디서> <어디로>", "이어 듣기 (this = 이 PC)"); H("pair [show | new] | pair <주소> --code 123456", "기기 연결 (new = 새 코드)"); H("pair <midias://pair…> | nearby | forget <기기>", "QR 링크로 연결 · 근처 기기 · 연결 지우기"); Cli.Out("");
            H("connect start [--system | --app <이름> | --files <경로…>]", "MusiConnect 시작"); H("        [--to <기기,기기 | all | none>] [--own]", "함께 들을 기기 · 각자 앱으로"); H("        [--buffer 500] [--codec opus|pcm]", "버퍼(ms) · 소리 형식"); H("connect status | stop | leave | link | web on|off", "상태 · 끝내기 · 초대 링크 · 브라우저로 듣기"); H("connect add|remove <기기> | join <링크>", "기기 넣기 · 빼기 · 참여"); H("connect volume <0-100> | offset <ms | +1 | -1> [--device <기기>]", "볼륨 · 시간 보정"); H("connect clicks on|off | watch [off] [--mic <기기>]", "딸깍 소리로 견주기 · 듣는 동안 다시 재기 (실험실)"); H("connect calibrate [--mic <기기>]", "마이크로 자동 보정"); H("connect suggest <곡 이름이나 링크>", "곡 신청"); H("connect dj <기기 | off>", "방장 맡기기 · 되찾기"); H("connect dj play|pause|next|prev|back", "내가 방장일 때 조작 · 돌려주기"); H("connect even [--mic <기기>] | even undo", "방 소리 맞추기 · 되돌리기 (실험실)"); Cli.Out("");
            H("lyrics [show | offset <±ms | reset> [--output]]", "지금 줄 · 가사 창 · 싱크 맞추기 (이 곡만 | 이 장치로 듣는 모든 곡)"); H("serve", "창 없이 켜 두기"); H("version | help", ""); Cli.Out(I18n.T("공통") + ": --device <" + I18n.T("기기") + ">  --app <" + I18n.T("앱") + ">  --json");
        }
    }
}
