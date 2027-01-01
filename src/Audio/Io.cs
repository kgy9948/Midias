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
}
