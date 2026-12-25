// 완벽한 싱크 (실험실): 마이크로 재서 기기 · 출력 장치마다 기억하고, 듣는 동안에도 조금씩 다시 맞춤
//  SyncStore : 기기 + 출력 장치(블루투스 이름까지)마다의 보정값
//  Ear       : 처프(짧은 '삑')가 언제 들렸는지. 여러 번 재서 서로 맞는 것만 씀
//  Mark      : 음악에 아주 작게 섞는, 기기마다 다른 되풀이 소리. 마이크 녹음을 되풀이 길이로 겹쳐 더하면 음악은 지워지고 이것만 남음
// Android sync/Perfect.kt 와 같은 계산 (Mark 의 값이 한 자리라도 다르면 못 알아들음)
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using Midias.Audio;
using NowKit;

namespace Midias.Sync
{
    public static class SyncStore
    {
        static Dictionary<string, object> _d; static readonly object L = new object(); static string PathOf => Path.Combine(Kit.DataDir, "sync-out.json");
        static Dictionary<string, object> D { get { if (_d == null) try { _d = File.Exists(PathOf) ? MiniJson.Obj(MiniJson.Parse(File.ReadAllText(PathOf, Encoding.UTF8))) : null; } catch { } return _d ?? (_d = new Dictionary<string, object>()); } }
        static string K(string dev, string outp) => dev + "|" + outp;
        /// <summary>outp = "종류|이름" (예: bt|WH-1000XM4). 폰의 장치 번호는 연결할 때마다 바뀌므로 이름으로 기억</summary>
        public static double? Get(string dev, string outp) { lock (L) return outp != null && D.TryGetValue(K(dev, outp), out var v) && v != null ? MiniJson.Num(v, 0, "ms") : (double?)null; }
        public static bool Knows(string dev) { lock (L) return D.Keys.Any(k => k.StartsWith(dev + "|", StringComparison.Ordinal)); }
        public static void Put(string dev, string outp, double ms)
        {
            if (outp == null) return;
            lock (L) { if (D.Count > 500) D.Clear(); D[K(dev, outp)] = MiniJson.O("ms", Math.Round(ms, 1)); try { File.WriteAllText(PathOf, MiniJson.Write(D), new UTF8Encoding(false)); } catch (Exception ex) { Kit.Log("싱크 저장 실패: " + ex.Message); } }
        }
    }

    /// <summary>마이크로 처프 도착 시각 재기</summary>
    public static class Ear
    {
        /// <summary>at + k*gap 에 냈다는 소리들이 몇 ms 뒤에 들렸는지 [ms, 또렷함]. toHost = 내 시계 → 주인 시계. 녹음은 남기지 않음</summary>
        public static List<double[]> Listen(double at, double gap, int n, Func<double, double> toHost)
        {
            var rec = new List<float>(); var xs = new List<double>(); var ts = new List<double>(); object lk = new object(); string err = null;
            while (toHost(Mono.Now) < at - 5e8) Thread.Sleep(20);
            using (var c = new Capture(CapKind.Mic, null, (s, k, t) => { lock (lk) { xs.Add(rec.Count); ts.Add(t); for (int i = 0; i < k; i++) rec.Add((s[i * 2] + s[i * 2 + 1]) * .5f); } }))
            { while (toHost(Mono.Now) < at + gap * n + 4e8) { Thread.Sleep(50); if (c.Error != null) err = c.Error; } }
            float[] m; double[] x, y; lock (lk) { m = rec.ToArray(); x = xs.ToArray(); y = ts.ToArray(); } if (m.Length < 48000) throw new InvalidOperationException(err != null ? "mic" : "quiet");
            var ln = Line(x, y); return Measure(m, i => toHost(ln[0] + i * ln[1]), at, gap, n);
        }
        /// <summary>녹음 전체에 직선 하나: 샘플 번호 → 시각. 튀는 값은 빼고 한 번 더</summary>
        public static double[] Line(double[] x, double[] y)
        {
            double a = 0, k = 1e9 / 48000; bool All(int i) => true; bool Near(int i) => Math.Abs(y[i] - a - k * x[i]) < 3e6;
            foreach (var use in new Func<int, bool>[] { All, Near })
            {
                double sx = 0, sy = 0; int n = 0; var ok = new bool[x.Length]; for (int i = 0; i < x.Length; i++) if (ok[i] = use(i)) { sx += x[i]; sy += y[i] - y[0]; n++; } if (n < 10) break; sx /= n; sy /= n;
                double xx = 0, xy = 0; for (int i = 0; i < x.Length; i++) if (ok[i]) { xx += (x[i] - sx) * (x[i] - sx); xy += (x[i] - sx) * (y[i] - y[0] - sy); } k = xy / xx; a = y[0] + sy - k * sx;
            }
            return new[] { a, k };
        }
        public static List<double[]> Measure(float[] mono, Func<double, double> timeOf, double at, double gap, int n)
        {
            double t0 = timeOf(0), per = (timeOf(48000) - t0) / 48000; int win = (int)Math.Min(43200, (gap - 1.2e8) * 48e-6); var r = new List<double[]>();
            for (int k = 0; k < n; k++) { double c = (at + k * gap - t0) / per; double p = Chirp.Find(mono, (int)(c - 4800), (int)(c + win - Chirp.Len), out double q, out double lv); r.Add(new[] { double.IsNaN(p) ? 0 : (timeOf(p) - (at + k * gap)) / 1e6, double.IsNaN(p) ? 0 : q, double.IsNaN(p) ? 0 : Math.Round(lv, 6) }); }
            return r;
        }
        /// <summary>기기마다 들린 크기의 가운데 값 (또렷하게 들은 것만, 못 들었으면 0). 0.9.x 의 폰 · PC 마이크는 크기를 보내지 않으므로 null</summary>
        public static double[] Levels(List<double[]> r, int devs)
        {
            if (r.Any(x => x.Length < 3)) return null; var o = new double[devs]; for (int d = 0; d < devs; d++) { var v = r.Where((x, i) => i % devs == d && x[1] >= MinQ && x[2] > 0).Select(x => x[2]).OrderBy(x => x).ToList(); if (v.Count >= 2) o[d] = v[v.Count / 2]; } return o;
        }
        public const int LowVol = 25;
        /// <summary>가장 작게 들린 기기에 맞춘 볼륨 (볼륨 v 의 소리 크기는 (v/100)²). 너무 작은 기기 하나 때문에 모두 조용해지지 않게 25 아래로는 낮추지 않음</summary>
        public static int[] Even(double[] level) { double min = level.Where(x => x > 0).DefaultIfEmpty(0).Min(); return level.Select(x => x <= 0 ? -1 : (int)Math.Round(Math.Max(LowVol, 100 * Math.Sqrt(min / x)))).ToArray(); }
        public const double MinQ = 1.5, Agree = 1.0;
        /// <summary>여러 번 잰 값(기기 0,1,…,n-1,0,1,… 순서) → 기기마다 [가운데 값, 흩어짐]. 서로 1 ms 안에서 맞는 값이 절반을 넘지 않으면 NaN</summary>
        public static double[][] Settle(List<double[]> r, int devs)
        {
            var o = new double[devs][];
            for (int d = 0; d < devs; d++)
            {
                int asked = (r.Count + devs - 1 - d) / devs; var v = r.Where((x, i) => i % devs == d && x[1] >= MinQ).Select(x => x[0]).OrderBy(x => x).ToList(); o[d] = new[] { double.NaN, 0 }; List<double> best = new List<double>();
                foreach (double c in v) { var near = v.Where(x => Math.Abs(x - c) <= Agree).ToList(); if (near.Count > best.Count) best = near; }
                if (best.Count == 0 || best.Count * 2 <= asked && asked > 1) continue;
                o[d] = new[] { best.Count % 2 == 1 ? best[best.Count / 2] : (best[best.Count / 2 - 1] + best[best.Count / 2]) / 2, (best[best.Count - 1] - best[0]) / 2 };
            }
            return o;
        }
    }

    public static class Fft
    {
        /// <summary>길이 2^k. inv 면 나누기까지</summary>
        public static void Run(double[] re, double[] im, bool inv)
        {
            int n = re.Length; for (int i = 1, j = 0; i < n; i++) { int b = n >> 1; for (; (j & b) != 0; b >>= 1) j ^= b; j ^= b; if (i < j) { double t = re[i]; re[i] = re[j]; re[j] = t; t = im[i]; im[i] = im[j]; im[j] = t; } }
            for (int len = 2; len <= n; len <<= 1)
            {
                int h = len / 2; var wr = new double[h]; var wi = new double[h]; double a = (inv ? 2 : -2) * Math.PI / len; for (int k = 0; k < h; k++) { wr[k] = Math.Cos(a * k); wi[k] = Math.Sin(a * k); }
                for (int i = 0; i < n; i += len) for (int k = 0; k < h; k++) { int p = i + k, q = p + h; double xr = re[q] * wr[k] - im[q] * wi[k], xi = re[q] * wi[k] + im[q] * wr[k]; re[q] = re[p] - xr; im[q] = im[p] - xi; re[p] += xr; im[p] += xi; }
            }
            if (inv) for (int i = 0; i < n; i++) { re[i] /= n; im[i] /= n; }
        }
    }

    public static class Mark
    {
        public const int Len = 32768, Kinds = 16; const int Lo = 1707, Hi = 6144;       // 되풀이 0.68초 · 2.5 → 9 kHz
        public const float Level = 0.05f;                                             // 그 순간 음악의 높은 소리보다 26 dB 작게
        static readonly float[][] S = new float[Kinds][]; static readonly double[][] Ph = new double[Kinds][];
        static double[] Phase(int k)
        {
            if (Ph[k] != null) return Ph[k]; var p = new double[Hi - Lo]; uint x = 2463534242u + (uint)k * 7919u;
            for (int i = 0; i < p.Length; i++) { x ^= x << 13; x ^= x >> 17; x ^= x << 5; p[i] = 2 * Math.PI * (x >> 8) / 16777216.0; } return Ph[k] = p;
        }
        /// <summary>k 번 소리 한 바퀴 (RMS 1)</summary>
        public static float[] Of(int k)
        {
            lock (S)
            {
                if (S[k] != null) return S[k]; var p = Phase(k); var re = new double[Len]; var im = new double[Len]; for (int i = Lo; i < Hi; i++) { re[i] = Math.Cos(p[i - Lo]); im[i] = Math.Sin(p[i - Lo]); }
                Fft.Run(re, im, true); double e = 0; foreach (double v in re) e += v * v; double g = 1 / Math.Sqrt(e / Len); return S[k] = re.Select(v => (float)(v * g)).ToArray();
            }
        }
        /// <summary>겹쳐 더한 녹음 한 바퀴에서 k 번 소리가 몇 샘플 늦게 왔는지 (-4800 … Len-4800). q = 또렷함 (우연이면 5 아래)</summary>
        public static double Find(double[] folded, int k, out double q)
        {
            var re = (double[])folded.Clone(); var im = new double[Len]; Fft.Run(re, im, false); double[] p; lock (S) p = Phase(k);
            // 음악이 많이 남은 높이는 약하게 (주변 64칸의 크기로 고름)
            var cum = new double[Len / 2 + 1]; for (int i = 0; i < Len / 2; i++) cum[i + 1] = cum[i] + re[i] * re[i] + im[i] * im[i];
            var ar = new double[Len]; var ai = new double[Len];
            for (int i = Lo; i < Hi; i++) { double w = 1 / Math.Sqrt((cum[i + 33] - cum[i - 32]) / 65 + 1e-30), c = Math.Cos(p[i - Lo]), s = Math.Sin(p[i - Lo]); ar[i] = (re[i] * c + im[i] * s) * w; ai[i] = (im[i] * c - re[i] * s) * w; }
            Fft.Run(ar, ai, true); var m = new double[Len]; double sum = 0; int bi = 0; for (int i = 0; i < Len; i++) { m[i] = Math.Sqrt(ar[i] * ar[i] + ai[i] * ai[i]); sum += m[i] * m[i]; if (m[i] > m[bi]) bi = i; }
            double rms = Math.Sqrt(sum / Len); q = m[bi] / Math.Max(1e-30, rms);
            double At(int i) => m[(i % Len + Len) % Len];
            // 벽에 비친 소리가 더 클 수 있음 → 12 ms 앞까지에서 절반 넘게 큰 첫 봉우리
            double lim = Math.Max(m[bi] * 0.5, rms * 5); for (int i = bi - 576; i < bi; i++) if (At(i) > lim && At(i) >= At(i - 1) && At(i) >= At(i + 1)) { bi = i; break; }
            double a = At(bi - 1), b = At(bi), d = At(bi + 1), den = a - 2 * b + d, r = bi + (Math.Abs(den) > 1e-12 ? 0.5 * (a - d) / den : 0);
            r = (r % Len + Len) % Len; return r >= Len - 4800 ? r - Len : r;
        }
        public const double MinQ = 7;
    }

    /// <summary>마이크 소리를 주인 시계의 되풀이 자리에 겹쳐 더함</summary>
    public sealed class Folder
    {
        readonly double[] _f = new double[Mark.Len]; float _last; double _lastPos = double.NaN; public double From = double.NaN, Secs;
        public void Clear() { Array.Clear(_f, 0, _f.Length); From = double.NaN; Secs = 0; _lastPos = double.NaN; }
        /// <summary>n 샘플. 첫 샘플의 주인 시계 자리(48 kHz 샘플 번호)와 샘플마다 나아가는 양</summary>
        public void Add(float[] mono, int n, double pos, double step)
        {
            if (double.IsNaN(From)) From = pos; if (double.IsNaN(_lastPos) || Math.Abs(pos - _lastPos - step) > 48) { _lastPos = pos - step; _last = mono[0]; }
            for (int i = 0; i < n; i++)
            {
                double p = pos + i * step; float v = mono[i];
                for (long g = (long)Math.Floor(_lastPos) + 1; g <= p; g++) { double f = (g - _lastPos) / (p - _lastPos); long h = g % Mark.Len; if (h < 0) h += Mark.Len; _f[h] += _last + (v - _last) * f; }
                _lastPos = p; _last = v;
            }
            Secs += n * step / 48000;
        }
        public double[] Data => _f;
    }

    /// <summary>듣는 동안 마이크로 계속 다시 재기. Every 초마다 report(잰 때(주인 시계 ns), [[번호, ms, 또렷함], …])</summary>
    public sealed class Watch : IDisposable
    {
        public const double Every = 16; readonly Capture _c; readonly LineFit _fit = new LineFit(1e9 / 48000, 48000 * 12.0, 0.002, 2e7, 1400); readonly Folder _f = new Folder(); long _n; volatile bool _stop; public string Error => _c.Error;
        public Watch(int[] ks, Func<double, double> toHost, Action<double, List<double[]>> report)
        {
            float[] m = new float[0]; bool busy = false; double skip = 5;
            _c = new Capture(CapKind.Mic, null, (s, k, t) =>
            {
                if (_stop) return; if (m.Length < k) m = new float[k]; for (int i = 0; i < k; i++) m[i] = (s[i * 2] + s[i * 2 + 1]) * .5f;
                _fit.Add(_n, t); double a = toHost(_fit.At(_n)) * 48e-6, b = toHost(_fit.At(_n + k)) * 48e-6; _n += k; if ((skip -= k / 48000.0) > 0) return;      // 처음 5초는 시계가 덜 맞음
                _f.Add(m, k, a, (b - a) / k); if (_f.Secs < Every || busy) return;
                var d = (double[])_f.Data.Clone(); double from = _f.From / 48e-6; _f.Clear(); busy = true;
                System.Threading.Tasks.Task.Run(() => { try { var r = ks.Select(x => { double p = Mark.Find(d, x, out double q); return new[] { x, Math.Round(p / 48, 3), Math.Round(q, 1) }; }).ToList(); if (!_stop) report(from, r); } catch (Exception ex) { Kit.Log("듣는 동안 재기: " + ex.Message); } finally { busy = false; } });
            });
        }
        public void Dispose() { _stop = true; _c.Dispose(); }
    }
}
