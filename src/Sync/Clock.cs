// 시계 맞추기.
//  LineFit   : (x, y) 표본에 직선을 맞춰 떨림을 없앰. 소리 장치의 '재생한 샘플 수 ↔ 시각' 에 씀
//  ClockSync : NTP 처럼 네 시각(보냄 · 받음 · 답함 · 돌아옴)으로 상대 시계와의 차이를 잼. 왕복이 가장 짧았던 표본만 믿고, 빠르기 차이(ppm)까지 따라감
// Android sync/Clock.kt 와 같은 계산 (같은 시험을 통과해야 함)
using System;
using System.Collections.Generic;
using System.Linq;

namespace Midias.Sync
{
    public sealed class LineFit
    {
        readonly double _nominal, _span, _maxDev, _jump; readonly int _cap;
        readonly Queue<KeyValuePair<double, double>> _q = new Queue<KeyValuePair<double, double>>();
        double _x0, _y0, _k; int _bad;
        /// <param name="nominal">예상 기울기</param><param name="span">x 로 얼마 동안의 표본을 쓸지</param><param name="maxDev">기울기가 예상에서 벗어날 수 있는 비율</param><param name="jump">y 가 이만큼 어긋난 표본이 이어지면 새로 시작</param>
        public LineFit(double nominal, double span, double maxDev, double jump, int cap = 64) { _nominal = _k = nominal; _span = span; _maxDev = maxDev; _jump = jump; _cap = cap; }
        public int Count => _q.Count; public double Slope => _k; public int Resets;
        public void Reset() { _q.Clear(); _bad = 0; _k = _nominal; }
        public double At(double x) => _y0 + (x - _x0) * _k;
        public double Inverse(double y) => _x0 + (y - _y0) / _k;
        /// <summary>표본을 더함. 튀는 값이라 버렸으면 false</summary>
        public bool Add(double x, double y)
        {
            if (_q.Count >= 3 && Math.Abs(y - At(x)) > _jump)
            {
                if (++_bad < 4) return false;
                Reset(); Resets++;
            }
            else _bad = 0;
            _q.Enqueue(new KeyValuePair<double, double>(x, y));
            while (_q.Count > _cap || (_q.Count > 2 && x - _q.Peek().Key > _span)) _q.Dequeue();
            double mx = 0, my = 0; foreach (var p in _q) { mx += p.Key; my += p.Value; }
            mx /= _q.Count; my /= _q.Count;
            double sxx = 0, sxy = 0; foreach (var p in _q) { double dx = p.Key - mx; sxx += dx * dx; sxy += dx * (p.Value - my); }
            double width = x - _q.Peek().Key, k = _nominal;
            if (sxx > 0 && _q.Count >= 6)
            {
                // 표본이 짧은 동안에는 예상 기울기 쪽으로, 길어질수록 잰 기울기로
                double w = Math.Min(1, width / (_span * 0.4)); w *= w;
                k = _nominal + (sxy / sxx - _nominal) * w;
                double lim = _nominal * _maxDev; k = Math.Max(_nominal - lim, Math.Min(_nominal + lim, k));
            }
            _x0 = mx; _y0 = my; _k = k;
            return true;
        }
    }

    public sealed class ClockSync
    {
        struct S { public double T, Off, Rtt; }
        readonly List<S> _s = new List<S>(); readonly object _lock = new object();
        const int Cap = 240; const double SpanNs = 120e9, MaxSkew = 400e-6;
        double _x0, _off, _skew; double _best = double.MaxValue; public int Samples; public double RttMs => _best == double.MaxValue ? -1 : _best / 1e6;
        public double SkewPpm => _skew * 1e6;
        /// <summary>믿을 수 있을 만큼 쟀나</summary>
        public bool Ready { get { lock (_lock) return _s.Count >= 6; } }
        /// <summary>어림한 오차 (왕복 시간의 절반이 최악, 보통은 훨씬 작음)</summary>
        public double ErrorMs => Math.Max(0, RttMs) / 2;

        /// <summary>t1 내가 보냄 · t2 상대가 받음 · t3 상대가 답함 · t4 내가 받음 (모두 ns, 자기 시계)</summary>
        public void Add(double t1, double t2, double t3, double t4)
        {
            double rtt = (t4 - t1) - (t3 - t2); if (rtt < 0 || rtt > 2e9) return;
            lock (_lock)
            {
                Samples++;
                _s.Add(new S { T = (t1 + t4) / 2, Off = ((t2 - t1) + (t3 - t4)) / 2, Rtt = rtt });
                double now = (t1 + t4) / 2;
                _s.RemoveAll(x => now - x.T > SpanNs); if (_s.Count > Cap) _s.RemoveAt(0);
                double min = _s.Min(x => x.Rtt); _best = min;
                double med = _s.Select(x => x.Rtt).OrderBy(x => x).ElementAt(_s.Count / 2);
                double lim = min + Math.Max(0.15e6, (med - min) * 0.35);
                var good = _s.Where(x => x.Rtt <= lim).ToList();
                if (good.Count < 4) good = _s.OrderBy(x => x.Rtt).Take(Math.Min(4, _s.Count)).ToList();
                double sw = 0, mx = 0, my = 0;
                double W(S x) { double e = 0.05e6 + (x.Rtt - min); return 1 / (e * e) * 1e10; }
                foreach (var x in good) { double w = W(x); sw += w; mx += w * x.T; my += w * x.Off; }
                mx /= sw; my /= sw;
                double sxx = 0, sxy = 0, lo = double.MaxValue, hi = double.MinValue;
                foreach (var x in good) { double w = W(x), dx = x.T - mx; sxx += w * dx * dx; sxy += w * dx * (x.Off - my); lo = Math.Min(lo, x.T); hi = Math.Max(hi, x.T); }
                double span = hi - lo;
                if (sxx > 0 && good.Count >= 8 && span > 8e9)
                {
                    double k = Math.Max(-MaxSkew, Math.Min(MaxSkew, sxy / sxx)), w = Math.Min(1, (span - 8e9) / 25e9);
                    _skew += (k - _skew) * Math.Max(0.05, w);
                }
                _x0 = mx; _off = my;
            }
        }
        public double ToRemote(double local) { lock (_lock) return local + _off + (local - _x0) * _skew; }
        public double ToLocal(double remote) { lock (_lock) return (remote - _off + _x0 * _skew) / (1 + _skew); }
        public void Reset() { lock (_lock) { _s.Clear(); _best = double.MaxValue; _skew = 0; } }
    }
}
