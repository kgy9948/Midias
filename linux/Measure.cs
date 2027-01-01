#if NOWSHOT
// (검수용) 소리 시각 재기: '이때 들린다' 고 한 때에 딸깍 소리를 내고, 같은 장치의 모니터에서 정말 언제 들렸는지 견줌
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace Midias.Audio
{
    static class Measure
    {
        /// <summary>--measure 장치 초 · --measure 장치 초 파일: 그 장치에서 난 소리를 '언제' 와 함께 적음 (첫 줄: 첫 샘플의 때 ns, 그다음 float)</summary>
        public static int Run(string[] a)
        {
            if (a.Length > 3) { using var f = System.IO.File.Create(a[3]); double t1 = double.NaN; long n1 = 0; var bs = new List<float>(); object g1 = new(); using (new PaStream(false, a[1] + ".monitor", "measure", 10, null, (s, b, n, t) => { lock (g1) { t1 = t - bs.Count * 1e9 / 48000; for (int i = 0; i < n; i++) bs.Add(b[i * 2]); n1 += n; } })) Thread.Sleep((int)(double.Parse(a[2]) * 1000)); f.Write(System.Text.Encoding.ASCII.GetBytes(((long)t1).ToString().PadLeft(24) + "\n")); f.Write(System.Runtime.InteropServices.MemoryMarshal.AsBytes<float>(bs.ToArray())); return 0; }
            double secs = double.Parse(a[2]), t0 = Mono.Now + 2e9; const double Every = 0.5e9; var o = new PulseOut(); var x = new List<float>(); double first = double.NaN; var at = new List<(int n, double t)>(); object l = new();
            using var cap = new PaStream(false, a[1] + ".monitor", "measure", 10, null, (s, b, n, t) => { lock (l) { at.Add((x.Count, t)); for (int i = 0; i < n; i++) x.Add(b[i * 2]); } });
            o.Start(a[1], (b, n, dac) => { for (int i = 0; i < n; i++) { double p = (dac + i * 1e9 / 48000 - t0) % Every / 1e9 * 48000; b[i * 2] = b[i * 2 + 1] = dac + i * 1e9 / 48000 < t0 ? 0 : (float)Chirp_(p); } }); Thread.Sleep((int)(secs * 1000) + 3000); o.Dispose(); var d = new List<double>(); int k = 0; float[] w; lock (l) w = x.ToArray();
            double Time(double i) { while (k + 1 < at.Count && at[k + 1].n <= i) k++; return at[k].t + (i - at[k].n) * 1e9 / 48000; }
            for (double c = t0 + Every; c < t0 + secs * 1e9; c += Every) { k = 0; int g = at.FindLastIndex(z => z.t <= c - 60e6); if (g < 0) continue; int from = at[g].n; double q = Sync.Chirp.Find(w, from, Math.Min(w.Length, from + 9600), out double sure); if (double.IsNaN(q) || sure < 3) { Console.WriteLine("missing at " + ((c - t0) / 1e9)); continue; } d.Add((Time(q) - c) / 1e6); }
            d.Sort(); int gaps = 0; for (int i = 1; i < at.Count; i++) if (Math.Abs(at[i].t - at[i - 1].t - (at[i].n - at[i - 1].n) * 1e9 / 48000) > 1e6) gaps++;
            Console.WriteLine(d.Count == 0 ? "nothing heard" : FormattableString.Invariant($"heard minus promised, ms: median {d[d.Count / 2]:0.000}  min {d[0]:0.000}  max {d[^1]:0.000}  n={d.Count}  latency {o.LatencyMs:0.0} ms  drift {o.DriftPpm:0} ppm  time steps {gaps}  late {o.Late}")); return 0;
        }
        static double Chirp_(double p) => Sync.Chirp.At(p) * 0.5;
    }
}
#endif
