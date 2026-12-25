// 이 기기의 스피커 하나: 시간줄(Ring)을 '모두가 같은 순간에 들리도록' 내보냄 + 자동 보정용 짧은 소리(처프)
using System;
using System.Collections.Generic;
using Midias.Audio;

namespace Midias.Sync
{
    public sealed class Speaker : IDisposable
    {
        readonly Ring _ring; readonly Func<double, double> _toHost; readonly Func<bool> _ready; readonly ISink _sink; readonly Slave _s = new Slave(); readonly List<KeyValuePair<double, bool>> _chirps = new List<KeyValuePair<double, bool>>(); double _quiet, _smooth; int _sn; float _hx, _he;
        public volatile int MarkK = -1;         // 듣는 동안 다시 재기: 음악에 섞는 표시 소리의 번호 (-1 = 안 섞음)
        public double T0;                       // 0번 샘플이 들려야 할 시각 (주인 시계 ns)
        public double OffsetMs;                 // 이 기기의 소리가 늦게 나오는 만큼 (+ 면 그만큼 먼저 내보냄)
        public int Volume = 100, Master = 100; public bool Mute;
        public double ErrMs => _s.ErrMs; public double AdjPpm => _s.AdjPpm; public int Jumps => _s.Jumps; public float Peak => _s.Peak;
        public double LatencyMs => _sink.LatencyMs; public double DriftPpm => _sink.DriftPpm; public string Device => _sink.Name; public string Out => _sink.Out; public string Error => _sink.Error;
        public Speaker(Ring ring, Func<double, double> toHost, Func<bool> ready, double t0, string deviceId) { _ring = ring; _toHost = toHost; _ready = ready; T0 = t0; _sink = Sinks.New(); _device = deviceId; }
        readonly string _device; public void Start() => _sink.Start(_device, Fill);

        void Fill(float[] b, int n, double dac)
        {
            if (!_ready()) { Array.Clear(b, 0, n * 2); _s.Reset(); return; }
            double host = _toHost(dac) + OffsetMs * 1e6, g = Mute || Mono.Now < _quiet ? 0 : Volume / 100.0 * Master / 100.0; _s.Gain = (float)(g * g);   // 귀에 고르게 들리는 볼륨 곡선
            _s.Read(_ring, b, 0, n, (host - T0) * 48e-6, 1); int mk = MarkK; 
            // 재는 소리는 장치가 알려 준 시각의 떨림(0.1 ms)을 따라 흔들리지 않게: 매끄럽게 이어 가며 천천히 따라감
            double run = _smooth + _sn * (1e9 / 48000); _smooth = Math.Abs(host - run) > 1e6 ? host : run + (host - run) * 0.08; _sn = n; host = _smooth; if (mk >= 0 && mk < Mark.Kinds) AddMark(b, n, host * 48e-6, Mark.Of(mk));
            lock (_chirps)
            {
                for (int k = _chirps.Count - 1; k >= 0; k--)
                {
                    bool click = _chirps[k].Value; double p0 = (host - _chirps[k].Key) * 48e-6; if (p0 > Chirp.Len) { _chirps.RemoveAt(k); continue; }
                    if (p0 + n < 0) continue; for (int i = 0; i < n; i++) { float v = (float)((click ? Chirp.Click(p0 + i) : Chirp.At(p0 + i)) * 0.3); b[i * 2] += v; b[i * 2 + 1] += v; }
                }
            }
        }
        // 음악의 높은 소리(이웃 샘플의 차이) 크기를 따라가며 그보다 훨씬 작게 섞음 → 음악이 없으면 이것도 없음
        void AddMark(float[] b, int n, double pos, float[] m)
        {
            pos -= Math.Floor(pos / Mark.Len) * Mark.Len;
            for (int i = 0; i < n; i++)
            {
                float d = b[i * 2] - _hx; _hx = b[i * 2]; d *= d; _he += (d - _he) * (d > _he ? 0.004f : 0.0008f); double p = pos + i; int k = (int)p; float f = (float)(p - k);
                float v = (m[k % Mark.Len] * (1 - f) + m[(k + 1) % Mark.Len] * f) * Mark.Level * (float)Math.Sqrt(_he); b[i * 2] += v; b[i * 2 + 1] += v;
            }
        }
        /// <summary>주인 시계 at 에 처프(또는 딸깍)를 냄. 그동안 음악은 조용히</summary>
        public void AddChirp(double at, bool click = false) { lock (_chirps) { if (_chirps.Count > 64) return; _chirps.Add(new KeyValuePair<double, bool>(at, click)); } Calib(true); }
        /// <summary>재는 동안 음악을 조용히. 끝났다는 말이 안 와도 60초 뒤에는 돌아옴</summary>
        public void Calib(bool on) { if (on) { _quiet = Mono.Now + 60e9; return; } _quiet = 0; lock (_chirps) _chirps.Clear(); }
        public void Dispose() => _sink.Dispose();
    }

    /// <summary>1.5 → 7 kHz 로 60 ms 동안 올라가는 소리. 자기 자신하고만 잘 맞아서 시끄러워도 도착 시각을 0.1 ms 까지 잼</summary>
    public static class Chirp
    {
        public const int Len = 2880; const double F0 = 1500, F1 = 7000;
        public static double At(double p)
        {
            if (p < 0 || p >= Len) return 0; double t = p / 48000, T = Len / 48000.0;
            return Math.Sin(2 * Math.PI * (F0 * t + (F1 - F0) * t * t / (2 * T))) * Math.Sin(Math.PI * p / Len);
        }
        /// <summary>귀로 견주는 딸깍 소리 (6 ms)</summary>
        public static double Click(double p) => p < 0 || p >= 288 ? 0 : 1.6 * Math.Sin(2 * Math.PI * 2500 * p / 48000) * Math.Exp(-p / 60);
        /// <summary>녹음에서 처프를 찾음. from..to 샘플 사이에서 시작 자리와 또렷함(1 = 겨우, 5 이상이면 믿을 만함)</summary>
        public static double Find(float[] mono, int from, int to, out double q) => Find(mono, from, to, out q, out _);
        /// <summary>level: 들린 크기 (낸 소리 그대로면 1)</summary>
        public static double Find(float[] mono, int from, int to, out double q, out double level)
        {
            from = Math.Max(0, from); to = Math.Min(mono.Length - Len, to); q = level = 0; if (to <= from) return double.NaN;
            var w = new double[Len]; double ww = 0; for (int i = 0; i < Len; i++) { w[i] = At(i); ww += w[i] * w[i]; }
            var c = new double[to - from]; double best = 0; int bi = 0, step = 1; System.Threading.Tasks.Parallel.For(0, c.Length, k => { double s = 0; for (int i = 0; i < Len; i += 1) s += mono[from + k + i] * w[i]; c[k] = Math.Abs(s); });
            for (int k = 0; k < c.Length; k += step) if (c[k] > best) { best = c[k]; bi = k; }
            // 벽에 비친 소리가 더 클 수 있음 → 12 ms 앞까지에서 절반 넘게 큰 첫 봉우리를 고름
            for (int k = Math.Max(1, bi - 576); k < bi; k++) if (c[k] > best * 0.55 && c[k] >= c[k - 1] && c[k] >= c[k + 1]) { int m = k; for (int j = k; j < Math.Min(k + 24, c.Length); j++) if (c[j] > c[m]) m = j; bi = m; break; }
            level = best / ww; double sum = 0; int cnt = 0; for (int k = 0; k < c.Length; k++) if (Math.Abs(k - bi) > 1500) { sum += c[k] * c[k]; cnt++; }
            q = cnt > 0 ? best / Math.Max(1e-9, Math.Sqrt(sum / cnt) * 4) : 0; double frac = 0;
            if (bi > 0 && bi < c.Length - 1) { double a = c[bi - 1], b = c[bi], d = c[bi + 1], den = a - 2 * b + d; if (Math.Abs(den) > 1e-12) frac = 0.5 * (a - d) / den; }
            return from + bi + frac;
        }
    }
}
