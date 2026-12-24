// 소리 내보내기 · 받아 오기. 모든 시각은 Mono 시계(ns)
//   ISink     : pull(버퍼, 샘플 수, 첫 샘플이 스피커에서 나올 시각) 을 불러 소리를 받아 감
//   WasapiOut : 공유 모드. IAudioClock 으로 장치 시계를 재서 '나올 시각' 을 1 ms 아래로 맞힘
//   FileSink  : 시험용. 자기 빠르기(ppm)와 지연을 가진 가상 장치 — 스피커로 소리를 내지 않고 파일로 적음
//   Capture   : 앱 하나 · 이 앱을 뺀 전체 · 마이크
using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using Midias.Sync;
using NowKit;

namespace Midias.Audio
{
    public delegate void Pull(float[] buf, int frames, double dacNs);

    public interface ISink : IDisposable
    {
        void Start(string deviceId, Pull pull);
        string Name { get; } string Out { get; } string Error { get; } double LatencyMs { get; } double DriftPpm { get; }
    }
    public static class Sinks
    {
        public static ISink New() => Mono.Env("MIDIAS_TEST_SINK") is string d ? new FileSink(d) : Mono.Test ? (ISink)new FileSink(null) : new WasapiOut();
    }

    public sealed class WasapiOut : ISink
    {
        volatile bool _stop; Thread _t; string _want; Pull _pull; public string Name { get; private set; } = ""; public string Out { get; private set; } public string Error { get; private set; }
        public double LatencyMs { get; private set; } public double DriftPpm { get; private set; }
        [DllImport("avrt.dll", CharSet = CharSet.Unicode)] static extern IntPtr AvSetMmThreadCharacteristics(string task, ref int idx);
        [DllImport("avrt.dll")] static extern bool AvRevertMmThreadCharacteristics(IntPtr h);

        public void Start(string deviceId, Pull pull) { _want = deviceId; _pull = pull; _t = new Thread(Run) { IsBackground = true, Name = "mn-out", Priority = ThreadPriority.Highest }; _t.SetApartmentState(ApartmentState.MTA); _t.Start(); }
        public void Dispose() { _stop = true; if (_t != null && _t != Thread.CurrentThread) _t.Join(1500); }

        void Run()
        {
            int idx = 0; IntPtr av = AvSetMmThreadCharacteristics("Pro Audio", ref idx);
            try { while (!_stop) { try { Session(); Error = null; } catch (Exception ex) { Error = ex.Message; Kit.Log("소리 장치: " + ex.Message); for (int i = 0; i < 20 && !_stop; i++) Thread.Sleep(50); } } }
            finally { if (av != IntPtr.Zero) AvRevertMmThreadCharacteristics(av); }
        }
        void Session()
        {
            IMMDeviceEnumerator en = Com.Enumerator(); IMMDevice d = null; IAudioClient ac = null; IAudioRenderClient rc = null; IAudioClock ck = null; IntPtr wf = Com.Float48(); object o1 = null, o2 = null;
            using (var ev = new AutoResetEvent(false))
                try
                {
                    bool named = !string.IsNullOrEmpty(_want) && en.GetDevice(_want, out d) >= 0 && d != null && d.GetState(out int st) >= 0 && st == 1;
                    if (!named) { Com.Free(d); Com.Check(en.GetDefaultAudioEndpoint(0, 1, out d)); }
                    d.GetId(out string id); Name = Devices.FriendlyName(d); Out = Devices.Kind(d) + "|" + Name;
                    ac = Com.Get<IAudioClient>(d) ?? throw new InvalidOperationException("IAudioClient");
                    Com.Check(ac.Initialize(0, Com.Event | Com.Convert, 400_000, 0, wf, IntPtr.Zero));
                    Com.Check(ac.SetEventHandle(ev.SafeWaitHandle.DangerousGetHandle())); Com.Check(ac.GetBufferSize(out uint size)); ac.GetStreamLatency(out long lat);
                    Guid g = typeof(IAudioRenderClient).GUID; Com.Check(ac.GetService(ref g, out o1)); rc = (IAudioRenderClient)o1;
                    g = typeof(IAudioClock).GUID; Com.Check(ac.GetService(ref g, out o2)); ck = (IAudioClock)o2; Com.Check(ck.GetFrequency(out ulong freq));
                    Com.Check(rc.GetBuffer(size, out _)); Com.Check(rc.ReleaseBuffer(size, 2)); long written = size;   // 처음은 무음
                    Com.Check(ac.Start());
                    var fit = new LineFit(1e9 / 48000, 48000 * 6, 0.002, 4e6, 700); var buf = new float[size * 2]; ulong lastPos = 0; long nextCheck = Mono.True + 2_000_000_000L;
                    while (!_stop)
                    {
                        if (!ev.WaitOne(500)) { Com.Check(ac.GetCurrentPadding(out _)); continue; }
                        Com.Check(ac.GetCurrentPadding(out uint pad)); int n = (int)(size - pad);
                        if (ck.GetPosition(out ulong pos, out ulong qpc) == 0 && pos != lastPos && pos > 0) { lastPos = pos; fit.Add(pos / (double)freq * 48000, Mono.FromQpc100(qpc)); }
                        if (n > 0)
                        {
                            bool ok = fit.Count >= 5; double dac = ok ? fit.At(written) : 0; if (ok) { LatencyMs = (dac - Mono.Now) / 1e6; DriftPpm = (fit.Slope / (1e9 / 48000) - 1) * 1e6; }
                            Com.Check(rc.GetBuffer((uint)n, out IntPtr p));
                            if (ok) { try { _pull(buf, n, dac); } catch (Exception ex) { Array.Clear(buf, 0, n * 2); Kit.Log("소리 만들기 오류: " + ex.Message); } Marshal.Copy(buf, 0, p, n * 2); }
                            Com.Check(rc.ReleaseBuffer((uint)n, ok ? 0 : 2)); written += n;
                        }
                        if (Mono.True > nextCheck)
                        {
                            nextCheck = Mono.True + 2_000_000_000L; IMMDevice w = null;
                            try
                            {
                                if (!string.IsNullOrEmpty(_want) && !named) { if (en.GetDevice(_want, out w) >= 0 && w != null && w.GetState(out int s2) >= 0 && s2 == 1) return; }
                                else if (!named && en.GetDefaultAudioEndpoint(0, 1, out w) >= 0 && w != null) { w.GetId(out string nid); if (nid != id) return; }
                            }
                            finally { Com.Free(w); }
                        }
                    }
                }
                finally { try { ac?.Stop(); } catch { } Marshal.FreeCoTaskMem(wf); Com.Free(rc, ck, ac, d, en); }
        }
    }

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

    public enum CapKind { System, App, Mic }
    /// <summary>소리 받아 오기 (48 kHz 스테레오 float). got(샘플, 수, 첫 샘플 시각) · gap() = 한동안 아무 소리도 안 옴</summary>
    public sealed class Capture : IDisposable
    {
        readonly CapKind _kind; readonly Func<int> _pid; volatile bool _stop; readonly Thread _t; readonly Action<float[], int, double> _got; readonly Action _gap;
        public string Error; public bool Running;
        public Capture(CapKind kind, Func<int> pid, Action<float[], int, double> got, Action gap = null)
        {
            _kind = kind; _pid = pid; _got = got; _gap = gap ?? (() => { });
            if (kind == CapKind.Mic && Mono.Test) { _t = new Thread(() => { try { TestRoom.Run(_got, () => _stop); } catch (Exception ex) { Error = ex.Message; Kit.Log("가짜 마이크: " + ex.Message); } }) { IsBackground = true, Name = "mn-room" }; _t.Start(); return; }
            _t = new Thread(() => { while (!_stop) { try { Session(); } catch (Exception ex) { Error = ex.Message; } Running = false; _gap(); for (int i = 0; i < 20 && !_stop; i++) Thread.Sleep(50); } }) { IsBackground = true, Name = "mn-cap", Priority = ThreadPriority.Highest };
            _t.SetApartmentState(ApartmentState.MTA); _t.Start();
        }
        public void Dispose() { _stop = true; if (Thread.CurrentThread != _t) _t.Join(1500); }

        void Session()
        {
            IMMDeviceEnumerator en = null; IMMDevice d = null; IAudioClient ac = null; IAudioCaptureClient cc = null; IntPtr wf = Com.Float48(); object o = null; int pid = 0;
            try
            {
                int flags = Com.Convert;
                if (_kind == CapKind.App) { pid = _pid(); if (pid <= 0) throw new InvalidOperationException("app-closed"); if (!Com.ProcessLoopbackOk) throw new NotSupportedException("old-windows"); ac = Com.ProcessLoopback(pid, true); flags |= Com.Loopback; }
                else if (_kind == CapKind.System && Com.ProcessLoopbackOk) { ac = Com.ProcessLoopback(Process.GetCurrentProcess().Id, false); flags |= Com.Loopback; }
                else
                {
                    en = Com.Enumerator(); Com.Check(en.GetDefaultAudioEndpoint(_kind == CapKind.Mic ? 1 : 0, 0, out d));
                    ac = Com.Get<IAudioClient>(d) ?? throw new InvalidOperationException("IAudioClient"); if (_kind == CapKind.System) flags |= Com.Loopback;
                }
                Com.Check(ac.Initialize(0, flags, 2_000_000, 0, wf, IntPtr.Zero));
                Guid g = typeof(IAudioCaptureClient).GUID; Com.Check(ac.GetService(ref g, out o)); cc = (IAudioCaptureClient)o; Com.Check(ac.Start());
                Error = null; Running = true; var buf = new float[9600]; long last = Mono.True, check = last; bool gapped = false;
                while (!_stop)
                {
                    Com.Check(cc.GetNextPacketSize(out uint pk)); long now = Mono.True;
                    while (pk > 0)
                    {
                        Com.Check(cc.GetBuffer(out IntPtr p, out uint fr, out uint fl, out _, out ulong qpc)); int n = (int)fr; if (buf.Length < n * 2) buf = new float[n * 2];
                        if ((fl & 2) != 0 || p == IntPtr.Zero) Array.Clear(buf, 0, n * 2); else Marshal.Copy(p, buf, 0, n * 2);
                        Com.Check(cc.ReleaseBuffer(fr));
                        double t = Mono.FromQpc100(qpc), m = Mono.Now; if (qpc == 0 || Math.Abs(t - m) > 1e9) t = m - n / 48000.0 * 1e9;
                        last = now; gapped = false; _got(buf, n, t);
                        Com.Check(cc.GetNextPacketSize(out pk));
                    }
                    if (now - last > 60_000_000L && !gapped) { gapped = true; _gap(); }
                    if (_kind == CapKind.App && now - check > 1_000_000_000L) { check = now; int np = _pid(); if (np != pid) { if (np > 0) return; try { using (var q = Process.GetProcessById(pid)) if (q.HasExited) throw new InvalidOperationException(); } catch { throw new InvalidOperationException("app-closed"); } } }
                    Thread.Sleep(5);
                }
            }
            finally { try { ac?.Stop(); } catch { } Marshal.FreeCoTaskMem(wf); Com.Free(cc, ac, d, en); }
        }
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
}
