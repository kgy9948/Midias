// 시험용 가상 장치 · 가짜 방 · 48 kHz 로 바꾸기: Windows · 리눅스가 같이 씀
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using Midias.Sync;
using NowKit;

namespace Midias.Audio
{
    /// <summary>가상 장치 (시험). MIDIAS_TEST_DAC=빠르기 ppm:지연 ms. 폴더를 주면 out.f32(스테레오 float) 와 out.csv(샘플 번호, 진짜 시각 ns) 를 남김.
    /// MIDIAS_TEST_HIDDEN=장치가 알려 주지 않는 지연 ms(,장치 b 일 때) — 블루투스처럼. 폴더에 hidden.txt 를 쓰면 켜 둔 채로 바뀜</summary>
    public sealed class FileSink : ISink
    {
        readonly string _dir; volatile bool _stop; Thread _t; readonly double _ppm, _lat; public static volatile string TestOut = "speaker|스피커"; public string Name => "test sink"; public string Out => TestOut; public string Error => null; public double LatencyMs => _lat; public double DriftPpm => _ppm;
        public FileSink(string dir)
        {
            _dir = dir; var p = (Mono.Env("MIDIAS_TEST_DAC") ?? "0:20").Split(':'); _ppm = double.Parse(p[0], CultureInfo.InvariantCulture); _lat = p.Length > 1 ? double.Parse(p[1], CultureInfo.InvariantCulture) : 20;
        }
        public void Start(string deviceId, Pull pull)
        {
            _t = new Thread(() =>
            {
                FileStream f = null; StreamWriter c = null; if (_dir != null) { Directory.CreateDirectory(_dir); f = new FileStream(Path.Combine(_dir, "out.f32"), FileMode.Create, FileAccess.Write, FileShare.Read, 1 << 16); c = new StreamWriter(Path.Combine(_dir, "out.csv")); }
                double rate = 48000 * (1 + _ppm / 1e6), hid = 0; long t0 = Mono.True, w = 0, look = 0; var hs = (Mono.Env("MIDIAS_TEST_HIDDEN") ?? "0").Split(',').Select(x => double.Parse(x, CultureInfo.InvariantCulture)).ToArray(); var r = new Random(3); var buf = new float[9600]; var by = new byte[buf.Length * 4];
                while (!_stop)
                {
                    Thread.Sleep(8);
                    if (Mono.True > look)
                    {
                        look = Mono.True + 100_000_000L; double h = TestOut.StartsWith("speaker") || hs.Length < 2 ? hs[0] : hs[1]; try { var hf = _dir == null ? null : Path.Combine(_dir, "hidden.txt"); if (hf != null && File.Exists(hf)) h = double.Parse(File.ReadAllText(hf), CultureInfo.InvariantCulture); } catch { }
                        if (_dir != null && (h != hid || w == 0)) try { hid = h; File.WriteAllText(Path.Combine(_dir, "map.txt"), string.Format(CultureInfo.InvariantCulture, "{0} {1:R} {2:R}", t0, rate, h * 1e6)); } catch { }
                    }
                    long want = (long)((Mono.True - t0) / 1e9 * rate + _lat * 48);
                    while (w < want)
                    {
                        int n = (int)Math.Min(480, want - w); double at = t0 + w / rate * 1e9;                    // w 번째 샘플이 '스피커에서' 나오는 진짜 시각
                        pull(buf, n, Mono.FromTrue((long)(at + (r.NextDouble() - 0.5) * 2e5)));                      // 장치가 알려 주는 시각은 ±0.1 ms 떨림
                        if (f != null) { Buffer.BlockCopy(buf, 0, by, 0, n * 8); f.Write(by, 0, n * 8); c.WriteLine(w + "," + ((long)(at + hid * 1e6)).ToString(CultureInfo.InvariantCulture)); }
                        w += n;
                    }
                    f?.Flush();
                }
                c?.Dispose(); f?.Dispose();
            }) { IsBackground = true, Name = "mn-filesink" }; _t.Start();
        }
        public void Dispose() { _stop = true; _t?.Join(1000); }
    }

    /// <summary>시험용 마이크: 가상 장치들이 파일에 적은 소리를 방 하나에서 듣는 것처럼 섞음 (거리 · 벽 울림 · 잡음 · 마이크 시계 어긋남).
    /// MIDIAS_TEST_MIC = 폴더|거리 ms|크기;폴더|거리 ms|크기 … 그리고 MIDIAS_TEST_ROOM = 잡음 크기:울림 크기:마이크 ppm. 없으면 마이크가 없는 PC</summary>
    static class TestRoom
    {
        sealed class Src { public string Dir; public double Dist, Gain, T0, Rate, Hid; public FileStream F; public int[] D; public float[] G; public float[] X = new float[0]; public long Look; }
        /// <summary>벽 울림: 첫 소리보다 큰 반사 하나(4 ms 뒤) + 300 ms 동안 잦아드는 반사들</summary>
        public static void Echo(int seed, double wet, out int[] d, out float[] g)
        {
            var r = new Random(seed); d = new int[42]; g = new float[42]; g[0] = 1; d[1] = 190 + r.Next(20); g[1] = (float)(wet * 1.2);
            for (int i = 2; i < 42; i++) { double ms = 6 + 294 * Math.Pow(r.NextDouble(), 1.6); d[i] = (int)(ms * 48); g[i] = (float)(wet * 0.55 * Math.Exp(-ms / 70) * (r.Next(2) * 2 - 1)); }
        }
        public static void Run(Action<float[], int, double> got, Func<bool> stop)
        {
            var spec = Mono.Env("MIDIAS_TEST_MIC"); if (string.IsNullOrEmpty(spec)) throw new InvalidOperationException("no microphone");
            double P(string s) => double.Parse(s, CultureInfo.InvariantCulture); var rm = (Mono.Env("MIDIAS_TEST_ROOM") ?? "0.01:0.5:0").Split(':').Select(P).ToArray();
            var src = spec.Split(';').Select((x, i) => { var a = x.Split('|'); Echo(50 + i, rm[1], out var d, out var g); return new Src { Dir = a[0], Dist = P(a[1]), Gain = P(a[2]), D = d, G = g }; }).ToList();
            var rnd = new Random(9); double per = 1e9 / (48000 * (1 + rm[2] / 1e6)); long t0 = Mono.True - 60_000_000L, n = 0; const int N = 1920, Back = 14600; var x1 = new float[Back + N]; var o = new float[N * 2]; var by = new byte[(Back + N + 8) * 8];
            while (!stop())
            {
                double at = t0 + n * per; if (Mono.True < at + N * per + 40e6) { System.Threading.Thread.Sleep(5); continue; }                 // 60 ms 늦게 건네줌
                Array.Clear(o, 0, o.Length); for (int i = 0; i < N; i++) o[i * 2] = (float)((rnd.NextDouble() + rnd.NextDouble() + rnd.NextDouble() - 1.5) * 2 * rm[0]);
                foreach (var s in src)
                {
                    try
                    {
                        if (Mono.True > s.Look) { s.Look = Mono.True + 50_000_000L; var m = File.ReadAllText(Path.Combine(s.Dir, "map.txt")).Split(' '); if (P(m[0]) != s.T0) { s.F?.Dispose(); s.F = new FileStream(Path.Combine(s.Dir, "out.f32"), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1); } s.T0 = P(m[0]); s.Rate = P(m[1]); s.Hid = P(m[2]); }
                        double p = (at - s.T0 - s.Hid - s.Dist * 1e6) / 1e9 * s.Rate, st = per / 1e9 * s.Rate; long b = (long)Math.Floor(p) - Back; int cnt = (int)(Back + N * st + 4); if (b < 0) continue;
                        s.F.Position = b * 8; int have = 0, k; while (have < cnt * 8 && (k = s.F.Read(by, have, cnt * 8 - have)) > 0) have += k; Array.Clear(by, have, by.Length - have); if (s.X.Length < by.Length / 4) s.X = new float[by.Length / 4]; Buffer.BlockCopy(by, 0, s.X, 0, by.Length);
                        double q0 = p - b - Back * st; for (int i = 0; i < x1.Length; i++) { double q = q0 + i * st; int j = (int)q; if (q < 0) { x1[i] = 0; continue; } float f = (float)(q - j); x1[i] = s.X[j * 2] * (1 - f) + s.X[j * 2 + 2] * f; }
                        for (int e = 0; e < s.D.Length; e++) { int z = Back - s.D[e]; float g = s.G[e] * (float)s.Gain; for (int i = 0; i < N; i++) o[i * 2] += x1[z + i] * g; }
                    }
                    catch (IOException) { } catch (FormatException) { } catch (IndexOutOfRangeException) { }
                }
                for (int i = 0; i < N; i++) o[i * 2 + 1] = o[i * 2]; got(o, N, Mono.FromTrue((long)(at + (rnd.NextDouble() - .5) * 6e5))); n += N;
            }
            foreach (var s in src) s.F?.Dispose();
        }
    }
    /// <summary>아무 샘플률 → 48 kHz (창 씌운 sinc)</summary>
    public sealed class Resample48
    {
        const int Ph = 256; readonly int _taps; readonly float[] _k; readonly double _step; readonly float[] _l, _r; readonly int _mask; long _n; double _pos;
        public readonly int Rate;
        public Resample48(int rate)
        {
            Rate = rate;             _step = rate / 48000.0; double sc = Math.Max(1, _step), cut = 0.95 / sc; int half = (int)Math.Ceiling(16 * sc); _taps = half * 2;
            _k = new float[(Ph + 1) * _taps];
            for (int p = 0; p <= Ph; p++)
            {
                double sum = 0; for (int t = 0; t < _taps; t++) { double x = t - (half - 1) - p / (double)Ph, w = x / half, v = Math.Abs(w) >= 1 ? 0 : (0.42 + 0.5 * Math.Cos(Math.PI * w) + 0.08 * Math.Cos(2 * Math.PI * w)) * (Math.Abs(x) < 1e-9 ? cut : Math.Sin(Math.PI * x * cut) / (Math.PI * x)); _k[p * _taps + t] = (float)v; sum += v; }
                for (int t = 0; t < _taps; t++) _k[p * _taps + t] = (float)(_k[p * _taps + t] / sum);
            }
            int c = 1; while (c < _taps * 2) c *= 2; _mask = c - 1; _l = new float[c]; _r = new float[c];
        }
        public void Reset() { _n = 0; _pos = 0; Array.Clear(_l, 0, _l.Length); Array.Clear(_r, 0, _r.Length); }
        public void Push(float l, float r, List<float> o)
        {
            _l[_n & _mask] = l; _r[_n & _mask] = r; _n++; int half = _taps / 2;
            while (true)
            {
                long b = (long)Math.Floor(_pos); if (b + half >= _n) return;
                double f = (_pos - b) * Ph; int p = (int)f; float fr = (float)(f - p); int a = p * _taps; float x = 0, y = 0;
                for (int t = 0; t < _taps; t++) { long i = b + t - (half - 1); if (i < 0) continue; float k = _k[a + t] + (_k[a + _taps + t] - _k[a + t]) * fr; x += _l[i & _mask] * k; y += _r[i & _mask] * k; }
                o.Add(x); o.Add(y); _pos += _step;
            }
        }
    }
}
