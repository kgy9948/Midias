// 이상한 음악 파일들로 AudioFile · Tags · FilePlayer 를 시험. 파일은 tests/makefiles.py 가 만듦 (MIDIAS_TEST_FILES = 그 폴더)
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Midias.Audio;
using Midias.Sync;

namespace Midias.Tests
{
    static class Files
    {
        public static readonly string Dir = Environment.GetEnvironmentVariable("MIDIAS_TEST_FILES");
        /// <summary>소리만 보고 몇 초 자리인지 (0~39, 모르면 -1)</summary>
        public static int Second(float[] b, int n) { double best = 0, sum = 1e-12; int at = -1; for (int s = 0; s < 40; s++) { double f = 300 + 50 * s, x = 0, y = 0; for (int i = 0; i < n; i++) { double w = 2 * Math.PI * f * i / 48000; x += b[i * 2] * Math.Cos(w); y += b[i * 2] * Math.Sin(w); } double p = x * x + y * y; sum += p; if (p > best) { best = p; at = s; } } return best / sum > .5 ? at : -1; }
        /// <summary>끝까지 풀어 본 길이(초)와 가장 큰 소리</summary>
        static double Length(AudioFile f, out float peak) { var b = new float[4800 * 2]; long n = 0; peak = 0; int k; while ((k = f.Read(b, 0, 4800)) > 0) { n += k; for (int i = 0; i < k * 2; i++) peak = Math.Max(peak, Math.Abs(b[i])); } return n / 48000.0; }
        public static void Probe()
        {
            foreach (var p in Directory.GetFiles(Dir, "*", SearchOption.AllDirectories).OrderBy(x => x))
            {
                string n = Path.GetFileName(p); if (n.Length > 40) n = n.Substring(0, 40) + "…"; string s = ""; var sw = System.Diagnostics.Stopwatch.StartNew();
                try
                {
                    double real = -1; float pk = 0; double dur; if (n != "long.mp3") using (var f = new AudioFile(p)) { sw.Restart(); real = Length(f, out pk); Console.WriteLine("   decoded " + (real / sw.Elapsed.TotalSeconds).ToString("0") + " x"); }
                    using (var f = new AudioFile(p)) { dur = f.Dur; var b = new float[9600 * 2]; if (dur > 5) foreach (var t in (dur > 300 ? new[] { 30.4, 101.3, 217.6, 333.3, 402.2, 555.5, dur - 2.6, 44.4 } : new[] { 3.4, dur * .55, dur - 2.6 })) { f.Seek(t); int k = f.Read(b, 0, 9600); s += "  " + t.ToString("0.0") + "→" + (k < 9600 ? "end" : Second(b, 9600).ToString()) + "/" + (int)t % 40; } }
                    s = "dur " + dur.ToString("0.00") + " real " + real.ToString("0.00") + " peak " + pk.ToString("0.00") + s;
                }
                catch (Exception e) { s = e.GetType().Name + " " + e.Message.Split('\n')[0]; }
                var tr = Tags.Read(p, out var art); Console.WriteLine("  " + n + " | " + s + " | " + tr.Title + " / " + tr.Artist + " " + tr.Dur.ToString("0.0"));
            }
        }
        /// <summary>찾은 자리가 몇 ms 빗나갔는지: 음 높이가 바뀌는 순간으로</summary>
        public static double Off(AudioFile f, double t)
        {
            var b = new float[48000 * 3]; f.Seek(t); int n = f.Read(b, 0, 72000); int s = (int)t % 40, next = (s + 1) % 40; double P(int at, int sec) { double w = 2 * Math.PI * (300 + 50 * sec) / 48000, x = 0, y = 0; for (int i = 0; i < 1920; i++) { x += b[(at + i) * 2] * Math.Cos(w * i); y += b[(at + i) * 2] * Math.Sin(w * i); } return x * x + y * y; }
            for (int at = 0; at + 1920 < n; at += 48) if (P(at, next) > P(at, s)) return ((at + 960) / 48000.0 - (Math.Floor(t) + 1 - t)) * -1000; return double.NaN;
        }
        public static void Fine() { foreach (var p in Directory.GetFiles(Dir)) { try { using (var f = new AudioFile(p)) { if (f.Dur < 20) continue; Console.WriteLine("  " + Path.GetFileName(p) + "  " + string.Join(" ", new[] { 2.5, 10.4, 21.6, 21.2, 33.3, 40.7, 52.5, 13.1 }.Where(t => t < f.Dur - 2).Select(t => Off(f, t).ToString("0")))); } } catch (Exception e) { Console.WriteLine(Path.GetFileName(p) + " " + e.GetType().Name); } } }
        /// <summary>재생 목록을 끝까지 돌려 나온 소리를 그대로 적음 (곡 사이 빈틈 · 튀는 소리 재기)</summary>
        public static void Render(string to, string[] files) { using (var p = new FilePlayer()) using (var o = new BinaryWriter(File.Create(to))) { double to0 = 0; if (files[0][0] == '@') { to0 = double.Parse(files[0].Substring(1), System.Globalization.CultureInfo.InvariantCulture); files = files.Skip(1).ToArray(); } p.Add(files); p.Play(true); if (to0 > 0) p.Seek(to0); long at = 0; bool on = true; while (on && at < 48000L * 600) { var b = p.Block(at); for (int i = 0; i < Ring.Block * 2; i++) o.Write(b[i]); at += Ring.Block; p.Heard(at, out _, out on); } } }
        static Action<bool, string> _is; static void Is(bool c, string w) => _is(c, w);
        static string Wav(string name, double sec, double hz, int rate = 48000)
        {
            string d = Path.Combine(Path.GetTempPath(), "midias-files"); Directory.CreateDirectory(d); string p = Path.Combine(d, name + ".wav"); int n = (int)(sec * rate); using (var w = new BinaryWriter(File.Create(p))) { w.Write(new[] { 'R', 'I', 'F', 'F' }); w.Write(36 + n * 4); w.Write("WAVEfmt ".ToCharArray()); w.Write(16); w.Write((short)1); w.Write((short)2); w.Write(rate); w.Write(rate * 4); w.Write((short)4); w.Write((short)16); w.Write("data".ToCharArray()); w.Write(n * 4); for (int i = 0; i < n; i++) { short v = (short)(9000 * Math.Sin(2 * Math.PI * hz * i / rate)); w.Write(v); w.Write(v); } } return p;
        }
        static FilePlayer Player(params string[] f) { var p = new FilePlayer(); p.Add(f); return p; }
        static string Now(FilePlayer p, long at) => p.Heard(at, out _, out _)?.T.Title;
        /// <summary>목록 · 섞기 · 이전/다음 · 이상한 파일</summary>
        public static void Queue(Action<bool, string> isOk)
        {
            _is = isOk; var ab = "abcdef".Select((c, i) => Wav("q" + c, .5, 300 + 100 * i)).ToArray(); long at = 0; void Run(FilePlayer p, double sec) { long end = at + (long)(sec * 48000); for (; at < end; at += Ring.Block) p.Block(at); }
            // 섞기: 한 바퀴에 한 번씩, 끝나면 멈춤. 이전 곡 = 정말 바로 전 곡
            using (var p = Player(ab)) { p.Shuffle = true; p.Play(true); var seen = new List<string>(); for (int i = 0; i < 600 && (i == 0 || p.Heard(at, out _, out bool on) != null && on || i < 5); i++) { Run(p, .02); var n = Now(p, at); if (seen.LastOrDefault() != n) seen.Add(n); } Is(seen.Count == 6 && seen.Distinct().Count() == 6, "shuffle plays each song once, then stops: " + string.Join(" ", seen)); }
            using (var p = Player(ab)) { p.Shuffle = true; p.Play(true); Run(p, .05); var l = new List<string> { Now(p, at) }; for (int i = 0; i < 4; i++) { p.Next(); Run(p, .05); l.Add(Now(p, at)); } var back = new List<string>(); for (int i = 0; i < 4; i++) { p.Prev(); Run(p, .05); back.Add(Now(p, at)); } l.Reverse(); Is(back.SequenceEqual(l.Skip(1)), "previous goes back the way it came: " + string.Join(" ", back)); }
            // 못 여는 파일: 앞으로도 뒤로도 건너뜀, 알려 줌
            string bad = Path.Combine(Path.GetTempPath(), "midias-files", "bad.mp3"); File.WriteAllText(bad, "no music"); int told = 0; bool stopped = false;
            using (var p = Player(ab[0], bad, ab[1])) { p.Failed += (n, all) => { told++; stopped = all; }; p.Play(true); Run(p, .05); p.Next(); Run(p, .05); Is(Now(p, at) == "qb", "next jumps over it"); p.Prev(); Run(p, .05); Is(Now(p, at) == "qa", "previous too: " + Now(p, at)); System.Threading.Thread.Sleep(200); Is(told == 2 && !stopped, "told"); }
            using (var p = Player(bad)) { p.Failed += (n, all) => stopped = all; p.Play(true); Run(p, .1); System.Threading.Thread.Sleep(200); p.Heard(at, out _, out bool on); Is(!on && stopped, "nothing playable: stops and says so"); }
            // 재생하는 동안 파일이 사라졌다 돌아옴
            string gone = Wav("gone", 2, 500), away = gone + ".away"; File.Delete(away);
            using (var p = Player(gone)) { p.Play(true); Run(p, .5); p.Play(false); }
            using (var p = Player(gone, ab[0])) { File.Move(gone, away); p.Remove(p.Items[1].Id); p.Play(true); Run(p, .1); p.Heard(at, out _, out bool on); p.Play(false); p.Jump(p.Items[0].Id); Run(p, .1); p.Heard(at, out _, out on); Is(!on, "file away: stops"); File.Move(away, gone); p.Play(true); Run(p, .1); p.Heard(at, out _, out on); Is(on, "back again: plays"); }
            using (var f = File.Open(gone, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) Is(true, "not held open afterwards");
            // 빼기 · 옮기기 · 재생 중 목록 바꾸기
            using (var p = Player(ab.Take(4).ToArray())) { p.Play(true); Run(p, .05); var id = p.Items.Select(x => x.Id).ToArray(); p.Move(id[0], 2); Run(p, .02); Is(Now(p, at) == "qa" && string.Join("", p.Items.Select(x => x.T.Title[1])) == "bcad", "moved while playing: " + string.Join("", p.Items.Select(x => x.T.Title[1]))); p.Next(); Run(p, .05); Is(Now(p, at) == "qd", "the next one is the one below"); p.Remove(id[1]); Run(p, .02); Is(Now(p, at) == "qd", "removing another one doesn't disturb"); p.Remove(id[3]); Run(p, .05); Is(Now(p, at) == "qa", "removing the playing one goes on"); Is(!p.Jump("99"), "a song that is gone can't be started"); }
            // 이어짐: 곡 사이에 빈 샘플이 없음
            using (var p = Player(ab[0], ab[1])) { p.Play(true); var o = new List<float>(); long s = at; for (; at < s + 48000; at += Ring.Block) o.AddRange(p.Block(at).Take(Ring.Block * 2)); int quiet = 0, most = 0; for (int i = 0; i < 47000; i++) { quiet = Math.Abs(o[i * 2]) < 1e-5 ? quiet + 1 : 0; most = Math.Max(most, quiet); } Is(most < 4, "no gap between songs: " + most); }
            // 폴더 차례 · 없는 것
            string dir = Path.Combine(Path.GetTempPath(), "midias-files", "dir"); if (Directory.Exists(dir)) Directory.Delete(dir, true); Directory.CreateDirectory(Path.Combine(dir, "sub")); foreach (var n in new[] { "10 x", "2 x", "1 x" }) File.Copy(ab[0], Path.Combine(dir, n + ".wav")); File.Copy(ab[0], Path.Combine(dir, "sub", "z.wav")); File.WriteAllText(Path.Combine(dir, "._1 x.wav"), ""); Is(string.Join(",", FilePlayer.Expand(new[] { dir }).Select(Path.GetFileNameWithoutExtension)) == "1 x,2 x,10 x,z", "folder in Explorer's order"); Is(!FilePlayer.Expand(new[] { dir + "none", Path.Combine(dir, "x.wav") }).Any(), "nothing there");
            var many = Path.Combine(dir, "many"); Directory.CreateDirectory(many); for (int i = 0; i < 3000; i++) File.WriteAllBytes(Path.Combine(many, i + ".mp3"), new byte[0]); File.Copy(ab[0], Path.Combine(many, "0.wav")); var sw = System.Diagnostics.Stopwatch.StartNew(); using (var p = new FilePlayer()) { int n = p.Add(new[] { many }); Is(n == 3001 && sw.ElapsedMilliseconds < 4000, "3000 files are in after " + sw.ElapsedMilliseconds + " ms"); } Directory.Delete(dir, true);
        }
        /// <summary>자리 찾기가 정확한지: 소리만 듣고 몇 초인지 (tests/makefiles.py 의 파일)</summary>
        public static void Seeks(Action<bool, string> isOk)
        {
            _is = isOk; if (Dir == null) { Console.WriteLine("  skipped: MIDIAS_TEST_FILES not set"); return; }
            foreach (var n in new[] { "cbr.mp3", "vbr.mp3", "vbr-noheader.mp3", "aac.m4a", "raw.aac", "flac.flac", "long.mp3", "tag-utf16.mp3" }) { string p = Path.Combine(Dir, n); if (!File.Exists(p)) continue; using (var f = new AudioFile(p)) { var b = new float[9600 * 2]; foreach (var t in new[] { 33.3, 7.2, 57.4, 21.6, f.Dur - 3.6 }) { f.Seek(t); int k = f.Read(b, 0, 9600); Is(k == 9600 && Second(b, k) == (int)t % 40, n + " at " + t.ToString("0.0") + ": " + (k < 9600 ? "end" : Second(b, k).ToString())); } if (n.StartsWith("vbr")) Is(Math.Abs(f.Dur - 60) < .2, n + " length " + f.Dur); } }
            string T(string n) { var t = Tags.Read(Path.Combine(Dir, n), out _, false); return t.Title + "/" + t.Artist; } Is(T("tag-utf16.mp3") == "밤의 산책/나무그늘" && T("tag-cp949.mp3") == "밤의 산책/나무그늘", "Korean tags"); Is(T("tag-sjis.mp3") == "さくらの歌/花の声", "Japanese tags " + T("tag-sjis.mp3")); Is(T("tag-latin.mp3") == "Café Été/Björk", "western tags " + T("tag-latin.mp3"));
            foreach (var p in Directory.GetFiles(Dir, "*", SearchOption.AllDirectories)) { var x = File.ReadAllBytes(p); try { using (var f = new AudioFile(p)) { f.Seek(3); f.Read(new float[960], 0, 480); } } catch { } Tags.Read(p, out _); Is(File.ReadAllBytes(p).SequenceEqual(x), "file untouched " + Path.GetFileName(p)); using (File.Open(p, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { } }
        }
        /// <summary>저장 파일이 깨졌을 때 · 옛 글자표</summary>
        public static void Stores(Action<bool, string> isOk)
        {
            _is = isOk; string p = Path.Combine(Path.GetTempPath(), "midias-store.json"); foreach (var x in new[] { "", ".bak", ".broken", ".tmp" }) File.Delete(p + x); Is(Store.Read(p) == null, "nothing there"); Store.Write(p, "[1]", true); Store.Write(p, "[2]", true); File.WriteAllBytes(p, new byte[300]); var l = NowKit.MiniJson.Arr(Store.Read(p)); Is(l != null && (double)l[0] == 1 && File.Exists(p + ".broken"), "broken file: the one before, and the broken one is kept"); Store.Write(p, "[3]"); Is((double)NowKit.MiniJson.Arr(Store.Read(p))[0] == 3 && !File.Exists(p + ".tmp"), "goes on");
            var d = new Dictionary<string, object>(); for (int i = 0; i < 120; i++) { d["k" + i] = 1.0; Store.Trim(d, 100); } Is(d.Count > 80 && d.ContainsKey("k119") && !d.ContainsKey("k0"), "the oldest go, not everything: " + d.Count);
            string D(string s, int cp) => OldText.Decode(System.Text.Encoding.GetEncoding(cp).GetBytes(s)); foreach (var s in new[] { "[00:01.00]창문을 열면 새벽이 와요\n[00:05.00]Hello 안녕", "사랑해", "가 나 다" }) Is(D(s, 949) == s, "cp949 " + s); foreach (var s in new[] { "[00:01.00]君の名前を呼んでいる\n[00:05.00]さよなら", "ありがとう", "サクラ" }) Is(D(s, 932) == s, "sjis " + D(s, 932)); foreach (var s in new[] { "Café del Mar", "Señorita, mañana", "Für Elise" }) Is(D(s, 1252) == s, "western " + D(s, 1252)); foreach (var cp in new[] { 65001, 1200, 1201 }) { var e = System.Text.Encoding.GetEncoding(cp); Is(OldText.Decode(e.GetPreamble().Concat(e.GetBytes("한글 가사")).ToArray()) == "한글 가사", "with a mark " + cp); } Is(OldText.Decode(new System.Text.UTF8Encoding(false).GetBytes("한글 é 日本")) == "한글 é 日本", "utf-8");
            var ly = Lyric.Parse("[00:01.00]<00:01.00> 새벽 <00:01.50> 산책\n[00:05.00]끝", "x"); Is(ly.Lines[0].Value == "새벽 산책", "word times aren't shown: " + ly.Lines[0].Value);
            try { Tags.Await(new System.Threading.Tasks.TaskCompletionSource<int>().Task, 200); Is(false, "waits forever"); } catch (TimeoutException) { Is(true, "an app that never answers"); }
            var q = Enumerable.Range(0, 300).Select(i => new QueueItem { Id = "" + i, Now = i == 250 }).ToList(); var w = Hub.Near(q).ToList(); Is(w.Count == 100 && w.Any(x => x.Now), "a long queue is sent around the song that plays"); Is(Hub.Near(q.Take(3).ToList()).Count() == 3, "a short one whole");
        }
    }
}
