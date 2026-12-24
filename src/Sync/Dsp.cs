// 소리를 아주 조금씩 늘리고 줄여 시각에 맞추는 부분.
//  Ring  : 시간줄(48 kHz 스테레오, 샘플 번호 = 시각) 위의 최근 몇 초. 아직 안 온 자리는 무음
//  Slave : Ring 을 '지금 나와야 할 자리' 에 맞춰 읽음. 어긋남을 PI 제어로 빠르기를 최대 0.1% 바꿔 없애고(음 높이 변화 1.7센트 이하 = 들리지 않음), 크게 어긋나면 20 ms 동안 앞뒤를 겹쳐 넘어감(뚝 소리 없음). 조용히 해 둔 동안에는 바로 맞춤
// Android sync/Dsp.kt 와 같은 계산
using System;

namespace Midias.Sync
{
    public sealed class Ring
    {
        public const int Rate = 48000, Block = 120;
        readonly float[] _d; readonly long[] _tag; readonly int _mask, _bm;
        public Ring(int bits = 18)
        {
            int n = 1 << bits; _d = new float[n * 2]; _mask = n - 1;
            int blocks = n / Block; int b = 1; while (b * 2 <= blocks) b *= 2; _bm = b - 1; _tag = new long[b];
            Clear();
        }
        /// <summary>한꺼번에 담아 둘 수 있는 길이 (샘플)</summary>
        public int Capacity => (_bm + 1) * Block;
        public void Clear() { for (int i = 0; i < _tag.Length; i++) _tag[i] = long.MinValue; }
        /// <summary>블록(120샘플) 단위로 씀. index 와 n 은 블록의 배수</summary>
        public void Write(long index, float[] s, int off, int n)
        {
            for (int i = 0; i < n; i++) { int p = (int)((index + i) & _mask) * 2; _d[p] = s[off + i * 2]; _d[p + 1] = s[off + i * 2 + 1]; }
            for (long b = Div(index); b * Block < index + n; b++) System.Threading.Volatile.Write(ref _tag[b & _bm], b);
        }
        static long Div(long i) => i >= 0 ? i / Block : -((-i + Block - 1) / Block);
        public bool Has(long index) { long b = Div(index); return System.Threading.Volatile.Read(ref _tag[b & _bm]) == b; }
        public void Get(long index, out float l, out float r)
        {
            if (!Has(index)) { l = r = 0; return; }
            int p = (int)(index & _mask) * 2; l = _d[p]; r = _d[p + 1];
        }
    }

    public sealed class Slave
    {
        const int Taps = 16, Phases = 256;
        static readonly float[] K = Kernel();
        static float[] Kernel()
        {
            // 창(Kaiser) 씌운 sinc. 21 kHz 아래는 그대로 통과
            var k = new float[(Phases + 1) * Taps]; double beta = 7.5, cut = 0.96, i0b = I0(beta);
            for (int p = 0; p <= Phases; p++)
            {
                double sum = 0; int o = p * Taps;
                for (int t = 0; t < Taps; t++)
                {
                    double x = t - (Taps / 2 - 1) - p / (double)Phases, w = x / (Taps / 2.0);
                    double v = Math.Abs(w) >= 1 ? 0 : I0(beta * Math.Sqrt(1 - w * w)) / i0b * (Math.Abs(x) < 1e-9 ? cut : Math.Sin(Math.PI * x * cut) / (Math.PI * x));
                    k[o + t] = (float)v; sum += v;
                }
                for (int t = 0; t < Taps; t++) k[o + t] = (float)(k[o + t] / sum);
            }
            return k;
        }
        static double I0(double x) { double s = 1, t = 1; for (int i = 1; i < 30; i++) { t *= x / 2 / i * (x / 2 / i); s += t; } return s; }

        public const double Kp = 0.4, Ki = 0.04, MaxAdj = 0.001, JumpMs = 40;
        double _rd, _integ, _old; bool _on; int _fade, _cross; const int FadeLen = 240, CrossLen = 960;
        /// <summary>마지막으로 잰 어긋남 (ms, + 면 늦게 나오는 중) · 지금 빠르기 보정 (ppm) · 건너뛴 횟수</summary>
        public double ErrMs, AdjPpm; public int Jumps; public double Position => _rd;
        public float Gain = 1, _g = 1;
        /// <summary>소리가 있었는지 (빈 자리만 읽었으면 false)</summary>
        public bool Heard; public float Peak;
        public void Reset() { _on = false; _integ = 0; }

        /// <summary>어긋남을 재고 이번 덩어리에서 샘플마다 나아갈 양을 정함</summary>
        double Plan(int n, double desired, double step)
        {
            double err = desired - _rd, ems = err * 1000 / Ring.Rate;
            bool quiet = Gain < 1e-4f && _g < 1e-4f;
            if (!_on || Math.Abs(ems) > JumpMs || quiet && Math.Abs(ems) > 0.05)
            {
                if (_on && !quiet) { Jumps++; _old = _rd; _cross = CrossLen; } else _fade = FadeLen;
                _rd = desired; err = ems = 0; _on = true;
            }
            ErrMs = ems;
            double dt = n * step / Ring.Rate, e = err / Ring.Rate;
            double adj = Kp * e + _integ;
            if (adj > MaxAdj) adj = MaxAdj; else if (adj < -MaxAdj) adj = -MaxAdj; else _integ += Ki * e * dt;
            _integ = Math.Max(-MaxAdj, Math.Min(MaxAdj, _integ));
            AdjPpm = adj * 1e6;
            return step * (1 + adj);
        }
        /// <summary>소리를 만들지 않고 시간만 보냄 (긴 시간 시험 · 음소거)</summary>
        public void Skip(int n, double desired, double step) { double inc = Plan(n, desired, step); _rd += inc * n; }

        static void Sample(Ring ring, double rd, out float l, out float r)
        {
            double fl = Math.Floor(rd); long b = (long)fl; double f = (rd - fl) * Phases; int ph = (int)f; float fr = (float)(f - ph);
            int o = ph * Taps; l = 0; r = 0;
            for (int t = 0; t < Taps; t++)
            {
                ring.Get(b + t - (Taps / 2 - 1), out float x, out float y);
                float k = K[o + t] + (K[o + Taps + t] - K[o + t]) * fr; l += x * k; r += y * k;
            }
        }
        /// <summary>desired = 이 덩어리의 첫 샘플이 있어야 할 자리(샘플 번호), step = 장치 샘플 하나마다 나아갈 양 (48000/장치 샘플률)</summary>
        public void Read(Ring ring, float[] dst, int off, int n, double desired, double step)
        {
            double inc = Plan(n, desired, step), rd = _rd; float peak = 0;
            for (int i = 0; i < n; i++)
            {
                Sample(ring, rd, out float l, out float r);
                if (_cross > 0) { double a = Math.PI / 2 * _cross-- / CrossLen; float p = (float)Math.Cos(a), q = (float)Math.Sin(a); Sample(ring, _old, out float ol, out float or); _old += inc; l = l * p + ol * q; r = r * p + or * q; }
                _g += (Gain - _g) * 0.002f; float g = _g;
                if (_fade > 0) { g *= 1 - _fade / (float)FadeLen; _fade--; }
                l *= g; r *= g; dst[off + i * 2] = l; dst[off + i * 2 + 1] = r;
                float v = l < 0 ? -l : l; if (v > peak) peak = v;
                rd += inc;
            }
            Heard = peak > 1e-5f; Peak = peak; _rd = rd;
        }
    }

    /// <summary>캡처한 소리(장치 시계)를 시간줄(이 PC 시계)에 정확히 맞춰 얹음. 장치 시계가 조금 빠르거나 느려도 몇 시간 동안 밀리지 않게</summary>
    public sealed class CaptureLock
    {
        readonly Ring _in = new Ring(17); readonly LineFit _fit; readonly Slave _sl = new Slave();
        readonly double _rate; long _n; float[] _part = new float[Ring.Block * 2]; int _pn; bool _any;
        long _out; readonly float[] _buf = new float[Ring.Block * 2];
        public double DriftPpm => (_fit.Slope / (1e9 / _rate) - 1) * 1e6;
        public CaptureLock(double rate) { _rate = rate; _fit = new LineFit(1e9 / rate, rate * 8, 0.002, 12e6, 900); }

        /// <summary>캡처 덩어리: 첫 샘플의 시각 tNs</summary>
        public void Push(float[] s, int frames, double tNs)
        {
            _fit.Add(_n, tNs); _any = true;
            for (int i = 0; i < frames; i++)
            {
                _part[_pn * 2] = s[i * 2]; _part[_pn * 2 + 1] = s[i * 2 + 1];
                if (++_pn == Ring.Block) { _in.Write(_n + i + 1 - Ring.Block, _part, 0, Ring.Block); _pn = 0; }
            }
            _n += frames;
        }
        public void Gap() { _fit.Reset(); _sl.Reset(); _any = false; _n = (_n + Ring.Block) / Ring.Block * Ring.Block; _pn = 0; }

        /// <summary>시간줄의 [from, …) 을 채울 수 있는 데까지 블록 단위로 만들어 write 로 넘김. 다음 번호를 돌려줌.
        /// index → 시각 = originNs + index/48000</summary>
        public long Pull(long from, double originNs, long limit, Action<long, float[], int> write)
        {
            _out = from; double step = _rate / Ring.Rate;
            while (_out < limit)
            {
                double t = originNs + _out * (1e9 / Ring.Rate), p = _any ? _fit.Inverse(t) : double.MaxValue;
                if (!_any || p + Ring.Block * step + 12 > _n - _pn) break;
                _sl.Read(_in, _buf, 0, Ring.Block, p, step);
                write(_out, _buf, Ring.Block); _out += Ring.Block;
            }
            return _out;
        }
    }
}
