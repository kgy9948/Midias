using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using Midias.Sync;
using NowKit;

namespace Midias.Tests
{
    static class Program
    {
        static int _ok, _bad;
        static void Is(bool c, string what) { if (c) _ok++; else { _bad++; Console.WriteLine("  FAIL " + what); } }
        static void Throws(string code, Action a, string what) { try { a(); Is(false, what + " (no error)"); } catch (WireException e) { Is(e.Code == code, what + " → " + e.Code); } catch (Exception e) { Is(false, what + " → " + e.GetType().Name + " " + e.Message); } }

        static int Main(string[] args)
        {
            Kit.Meta = new AppMeta { Name = "MidiasTests", Repo = "kgy9948/Midias", Brand = Color.Teal };
            if (args.Length > 0 && args[0] == "real-tone") return Real.Tone(int.Parse(args[1])); if (args.Length > 0 && args[0] == "real-player") return Real.Player(int.Parse(args[1])); if (args.Length > 0 && args[0] == "real") return Real.Run(); if (args.Length > 0 && args[0] == "real-read") return Real.Read(); if (args.Length > 2 && args[0] == "render") { Files.Render(args[1], args.Skip(2).ToArray()); return 0; } if (args.Length > 0 && args[0] == "probe") { if (args.Length > 1) Files.Fine(); else Files.Probe(); return 0; }
            var tests = new Dictionary<string, Action> { ["crypto"] = Crypto, ["links"] = LinksT, ["model"] = ModelT, ["position"] = PositionT, ["lyrics"] = LyricsT, ["pake"] = PakeT, ["wire"] = WireT, ["clock"] = ClockT, ["resampler"] = Resampler, ["capture"] = CaptureT, ["longrun"] = LongRun, ["codec"] = CodecT, ["ear"] = EarT, ["mark"] = MarkT, ["glide"] = GlideT, ["stream"] = StreamT, ["version"] = VersionT, ["night"] = NightT, ["today"] = TodayT, ["rules"] = RulesT, ["loud"] = LoudT, ["room"] = RoomT, ["gap"] = GapT, ["taps"] = TapsT, ["queue"] = () => Files.Queue(Is), ["seeks"] = () => Files.Seeks(Is), ["stores"] = () => Files.Stores(Is) };
            foreach (var t in tests)
            {
                if (args.Length > 0 && !args.Contains(t.Key)) continue;
                int b = _bad; var w = Stopwatch.StartNew(); try { t.Value(); } catch (Exception e) { _bad++; Console.WriteLine("  FAIL " + t.Key + ": " + e); }
                Console.WriteLine((_bad == b ? "ok   " : "BAD  ") + t.Key + "  " + w.ElapsedMilliseconds + " ms");
            }
            Console.WriteLine(_ok + " passed, " + _bad + " failed"); return _bad == 0 ? 0 : 1;
        }

        static void VersionT()
        {
            Is(Updater.Parse("v0.10.0") > Updater.Parse("v0.9.5"), "0.10.0 is newer than 0.9.5"); Is(Updater.Parse("0.9.5") < Updater.Parse("0.10.0") && Updater.Parse("0.10.0") < Updater.Parse("0.10.1"), "and the other way round");
        }
        static void NightT()
        {
            Is(Sleeper.Curve(0) == 1 && Sleeper.Curve(1) == 0 && Sleeper.Curve(.5) == .5, "curve ends"); double p = 1; bool down = true; for (double x = 0; x <= 1.2; x += .01) { double c = Sleeper.Curve(x); down &= c <= p + 1e-12; p = c; } Is(down, "never louder on the way down"); Is(1 - Sleeper.Curve(.1) < .03, "starts gently");
            // 0.9.x 의 상태에는 feat 가 없음 → 할 줄 아는 것이 없다고 봄. 새 상태를 예전 판이 읽어도 전부터 있던 값은 그대로
            var old = DevState.From(MiniJson.Parse("{\"t\":\"state\",\"plays\":[],\"vol\":30,\"sleep\":60}")); Is(!old.Has("night") && old.Night == null && old.Vol == 30 && old.Sleep == 60, "a 0.9 state");
            var s = new DevState { Vol = 30, Night = "ab12", Fading = true, SleepAt = Mono.Now + 90_000_000_000L }; foreach (var f in DevState.Mine) s.Feats.Add(f); var j = MiniJson.Parse(MiniJson.Write(s.ToJson())); var r = DevState.From(j); Is(r.Has("night") && r.Has("today") && r.Has("dj") && r.Night == "ab12" && r.Fading && r.Sleep > 85, "a 0.10 state"); Is(MiniJson.Num(j, 0, "sleep") > 85, "older versions still see the time left");
            var g = new Night.Group { Id = "x", Until = DateTime.UtcNow.AddMinutes(12), L = { new Night.Who { Name = "A", State = "ok" }, new Night.Who { Name = "B", State = "none" }, new Night.Who { Name = "C", State = "off" } } }; var t = Night.Say(g).Split('\n'); Is(t.Length == 3 && t[0].Contains("A") && t[0].Contains("12") && t[1].Contains("B") && t[2].Contains("C") && g.Bad.Count == 2, "says who didn't answer: " + string.Join(" / ", t));
            g.Done = true; g.L[0].State = "lost"; g.L[1].State = "stopped"; t = Night.Say(g).Split('\n'); Is(t.Length == 3 && t[0].Contains("B") && t[1].Contains("A") && t[2].Contains("C"), "and afterwards: " + string.Join(" / ", t));
        }
        static void TodayT()
        {
            History.Row R(string dev, double min, string title, double heard, double pos = 0, double dur = 200) => new History.Row { At = DateTime.Today.AddMinutes(min), Dev = dev, DevName = dev, Title = title, Artist = "a", Heard = heard, Pos = pos, Dur = dur };
            Is(R("me", 1, "x", 60, 80).Resume == 80 && R("me", 1, "x", 60, 190).Resume == 0 && R("me", 1, "x", 60, 2).Resume == 0 && R("me", 1, "x", 60, 500, 0).Resume == 500, "where to go on");
            var m = Today.Merge(new List<History.Row> { R("me", 10, "one", 200), R("p", 20, "Two (Live)", 200), R("p", 60, "two", 200), R("p", 80, "three", 100) }, new List<History.Row> { R("p", 20.5, "Two", 180, 180), R("p", 5, "outside", 60) }); Is(m.Count == 5 && m.Count(x => x.Title.StartsWith("Two")) == 1 && m.Single(x => x.Title == "Two").Pos == 180, "one row where both wrote it down, the device's own: " + string.Join(",", m.Select(x => x.Title)));
            double now = Math.Round((DateTime.UtcNow - new DateTime(1970, 1, 1)).TotalSeconds); var w = MiniJson.Obj(MiniJson.Parse("{\"now\":" + (now - 600) + ",\"rows\":[{\"at\":" + (now - 1200) + ",\"pkg\":\"com.x\",\"tr\":{\"title\":\"t\",\"artist\":\"a\",\"dur\":200,\"yt\":\"abcdefghijk\"},\"heard\":100,\"pos\":77},{\"at\":1,\"tr\":{\"title\":\"\"}},{\"at\":-5,\"tr\":{\"title\":\"q\",\"url\":\"javascript:1\"},\"pos\":1e99}]}"));
            var q = Today.Parse(w, "p", "폰"); Is(q.Count == 2 && Math.Abs((DateTime.Now - q[0].At).TotalSeconds - 600) < 5 && q[0].Track().Yt == "abcdefghijk" && q[0].Pos == 77 && q[1].Link == null, "a clock ten minutes behind is corrected, bad rows cleaned");
        }
        static void RulesT()
        {
            var bt = new OutDev { Id = "1", Name = "헤드폰", Kind = "bt" }; var other = new OutDev { Id = "2", Name = "이어폰", Kind = "head" }; Rule N(string on, string act, string o = "", string dev = "", int h1 = 0, int h2 = 24, bool use = true) => new Rule { On = on, Act = act, Out = o, Dev = dev, H1 = h1, H2 = h2, Use = use };
            var l = new List<Rule> { N("plug", "take"), N("plug", "take", "bt|헤드폰", "d1", 22, 7), N("unplug", "give", "", "d2", 18, 22), N("plug", "take", "head|이어폰", "d3", use: false) };
            Is(Rules.Pick(l, "plug", bt, 23) == l[1] && Rules.Pick(l, "plug", bt, 3) == l[1] && Rules.Pick(l, "plug", bt, 12) == l[0], "the named one first, over midnight too"); Is(Rules.Pick(l, "plug", other, 12) == l[0], "switched off is skipped"); Is(Rules.Pick(l, "unplug", bt, 19) == l[2] && Rules.Pick(l, "unplug", bt, 22) == null, "hours");
            var r = Rule.From(MiniJson.Parse(MiniJson.Write(l[1].ToJson()))); Is(r.Out == "bt|헤드폰" && r.Dev == "d1" && r.H1 == 22 && r.H2 == 7 && r.Use, "kept"); Is(Rule.From(MiniJson.Parse("{\"on\":\"unplug\",\"act\":\"give\"}")) == null && Rule.From(MiniJson.Parse("{\"act\":\"format\"}")) == null, "broken rules dropped"); Is(l.All(x => x.Say(d => "거실").Length > 5), "can be read");
            I18n.Init("ko"); Is(Ui.Jo("이어폰", "을", "를") == "이어폰을" && Ui.Jo("스피커", "을", "를") == "스피커를" && Ui.Ro("서울") == "서울로" && Ui.Ro("거실 태블릿") == "거실 태블릿으로" && Ui.Ro("폰 7") == "폰 7로" && Ui.Ro("PC") == "PC로", "particles");
        }
        static void LoudT()
        {
            var o = new OutDev { Id = "1", Name = "시험 " + Guid.NewGuid(), Kind = "bt", On = true }; Is(Loud.Get(o, false) == null, "nothing known"); Loud.Put(o, false, 40); Loud.Put(o, true, 15); Is(Loud.Get(o, false) == 40 && Loud.Get(o, true) == 15, "day and night apart"); Loud.Put(o, false, 0); Is(Loud.Get(o, false) == 40, "silence isn't learned"); var i = Loud.All().Single(x => x.Name == o.Name); Is(i.Day == 40 && i.Night == 15, "listed"); Is(Loud.IsNight(DateTime.Today.AddHours(23)) && Loud.IsNight(DateTime.Today.AddHours(6.5)) && !Loud.IsNight(DateTime.Today.AddHours(12)), "what night is"); Loud.Clear();
        }
        static void RoomT()
        {
            var r = new Random(3); double[] real = { .30, .12, .20 }; int gap = 48000; var rec = new float[gap * 9 + 48000]; for (int i = 0; i < rec.Length; i++) rec[i] = (float)((r.NextDouble() - .5) * .01);
            for (int k = 0; k < 9; k++) for (int d = 0; d < 2; d++) { int at = 24000 + k * gap + (d == 0 ? 480 : 480 + 700); for (int i = 0; i < Chirp.Len; i++) rec[at + i] += (float)(Chirp.At(i) * real[k % 3] * (d == 0 ? 1 : .3)); }
            var m = Ear.Measure(rec, x => x * 1e9 / 48000, 24000 * 1e9 / 48000, 1e9, 9); var lv = Ear.Levels(m, 3); Is(Enumerable.Range(0, 3).All(i => Math.Abs(20 * Math.Log10(lv[i] / real[i])) < .7), "loudness within 0.7 dB: " + string.Join(" ", lv.Select(x => x.ToString("0.000"))));
            var v = Ear.Even(lv); var after = Enumerable.Range(0, 3).Select(i => real[i] * v[i] * v[i] / 1e4).ToArray(); Is(v[1] == 100 && 20 * Math.Log10(after.Max() / after.Min()) < 1, "even afterwards: " + string.Join(" ", v)); Is(Ear.Even(new[] { 1, .001, 0 }).SequenceEqual(new[] { Ear.LowVol, 100, -1 }), "never turned down to nothing, unheard left alone"); Is(Ear.Levels(new List<double[]> { new[] { 1.0, 9 }, new[] { 1.0, 9 } }, 2) == null, "a 0.9 microphone doesn't tell loudness");
        }
        static string Wav(string f, params (double sec, double hz)[] parts)
        {
            var s = new List<short>(); foreach (var p in parts) { int n = (int)(p.sec * 48000); for (int i = 0; i < n; i++) s.Add(p.hz == 0 ? (short)0 : (short)(12000 * Math.Sin(2 * Math.PI * p.hz * i / 48000 + .5))); } using (var w = new BinaryWriter(File.Create(f))) { int b = s.Count * 2; w.Write("RIFF".ToCharArray()); w.Write(36 + b); w.Write("WAVEfmt ".ToCharArray()); w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(48000); w.Write(96000); w.Write((short)2); w.Write((short)16); w.Write("data".ToCharArray()); w.Write(b); foreach (var x in s) w.Write(x); } return f;
        }
        /// <summary>두 파일을 이어 재생한 소리에서 가장 긴 무음(ms)</summary>
        static double Silence(bool tight, string[] fs, out double total, out double lastPos)
        {
            using (var p = new FilePlayer { Tight = tight })
            {
                p.Add(fs); p.Play(true); double run = 0, worst = 0; long at = 0; total = 0; bool any = false; for (int k = 0; k < 48000 * 14 / Ring.Block; k++, at += Ring.Block) { var b = p.Block(at); for (int i = 0; i < Ring.Block; i++) { if (Math.Abs(b[i * 2]) > .001) { if (any) worst = Math.Max(worst, run); any = true; run = 0; total = (at + i) / 48000.0; } else run++; } }
                p.Heard(at, out lastPos, out _); return worst / 48;
            }
        }
        static void GapT()
        {
            string d = Path.Combine(Path.GetTempPath(), "midias-gap"); Directory.CreateDirectory(d); var a = Wav(Path.Combine(d, "a.wav"), (.8, 0), (2, 440), (1.2, 0)); var b = Wav(Path.Combine(d, "b.wav"), (.5, 0), (2, 660), (.4, 0)); var c = Wav(Path.Combine(d, "c.wav"), (1.013, 500)); var e = Wav(Path.Combine(d, "e.wav"), (1.007, 500));
            try
            {
                double plain = Silence(false, new[] { a, b }, out _, out _), tight = Silence(true, new[] { a, b }, out double end, out _); Is(plain > 1600 && plain < 1800, "off: silence stays as in the files, " + plain.ToString("0") + " ms"); Is(tight < 25 && Math.Abs(end - 4.03) < .1, "on: " + tight.ToString("0.0") + " ms between songs, ends at " + end.ToString("0.00"));
                Is(Silence(false, new[] { c, e }, out _, out _) < 2, "files without silence join without a gap even when it's off");
                using (var p = new FilePlayer { Tight = true }) { p.Add(new[] { a, b }); p.Play(true); long at = 0; for (; at < 48000 * 1; at += Ring.Block) p.Block(at); p.Heard(at, out double pos, out _); Is(Math.Abs(pos - 1.79) < .03, "position counts the skipped part: " + pos.ToString("0.00")); p.Seek(.2); var x = p.Block(at); Is(x.Take(200).All(v => Math.Abs(v) < .001), "seeking into the quiet part isn't jumped over"); }
                var q = Wav(Path.Combine(d, "q.wav"), (2, 0)); Silence(true, new[] { q, c }, out double t, out _); Is(t > .9 && t < 3.2, "a silent file doesn't get stuck");
            }
            finally { try { Directory.Delete(d, true); } catch { } }
        }
        static void TapsT()
        {
            Is(LyricsForm.OffsetFor(62.2, 60, 1) == 2000 && LyricsForm.OffsetFor(58.2, 60, 1) == -2000 && LyricsForm.OffsetFor(90, 60, 1) == null, "this line is now"); Is(LyricsForm.OffsetFor(63.2, 60, 1.5) is int o && Math.Abs(o - 1930) <= 10, "at another speed");
            var t = new Track { Title = "시각 " + Guid.NewGuid(), Artist = "시험", Dur = 90 }; string own = Path.Combine(Lyrics.Dir, t.Title + ".lrc"); File.WriteAllText(own, "첫 줄\n둘째 줄\n셋째 줄"); try { var l = Lyrics.Local(t); Is(l != null && !l.Synced && l.From == "file", "no times yet"); var m = Lyrics.SaveMine(t, new[] { "첫 줄", "둘째 줄", "셋째 줄" }, new[] { 1.5, 70.25, 69 }); Is(m.Synced && m.Lines[1].Key == 70.25 && m.Lines[2].Key == 70.25, "saved in order"); l = Lyrics.Local(t); Is(l.From == "mine" && l.Synced, "used from now on"); Is(File.ReadAllText(own) == "첫 줄\n둘째 줄\n셋째 줄", "the user's own file isn't touched"); Lyrics.DropMine(t); Is(!Lyrics.Local(t).Synced, "and back"); } finally { File.Delete(own); Lyrics.DropMine(t); }
        }
        static void Crypto()
        {
            using (var a = new Ecdh()) using (var b = new Ecdh())
            {
                Is(Cr.Same(a.Derive(b.Pub), b.Derive(a.Pub)), "ecdh same"); var bad = (byte[])b.Pub.Clone(); bad[5] ^= 1;
                bool thrown = false; try { a.Derive(bad); } catch { thrown = true; } Is(thrown, "point not on curve refused");
            }
            // NIST GCM 시험값 (AES-256, 96비트 nonce, 빈 글)
            using (var g = new Gcm(new byte[32])) { var o = new byte[16]; g.Encrypt(new byte[12], new byte[0], 0, 0, null, 0, 0, o, 0); Is(Cr.Hex(o) == "530f8afbc74536b9a963b4f1c4cb738b", "gcm vector"); }
            using (var g = new Gcm(Cr.Rand(32)))
            {
                var body = Cr.Rand(700); var p = Pkt.Seal(g, Pkt.Audio, 77, 3, 9, body, 700); Is(Cr.Same(Pkt.Open(g, p, p.Length), body), "packet round trip");
                foreach (int i in new[] { 0, 2, 5, 9, 20, p.Length - 1 }) { var q = (byte[])p.Clone(); q[i] ^= 4; Is(Pkt.Open(g, q, q.Length) == null, "tamper byte " + i); }
            }
            for (int i = 0; i < 1000; i++) { int c = Cr.Code(); if (c < 0 || c > 999999) Is(false, "code range"); }
        }

        static void LinksT()
        {
            Is(Links.YtId("https://music.youtube.com/watch?v=abcdefghijk&list=RD") == "abcdefghijk", "ytm"); Is(Links.YtId("https://www.youtube.com/watch?list=1&v=abc_efg-ijk") == "abc_efg-ijk", "v second");
            Is(Links.YtId("https://youtu.be/abcdefghijk?t=3") == "abcdefghijk", "short"); Is(Links.YtId("https://i.ytimg.com/vi/abcdefghijk/hq.jpg") == "abcdefghijk", "thumb");
            Is(Links.YtId("https://evil.example/watch?v=abcdefghijk") == null, "other host"); Is(Links.YtId("https://youtube.com.evil.example/watch?v=abcdefghijk") == null, "look-alike host");
            Is(Links.SpotifyUri("https://open.spotify.com/intl-ko/track/0123456789012345678901?si=x") == "spotify:track:0123456789012345678901", "spotify"); Is(Links.Web("javascript:alert(1)") == null && Links.Web("file:///c:/x") == null, "only http");
            Is(Links.Parse("이 노래! https://youtu.be/abcdefghijk")?.Yt == "abcdefghijk", "in text"); Is(Links.Parse("그냥 글") == null, "plain text");
            Is(Track.Norm("Blue Sky (Official Video)") == Track.Norm("blue  sky"), "norm"); Is(new Track { Title = "A", Artist = "Band - Topic" }.Same(new Track { Title = "a", Artist = "band" }), "topic");
        }
        static void ModelT()
        {
            var p = new Play { Sid = "s", App = "a", AppName = "앱", T = new Track { Title = "곡", Artist = "가수", Dur = 200, Yt = "abcdefghijk" }, Pos = 12.5, Playing = true, Shuffle = true, Repeat = "one", Like = 1 }; p.Can.Add("next"); p.Extra.Add(new KeyValuePair<string, string>("x", "y"));
            var s = new DevState { Vol = 40, SleepAt = Mono.Now + 60_000_000_000L }; s.Plays.Add(p); s.Outs.Add(new OutDev { Id = "1", Name = "스피커", On = true });
            var r = DevState.From(MiniJson.Parse(MiniJson.Write(s.ToJson()))); var q = r.Main;
            Is(q.T.Same(p.T) && q.T.Dur == 200 && Math.Abs(q.Now - 12.5) < .2 && q.Shuffle == true && q.Repeat == "one" && q.Like == 1 && q.Can.Contains("next") && q.Extra.Count == 1, "play round trip"); Is(r.Vol == 40 && r.Out.Name == "스피커" && r.Sleep > 55, "device round trip");
            var evil = DevState.From(MiniJson.Parse("{\"plays\":[{\"tr\":{\"title\":\"" + new string('x', 9000) + "\",\"yt\":\"../../etc\",\"url\":\"javascript:1\",\"art\":\"..\"},\"rate\":-5,\"repeat\":\"zzz\",\"pos\":1e99}]}")).Main; Is(evil.T.Title.Length == 300 && evil.T.Yt == null && evil.T.Url == null && evil.T.Art == null && evil.Rate == 1 && evil.Repeat == null, "bad values cleaned");
        }

        /// <summary>진짜 재생을 흉내 내고(재생 · 멈춤 · 옮기기 · 곡 바꿈 · 속도), 앱마다 다른 버릇으로 알린 값만 PosTrack 에 줌. 0.9.1 의 셈과 견줌</summary>
        static void PositionT()
        {
            // on: 재생/멈춤 때 위치를 적는가 (0 안 적음 · 1 바로 · 2 늦게) · every: 몇 초마다 적는가 (0 안 적음) · whole: 초 단위
            foreach (var h in new[] { (n: "writes at once", on: 1, every: 0.0, whole: false), (n: "writes late", on: 2, every: 0.0, whole: false), (n: "only on seek", on: 0, every: 0.0, whole: false), (n: "every 4 s", on: 0, every: 4.0, whole: false), (n: "whole seconds", on: 1, every: 1.0, whole: true) })
            {
                double bad = 0, oldBad = 0, all = 0, worst = 0; 
                for (int seed = 0; seed < 40; seed++)
                {
                    var r = new Random(seed); var k = new PosTrack(); double t = 1000, pos = 0, dur = 200, raw = 0, wrote = t, rd = dur; int song = 0, told = 0; bool play = true; string Key() => "song" + told + "|a"; bool rplay = true; double writeAt = 0, titleAt = double.MaxValue, evAt = 0, readAt = t, next = t + 8, tick = t; int step = 0; double calm = t; double est = 0, estAt = t; double[] again = { .3, 1, 3, 15 };
                    void Ev(bool ev) { if (ev && evAt == 0) evAt = t; readAt = Math.Min(readAt, t + .06); step = 0; }
                    for (; t < 1120; t += .01)
                    {
                        if (play) pos += .01;
                        if (t >= next)
                        {
                            next = t + 4 + r.NextDouble() * 8; calm = t + (h.on == 2 ? 1.2 : 0.5); int a = r.Next(5); double late = h.on == 2 ? .3 + r.NextDouble() * .6 : 0;
                            if (a <= 1) { play = !play; rplay = play; Ev(true); if (h.on > 0) writeAt = t + late; } else if (a == 2) { pos = 10 + r.NextDouble() * 150; writeAt = t + late; }
                            else if (a == 3) { song++; pos = 0; dur = 150 + r.Next(80); if (r.Next(2) == 0) { told = song; Ev(true); writeAt = t + .05 + late; } else { writeAt = t; titleAt = t + .1; } } else if (!play) { play = rplay = true; Ev(true); if (h.on > 0) writeAt = t + late; }
                        }
                        if (h.every > 0 && play && t >= tick) { tick = t + h.every * (h.whole ? .8 + r.NextDouble() * .4 : 1); writeAt = t; }
                        if (writeAt > 0 && t >= writeAt) { writeAt = 0; raw = h.whole ? Math.Floor(pos) : pos; wrote = t; rd = dur; Ev(false); } if (t >= titleAt) { titleAt = double.MaxValue; told = song; Ev(true); }
                        if (t >= readAt) { long now = (long)(t * 1e9); est = k.Feed(Key(), raw, (long)(wrote * 1e7), t - wrote, rd, rplay, 1, now, evAt > 0 ? (long)(evAt * 1e9) : 0); estAt = t; evAt = 0; readAt = t + again[Math.Min(step++, 3)]; }
                        if (t < calm) continue; double e = Math.Abs(k.At((long)(t * 1e9)) - pos), o = Math.Abs((rplay ? raw + t - wrote : raw) - pos); all += .01; if (e > .25) bad += .01; if (o > .25) oldBad += .01; worst = Math.Max(worst, e);
                    }
                }
                Console.WriteLine($"  {h.n,-15} off by more than 0.25 s: 0.9.1 {oldBad / all * 100,5:0.0} % of the time, now {bad / all * 100,5:0.00} % (worst {worst:0.00} s)"); Is(bad / all < (h.whole ? .2 : .005), h.n + " " + bad / all);
            }
            const long S = 1_000_000_000L; long st(double x) => (long)(x * 1e7); var p = new PosTrack(); p.Feed("a|x", 50, st(100), 0, 200, true, 1, 100 * S); double b = p.Feed("b|x", 50, st(100), 20, 200, true, 1, 120 * S, 120 * S); Is(b < .1, "new title starts at 0: " + b); b = p.Feed("b|x", 50, st(100), 25, 200, true, 1, 125 * S); Is(Math.Abs(b - 75) < .1, "only the title was corrected: " + b);
            p = new PosTrack(); p.Feed("a|x", 0, 0, 0, 0, true, 1, 100 * S); b = p.Feed("a|x", 0, 0, 0, 0, true, 1, 110 * S); Is(Math.Abs(b - 10) < .1, "app without positions: own clock " + b); b = p.Feed("a|x", 0, 0, 0, 0, false, 1, 115 * S, 114 * S); Is(Math.Abs(b - 14) < .1, "and pauses: " + b);
            p = new PosTrack(); for (int i = 0; i < 6; i++) b = p.Feed("a|x", i * 5 * 1.5, st(100 + i * 5), 0, 200, true, 1, (100 + i * 5) * S); Is(Math.Abs(p.Rate - 1.5) < .001, "learned speed " + p.Rate); b = p.Feed("a|x", 37.5, st(125), 4, 200, true, 1, 129 * S); Is(Math.Abs(b - 43.5) < .1, "and uses it " + b);
            p = new PosTrack(); p.Feed("a|x", 10, st(100), 0, 200, true, 1.25, 100 * S); b = p.Feed("a|x", 10, st(100), 4, 200, true, 1.25, 104 * S); Is(Math.Abs(b - 15) < .01, "told speed"); p.Seek(80, 104 * S); b = p.Feed("a|x", 10, st(100), 5, 200, true, 1.25, 105 * S); Is(Math.Abs(b - 81.25) < .01, "own seek before the app writes it " + b);
        }
        static void LyricsT()
        {
            var l = Lyric.Parse("[length:03:20.5]\n[offset:+200]\n[00:10.20]a\n[00:12.70][00:20.70]b\n[00:15.2]", "x"); Is(l.Synced && l.Lines.Count == 4 && Math.Abs(l.Lines[0].Key - 10) < 1e-9 && l.Lines[3].Value == "b" && Math.Abs(l.Dur - 200.5) < 1e-9, "parse"); Is(l.At(9.9) == -1 && l.At(10) == 0 && l.At(12.4) == 0 && l.At(12.5) == 1, "line at"); Is(l.At(12.35, 1) == 1 && l.At(12.1, 1) == 0 && l.At(12.35) == 0, "no flicker on small corrections"); Is(Math.Abs(l.Next(10) - 2.47) < 1e-6, "next line"); Is(l.Off(199) == 0 && Math.Abs(l.Off(190) - 10.5) < 1e-9, "other version");
            object V(double d, string syn, string plain = "p") => MiniJson.O("albumName", "A" + d, "duration", d, "syncedLyrics", syn, "plainLyrics", plain); var k = Lyrics.Rank(new[] { V(208, "[00:01.00]live"), V(201, null), V(201.5, "[00:01.00]right"), V(300, "[00:01.00]far"), V(199, null, null) }, 200); Is(k.Count == 3 && k[0].Dur == 201.5 && k[1].Dur == 201 && k[2].Dur == 208, "version order " + string.Join(",", k.Select(x => x.Dur)));
            Is(Lyrics.OriginalTitle("Example (Live) [2025 Remaster]") == "Example" && Lyrics.OriginalTitle("제목 - 리믹스") == "제목", "remove edition only");
            Is(Lyrics.OriginalTitle("Example (Part II)") == "Example (Part II)", "keep meaningful title");
            var edition = new Track { Title = "Example (Live)", Artist = "Test", Dur = 360 };
            object Candidate(string artist) => MiniJson.O("artistName", artist, "trackName", "Example", "duration", 210.0, "syncedLyrics", "[00:01]예시 1\n[00:02]예시 2");
            var alt = Lyrics.OtherRecordings(edition, new[] { Candidate("Test"), Candidate("Other") });
            Is(alt.Count == 1 && alt[0].Original && !alt[0].Synced && !alt[0].Text.Contains("00:"), "original without unrelated timing");
            Is(LyricMood.Detect("Film OST") == "cinema" && LyricMood.Detect("Boss BGM") == "game", "soundtrack mood");
            Is(LyricMood.Detect("Lost") == "" && LyricMood.Detect("Piano") == "soft" && LyricMood.Detect("댄스") == "energy", "mood boundaries");
            var unknown = new Track { Title = "Example", Artist = "Release", Dur = 210 };
            Is(!Lyrics.TitleMatches(unknown, new[] { Candidate("Test") }).Single().ManualOnly, "placeholder artist falls back to title and length");
            var other = MiniJson.O("artistName", "Else", "trackName", "Example", "duration", 211.0, "plainLyrics", "sample");
            Is(Lyrics.TitleMatches(unknown, new[] { Candidate("Test"), other }).All(v => v.ManualOnly), "ambiguous title needs confirmation");
            var bilingual = MiniJson.O("artistName","가수 (Singer)","trackName","노래 (Song)","duration",210.0,"plainLyrics","시험");
            var testSong = new Track { Title = "노래", Artist = "Singer", Dur = 210 };
            Is(!Lyrics.Alternatives(testSong, new[]{ bilingual }).Single().ManualOnly, "Korean bilingual artist");
            testSong.Artist = "Release";
            Is(Lyrics.Alternatives(testSong, new[]{ bilingual }).Single().ManualOnly, "no guess for unknown singer");
            Is(Lyrics.Names("노래 (Live)").Count() == 1, "edition is not alias");
            string Mood(string title, string artist = "") => LyricMood.Auto(new Track { Title = title, Artist = artist });
            Is(Mood("Never Gonna Give You Up (Official Video)") == "meme", "meme video");
            Is(Mood("Nyan Cat") == "pixel" && Mood("Bad Apple!!") == "mono", "meme looks");
            Is(Mood("All Star", "Other") == "night" && Mood("All Star","Smash Mouth") == "meme", "ambiguous song");
            Is(Mood("Life Will Change", "Lyn") == "p5" && Mood("게임 OST") == "game", "game priority");
            Is(Mood("Jazz") == "jazz" && Mood("K-pop") == "pop", "genre");
            Is(LyricMood.Styles.Skip(1).Where(x => x != "off").All(x => LyricMood.Ink(x,true) != 0 && LyricMood.Ink(x,false) != 0), "dark and light palettes");
            Is(Mood("Color Your Night") == "p3" && Mood("Reach Out To The Truth") == "p4", "standalone tracks");
            Is(Mood("ペルソナ４ Golden") == "p4" && Mood("P3R OST") == "p3" && Mood("페르소나 5") == "p5", "series metadata");
            Is(Mood("Heaven", "Other") == "night" && Mood("P50") == "night", "avoid ambiguous matches");
            var portal = new Track { Title="Portal 2 - Want You Gone", Artist="GLaDOS", Dur=130 };
            var hit = MiniJson.O("artistName","Aperture Science Psychoacoustic Laboratories","trackName","Want You Gone","duration",130.0,"plainLyrics","test");
            Is(!Lyrics.PortalOptions(portal,new[]{hit}).Single().ManualOnly,"portal alternate credit");
            portal.Dur = 136;
            Is(Lyrics.PortalOptions(portal,new[]{hit}).Single().ManualOnly,"portal alternate recording");
            portal.Artist = "Unrelated";
            Is(!Lyrics.PortalSong(portal),"unrelated recording");
            var demoTrack = new Track { Title="Example", Artist="Test", Dur=210 };
            var sample = MiniJson.O("trackName","Example","artistName","Test","duration",210.0,"syncedLyrics","[00:01.00]<00:01.25>시험");
            var secondary = Lyrics.Karalyr(demoTrack,new[]{sample});
            Is(secondary.First().Source=="Karalyr" && !secondary.First().Text.Contains("<00:"),"word cue conversion");
            var plainResult = Lyrics.Plain(demoTrack, MiniJson.O("lyrics","example"));
            Is(plainResult.Single().Original && !plainResult.Single().Synced,"plain result is untimed");
            Is(Lyrics.Plain(demoTrack,MiniJson.O("lyrics","<html>")).Count==0,"reject html");
            var combined = Lyrics.Combine(210, System.Threading.Tasks.Task.FromException<List<Lyrics.Version>>(new Exception()),
                System.Threading.Tasks.Task.FromResult(secondary), System.Threading.Tasks.Task.FromResult(plainResult)).GetAwaiter().GetResult();
            Is(combined.Count==2 && combined.First().Korean && combined.First().Synced,"failure isolation and deduplication");
            var rawVideo = new Track { Title="米津玄師 Kenshi Yonezu - KICKBACK", Artist="Kenshi Yonezu 米津玄師", Dur=193 };
            var japanese = Lyrics.QueryTrack(rawVideo);
            Is(japanese.Title == "KICK BACK" && rawVideo.Title.Contains("米津玄師"), "video credit order, preserve input");
            var jp = MiniJson.O("trackName","KICK BACK","artistName","米津玄師","duration",193.0,"plainLyrics","テスト");
            Is(!Lyrics.TitleMatches(japanese,new[]{jp}).Single().ManualOnly,"Japanese alias");
            Is(Lyrics.SameArtist("Kenshi Yonezu 米津玄師","Kenshi Yonezu - Topic"), "romanized credit");
            Is(Lyrics.SameArtist("아이유 (IU)", "IU") && Lyrics.SameArtist("周杰倫 Jay Chou", "周杰倫"), "Korean and Chinese credits");
            Is(Lyrics.Names("夜 (Night)").Contains("Night") && Lyrics.Names("Песня (Song)").Contains("Песня"),"bilingual titles");
            Is(!Lyrics.SameArtist("Other","米津玄師"),"different artist");
            japanese.Dur += 30;
            var reference = Lyrics.Alternatives(japanese,new[]{jp}).Single();
            Is(reference.Original && !reference.Synced && !reference.ManualOnly,"MV fallback without false timestamps");
            var gaho = Lyrics.QueryTrack(new Track { Title="가호(Gaho) - 시작 [이태원 클라쓰 OST] [가사/Lyrics]", Artist="웅키", Dur=202 });
            Is(gaho.Title=="시작" && Lyrics.ArtistQuery(gaho)=="Gaho", "Korean OST uploader is not singer");
            var conan = Lyrics.QueryTrack(new Track { Title="명탐정 코난(Detective Conan) - Hello Mr. My Yesterday", Artist="Uploader" });
            Is(conan.Title=="Hello Mr. My Yesterday" && conan.Artist=="", "show name not singer");
            Is(Lyrics.ManualRows(new[]{jp}, "LRCLIB").Single().Title=="KICK BACK","manual search keeps title regardless of duration");
            var vocal = Lyrics.QueryTrack(new Track { Title="Hiiragi Magnetite - Tetoris feat. Kasane Teto SV", Artist="柊マグネタイト", Dur=142 });
            Is(vocal.Title=="Tetoris" && Lyrics.SameArtist(vocal.Artist,"柊マグネタイト"), "Vocal synth credit and bilingual name");
            var plain = Lyric.Parse("first\n\nlast\n   \n\u200b\n" + new string('\n',160),"test");
            Is(plain.Lines.Count == 3 && plain.Lines.Last().Value == "last","trim trailing blank rows only");
            Is(Lyric.Parse("[00:01]first\n[00:03]","test").Lines.Count == 2,"keep timed end marker");
            var hint = new Track { Title = "Kakera", Artist = "Release", Dur = 147 };
            Is(Lyrics.KakeraHint(hint), "placeholder metadata hint");
            hint.Dur = 210;
            Is(!Lyrics.KakeraHint(hint), "same title different recording");
            unknown.Dur = 0;
            Is(Lyrics.TitleMatches(unknown, new[] { other }).Single().ManualOnly, "missing duration is ambiguous");
            var side = Path.Combine(Lyrics.Dir, Guid.NewGuid().ToString("N"));
            try
            {
                File.WriteAllText(side + ".en.lrc", "sample");
                Is(Lyrics.Local(unknown, side + ".wav").Lines.First().Value == "sample", "local English sidecar");
                File.WriteAllText(side + ".ko.lrc", "예시");
                Is(Lyrics.Local(unknown, side + ".wav").Lines.First().Value == "예시", "local Korean preference");
            }
            finally { File.Delete(side + ".en.lrc"); File.Delete(side + ".ko.lrc"); }
            var multilingual = Lyrics.Rank(new[] { V(200, "[00:01]sample"), V(201, null, "한국어 예시"), V(202, "[00:01]한글 예시", null), V(201, null, "한국어 예시") }, 200);
            Is(multilingual.Count == 3 && multilingual[0].Korean && multilingual[0].Synced && multilingual[1].Korean, "Korean preference and dedup");
            Is(!Lyrics.Rank(new[] { V(200, "sample"), V(212, "한글") }, 200)[0].Korean, "recording before language");
            Is(Lyrics.Rank(new[] { V(200, "sample", "한국어 예시") }, 200)[0].Korean, "plain Korean beside timed Latin");
            Is(Lyrics.ScriptOf("[ar:한국어]\n[00:01]テスト") == "일본어" && Lyrics.ScriptOf("Пример") == "키릴 문자", "script without metadata");
            Is(Lyrics.ScriptOf("sample\n한글") == "한국어 포함", "mixed script");
            var t = new Track { Title = "시험 곡 " + Guid.NewGuid(), Artist = "시험", Dur = 200 }; Lyrics.Keep(t, k[2]); var g = Lyrics.Local(t); Is(g != null && Math.Abs(g.Off(200) - 8) < .01, "kept with its length"); t.Dur = 260; Is(Lyrics.Local(t) == null, "not used for another recording"); System.IO.File.Delete(System.IO.Path.Combine(Lyrics.Dir, "_" + Cr.Hex(Cr.Sha(Cr.U(t.Key)), 8) + "-200.lrc"));
            var bt = new OutDev { Id = "1", Name = "이어폰 " + Guid.NewGuid(), Kind = "bt", On = true }; var sp = new OutDev { Id = "2", Name = "스피커", Kind = "speaker" }; Is(LyricSync.Out("d", "pc", bt) == LyricSync.BtDefault && LyricSync.Out("d", "pc", sp) == 0 && LyricSync.Out("d", "phone", bt) == 0, "bluetooth default"); LyricSync.SetOut("d", bt, 0); Is(LyricSync.Out("d", "pc", bt) == 0, "zero is remembered for a device"); LyricSync.SetOut("d", bt, null); LyricSync.SetSong(t, -300); Is(LyricSync.Song(t) == -300, "song"); LyricSync.SetSong(t, 0); Is(LyricSync.Song(t) == 0, "song reset");
            var p = Play.From(MiniJson.Parse(MiniJson.Write(new Play { Playing = true, Hold = true, Pos = 7 }.ToJson()))); Thread.Sleep(60); Is(p.Hold && Math.Abs(p.Now - 7) < .01, "hold stands still");
        }

        sealed class Door : IDoor
        {
            public DevInfo Me { get; set; } public Dictionary<string, byte[]> Keys = new Dictionary<string, byte[]>(); public byte[] Tok; public int Code = -1; public List<bool> Used = new List<bool>(); public int Max = 5;
            public byte[] PairKey(string id) => Keys.TryGetValue(id, out var k) ? k : null; public byte[] Token(string mode, string tid) => Tok != null && tid == Wire.TokenId(Tok) ? Tok : null;
            public int PinCode() { if (Code < 0) throw new WireException("closed"); return Code; } public void PinProof(int code, bool ok) { Used.Add(ok); if (!ok) throw new WireException("code", Max - Used.Count(u => !u)); } public bool TakeToken(string tid) { if (Token("qr", tid) == null) return false; Once = Tok; Tok = null; return true; } public byte[] Once; public void Paired(DevInfo w, byte[] k) => Keys[w.Id] = k;
        }
        static Channel[] Shake(Door d, string mode, byte[] psk, int code, Func<TcpClient, TcpClient> via = null)
        {
            var l = new TcpListener(IPAddress.Loopback, 0); l.Start(); var c = new TcpClient(); c.Connect((IPEndPoint)l.LocalEndpoint); var s = l.AcceptTcpClient(); l.Stop(); Channel sc = null;
            var t = Task.Run(() => { try { Channel.ReadAll(s.GetStream(), new byte[4], 4); sc = Wire.Accept(s, d); } catch { s.Close(); } });
            try { var cc = Wire.Connect(c, new DevInfo { Id = "aaaaaaaaaaaaaaaa", Name = "가", Kind = "phone" }, mode, psk, code); t.Wait(5000); return new[] { cc, sc }; } finally { t.Wait(5000); }
        }
        static byte[] Unhex(string s) => Enumerable.Range(0, s.Length / 2).Select(i => Convert.ToByte(s.Substring(i * 2, 2), 16)).ToArray();
        /// <summary>RFC 9382 부록 B 의 첫 P-256 예</summary>
        static void PakeT()
        {
            byte[] w = Unhex("2ee57912099d31560b3a44b1184b9b4866e904c49d12ac5042c97dca461b1a5f"), x = Unhex("43dd0fd7215bdcb482879fca3220c6a968e66d70b1356cac18bb26c84a78d729"), y = Unhex("dcb60106f276b02606d8ef0a328c02e4b629f84f89786af5befb0bc75b6e66be"), pa = Unhex("a56fa807caaa53a4d28dbb9853b9815c61a411118a6fe516a8798434751470f9010153ac33d0d5f2047ffdb1a3e42c9b4e6be662766e1eeb4116988ede5f912c"), pb = Unhex("06557e482bd03097ad0cbaa5df82115460d951e3451962f1eaf4367a420676d09857ccbc522686c83d1852abfa8ed6e4a1155cf8f1543ceca528afb591a1e0b7"), k = Unhex("12af7e89717850671913e6b469ace67bd90a4df8ce45c2af19010175e37eed69f75897996d539356e2fa6a406d528501f907e04d97515fbe83db277b715d3325");
            Is(Cr.Same(Pake.Share(x, w, true), pa), "RFC 9382 pA"); Is(Cr.Same(Pake.Share(y, w, false), pb), "RFC 9382 pB"); Is(Cr.Same(Pake.Common(x, w, pb, true), k) && Cr.Same(Pake.Common(y, w, pa, false), k), "RFC 9382 K");
            for (int i = 0; i < 20; i++) { int c = Cr.Code(); byte[] a = Pake.Secret(), b = Pake.Secret(), wc = Pake.W(c), wd = Pake.W((c + 1 + i) % 1000000); var sa = Pake.Share(a, wc, true); var s1 = Pake.Common(a, wc, Pake.Share(b, wc, false), true); if (!Cr.Same(s1, Pake.Common(b, wc, sa, false)) || Cr.Same(Pake.Common(a, wc, Pake.Share(b, wd, false), true), Pake.Common(b, wd, sa, false))) { Is(false, "pake " + c); return; } } Is(true, "20 random codes");
            var bad = (byte[])pa.Clone(); bad[63] ^= 1; foreach (var q in new[] { bad, new byte[64], new byte[63], null, Enumerable.Repeat((byte)255, 64).ToArray() }) { bool no = false; try { Pake.Common(y, w, q, false); } catch (System.Security.Cryptography.CryptographicException) { no = true; } Is(no, "bad point refused"); }
            var sw = System.Diagnostics.Stopwatch.StartNew(); for (int i = 0; i < 10; i++) { Pake.Share(x, w, true); Pake.Common(x, w, pb, true); } Console.WriteLine($"  one side of a pairing: {sw.ElapsedMilliseconds / 10.0:0} ms");
        }
        static void WireT()
        {
            var d = new Door { Me = new DevInfo { Id = "bbbbbbbbbbbbbbbb", Name = "나" }, Code = 482913 };
            var p = Shake(d, "pake", null, 482913); Is(p[0].NewKey != null && Cr.Same(p[0].NewKey, d.Keys["aaaaaaaaaaaaaaaa"]) && d.Used.SequenceEqual(new[] { true }), "pin pairs"); var key = p[0].NewKey;
            var big = Cr.Rand(300000); p[0].Send(MiniJson.O("t", "art", "h", "한글"), big); var m = p[1].Read(out var bin); Is(MiniJson.Str(m, "h") == "한글" && Cr.Same(bin, big), "binary message"); p[1].Send(MiniJson.O("t", "x")); Is(MiniJson.Str(p[0].Read(out _), "t") == "x", "reply"); p[0].Dispose(); p[1].Dispose();
            Throws("code", () => Shake(d, "pake", null, 482912), "one wrong digit"); Is(d.Used.Last() == false, "wrong code counted"); Throws("code", () => Shake(d, "pake", null, 0), "zero code");
            d.Code = -1; Throws("closed", () => Shake(d, "pake", null, 482913), "pairing closed");
            var a = Shake(d, "auth", key, -1); Is(a[1].Remote.Id == "aaaaaaaaaaaaaaaa" && a[1].Mode == "auth", "reconnect"); a[0].Dispose(); a[1].Dispose();
            bool refused = false; try { Shake(d, "auth", Cr.Rand(32), -1); } catch { refused = true; } Is(refused, "wrong key refused"); d.Keys.Clear(); Throws("unknown", () => Shake(d, "auth", key, -1), "forgotten device");
            d.Tok = Cr.Rand(16); var q = Shake(d, "qr", d.Tok, -1); Is(q[0].NewKey?.Length == 32, "qr pairs"); Throws("closed", () => Shake(d, "qr", d.Once, -1), "qr works once"); d.Tok = d.Once; Throws("closed", () => Shake(d, "qr", Cr.Rand(16), -1), "old qr"); var g = Shake(d, "guest", d.Tok, -1); Is(g[0].NewKey == null && g[1].Mode == "guest", "guest gets no key");
        }

        static double Gauss(Random r) => Math.Sqrt(-2 * Math.Log(1 - r.NextDouble())) * Math.Cos(2 * Math.PI * r.NextDouble());
        /// <summary>와이파이 같은 한쪽 지연 (ns): 기본 + 보통 조금 + 가끔 크게</summary>
        static double Delay(Random r, double baseMs, double jitMs) => (baseMs + Math.Abs(Gauss(r)) * jitMs + (r.NextDouble() < .08 ? r.NextDouble() * jitMs * 10 : 0)) * 1e6;

        static void ClockT()
        {
            foreach (var cs in new[] { new[] { 0.3, 0.2, 40 }, new[] { 2, 3, -120.0 }, new[] { 6, 8, 80.0 } })
            {
                var r = new Random(5); var c = new ClockSync(); double off = 7e13, ppm = cs[2], worst = 0, t = 1e12; double Local(double h) => h * (1 + ppm / 1e6) + off;
                for (int i = 0; i < 1400; i++)
                {
                    t += i < 12 ? 25e6 : i < 40 ? 250e6 : 5e8; double up = Delay(r, cs[0], cs[1]), dn = Delay(r, cs[0], cs[1]), th = 0.05e6;
                    c.Add(Local(t), t + up, t + up + th, Local(t + up + th + dn)); if (i > 60) worst = Math.Max(worst, Math.Abs(c.ToRemote(Local(t + 3e8)) - (t + 3e8)) / 1e6);
                }
                Console.WriteLine($"  one-way {cs[0]}+{cs[1]} ms, {ppm} ppm → worst clock error {worst:0.00} ms, skew {c.SkewPpm:0} ppm"); Is(worst < (cs[1] < 1 ? 0.5 : cs[1] < 5 ? 3 : 6), "clock error " + worst); Is(Math.Abs(c.ToLocal(c.ToRemote(5e13)) - 5e13) < 1e3, "inverse");
            }
            var f = new LineFit(1e9 / 48000, 48000 * 6, 0.002, 4e6, 700); var q = new Random(2); for (int i = 0; i < 600; i++) f.Add(i * 480, i * 480 * 1e9 / 48000 * 1.00005 + Gauss(q) * 1e5 + (i % 50 == 49 ? 3e7 : 0));
            Is(f.Resets == 0 && Math.Abs(f.Slope / (1e9 / 48000) - 1.00005) < 2e-5, "line fit ignores spikes"); for (int i = 600; i < 700; i++) f.Add(i * 480, i * 480 * 1e9 / 48000 + 9e8); Is(f.Resets == 1 && Math.Abs(f.At(700 * 480) - (700 * 480 * 1e9 / 48000 + 9e8)) < 1e6, "line fit follows a real jump");
        }

        static Ring Tone(double hz, int n, int bits = 18) { var r = new Ring(bits); var b = new float[n * 2]; for (int i = 0; i < n; i++) b[i * 2] = b[i * 2 + 1] = (float)(0.5 * Math.Sin(2 * Math.PI * hz * i / 48000)); r.Write(0, b, 0, n / 120 * 120); return r; }
        static void Resampler()
        {
            foreach (double hz in new[] { 100, 1000, 10000, 16000.0 })
            {
                var ring = Tone(hz, 96000); var s = new Slave(); var o = new float[960 * 2]; double e = 0, p = 0; int k = 0; double pos = 1000.37;
                for (int b = 0; b < 60; b++) { s.Read(ring, o, 0, 960, pos, 1.0002); for (int i = 0; i < 960; i++) { double x = pos + i * 1.0002; if (b < 4) continue; double w = 0.5 * Math.Sin(2 * Math.PI * hz * x / 48000), d = o[i * 2] - w; e += d * d; p += w * w; k++; } pos += 960 * 1.0002; }
                double snr = 10 * Math.Log10(p / e); Console.WriteLine($"  {hz} Hz: SNR {snr:0} dB (control {s.AdjPpm:0.0} ppm)"); Is(snr > (hz > 12000 ? 45 : 60), "resampler SNR at " + hz);
            }
            var empty = new Slave(); var z = new float[960]; empty.Read(new Ring(), z, 0, 480, 5000, 1); Is(z.All(x => x == 0) && !empty.Heard, "holes are silent");
            foreach (int rate in new[] { 44100, 96000, 22050 })
            {
                var rs = new Midias.Audio.Resample48(rate); var q = new List<float>(); for (int i = 0; i < rate; i++) { float v = (float)Math.Sin(2 * Math.PI * 997 * i / rate); rs.Push(v, -v, q); }
                double e = 0, p = 0; for (int i = 500; i < q.Count / 2 - 500; i++) { double w = Math.Sin(2 * Math.PI * 997 * i / 48000.0), d = q[i * 2] - w; e += d * d; p += w * w; } Is(Math.Abs(q.Count / 2 - 48000) < 100 && 10 * Math.Log10(p / e) > 70, rate + " → 48000: " + (10 * Math.Log10(p / e)).ToString("0") + " dB");
            }
        }

        static void CaptureT()
        {
            // 80 ppm 빠른 장치에서 1 kHz 를 받아 시간줄에 얹음: 시간이 지나도 위상이 밀리지 않아야
            foreach (double ppm in new[] { 80, -150.0 })
            {
                var c = new CaptureLock(48000); var ring = new Ring(); var r = new Random(1); double rate = 48000 * (1 + ppm / 1e6), t0 = 5e12; long n = 0, outp = 0; var b = new float[960]; double worst = 0; long from = -1;
                for (int k = 0; k < 6000; k++)
                {
                    for (int i = 0; i < 480; i++) { double t = (n + i) / rate; b[i * 2] = b[i * 2 + 1] = (float)Math.Sin(2 * Math.PI * 100 * t); }
                    c.Push(b, 480, t0 + n / rate * 1e9 + Gauss(r) * 5e4); n += 480; if (from < 0) { from = 4800; outp = from; }
                    outp = c.Pull(outp, t0, (long)(n / rate * 48000) - 480, (i, s, m) => { ring.Write(i, s, 0, m); if (i > 48000 * 20) for (int j = 0; j < m; j++) worst = Math.Max(worst, Math.Abs(s[j * 2] - Math.Sin(2 * Math.PI * 100 * (i + j) / 48000.0))); });
                }
                double ms = Math.Asin(Math.Min(1, worst)) / (2 * Math.PI * 100) * 1000; Console.WriteLine($"  capture at {ppm} ppm for 60 s: worst timing error {ms:0.000} ms, measured {c.DriftPpm:0} ppm"); Is(ms < 0.2, "capture lock " + ms); Is(outp > 48000 * 58, "keeps up");
            }
        }

        /// <summary>여섯 시간: 시계 · 장치 · 망이 모두 어긋난 두 기기가 같은 자리를 지키는지 (소리는 만들지 않고 제어만)</summary>
        static void LongRun()
        {
            var cs = new[] { new[] { 60.0, -45, 2, 3 }, new[] { -90.0, 70, 5, 6 }, new[] { 20.0, 100, 1, 1 } }; var pos = new double[cs.Length][]; const int Steps = 6 * 3600 * 20; // 50 ms 씩
            for (int d = 0; d < cs.Length; d++)
            {
                double cp = cs[d][0] / 1e6, dp = cs[d][1] / 1e6; var r = new Random(d + 10); var clk = new ClockSync(); var fit = new LineFit(1e9 / 48000, 48000 * 6, 0.002, 4e6, 700); var sl = new Slave(); double off = 1e12 * d + 3e9; double Local(double h) => h * (1 + cp) + off;
                double rate = 48000 * (1 + dp), lat = 960 * (d + 1), T0 = 1e9, worst = 0; long w = 0; double nextPing = 0; int pings = 0; var err = pos[d] = new double[Steps];
                for (int i = 0; i < Steps; i++)
                {
                    double h = i * 5e7;
                    while (nextPing <= h) { double up = Delay(r, cs[d][2], cs[d][3]), dn = Delay(r, cs[d][2], cs[d][3]); clk.Add(Local(nextPing), nextPing + up, nextPing + up + 2e4, Local(nextPing + up + 2e4 + dn)); pings++; nextPing += pings < 12 ? 25e6 : pings < 40 ? 250e6 : 5e8; }
                    double played = h / 1e9 * rate; fit.Add(played, Local(h) + Gauss(r) * 1.5e5); if (!clk.Ready || fit.Count < 5) { w = (long)(played + lat); err[i] = double.NaN; continue; }
                    double real = (w / rate * 1e9 - T0) * 48e-6; int n = (int)(played + lat - w); if (n <= 0) { err[i] = err[i - 1]; continue; }
                    sl.Skip(n, (clk.ToRemote(fit.At(w)) - T0) * 48e-6, 1); double at = real + n / rate * 48000; err[i] = (sl.Position - at) / 48; w += n; if (i > 1200) worst = Math.Max(worst, Math.Abs(err[i]));
                }
                double rms = Math.Sqrt(err.Skip(1200).Average(x => x * x)); Console.WriteLine($"  6 h, clock {cs[d][0]} ppm, DAC {cs[d][1]} ppm, wifi {cs[d][2]}+{cs[d][3]} ms: worst {worst:0.00} ms, rms {rms:0.00} ms, jumps {sl.Jumps}"); Is(worst < 6 && sl.Jumps == 0, "long run " + worst);
            }
            double pair = 0; for (int a = 0; a < pos.Length; a++) for (int b = a + 1; b < pos.Length; b++) for (int i = 1200; i < Steps; i++) pair = Math.Max(pair, Math.Abs(pos[a][i] - pos[b][i])); Console.WriteLine($"  worst difference between two devices in 6 h: {pair:0.00} ms"); Is(pair < 10, "pair difference");
        }

        /// <summary>방 하나: 거리 · 첫 소리보다 큰 반사 · 300 ms 울림 · 잡음 · 어긋난 마이크 시계. src(d, 진짜 시각 초) 를 마이크가 녹음한 것으로</summary>
        static float[] RoomRec(int devs, Func<int, double, double> src, double[] late, double wet, double noise, double ppm, double secs, int seed)
        {
            var r = new Random(seed); int n = (int)(secs * 48000); var o = new float[n]; double per = 1 / (48000 * (1 + ppm / 1e6));
            for (int d = 0; d < devs; d++)
            {
                var x = new double[n]; System.Threading.Tasks.Parallel.For(0, n, i => x[i] = src(d, i * per - late[d] / 1000)); Midias.Audio.TestRoom.Echo(seed * 10 + d, wet, out var dl, out var g);
                System.Threading.Tasks.Parallel.For(0, n, i => { double v = 0; for (int e = 0; e < dl.Length; e++) if (i >= dl[e]) v += x[i - dl[e]] * g[e]; o[i] += (float)v; });
            }
            for (int i = 0; i < n; i++) o[i] += (float)(Gauss(r) * noise); return o;
        }
        /// <summary>처프로 재기: 지연 0–400 ms, 울림, 잡음, 마이크 시계 ±200 ppm</summary>
        static void EarT()
        {
            var r = new Random(1); double worst = 0, sum = 0; int cnt = 0, lost = 0;
            foreach (double wet in new[] { 0.0, 0.5, 1.0 }) foreach (double noise in new[] { 0.002, 0.05 }) foreach (double ppm in new[] { -200.0, 200 })
            {
                var late = new[] { 3.3, 3.3 + r.NextDouble() * 400, 403.3 - r.NextDouble() * 60 }; double t0 = 5e9; const double Gap = 1e9; double at = t0 + 1e9; int n = 9;
                double Src(int d, double t) { double v = 0; for (int k = d; k < n; k += 3) v += Chirp.At((t - 1 - k) * 48000) * 0.3; return v; }
                var m = RoomRec(3, Src, late, wet, noise, ppm, 11, cnt + 5); double slope = 1e9 / (48000 * (1 + ppm / 1e6)); var s = Ear.Settle(Ear.Measure(m, i => t0 + i * slope, at, Gap, n), 3);
                for (int d = 1; d < 3; d++) { cnt++; double e = Math.Abs((s[d][0] - s[0][0]) - (late[d] - late[0])); if (double.IsNaN(e)) { lost++; continue; } sum += e; worst = Math.Max(worst, e); if (e > .3) Console.WriteLine($"    wet {wet} noise {noise} ppm {ppm}: off by {e:0.00} ms"); }
            }
            Console.WriteLine($"  chirps, {cnt} differences between 0 and 400 ms: mean error {sum / Math.Max(1, cnt - lost):0.000} ms, worst {worst:0.000} ms, not heard {lost}"); Is(worst < 0.5 && lost == 0, "chirp accuracy " + worst);
            var hush = Ear.Settle(Ear.Measure(RoomRec(1, (d, t) => 0, new[] { 0.0 }, 0, 0.05, 0, 11, 3), i => 5e9 + i * 1e9 / 48000, 6e9, 1e9, 9), 3); Is(hush.All(x => double.IsNaN(x[0])), "noise alone is never taken for a chirp");
            Is(Math.Abs(Ear.Settle(new List<double[]> { new[] { 10.0, 5 }, new[] { 50.0, 5 }, new[] { 10.4, 5 }, new[] { 90.0, 5 }, new[] { 300.0, 5 }, new[] { 50.1, 0.5 } }, 2)[0][0] - 10.2) < 1e-9, "one stray value is left out"); Is(double.IsNaN(Ear.Settle(new List<double[]> { new[] { 10.0, 5 }, new[] { 50.0, 5 }, new[] { 90.0, 5 } }, 1)[0][0]), "values that don't agree are refused");
        }
        /// <summary>듣는 동안 다시 재기: 음악에 -26 dB 로 섞은 표시 소리를 16초 모아서</summary>
        static void MarkT()
        {
            var a = Mark.Of(3); Console.WriteLine($"  mark 3: {a[0]:0.00000} {a[1000]:0.00000} {a[32767]:0.00000}"); Is(Math.Abs(a[0] - MarkRef[0]) < 2e-4 && Math.Abs(a[1000] - MarkRef[1]) < 2e-4 && Math.Abs(a[32767] - MarkRef[2]) < 2e-4, "same marks as on Android");
            var r = new Random(2); int N = 48000 * 18; var music = new float[N + 48000]; double y1 = 0, y2 = 0; for (int i = 0; i < music.Length; i++) { double beat = Math.Exp(-(i % 24000) / 5000.0); y1 += (Gauss(r) - y1) * .25; y2 += (y1 - y2) * .5; music[i] = (float)(y2 * (.25 + .6 * beat) + .15 * Math.Sin(i * 2 * Math.PI * 220 / 48000) * (1 + Math.Sin(i / 9000.0))); }
            double worst = 0; int bad = 0, cnt = 0; double low = 99, high = 0, back = 0;
            foreach (double wet in new[] { 0.0, 0.5, 1.0 }) foreach (double noise in new[] { 0.002, 0.02 }) foreach (double ppm in new[] { -200.0, 200 })
            {
                var late = new[] { 3.3, 3.3 + r.NextDouble() * 12 - 6 + (cnt % 3 == 0 ? 300 : 0) }; var outs = new float[2][]; var ring = new Ring(20); { var st = new float[(N + 48000) / 120 * 240]; for (int i = 0; i < st.Length / 2; i++) st[i * 2] = st[i * 2 + 1] = music[i]; ring.Write(0, st, 0, st.Length / 2); }
                for (int d = 0; d < 2; d++) { var x = new float[N]; float hx = 0, he = 0; var m = Mark.Of(d); double e1 = 0, e2 = 0; for (int i = 0; i < N; i++) { float v = music[i], df = v - hx; hx = v; df *= df; he += (df - he) * (df > he ? 0.004f : 0.0008f); float mk = m[i % Mark.Len] * Mark.Level * (float)Math.Sqrt(he); x[i] = v + mk; e1 += v * v; e2 += mk * mk; } outs[d] = x; back = 10 * Math.Log10(e2 / e1); }
                double Src(int d, double t) { double p = t * 48000; int i = (int)Math.Floor(p); if (i < 0 || i + 1 >= N) return 0; double f = p - i; return outs[d][i] * (1 - f) + outs[d][i + 1] * f; }
                var mic = RoomRec(2, Src, late, wet, noise, ppm, 17.5, cnt + 40); var fo = new Folder(); double step = 1 / (1 + ppm / 1e6); for (int i = 24000; i + 480 <= mic.Length; i += 480) { var b = new float[480]; Array.Copy(mic, i, b, 0, 480); fo.Add(b, 480, i * step, step); }
                double p0 = Mark.Find(fo.Data, 0, out double q0) / 48, p1 = Mark.Find(fo.Data, 1, out double q1) / 48, er = Math.Abs((p1 - p0) - (late[1] - late[0])); Mark.Find(fo.Data, 7, out double q7); cnt++; low = Math.Min(low, Math.Min(q0, q1)); high = Math.Max(high, q7);
                if (q0 < Mark.MinQ || q1 < Mark.MinQ) bad++; else { worst = Math.Max(worst, er); if (er > .3) Console.WriteLine($"    wet {wet} noise {noise} ppm {ppm}: off by {er:0.00} ms (q {q0:0} {q1:0})"); }
            }
            Console.WriteLine($"  while playing, {cnt} rooms: worst error {worst:0.000} ms, not heard {bad}, clearness {low:0.0}+ (a mark nobody plays: {high:0.0}), mark {back:0} dB below the music"); Is(worst < 0.5 && bad <= cnt / 4, "mark accuracy " + worst); Is(high < Mark.MinQ, "no false marks");
        }
        static readonly double[] MarkRef = { -0.53923, -0.93317, -0.24671 };
        /// <summary>보정을 바꿔도 뚝 소리가 나지 않는지: 이웃 샘플의 차이가 평소보다 커지지 않음 · 장치 ±200 ppm · 조용한 동안에는 바로 옮김</summary>
        static void GlideT()
        {
            foreach (double ppm in new[] { -200.0, 0, 200 }) foreach (double jump in new[] { 1.0, 5, 30, 180 })
            {
                var ring = Tone(300, 48000 * 5); var s = new Slave(); var o = new float[960]; float last = 0; double max = 0, pos = 2000, off = 0; double step = 1 / (1 + ppm / 1e6);
                for (int k = 0; k < 440; k++)
                {
                    if (k == 40) off = jump * 48; s.Read(ring, o, 0, 480, pos + off, 1); pos += 480 * step;
                    for (int i = 0; i < 480; i++) { if (k > 5) max = Math.Max(max, Math.Abs(o[i * 2] - last)); last = o[i * 2]; }
                }
                double usual = 0.5 * 2 * Math.PI * 300 / 48000; Is(max < usual * 1.6, $"no click at {jump} ms, {ppm} ppm: step {max:0.000} (usual {usual:0.000})"); if (ppm == 200) Console.WriteLine($"  {jump} ms: biggest step {max / usual:0.00} x usual, jumps {s.Jumps}");
            }
            foreach (double ppm in new[] { -200.0, 200 }) { var s = new Slave(); double pos = 0, off = 0, step = 1 / (1 + ppm / 1e6); int at = -1; for (int k = 0; k < 6000; k++) { if (k == 4000) off = 48; s.Skip(480, pos + off, 1); pos += 480 * step; if (k == 3999) Is(Math.Abs(s.ErrMs) < 0.02, "drift is learned: " + s.ErrMs); if (at < 0 && k > 4000 && Math.Abs(s.ErrMs) < 0.1) at = k - 4000; } Console.WriteLine($"  1 ms while playing, {ppm} ppm: within 0.1 ms after {at / 100.0:0.0} s"); Is(at > 0 && at < 900, "1 ms arrives"); }
            var q = new Slave { Gain = 0 }; var z = new float[960]; var rr = Tone(300, 48000); for (int k = 0; k < 20; k++) q.Read(rr, z, 0, 480, 2000 + k * 480, 1); q.Read(rr, z, 0, 480, 2000 + 20 * 480 + 1000, 1); Is(Math.Abs(q.Position - (2000 + 21 * 480 + 1000)) < 1 && q.Jumps == 0, "moves at once while silent");
        }

        /// <summary>Opus 로 줄였다 풀어도 소리가 제자리에 놓이는지 (0.5샘플 안쪽)</summary>
        static void CodecT()
        {
            var ring = new Ring(); var r = new Random(4); int n = 48000 * 2; var x = new float[n * 2]; double y1 = 0; for (int i = 0; i < n; i++) { y1 += (Gauss(r) * .3 - y1) * .2; x[i * 2] = x[i * 2 + 1] = (float)y1; } ring.Write(0, x, 0, n);
            var enc = new FrameEncoder(new Codec()); var dec = new FrameDecoder(new Codec()); var o = new float[n * 2]; long bytes = 0; for (int k = 0; (k + 1) * 960 + enc.Delay < n; k++) { var b = enc.Encode(ring, k * 960); bytes += b.Length; Array.Copy(dec.Decode(b, 0, b.Length), 0, o, k * 1920, 1920); }
            int best = 0; double bv = -1; for (int lag = -400; lag <= 400; lag++) { double c = 0; for (int i = 9600; i < 80000; i++) c += x[i * 2] * o[(i + lag) * 2]; if (c > bv) { bv = c; best = lag; } }
            double e = 0, p = 0; for (int i = 9600; i < 80000; i++) { double d = o[(i + best) * 2] - x[i * 2]; e += d * d; p += x[i * 2] * x[i * 2]; }
            Console.WriteLine($"  opus: delay used {enc.Delay}, left-over shift {best} samples, SNR {10 * Math.Log10(p / e):0} dB, {bytes * 8 / 2000.0:0} kbit/s"); Is(best == 0, "opus alignment " + best);
        }
        /// <summary>진짜 UDP(127.0.0.1) · 실제 시간: 잃고 늦고 순서가 바뀌는 망에서 opus · pcm</summary>
        static void StreamT()
        {
            Process.GetCurrentProcess().PriorityClass = ProcessPriorityClass.AboveNormal; using (new Mono.Fine())
            Task.WaitAll(new[] { ("pcm", "3:30:5", 7), ("opus", "3:30:5", 8), ("opus", "0:2:1", 9) }.Select(x => Task.Run(() => One(x.Item1, x.Item2, x.Item3))).ToArray());
        }
        static void One(string codec, string bad, int seed)
        {
            using (var hu = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0))) using (var cu = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0)))
            {
                foreach (var u in new[] { hu, cu }) u.Client.ReceiveBufferSize = 1 << 20;
                const int Buf = 250; var ring = new Ring(); var host = new StreamHost(new Net(hu, bad), new Codec { Name = codec }, ring); var rx = host.Add("c", "c"); long origin = Mono.Now; double t0 = origin + Buf * 1e6; bool stop = false;
                var cl = new StreamClient(new Net(cu, bad), (IPEndPoint)hu.Client.LocalEndPoint, host.Id, host.Key, rx.Slot, host.Codec, t0, Buf);
                new Thread(() => { var ep = new IPEndPoint(0, 0); try { while (!stop) { var b = hu.Receive(ref ep); host.OnPacket(b, ep, Mono.Now); } } catch { } }) { IsBackground = true }.Start(); new Thread(() => { var ep = new IPEndPoint(0, 0); try { while (!stop) { var b = cu.Receive(ref ep); cl.OnPacket(b, ep, Mono.Now); } } catch { } }) { IsBackground = true }.Start();
                long w = 0, stall = 0, lastGen = Mono.True; var block = new float[240]; double F(long i) => 0.4 * Math.Sin(2 * Math.PI * (300 + 40 * Math.Sin(i / 48000.0 * 1.3)) * i / 48000.0);
                var gen = new Thread(() => { while (!stop) { long now = (long)((Mono.Now - origin) / 1e9 * 48000); while (w + 120 <= now) { for (int i = 0; i < 120; i++) block[i * 2] = block[i * 2 + 1] = (float)F(w + i); ring.Write(w, block, 0, 120); w += 120; } host.Advance(w); long tn = Mono.True; stall = Math.Max(stall, tn - lastGen); lastGen = tn; Thread.Sleep(4); } }) { IsBackground = true, Priority = ThreadPriority.Highest }; gen.Start();
                double e = 0, p = 0; int holes = 0, seen = 0; long pos = -1; var end = Stopwatch.StartNew();
                while (end.ElapsedMilliseconds < 9000) { Thread.Sleep(10); if (end.ElapsedMilliseconds < 2000 || !cl.Clock.Ready) continue; long want = (long)cl.IndexAt(Mono.Now); if (pos < 0) pos = want; for (; pos < want; pos++) { cl.Ring.Get(pos, out float l, out _); seen++; if (!cl.Ring.Has(pos)) { if (holes++ == 0) Console.WriteLine($"  {codec}: first hole at {end.ElapsedMilliseconds} ms, index {pos}, buffered {cl.BufferedMs:0} ms, longest sender stall {stall / 1e6:0} ms"); } double x = F(pos); e += (l - x) * (l - x); p += x * x; } }
                stop = true; double snr = 10 * Math.Log10(p / e); Console.WriteLine($"  {codec} loss:jitter:delay {bad}: SNR {snr:0} dB, holes {holes * 100.0 / seen:0.00} %, concealed {cl.Lost}, asked again {cl.Asked}, late {cl.Late}, clock ±{cl.Clock.ErrorMs:0.00} ms (rtt {cl.Clock.RttMs:0.00})");
                Is(seen > 200000 && holes == 0 && cl.Lost <= 3, codec + " no holes " + holes + "/" + cl.Lost); Is(snr > (codec == "pcm" ? 40 : 14), codec + " SNR " + snr); cl.Dispose();
            }
        }
    }
}
