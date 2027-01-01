// 단조 시계 (나노초). 모든 동기화 · 재생 시각은 이 시계 기준이고, 기기끼리의 차이는 Sync\ClockSync 가 잰다.
// 시험 모드에서만 시계를 일부러 어긋나게 할 수 있다: MIDIAS_TEST=1 + MIDIAS_TEST_CLOCK=<시작 차이 ms>:<빠르기 ppm>
using System;
using System.Diagnostics;
using System.Globalization;

namespace Midias
{
    public static class Later
    {
        /// <summary>ms 뒤에 한 번</summary>
        public static void Run(int ms, Action a) => System.Threading.Tasks.Task.Delay(ms).ContinueWith(_ => { try { a(); } catch (Exception ex) { NowKit.Kit.Log("뒤늦은 작업 오류: " + ex.Message); } });
    }

    public static class Mono
    {
        static readonly double Tick = 1e9 / Stopwatch.Frequency;
        /// <summary>진짜 시계 (시험 모드에서도 어긋나지 않음)</summary>
        public static long True => (long)(Stopwatch.GetTimestamp() * Tick);
        public static readonly bool Test = Environment.GetEnvironmentVariable("MIDIAS_TEST") == "1";
        static readonly double _ppm, _off, _t0;

        static Mono()
        {
            _t0 = True;
            var s = Test ? Environment.GetEnvironmentVariable("MIDIAS_TEST_CLOCK") : null;
            if (string.IsNullOrEmpty(s)) return;
            var p = s.Split(':');
            _off = double.Parse(p[0], CultureInfo.InvariantCulture) * 1e6;
            _ppm = p.Length > 1 ? double.Parse(p[1], CultureInfo.InvariantCulture) : 0;
        }
        public static long FromTrue(long t) => _ppm == 0 && _off == 0 ? t : (long)(t + _off + (t - _t0) * _ppm / 1e6);
        public static long ToTrue(long m) => _ppm == 0 && _off == 0 ? m : (long)((m - _off + _t0 * _ppm / 1e6) / (1 + _ppm / 1e6));
        public static long Now => FromTrue(True);
        /// <summary>WASAPI 가 주는 100ns 단위 QPC 시각 → 이 시계</summary>
        public static long FromQpc100(ulong q) => FromTrue((long)(q * 100));

        // Windows 의 기본 잠들기 간격은 15.6 ms 라 소리를 제때 나르지 못함 → MusiConnect 가 도는 동안에만 1 ms 로
#if LINUX
        static int timeBeginPeriod(int ms) => 0; static int timeEndPeriod(int ms) => 0;
#else
        [System.Runtime.InteropServices.DllImport("winmm.dll")] static extern int timeBeginPeriod(int ms);
        [System.Runtime.InteropServices.DllImport("winmm.dll")] static extern int timeEndPeriod(int ms);
#endif
        public sealed class Fine : IDisposable { bool _on = true; public Fine() => timeBeginPeriod(1); public void Dispose() { if (_on) { _on = false; timeEndPeriod(1); } } }
        public static string Env(string name) => Test ? Environment.GetEnvironmentVariable(name) : null;
    }
}
