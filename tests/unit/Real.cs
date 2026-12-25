// 진짜 Windows API 가 되는지만 확인 (real): 곡 제목 · 소리 내용은 읽거나 남기지 않고, 스피커로는 들리지 않는 크기(-100 dBFS)만 냄
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using Midias.Audio;
using Midias.Sync;

namespace Midias.Tests
{
    static class Real
    {
        const double Hz = 1000, Amp = 1e-5;
        /// <summary>자식: 시각에 맞춘 아주 작은 소리를 냄. 위상 = 주인 시계 시각</summary>
        public static int Tone(int sec)
        {
            using (var o = new WasapiOut()) { o.Start(null, (b, n, dac) => { for (int i = 0; i < n; i++) b[i * 2] = b[i * 2 + 1] = (float)(Amp * Math.Sin(2 * Math.PI * Hz * ((dac + i * 1e9 / 48000) / 1e9 % 1))); }); Thread.Sleep(sec * 1000); Console.WriteLine("tone " + (o.Error ?? "ok") + " latency " + o.LatencyMs.ToString("0.0") + " ms drift " + o.DriftPpm.ToString("0") + " ppm"); return o.Error == null ? 0 : 1; }
        }
        /// <summary>자식: 소리 없이 미디어 세션만 하나 내놓는 시험용 플레이어 (지어낸 곡)</summary>
        public static int Player(int sec)
        {
            var mp = new Windows.Media.Playback.MediaPlayer(); mp.CommandManager.IsEnabled = false; var c = mp.SystemMediaTransportControls; var log = new List<string>(); double pos = 42; bool play = true;
            c.IsEnabled = c.IsPlayEnabled = c.IsPauseEnabled = c.IsNextEnabled = true; c.IsPreviousEnabled = false; var u = c.DisplayUpdater; u.Type = Windows.Media.MediaPlaybackType.Music; u.MusicProperties.Title = "유리 바다"; u.MusicProperties.Artist = "파도수집가"; u.MusicProperties.AlbumTitle = "여름의 끝"; u.Update();
            Action tell = () => { c.PlaybackStatus = play ? Windows.Media.MediaPlaybackStatus.Playing : Windows.Media.MediaPlaybackStatus.Paused; c.UpdateTimelineProperties(new Windows.Media.SystemMediaTransportControlsTimelineProperties { StartTime = TimeSpan.Zero, EndTime = TimeSpan.FromSeconds(187), MinSeekTime = TimeSpan.Zero, MaxSeekTime = TimeSpan.FromSeconds(187), Position = TimeSpan.FromSeconds(pos) }); };
            c.ButtonPressed += (s, e) => { log.Add(e.Button.ToString()); if (e.Button == Windows.Media.SystemMediaTransportControlsButton.Pause) play = false; if (e.Button == Windows.Media.SystemMediaTransportControlsButton.Play) play = true; tell(); }; c.PlaybackPositionChangeRequested += (s, e) => { pos = e.RequestedPlaybackPosition.TotalSeconds; log.Add("Seek"); tell(); }; c.ShuffleEnabled = false; c.ShuffleEnabledChangeRequested += (s, e) => { c.ShuffleEnabled = e.RequestedShuffleEnabled; log.Add("Shuffle"); };
            tell(); Thread.Sleep(sec * 1000); Console.WriteLine(string.Join(",", log)); return 0;
        }
        static double Level(List<float> x) { double s = 0, c = 0; int n = x.Count / 48 * 48; for (int i = 0; i < n; i++) { s += x[i] * Math.Sin(2 * Math.PI * Hz * i / 48000); c += x[i] * Math.Cos(2 * Math.PI * Hz * i / 48000); } return n == 0 ? 0 : 2 * Math.Sqrt(s * s + c * c) / n; }
        /// <summary>읽기만: 미디어 세션 · 출력 장치 · 볼륨 (아무것도 바꾸거나 틀지 않고, 곡 제목은 적지 않음)</summary>
        public static int Read() { using (var m = new Smtc(new ArtStore())) { Thread.Sleep(3500); var l = m.Plays(); Console.WriteLine("sessions " + l.Count + ", with a length " + l.Count(p => p.T.Dur > 0) + ", error " + (m.Error ?? "none")); Console.WriteLine("outputs " + Devices.Outputs().Count + ", volume readable " + (Devices.Volume >= 0)); return m.Error == null && Devices.Volume >= 0 ? 0 : 1; } }
        public static int Run()
        {
            int bad = 0; void Is(bool ok, string w) { Console.WriteLine((ok ? "  ok   " : "  FAIL ") + w); if (!ok) bad++; }
            using (var m = new Smtc(new ArtStore())) { Thread.Sleep(2500); var l = m.Plays(); Is(m.Error == null, "media session manager opens (" + l.Count + " session(s), " + l.Count(p => p.T.Dur > 0) + " with a length, " + l.Count(p => p.T.Art != null) + " with a picture, " + l.Count(p => p.Can.Contains("seek")) + " seekable)"); }
            var self = Process.GetCurrentProcess().MainModule.FileName; var alt = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(self), "tstplayer.exe"); System.IO.File.Copy(self, alt, true); System.IO.File.Copy(self + ".config", alt + ".config", true);
            var pl = Process.Start(new ProcessStartInfo(alt, "real-player 9") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, StandardOutputEncoding = System.Text.Encoding.UTF8 });
            using (var m = new Smtc(new ArtStore()))
            {
                Play mine() => m.Plays().FirstOrDefault(x => x.App.IndexOf("tstplayer", StringComparison.OrdinalIgnoreCase) >= 0); bool wait(Func<bool> f) { for (int i = 0; i < 50; i++) { if (f()) return true; Thread.Sleep(100); } return false; }
                Is(wait(() => mine() != null), "own test player shows up"); var p = mine(); if (p != null)
                {
                    Is(p.T.Title == "유리 바다" && p.T.Artist == "파도수집가" && p.T.Album == "여름의 끝", "title, artist, album"); Is(wait(() => Math.Abs(mine().T.Dur - 187) < .1) && mine().Playing && mine().Now > 41.5 && mine().Now < 50, "length and running position " + mine().Now.ToString("0.0")); p = mine(); Is(p.Can.Contains("next") && !p.Can.Contains("prev") && p.Can.Contains("seek"), "abilities: " + string.Join(" ", p.Can));
                    Is(m.Cmd(p.Sid, "pause", null) && wait(() => !mine().Playing), "pause"); Is(m.Cmd(p.Sid, "seek", 100.0) && wait(() => Math.Abs(mine().Now - 100) < 1), "seek"); Is(m.Cmd(p.Sid, "play", null) && wait(() => mine().Playing), "play"); Is(m.Cmd(p.Sid, "shuffle", true) && wait(() => mine().Shuffle == true), "shuffle"); Is(m.Cmd(p.Sid, "next", null), "next");
                }
                pl.WaitForExit(15000); Console.WriteLine("  player heard: " + pl.StandardOutput.ReadToEnd().Trim()); Is(wait(() => mine() == null), "closed player disappears");
            }
            var outs = Devices.Outputs(); Is(outs.Count > 0 && outs.Count(o => o.On) == 1, "output devices listed (" + outs.Count + ")"); Is(Devices.Volume >= 0, "volume readable"); Is(Com.ProcessLoopbackOk, "process loopback available");
            var me = Process.GetCurrentProcess().MainModule.FileName; var p1 = Process.Start(new ProcessStartInfo(me, "real-tone 9") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true }); Thread.Sleep(1500);
            var got = new List<float>(); double first = 0; object lk = new object(); int gaps = 0;
            using (var c = new Capture(CapKind.App, () => p1.Id, (s, n, t) => { lock (lk) { if (got.Count == 0) first = t; for (int i = 0; i < n; i++) got.Add(s[i * 2]); } }, () => gaps++))
            {
                Thread.Sleep(2500); Is(c.Error == null && c.Running, "app capture runs " + c.Error); List<float> a; lock (lk) a = got.ToList(); double lv = Level(a); Is(a.Count > 48000 && lv > Amp * .8 && lv < Amp * 1.2, "captured " + a.Count + " samples, level " + (lv / Amp).ToString("0.00") + " x");
                using (var d = new Devices.Duck("Midias.Tests.exe")) { Thread.Sleep(900); lock (lk) got.Clear(); Thread.Sleep(1200); lock (lk) a = got.ToList(); lv = Level(a) / Devices.Duck.Level; Is(lv > Amp * .7 && lv < Amp * 1.3, "lowered app still captured and restored to " + (lv / Amp).ToString("0.00") + " x"); }
                Thread.Sleep(500); lock (lk) got.Clear(); Thread.Sleep(800); lock (lk) a = got.ToList(); lv = Level(a); Is(lv > Amp * .8, "volume put back"); double noise = 0; for (int i = 48; i < a.Count; i++) noise = Math.Max(noise, Math.Abs(a[i] - a[i - 48])); Is(noise < Amp * .5, "no clicks (" + (noise / Amp).ToString("0.000") + ")");
            }
            p1.WaitForExit(12000); Console.WriteLine("  " + p1.StandardOutput.ReadToEnd().Trim()); Is(p1.ExitCode == 0, "WASAPI output runs");
            using (var c = new Capture(CapKind.System, null, (s, n, t) => { })) { Thread.Sleep(1200); Is(c.Running && c.Error == null, "whole-PC capture opens (sound discarded) " + c.Error); }
            return bad;
        }
    }
}
