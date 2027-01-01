// 소리 서버와 말하기: libpulse 하나로 PulseAudio 와 PipeWire(pipewire-pulse) 모두. 장치 목록 · 볼륨 · 앱별 소리 · 내보내기 · 받아 오기
//  시각은 어림하지 않고 서버가 알려 주는 (읽은 자리 · 장치까지 남은 시간 · 잰 때)를 직선에 맞춰 씀 (WASAPI 의 IAudioClock 과 같은 구실)
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Midias.Sync;
using NowKit;

namespace Midias.Audio
{
    /// <summary>libpulse 의 함수와 모양 (바뀌지 않는 ABI: libpulse.so.0)</summary>
    static unsafe class Pa
    {
        const string L = "libpulse.so.0";
        [StructLayout(LayoutKind.Sequential)] public struct Spec { public int Format; public uint Rate; public byte Ch; }
        [StructLayout(LayoutKind.Sequential)] public struct Map { public byte Ch; public fixed int M[32]; }
        [StructLayout(LayoutKind.Sequential)] public struct CVol { public byte Ch; public fixed uint V[32]; }
        [StructLayout(LayoutKind.Sequential)] public struct Attr { public uint Max, Target, Pre, Min, Frag; }
        [StructLayout(LayoutKind.Sequential)] public struct Timing { public long Sec, Usec; public int Sync; public ulong Sink, Source, Transport; public int Playing, WBad; public long Write; public int RBad; public long Read; public ulong SinkCfg, SourceCfg; public long SinceUnderrun; }
        [StructLayout(LayoutKind.Sequential)] public struct Port { public byte* Name, Desc; public uint Prio; public int Avail; }
        [StructLayout(LayoutKind.Sequential)] public struct SinkI { public byte* Name; public uint Index; public byte* Desc; public Spec S; public Map M; public uint Owner; public CVol Vol; public int Mute; public uint Monitor; public byte* MonitorName; public ulong Latency; public byte* Driver; public int Flags; public IntPtr Props; public ulong Cfg; public uint BaseVol; public int State; public uint Steps, Card, NPorts; public Port** Ports; public Port* Active; }
        [StructLayout(LayoutKind.Sequential)] public struct InputI { public uint Index; public byte* Name; public uint Owner, Client, Sink; public Spec S; public Map M; public CVol Vol; public ulong Buf, SinkUs; public byte* Resample, Driver; public int Mute; public IntPtr Props; public int Corked, HasVol, VolRw; }
        [StructLayout(LayoutKind.Sequential)] public struct ServerI { public byte* User, Host, Ver, Name; public Spec S; public byte* Sink, Source; }
        [StructLayout(LayoutKind.Sequential)] public struct ModuleI { public uint Index; public byte* Name, Arg; }
        [DllImport(L)] public static extern IntPtr pa_threaded_mainloop_new(); [DllImport(L)] public static extern void pa_threaded_mainloop_free(IntPtr m); [DllImport(L)] public static extern int pa_threaded_mainloop_start(IntPtr m); [DllImport(L)] public static extern void pa_threaded_mainloop_stop(IntPtr m);
        [DllImport(L)] public static extern void pa_threaded_mainloop_lock(IntPtr m); [DllImport(L)] public static extern void pa_threaded_mainloop_unlock(IntPtr m); [DllImport(L)] public static extern void pa_threaded_mainloop_wait(IntPtr m); [DllImport(L)] public static extern void pa_threaded_mainloop_signal(IntPtr m, int accept); [DllImport(L)] public static extern IntPtr pa_threaded_mainloop_get_api(IntPtr m);
        [DllImport(L)] public static extern IntPtr pa_proplist_new(); [DllImport(L)] public static extern void pa_proplist_free(IntPtr p); [DllImport(L)] public static extern int pa_proplist_sets(IntPtr p, [MarshalAs(UnmanagedType.LPUTF8Str)] string k, [MarshalAs(UnmanagedType.LPUTF8Str)] string v); [DllImport(L)] public static extern byte* pa_proplist_gets(IntPtr p, [MarshalAs(UnmanagedType.LPUTF8Str)] string k);
        [DllImport(L)] public static extern IntPtr pa_context_new_with_proplist(IntPtr api, [MarshalAs(UnmanagedType.LPUTF8Str)] string name, IntPtr props); [DllImport(L)] public static extern int pa_context_connect(IntPtr c, IntPtr server, int flags, IntPtr spawn); [DllImport(L)] public static extern void pa_context_disconnect(IntPtr c); [DllImport(L)] public static extern void pa_context_unref(IntPtr c); [DllImport(L)] public static extern int pa_context_get_state(IntPtr c); [DllImport(L)] public static extern int pa_context_errno(IntPtr c); [DllImport(L)] public static extern byte* pa_strerror(int e);
        [DllImport(L)] public static extern void pa_context_set_state_callback(IntPtr c, delegate* unmanaged<IntPtr, IntPtr, void> f, IntPtr u); [DllImport(L)] public static extern void pa_context_set_subscribe_callback(IntPtr c, delegate* unmanaged<IntPtr, int, uint, IntPtr, void> f, IntPtr u); [DllImport(L)] public static extern IntPtr pa_context_subscribe(IntPtr c, int mask, delegate* unmanaged<IntPtr, int, IntPtr, void> f, IntPtr u);
        [DllImport(L)] public static extern IntPtr pa_context_get_server_info(IntPtr c, delegate* unmanaged<IntPtr, ServerI*, IntPtr, void> f, IntPtr u); [DllImport(L)] public static extern IntPtr pa_context_get_sink_info_list(IntPtr c, delegate* unmanaged<IntPtr, SinkI*, int, IntPtr, void> f, IntPtr u); [DllImport(L)] public static extern IntPtr pa_context_get_sink_input_info_list(IntPtr c, delegate* unmanaged<IntPtr, InputI*, int, IntPtr, void> f, IntPtr u); [DllImport(L)] public static extern IntPtr pa_context_get_module_info_list(IntPtr c, delegate* unmanaged<IntPtr, ModuleI*, int, IntPtr, void> f, IntPtr u);
        [DllImport(L)] public static extern IntPtr pa_context_set_sink_volume_by_name(IntPtr c, [MarshalAs(UnmanagedType.LPUTF8Str)] string n, CVol* v, delegate* unmanaged<IntPtr, int, IntPtr, void> f, IntPtr u); [DllImport(L)] public static extern IntPtr pa_context_set_sink_mute_by_name(IntPtr c, [MarshalAs(UnmanagedType.LPUTF8Str)] string n, int m, delegate* unmanaged<IntPtr, int, IntPtr, void> f, IntPtr u); [DllImport(L)] public static extern IntPtr pa_context_set_default_sink(IntPtr c, [MarshalAs(UnmanagedType.LPUTF8Str)] string n, delegate* unmanaged<IntPtr, int, IntPtr, void> f, IntPtr u);
        [DllImport(L)] public static extern IntPtr pa_context_move_sink_input_by_name(IntPtr c, uint i, [MarshalAs(UnmanagedType.LPUTF8Str)] string n, delegate* unmanaged<IntPtr, int, IntPtr, void> f, IntPtr u); [DllImport(L)] public static extern IntPtr pa_context_load_module(IntPtr c, [MarshalAs(UnmanagedType.LPUTF8Str)] string n, [MarshalAs(UnmanagedType.LPUTF8Str)] string a, delegate* unmanaged<IntPtr, uint, IntPtr, void> f, IntPtr u); [DllImport(L)] public static extern IntPtr pa_context_unload_module(IntPtr c, uint i, delegate* unmanaged<IntPtr, int, IntPtr, void> f, IntPtr u);
        [DllImport(L)] public static extern int pa_operation_get_state(IntPtr o); [DllImport(L)] public static extern void pa_operation_unref(IntPtr o); [DllImport(L)] public static extern void pa_operation_cancel(IntPtr o); [DllImport(L)] public static extern CVol* pa_cvolume_scale(CVol* v, uint max); [DllImport(L)] public static extern uint pa_cvolume_max(CVol* v);
        [DllImport(L)] public static extern IntPtr pa_stream_new_with_proplist(IntPtr c, [MarshalAs(UnmanagedType.LPUTF8Str)] string n, Spec* s, IntPtr map, IntPtr props); [DllImport(L)] public static extern void pa_stream_unref(IntPtr s); [DllImport(L)] public static extern int pa_stream_get_state(IntPtr s); [DllImport(L)] public static extern int pa_stream_disconnect(IntPtr s);
        [DllImport(L)] public static extern int pa_stream_connect_playback(IntPtr s, [MarshalAs(UnmanagedType.LPUTF8Str)] string dev, Attr* a, int flags, IntPtr v, IntPtr sync); [DllImport(L)] public static extern int pa_stream_connect_record(IntPtr s, [MarshalAs(UnmanagedType.LPUTF8Str)] string dev, Attr* a, int flags);
        [DllImport(L)] public static extern void pa_stream_set_state_callback(IntPtr s, delegate* unmanaged<IntPtr, IntPtr, void> f, IntPtr u); [DllImport(L)] public static extern void pa_stream_set_write_callback(IntPtr s, delegate* unmanaged<IntPtr, nuint, IntPtr, void> f, IntPtr u); [DllImport(L)] public static extern void pa_stream_set_read_callback(IntPtr s, delegate* unmanaged<IntPtr, nuint, IntPtr, void> f, IntPtr u); [DllImport(L)] public static extern void pa_stream_set_latency_update_callback(IntPtr s, delegate* unmanaged<IntPtr, IntPtr, void> f, IntPtr u); [DllImport(L)] public static extern void pa_stream_set_moved_callback(IntPtr s, delegate* unmanaged<IntPtr, IntPtr, void> f, IntPtr u);
        [DllImport(L)] public static extern int pa_stream_write(IntPtr s, void* d, nuint n, IntPtr free, long off, int seek); [DllImport(L)] public static extern int pa_stream_peek(IntPtr s, void** d, nuint* n); [DllImport(L)] public static extern int pa_stream_drop(IntPtr s); [DllImport(L)] public static extern Timing* pa_stream_get_timing_info(IntPtr s); [DllImport(L)] public static extern IntPtr pa_stream_update_timing_info(IntPtr s, IntPtr f, IntPtr u); [DllImport(L)] public static extern byte* pa_stream_get_device_name(IntPtr s);
        public static string S(byte* p) => p == null ? null : Marshal.PtrToStringUTF8((IntPtr)p); public static string G(IntPtr props, string k) => props == IntPtr.Zero ? null : S(pa_proplist_gets(props, k));
        public const uint Norm = 0x10000;
    }

    /// <summary>서버와 이어진 줄 하나 (제 스레드에서 돎)</summary>
    unsafe class PaLink : IDisposable
    {
        public IntPtr M, C; GCHandle _h; public Action<int, uint> Event; public bool Dead { get { if (C == IntPtr.Zero) return true; int s = Pa.pa_context_get_state(C); return s is 5 or 6; } }
        protected IntPtr Me => GCHandle.ToIntPtr(_h);
        public static T Of<T>(IntPtr u) where T : class => GCHandle.FromIntPtr(u).Target as T;
        public PaLink()
        {
            M = Pa.pa_threaded_mainloop_new(); _h = GCHandle.Alloc(this); var p = Pa.pa_proplist_new(); Pa.pa_proplist_sets(p, "application.name", "Midias"); Pa.pa_proplist_sets(p, "application.id", "midias"); Pa.pa_proplist_sets(p, "application.icon_name", "midias");
            C = Pa.pa_context_new_with_proplist(Pa.pa_threaded_mainloop_get_api(M), "Midias", p); Pa.pa_proplist_free(p); Pa.pa_context_set_state_callback(C, &OnState, Me);
            try
            {
                if (Pa.pa_context_connect(C, IntPtr.Zero, 1, IntPtr.Zero) < 0) throw new InvalidOperationException(Err()); Pa.pa_threaded_mainloop_start(M); Lock();      // 1 = 서버를 저절로 켜지 않음
                try { long until = Environment.TickCount64 + 4000; while (true) { int s = Pa.pa_context_get_state(C); if (s == 4) break; if (s is 5 or 6 || Environment.TickCount64 > until) throw new InvalidOperationException(Err()); Wait(until); } } finally { Unlock(); }
            }
            catch { Dispose(); throw; }
        }
        public string Err() => Pa.S(Pa.pa_strerror(Pa.pa_context_errno(C)));
        public void Lock() => Pa.pa_threaded_mainloop_lock(M); public void Unlock() => Pa.pa_threaded_mainloop_unlock(M);
        /// <summary>신호를 기다림. 답이 없는 서버에 매달리지 않게, 시간이 되면 스스로 신호를 보냄</summary>
        protected void Wait(long until)
        {
            int st = 0; var m = M; using var t = new Timer(_ => { if (Interlocked.CompareExchange(ref st, 1, 0) != 0) return; Interlocked.Increment(ref _late); Pa.pa_threaded_mainloop_lock(m); Pa.pa_threaded_mainloop_signal(m, 0); Pa.pa_threaded_mainloop_unlock(m); Interlocked.Decrement(ref _late); }, null, Math.Max(1, until - Environment.TickCount64), Timeout.Infinite);
            Pa.pa_threaded_mainloop_wait(m); Interlocked.CompareExchange(ref st, 2, 0);
        }
        int _late;      // 아직 돌고 있는 '시간 됨' 신호
        [UnmanagedCallersOnly] static void OnState(IntPtr c, IntPtr u) { var l = Of<PaLink>(u); if (l != null) Pa.pa_threaded_mainloop_signal(l.M, 0); }
        /// <summary>일을 시키고 끝날 때까지 (잠근 채 부를 것)</summary>
        protected bool Finish(IntPtr op) { if (op == IntPtr.Zero) return false; long until = Environment.TickCount64 + 3000; while (Pa.pa_operation_get_state(op) == 0) { if (Dead || Environment.TickCount64 > until) { Pa.pa_operation_cancel(op); Pa.pa_operation_unref(op); return false; } Wait(until); } Pa.pa_operation_unref(op); return true; }
        public virtual void Dispose() { if (M == IntPtr.Zero) return; var m = M; SpinWait.SpinUntil(() => Volatile.Read(ref _late) == 0, 1000); if (C != IntPtr.Zero) { Lock(); Pa.pa_context_set_state_callback(C, null, IntPtr.Zero); Pa.pa_context_set_subscribe_callback(C, null, IntPtr.Zero); Pa.pa_context_disconnect(C); Pa.pa_context_unref(C); C = IntPtr.Zero; Unlock(); } Pa.pa_threaded_mainloop_stop(m); M = IntPtr.Zero; Pa.pa_threaded_mainloop_free(m); if (_h.IsAllocated) _h.Free(); }
    }

    /// <summary>묻고 시키는 줄 (장치 · 볼륨 · 앱 · 모듈)</summary>
    sealed unsafe class PaCtl : PaLink
    {
        public sealed class Sink { public string Name, Desc, Kind; public uint Index; public int Vol; public bool Mute; internal Pa.CVol V; }
        public sealed class Input { public uint Index, Sink; public string Name, App, Bin, Role, Icon; public int Pid; public bool Corked, Part; }
        public sealed class Module { public uint Index; public string Name, Arg; }
        readonly List<Sink> _s = new(); readonly List<Input> _i = new(); readonly List<Module> _m = new(); string _def, _ver; int _ok; uint _idx;
        public PaCtl(bool watch = false) { if (!watch) return; Lock(); try { Pa.pa_context_set_subscribe_callback(C, &OnEvent, Me); Finish(Pa.pa_context_subscribe(C, 0x1 | 0x4 | 0x80, &OnDone, Me)); } finally { Unlock(); } }      // 장치 · 소리 내는 앱 · 서버(기본 장치)
        [UnmanagedCallersOnly] static void OnEvent(IntPtr c, int t, uint i, IntPtr u) => Of<PaCtl>(u)?.Event?.Invoke(t, i);
        [UnmanagedCallersOnly] static void OnDone(IntPtr c, int ok, IntPtr u) { var l = Of<PaCtl>(u); l._ok = ok; Pa.pa_threaded_mainloop_signal(l.M, 0); }
        [UnmanagedCallersOnly] static void OnIndex(IntPtr c, uint i, IntPtr u) { var l = Of<PaCtl>(u); l._idx = i; Pa.pa_threaded_mainloop_signal(l.M, 0); }
        [UnmanagedCallersOnly] static void OnServer(IntPtr c, Pa.ServerI* i, IntPtr u) { var l = Of<PaCtl>(u); if (i != null) { l._def = Pa.S(i->Sink); l._ver = Pa.S(i->Name) + " " + Pa.S(i->Ver); } Pa.pa_threaded_mainloop_signal(l.M, 0); }
        [UnmanagedCallersOnly]
        static void OnSink(IntPtr c, Pa.SinkI* i, int end, IntPtr u)
        {
            var l = Of<PaCtl>(u); if (end != 0) { Pa.pa_threaded_mainloop_signal(l.M, 0); return; } string port = i->Active != null ? Pa.S(i->Active->Name) ?? "" : "", form = Pa.G(i->Props, "device.form_factor") ?? "", bus = Pa.G(i->Props, "device.bus") ?? "", n = Pa.S(i->Name) ?? "";
            string kind = bus == "bluetooth" || n.StartsWith("bluez") ? "bt" : port.Contains("headphone") || port.Contains("headset") || form is "headphone" or "headset" ? "head" : port.Contains("hdmi") || n.Contains("hdmi") ? "hdmi" : bus == "usb" ? "usb" : "speaker";
            l._s.Add(new Sink { Name = n, Index = i->Index, Desc = Pa.S(i->Desc) ?? n, Kind = kind, Mute = i->Mute != 0, V = i->Vol, Vol = (int)Math.Round(Pa.pa_cvolume_max(&i->Vol) * 100.0 / Pa.Norm) });
        }
        [UnmanagedCallersOnly]
        static void OnInput(IntPtr c, Pa.InputI* i, int end, IntPtr u)
        {
            var l = Of<PaCtl>(u); if (end != 0) { Pa.pa_threaded_mainloop_signal(l.M, 0); return; } int.TryParse(Pa.G(i->Props, "application.process.id"), out int pid);
            l._i.Add(new Input { Index = i->Index, Sink = i->Sink, Name = Pa.S(i->Name), App = Pa.G(i->Props, "application.name"), Bin = Pa.G(i->Props, "application.process.binary"), Role = Pa.G(i->Props, "media.role"), Icon = Pa.G(i->Props, "application.icon_name"), Pid = pid, Corked = i->Corked != 0,
                // 앱의 소리가 아니라 다른 장치 · 효과(가상 장치, EasyEffects 등)의 이음매: 옮기면 그 장치가 끊김
                Part = i->Client == uint.MaxValue || Pa.G(i->Props, "media.role") is "DSP" or "filter" || (Pa.G(i->Props, "application.id") ?? "").Contains("easyeffects") || Pa.G(i->Props, "node.virtual") == "true" });
        }
        [UnmanagedCallersOnly] static void OnModule(IntPtr c, Pa.ModuleI* i, int end, IntPtr u) { var l = Of<PaCtl>(u); if (end != 0) { Pa.pa_threaded_mainloop_signal(l.M, 0); return; } l._m.Add(new Module { Index = i->Index, Name = Pa.S(i->Name), Arg = Pa.S(i->Arg) ?? "" }); }
        X In<X>(Func<X> f) { Lock(); try { if (Dead) throw new InvalidOperationException("sound server gone"); return f(); } finally { Unlock(); } }
        public string Server => In(() => { _ver = null; Finish(Pa.pa_context_get_server_info(C, &OnServer, Me)); return _ver; });
        public string Default => In(() => { _def = null; Finish(Pa.pa_context_get_server_info(C, &OnServer, Me)); return _def; });
        public List<Sink> Sinks() => In(() => { _s.Clear(); Finish(Pa.pa_context_get_sink_info_list(C, &OnSink, Me)); return _s.ToList(); });
        public List<Input> Inputs() => In(() => { _i.Clear(); Finish(Pa.pa_context_get_sink_input_info_list(C, &OnInput, Me)); return _i.ToList(); });
        public List<Module> Modules() => In(() => { _m.Clear(); Finish(Pa.pa_context_get_module_info_list(C, &OnModule, Me)); return _m.ToList(); });
        bool Did(IntPtr op) { _ok = 0; return Finish(op) && _ok != 0; }
        /// <summary>왼쪽 · 오른쪽의 비율은 그대로 두고 크기만</summary>
        public bool Volume(Sink s, int p) => In(() => { var v = s.V; uint w = (uint)(Math.Clamp(p, 0, 100) * (double)Pa.Norm / 100); if (Pa.pa_cvolume_max(&v) == 0) for (int i = 0; i < v.Ch; i++) v.V[i] = w; else Pa.pa_cvolume_scale(&v, w); return Did(Pa.pa_context_set_sink_volume_by_name(C, s.Name, &v, &OnDone, Me)); });
        public bool Mute(string sink, bool m) => In(() => Did(Pa.pa_context_set_sink_mute_by_name(C, sink, m ? 1 : 0, &OnDone, Me)));
        public bool SetDefault(string sink) => In(() => Did(Pa.pa_context_set_default_sink(C, sink, &OnDone, Me)));
        public bool Move(uint input, string sink) => In(() => Did(Pa.pa_context_move_sink_input_by_name(C, input, sink, &OnDone, Me)));
        public uint Load(string name, string arg) => In(() => { _idx = uint.MaxValue; Finish(Pa.pa_context_load_module(C, name, arg, &OnIndex, Me)); return _idx; });
        public bool Unload(uint i) => In(() => Did(Pa.pa_context_unload_module(C, i, &OnDone, Me)));
    }

    /// <summary>소리가 드나드는 줄. 서버가 알려 준 시각으로 '몇 번째 샘플 = 언제' 를 직선에 맞춤</summary>
    sealed unsafe class PaStream : PaLink
    {
        readonly IntPtr _s; readonly GCHandle _me; readonly bool _play; readonly Action<PaStream, int> _need; readonly Action<PaStream, float[], int, double> _got; readonly float[] _b = new float[48000]; public string Device { get; private set; } public volatile bool Moved; long _n, _ask; int _seen;
        /// <summary>샘플 번호 → Mono 시각 (진짜 시계)</summary>
        public readonly LineFit Fit = new(1e9 / 48000, 48000 * 6, 0.002, 5e6, 700); public long Written => _n; public bool Broken => Dead || _s != IntPtr.Zero && Pa.pa_stream_get_state(_s) is 3 or 4; public long LastData = Mono.True;
        double _bx, _by, _br; int _bn; double _from;
        /// <summary>답은 늦을 수는 있어도 빠를 수는 없음(PC 가 바쁘면 몇 ms 씩 늦음) → 짧은 동안의 답 가운데 가장 이른 것만 직선에 넣음</summary>
        void Feed(double x, double y)
        {
            double r = y - x * (1e9 / 48000); if (_bn == 0) { _from = y; _br = double.MaxValue; } if (r < _br) { _br = r; _bx = x; _by = y; } _bn++; if (y - _from < (Fit.Count < 6 ? 80e6 : 350e6)) return; _bn = 0; Fit.Add(_bx, _by);
        }
        public int Underruns;
        IntPtr Self => GCHandle.ToIntPtr(_me);
        public PaStream(bool play, string device, string title, int ms, Action<PaStream, int> need, Action<PaStream, float[], int, double> got)
        {
            _play = play; _need = need; _got = got; _me = GCHandle.Alloc(this); var sp = new Pa.Spec { Format = 5, Rate = 48000, Ch = 2 }; Lock();
            try
            {
                var p = Pa.pa_proplist_new(); Pa.pa_proplist_sets(p, "media.role", "music"); _s = Pa.pa_stream_new_with_proplist(C, title, &sp, IntPtr.Zero, p); Pa.pa_proplist_free(p); if (_s == IntPtr.Zero) throw new InvalidOperationException(Err());
                Pa.pa_stream_set_state_callback(_s, &OnStream, Self); Pa.pa_stream_set_latency_update_callback(_s, &OnTiming, Self); Pa.pa_stream_set_moved_callback(_s, &OnMoved, Self); uint by = (uint)(ms * 48 * 8); var a = new Pa.Attr { Max = uint.MaxValue, Target = by, Pre = 0, Min = uint.MaxValue, Frag = by };
                // 0x2000 지연을 장치까지 합쳐서 맞춤. 시각을 저절로 되묻게(0x8) 하지 않음: PipeWire 는 자리를 한 바퀴(약 21 ms)에 한 번만 고치면서 '지금' 이라고 답하므로,
                // 바퀴가 돈 직후(소리를 달라 · 가져가라고 부를 때)에 물어야 맞고 아무 때나 물으면 한 바퀴까지 틀림
                int r; if (play) { Pa.pa_stream_set_write_callback(_s, &OnWrite, Self); r = Pa.pa_stream_connect_playback(_s, device, &a, 0x2000, IntPtr.Zero, IntPtr.Zero); } else { Pa.pa_stream_set_read_callback(_s, &OnRead, Self); r = Pa.pa_stream_connect_record(_s, device, &a, 0x2000 | (device == null ? 0 : 0x200)); }
                if (r < 0) throw new InvalidOperationException(Err()); long until = Environment.TickCount64 + 5000; while (true) { int st = Pa.pa_stream_get_state(_s); if (st == 2) break; if (st is 3 or 4 || Dead || Environment.TickCount64 > until) throw new InvalidOperationException(Err()); Wait(until); }
                Device = Pa.S(Pa.pa_stream_get_device_name(_s)); Ask();
            }
            catch { Unlock(); Dispose(); throw; }
            Unlock();
        }
        [UnmanagedCallersOnly] static void OnStream(IntPtr s, IntPtr u) { var l = Of<PaStream>(u); if (l != null) Pa.pa_threaded_mainloop_signal(l.M, 0); }
        [UnmanagedCallersOnly] static void OnMoved(IntPtr s, IntPtr u) { var l = Of<PaStream>(u); if (l == null) return; l.Device = Pa.S(Pa.pa_stream_get_device_name(s)); l.Fit.Reset(); l._bn = 0; l.Moved = true; }
        void Ask() { long now = Mono.True; if (now < _ask) return; _ask = now + (_seen < 40 ? 15_000_000L : 60_000_000L); var o = Pa.pa_stream_update_timing_info(_s, IntPtr.Zero, IntPtr.Zero); if (o != IntPtr.Zero) Pa.pa_operation_unref(o); }
        [UnmanagedCallersOnly]
        static void OnTiming(IntPtr s, IntPtr u)
        {
            var l = Of<PaStream>(u); if (l == null) return; try
            {
                var t = Pa.pa_stream_get_timing_info(s); if (t == null) return; l._seen++; long a = Mono.True, wall = (DateTime.UtcNow - DateTime.UnixEpoch).Ticks * 100, b = Mono.True; double at = (t->Sec * 1e9 + t->Usec * 1e3) - wall + (a + b) / 2.0; if (Math.Abs(at - b) > 2e9) return;      // 벽시계가 방금 바뀜
                // 내보내기: 지금 스피커에서 나오는 것 = 서버가 읽은 자리 - 장치까지 남은 시간.  받아 오기: 방금 적힌 것 = 장치에서 온 시간만큼 앞서 들어온 소리
                if (l._play) { if (t->Playing == 0 || t->RBad != 0) return; l.Feed(t->Read / 8.0, at + t->Sink * 1e3); } else { if (t->WBad != 0) return; l.Feed(t->Write / 8.0, at - t->Source * 1e3 + t->Sink * 1e3); }      // 모니터에서 받을 때는 그 장치에서 들릴 때까지의 시간(Sink)도
            }
            catch (Exception ex) { Kit.Log("소리 시각: " + ex.Message); }
        }
        [UnmanagedCallersOnly] static void OnWrite(IntPtr s, nuint n, IntPtr u) { var l = Of<PaStream>(u); if (l == null) return; try { l.Ask(); l._need(l, (int)(n / 8)); } catch (Exception ex) { Kit.Log("소리 내보내기: " + ex.Message); } }
        /// <summary>다음에 쓸 자리 (서버가 아는 것이 맞음: 끊겼다 이어지면 여기서 벌어짐)</summary>
        public long Next { get { var t = Pa.pa_stream_get_timing_info(_s); if (t != null && t->WBad == 0) { long w = t->Write / 8; if (t->RBad == 0 && t->Read > t->Write) w = -1; return w; } return _n; } }
        public void Write(float[] b, int frames) { fixed (float* p = b) Pa.pa_stream_write(_s, p, (nuint)(frames * 8), IntPtr.Zero, 0, 0); _n += frames; }
        /// <summary>읽는 자리가 쓴 자리를 앞질렀을 때(끊김): 지금 읽는 자리부터 다시</summary>
        public void Rejoin(float[] b, int frames) { fixed (float* p = b) Pa.pa_stream_write(_s, p, (nuint)(frames * 8), IntPtr.Zero, 0, 3); _n += frames; }
        [UnmanagedCallersOnly]
        static void OnRead(IntPtr s, nuint n, IntPtr u)
        {
            var l = Of<PaStream>(u); if (l == null) return; try
            {
                l.Ask(); while (true)
                {
                    void* d; nuint k; if (Pa.pa_stream_peek(s, &d, &k) < 0 || k == 0) return; int f = (int)(k / 8), o = 0; long at = l._n; l._n += f; l.LastData = Mono.True;
                    while (o < f) { int c = Math.Min(l._b.Length / 2, f - o); if (d == null) Array.Clear(l._b, 0, c * 2); else new ReadOnlySpan<float>((float*)d + o * 2, c * 2).CopyTo(l._b); if (l.Fit.Count >= 5) l._got(l, l._b, c, l.Fit.At(at + o)); o += c; } Pa.pa_stream_drop(s);
                }
            }
            catch (Exception ex) { Kit.Log("소리 받기: " + ex.Message); }
        }
        public override void Dispose() { if (M != IntPtr.Zero && _s != IntPtr.Zero) { Lock(); Pa.pa_stream_set_state_callback(_s, null, IntPtr.Zero); Pa.pa_stream_set_write_callback(_s, null, IntPtr.Zero); Pa.pa_stream_set_read_callback(_s, null, IntPtr.Zero); Pa.pa_stream_set_latency_update_callback(_s, null, IntPtr.Zero); Pa.pa_stream_set_moved_callback(_s, null, IntPtr.Zero); Pa.pa_stream_disconnect(_s); Pa.pa_stream_unref(_s); Unlock(); } base.Dispose(); if (_me.IsAllocated) _me.Free(); }
    }

    /// <summary>스피커로. 끊긴 서버 · 바뀐 장치는 스스로 다시 잡음</summary>
    public sealed class PulseOut : ISink
    {
        /// <summary>제때 못 채워 끊긴 횟수</summary>
        public int Late { get; private set; } volatile bool _stop; Thread _t; string _want; Pull _pull; float[] _buf = new float[9600]; public string Name { get; private set; } = ""; public string Out { get; private set; } public string Error { get; private set; } public double LatencyMs { get; private set; } public double DriftPpm { get; private set; }
        public void Start(string deviceId, Pull pull) { _want = deviceId; _pull = pull; _t = new Thread(Run) { IsBackground = true, Name = "mn-out" }; _t.Start(); }
        public void Dispose() { _stop = true; if (_t != null && _t != Thread.CurrentThread) _t.Join(2500); }
        void Run() { while (!_stop) { try { Session(); Error = null; } catch (Exception ex) { Error = Devices.Say(ex); Kit.Log("소리 장치: " + ex.Message); for (int i = 0; i < 40 && !_stop; i++) Thread.Sleep(50); } } }
        void Session()
        {
            string dev = !string.IsNullOrEmpty(_want) && Devices.Outputs().Any(o => o.Id == _want) ? _want : null; using var s = new PaStream(true, dev, "MusiConnect", 60, Need, null); void Who() { var o = Devices.Outputs().FirstOrDefault(x => x.Id == s.Device); Name = o?.Name ?? s.Device ?? ""; Out = (o?.Kind ?? "speaker") + "|" + Name; } Who(); int n = 0;
            while (!_stop) { Thread.Sleep(200); if (s.Broken) throw new InvalidOperationException("sound server gone"); if (s.Moved) { s.Moved = false; Who(); } if (dev == null && !string.IsNullOrEmpty(_want) && ++n % 15 == 0 && Devices.Outputs().Any(o => o.Id == _want)) return; }
        }
        void Need(PaStream s, int n)
        {
            if (n <= 0) return; if (_buf.Length < n * 2) _buf = new float[n * 2]; long at = s.Next; bool ok = s.Fit.Count >= 5 && at >= 0;
            if (ok) { double dac = s.Fit.At(at); LatencyMs = (dac - Mono.True) / 1e6; DriftPpm = (s.Fit.Slope / (1e9 / 48000) - 1) * 1e6; _pull(_buf, n, Mono.FromTrue((long)dac)); } else Array.Clear(_buf, 0, n * 2);
            if (at < 0) { s.Underruns++; Late = s.Underruns; s.Rejoin(_buf, n); } else s.Write(_buf, n);
        }
    }

    public static class Sinks { public static ISink New() => Mono.Env("MIDIAS_TEST_SINK") is string d ? new FileSink(d) : Mono.Test ? new FileSink(null) : new PulseOut(); }
    public delegate void Pull(float[] buf, int frames, double dacNs);
    public interface ISink : IDisposable { void Start(string deviceId, Pull pull); string Name { get; } string Out { get; } string Error { get; } double LatencyMs { get; } double DriftPpm { get; } }
    static class Com { public const string NoCapture = "no-sound"; public static bool ProcessLoopbackOk => Mono.Test || Devices.Ok; }

    public enum CapKind { System, App, Mic }
    /// <summary>소리 받아 오기. 앱 · 전체는 Duck 이 만든 '들리지 않는 장치' 의 모니터에서, 마이크는 기본 입력에서</summary>
    public sealed class Capture : IDisposable
    {
        readonly CapKind _kind; readonly Func<int> _pid; volatile bool _stop; readonly Thread _t; readonly Action<float[], int, double> _got; readonly Action _gap; public string Error; public bool Running;
        public Capture(CapKind kind, Func<int> pid, Action<float[], int, double> got, Action gap = null)
        {
            _kind = kind; _pid = pid; _got = got; _gap = gap ?? (() => { }); bool room = kind == CapKind.Mic && Mono.Test;
            _t = new Thread(() => { if (room) { try { TestRoom.Run(_got, () => _stop); } catch (Exception ex) { Error = ex.Message; Kit.Log("가짜 마이크: " + ex.Message); } return; } while (!_stop) { try { Session(); } catch (Exception ex) { Error = Devices.Say(ex); } Running = false; _gap(); for (int i = 0; i < 20 && !_stop; i++) Thread.Sleep(50); } }) { IsBackground = true, Name = "mn-cap" }; _t.Start();
        }
        public void Dispose() { _stop = true; if (Thread.CurrentThread != _t) _t.Join(2500); }
        void Session()
        {
            string dev = null; if (_kind != CapKind.Mic) { var d = Devices.Duck.Now ?? throw new InvalidOperationException("no-sound"); dev = d.SinkName + ".monitor"; if (_kind == CapKind.App && _pid() <= 0) throw new InvalidOperationException("app-closed"); }
            using var s = new PaStream(false, dev, _kind == CapKind.Mic ? "Midias 마이크" : "MusiConnect", 10, null, (_, b, n, t) => _got(b, n, Mono.FromTrue((long)t))); Error = null; Running = true; bool gapped = false; long check = Mono.True;
            while (!_stop)
            {
                Thread.Sleep(20); long now = Mono.True; if (s.Broken) throw new InvalidOperationException("sound server gone"); if (now - s.LastData > 80_000_000L) { if (!gapped) { gapped = true; _gap(); } } else gapped = false;
                if (_kind == CapKind.App && now - check > 2_000_000_000L) { check = now; if (_pid() <= 0) throw new InvalidOperationException("app-closed"); }
            }
        }
    }

    public sealed class AppAudio { public int Pid; public string Exe = "", Title = ""; public bool Active; }
    /// <summary>출력 장치 · 볼륨 · 소리 내는 앱 (Windows 판의 Devices 와 같은 이름 · 같은 구실)</summary>
    public static class Devices
    {
        static PaCtl _c; static readonly object L = new(); static long _retry; static string _last; public static event Action Changed;
        /// <summary>서버에 말하기. 끊겼으면 다시 잇고, 서버가 없으면 5초에 한 번만 다시 해 봄</summary>
        static X With<X>(Func<PaCtl, X> f, X def)
        {
            lock (L)
            {
                try
                {
                    if (_c != null && _c.Dead) { _c.Dispose(); _c = null; } if (_c == null) { if (Environment.TickCount64 < _retry) return def; _retry = Environment.TickCount64 + 5000; _c = new PaCtl(true) { Event = (t, i) => { if ((t & 0xF) != 2 || Duck.Now != null) ThreadPool.QueueUserWorkItem(_ => { Duck.Now?.Look(); Changed?.Invoke(); }); } }; _last = null; Kit.Log("소리 서버: " + _c.Server); } return f(_c);
                }
                catch (DllNotFoundException) { Note("libpulse 가 없습니다"); _retry = long.MaxValue; return def; } catch (Exception ex) { Note(ex.Message); return def; }
            }
        }
        static void Note(string s) { if (s != _last) { _last = s; Kit.Log("소리 서버에 연결하지 못함: " + s); } }
        internal static string Say(Exception ex) => ex is DllNotFoundException ? "no-sound" : ex.Message;
        public static bool Ok => With(c => true, false); public static string Server => With(c => c.Server, null);
        static bool Ours(string name) => name.StartsWith("midias_");
        public static List<OutDev> Outputs() => With(c => { var d = c.Default; return c.Sinks().Where(s => !Ours(s.Name)).Select(s => new OutDev { Id = s.Name, Name = s.Desc, Kind = s.Kind, On = s.Name == d }).ToList(); }, new List<OutDev>());
        static PaCtl.Sink Cur(PaCtl c) { var d = c.Default; return c.Sinks().FirstOrDefault(s => s.Name == d); }
        public static int Volume => With(c => Cur(c)?.Vol ?? -1, -1); public static bool Mute => With(c => Cur(c)?.Mute ?? false, false);
        public static bool SetVolume(int p) => With(c => { var s = Cur(c); if (s == null) return false; bool ok = c.Volume(s, p); if (p > 0 && s.Mute) c.Mute(s.Name, false); return ok; }, false);
        public static bool SetMute(bool m) => With(c => Cur(c) is { } s && c.Mute(s.Name, m), false);
        public static bool SetDefault(string id) => With(c => c.Sinks().Any(s => s.Name == id) && c.SetDefault(id), false);
        static bool Mine(PaCtl.Input i) => i.Part || i.Pid == Environment.ProcessId || i.App == "Midias";
        /// <summary>앱의 이름표: 실행 파일 이름 (Flatpak 안의 것도 소리 서버가 알려 줌). 뒤의 .exe 는 Windows 판과 같은 비교를 쓰려고 붙인 꼬리일 뿐, 보이지 않음</summary>
        static string ExeOf(PaCtl.Input i) => AppNames.Exe(string.IsNullOrEmpty(i.Bin) ? i.App ?? i.Name ?? "?" : i.Bin) + ".exe";
        public static List<AppAudio> Apps() => With(c => c.Inputs().Where(i => !Mine(i) && i.Role != "event").GroupBy(ExeOf).Select(g => new AppAudio { Exe = g.Key, Pid = g.First().Pid, Title = AppNames.IsBrowser(g.Key) ? AppNames.Of(g.Key) : g.First().App ?? AppNames.Of(g.Key), Active = g.Any(i => !i.Corked) }).OrderByDescending(a => a.Active).ThenBy(a => a.Title).ToList(), new List<AppAudio>());
        /// <summary>그 앱이 소리를 내고 있거나(줄이 있거나) 켜져 있으면 0 보다 큼</summary>
        public static int RootPid(string exe) => With(c => c.Inputs().FirstOrDefault(i => !Mine(i) && string.Equals(ExeOf(i), exe, StringComparison.OrdinalIgnoreCase)), null) is { } x ? Math.Max(1, x.Pid) : Running(exe);
        static int Running(string exe) { string n = System.IO.Path.GetFileNameWithoutExtension(exe ?? ""); try { foreach (var d in System.IO.Directory.EnumerateDirectories("/proc")) if (int.TryParse(System.IO.Path.GetFileName(d), out int pid)) try { if (AppNames.Exe(System.IO.File.ReadAllText(d + "/comm").Trim()).Equals(n, StringComparison.OrdinalIgnoreCase)) return pid; } catch (System.IO.IOException) { } catch (UnauthorizedAccessException) { } } catch (System.IO.IOException) { } return 0; }

        /// <summary>원래 소리를 가로채기: '들리지 않는 장치' 를 하나 만들어 앱들의 소리를 그리로 옮기고, 그 모니터에서 받음. 끝나면 제자리로. 갑자기 꺼지면 지킴이가 장치를 없애고, 소리는 서버가 원래 장치로 돌려놓음</summary>
        public sealed class Duck : IDisposable
        {
            public const float Level = 1; public static Duck Now { get; private set; } public readonly string SinkName = "midias_" + Environment.ProcessId; readonly string _exe; uint _mod = uint.MaxValue; readonly Dictionary<uint, string> _was = new(); readonly object _l = new(); bool _done; Process _guard;
            public Duck(string exe)
            {
                _exe = exe; if (Mono.Test) return; Restore();
                With(c => { _mod = c.Load("module-null-sink", "sink_name=" + SinkName + " rate=48000 channels=2 sink_properties=device.description=MusiConnect"); return true; }, false); if (_mod == uint.MaxValue) throw new InvalidOperationException("no-sound"); Now = this; Guard(); Look();
            }
            /// <summary>새로 소리를 내기 시작한 앱도 옮김 (소리 서버가 알려 줄 때마다)</summary>
            internal void Look()
            {
                lock (_l) if (!_done) With(c =>
                {
                    var sinks = c.Sinks(); var me = sinks.FirstOrDefault(s => s.Name == SinkName); if (me == null) return false; string def = c.Default;
                    foreach (var i in c.Inputs()) if (!Mine(i) && i.Sink != me.Index && i.Role != "event" && (_exe == null || string.Equals(ExeOf(i), _exe, StringComparison.OrdinalIgnoreCase))) { var from = sinks.FirstOrDefault(s => s.Index == i.Sink)?.Name; if (c.Move(i.Index, SinkName)) _was[i.Index] = from == def ? null : from; } return true;
                }, false);
            }
            void Guard()
            {
                try { if (System.IO.Path.GetFileName(Kit.ExePath) != Kit.Meta.Cmd) return; var p = Kit.Psi(Kit.ExePath, new[] { "--guard", _mod.ToString(), SinkName }); p.RedirectStandardInput = p.RedirectStandardOutput = p.RedirectStandardError = true; _guard = Process.Start(p); } catch (Exception ex) { Kit.Log("지킴이: " + ex.Message); }
            }
            /// <summary>--guard: 앱이 살아 있는 동안 기다리기만 하다가, 말없이 사라지면 장치를 없앰</summary>
            internal static int Watch(string[] a) { if (Console.In.ReadLine() != null) return 0; try { using var c = new PaCtl(); if (c.Modules().Any(m => m.Index == uint.Parse(a[1]) && m.Arg.Contains("sink_name=" + a[2]))) c.Unload(uint.Parse(a[1])); } catch (Exception) { } return 0; }
            public void Dispose()
            {
                lock (_l) { if (_done) return; _done = true; } if (Now == this) Now = null; if (_mod == uint.MaxValue) return;
                With(c => { var live = c.Inputs().Select(i => i.Index).ToHashSet(); foreach (var (i, to) in _was) if (to != null && live.Contains(i)) c.Move(i, to); return c.Unload(_mod); }, false);      // 기본 장치에 있던 것은 장치가 없어질 때 서버가 기본 장치로 (묶어 두지 않게 직접 옮기지 않음)
                try { _guard?.StandardInput.WriteLine("ok"); _guard?.Dispose(); } catch (Exception ex) when (ex is System.IO.IOException or InvalidOperationException) { }
            }
            /// <summary>전에 갑자기 꺼져 남은 장치가 있으면 치움</summary>
            public static bool Restore() => With(c => { foreach (var m in c.Modules().Where(m => m.Name == "module-null-sink")) { var x = System.Text.RegularExpressions.Regex.Match(m.Arg, @"sink_name=midias_(\d+)"); if (x.Success && int.Parse(x.Groups[1].Value) is var pid && pid != Environment.ProcessId && !System.IO.Directory.Exists("/proc/" + pid)) c.Unload(m.Index); } return true; }, false);
        }
    }
}
