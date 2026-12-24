// 출력 장치 목록 · 볼륨 · 기본 장치 바꾸기 · 소리 내는 앱 목록 · 원래 소리 낮추기(MusiConnect 에서 이 PC 도 같은 박자로 듣기 위해)
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using NowKit;

namespace Midias.Audio
{
    public sealed class AppAudio { public int Pid; public string Exe = "", Title = ""; public bool Active; }

    public static class Devices
    {
        static readonly Guid Fmt = new Guid("a45c254e-df1c-4efd-8020-67d146a850e0");
        static string Prop(IPropertyStore ps, Guid f, int pid, out uint num)
        {
            num = uint.MaxValue; var k = new PropertyKey { fmtid = f, pid = pid }; if (ps.GetValue(ref k, out PropVariant v) < 0) return null;
            string s = v.vt == 31 ? Marshal.PtrToStringUni(v.p) : null; if (v.vt == 19) num = v.u; Com.PropVariantClear(ref v); return s;
        }
        internal static string FriendlyName(IMMDevice d) { if (d.OpenPropertyStore(0, out var ps) < 0) return ""; try { return Prop(ps, Fmt, 14, out _) ?? ""; } finally { Com.Free(ps); } }
        internal static string Kind(IMMDevice d) { if (d.OpenPropertyStore(0, out var ps) < 0) return "speaker"; try { return KindOf(ps); } finally { Com.Free(ps); } }
        static string KindOf(IPropertyStore ps)
        {
            string bus = Prop(ps, Fmt, 24, out _) ?? "";                                                              // PKEY_Device_EnumeratorName
            Prop(ps, new Guid("1da5d803-d492-4edd-8c23-e0c0ffee7f0e"), 0, out uint form);                              // PKEY_AudioEndpoint_FormFactor
            if (bus.StartsWith("BTH", StringComparison.OrdinalIgnoreCase)) return "bt";
            return form == 3 || form == 5 ? "head" : form == 9 || form == 8 ? "hdmi" : bus == "USB" ? "usb" : "speaker";
        }
        public static List<OutDev> Outputs()
        {
            var l = new List<OutDev>(); IMMDeviceEnumerator en = null; IMMDeviceCollection col = null; IMMDevice def = null;
            try
            {
                en = Com.Enumerator(); string did = null; if (en.GetDefaultAudioEndpoint(0, 1, out def) >= 0) def.GetId(out did);
                if (en.EnumAudioEndpoints(0, 1, out col) < 0) return l; col.GetCount(out int n);
                for (int i = 0; i < n; i++)
                {
                    if (col.Item(i, out var d) < 0) continue; IPropertyStore ps = null;
                    try { d.GetId(out string id); if (d.OpenPropertyStore(0, out ps) < 0) continue; l.Add(new OutDev { Id = id, Name = Prop(ps, Fmt, 14, out _) ?? "", Kind = KindOf(ps), On = id == did }); }
                    finally { Com.Free(ps, d); }
                }
            }
            catch (Exception ex) { Kit.Log("출력 장치 목록 실패: " + ex.Message); }
            finally { Com.Free(def, col, en); }
            return l;
        }
        static X WithVol<X>(Func<IAudioEndpointVolume, X> f, X def)
        {
            IMMDeviceEnumerator en = null; IMMDevice d = null; IAudioEndpointVolume v = null;
            try { en = Com.Enumerator(); if (en.GetDefaultAudioEndpoint(0, 1, out d) < 0) return def; v = Com.Get<IAudioEndpointVolume>(d); return v == null ? def : f(v); }
            catch { return def; } finally { Com.Free(v, d, en); }
        }
        public static int Volume => WithVol(v => v.GetMasterVolumeLevelScalar(out float x) >= 0 ? (int)Math.Round(x * 100) : -1, -1);
        public static bool Mute => WithVol(v => v.GetMute(out bool m) >= 0 && m, false);
        public static bool SetVolume(int p) => WithVol(v => { v.SetMasterVolumeLevelScalar(Math.Max(0, Math.Min(100, p)) / 100f, IntPtr.Zero); if (p > 0) v.SetMute(false, IntPtr.Zero); return true; }, false);
        public static bool SetMute(bool m) => WithVol(v => v.SetMute(m, IntPtr.Zero) >= 0, false);
        public static bool SetDefault(string id)
        {
            if (Outputs().All(o => o.Id != id)) return false;
            object o1 = null; try { o1 = new PolicyConfigCom(); var p = (IPolicyConfig)o1; bool ok = true; foreach (int role in new[] { 0, 1, 2 }) ok &= p.SetDefaultEndpoint(id, role) >= 0; return ok; } catch (Exception ex) { Kit.Log("기본 출력 바꾸기 실패: " + ex.Message); return false; } finally { Com.Free(o1); }
        }

        // ── 앱별 소리 ──
        delegate void OnSession(IAudioSessionControl2 c, ISimpleAudioVolume v, int pid, string key);
        static void EachSession(OnSession f)
        {
            IMMDeviceEnumerator en = null; IMMDeviceCollection col = null;
            try
            {
                en = Com.Enumerator(); if (en.EnumAudioEndpoints(0, 1, out col) < 0) return; col.GetCount(out int n);
                for (int i = 0; i < n; i++)
                {
                    IMMDevice d = null; IAudioSessionManager2 m = null; IAudioSessionEnumerator e = null;
                    try
                    {
                        if (col.Item(i, out d) < 0) continue; m = Com.Get<IAudioSessionManager2>(d); if (m == null || m.GetSessionEnumerator(out e) < 0) continue; e.GetCount(out int k);
                        for (int j = 0; j < k; j++)
                        {
                            if (e.GetSession(j, out var c) < 0 || c == null) continue;
                            try { c.GetProcessId(out uint pid); if (pid == 0 || c.IsSystemSoundsSession() == 0) continue; c.GetSessionInstanceIdentifier(out string key); f(c, c as ISimpleAudioVolume, (int)pid, key ?? ""); }
                            finally { Com.Free(c); }
                        }
                    }
                    catch { }
                    finally { Com.Free(e, m, d); }
                }
            }
            catch (Exception ex) { Kit.Log("앱별 소리 읽기 실패: " + ex.Message); }
            finally { Com.Free(col, en); }
        }
        public static List<AppAudio> Apps()
        {
            var r = new Dictionary<string, AppAudio>(StringComparer.OrdinalIgnoreCase); int me = Process.GetCurrentProcess().Id;
            EachSession((c, v, pid, key) =>
            {
                if (pid == me) return; c.GetState(out int st); string exe, title;
                try { using (var p = Process.GetProcessById(pid)) { exe = p.ProcessName + ".exe"; title = p.ProcessName; try { var fd = p.MainModule.FileVersionInfo.FileDescription; if (!string.IsNullOrWhiteSpace(fd)) title = fd; } catch { } } } catch { return; }
                if (!r.TryGetValue(exe, out var a)) r[exe] = a = new AppAudio { Pid = pid, Exe = exe, Title = title }; if (st == 1) a.Active = true;
            });
            return r.Values.OrderByDescending(a => a.Active).ThenBy(a => a.Title).ToList();
        }
        /// <summary>같은 이름의 프로세스가 여러 개면 가장 먼저 켜진 것 (대개 부모) — 앱 소리는 프로세스 나무째 받음</summary>
        public static int RootPid(string exe)
        {
            Process[] ps = null; try { ps = Process.GetProcessesByName(Path.GetFileNameWithoutExtension(exe ?? "")); int best = 0; var bt = DateTime.MaxValue; foreach (var p in ps) { DateTime t; try { t = p.StartTime; } catch { t = DateTime.MaxValue.AddDays(-1); } if (t < bt) { bt = t; best = p.Id; } } return best; }
            catch { return 0; } finally { if (ps != null) foreach (var p in ps) p.Dispose(); }
        }

        /// <summary>원래 소리를 -60 dB 로 낮춤 (받아 온 소리는 그만큼 다시 키움). 원래 볼륨은 파일에 적어 두고, 갑자기 꺼져도 다음에 켤 때 되돌림</summary>
        public sealed class Duck : IDisposable
        {
            public const float Level = 0.001f; readonly string _exe; readonly System.Threading.Timer _t; readonly object _lock = new object(); Dictionary<string, object> _was = new Dictionary<string, object>(); bool _done;
            static string PathOf => Path.Combine(Kit.DataDir, "ducked.json");
            /// <param name="exe">앱 하나만. null 이면 이 앱을 뺀 모두</param>
            public Duck(string exe) { _exe = exe; Apply(); _t = new System.Threading.Timer(_ => Apply(), null, 700, 700); }
            void Apply()
            {
                lock (_lock)
                {
                    if (_done) return; bool dirty = false; int me = Process.GetCurrentProcess().Id; var todo = new List<string>();
                    EachSession((c, v, pid, key) =>
                    {
                        if (v == null || pid == me || (_exe != null && !IsExe(pid, _exe))) return;
                        if (v.GetMasterVolume(out float x) < 0 || Math.Abs(x - Level) < 1e-4) return;
                        _was[key] = (double)x; dirty = true; todo.Add(key);
                    });
                    if (!dirty) return;
                    // 먼저 적고 나서 낮춤 (중간에 꺼져도 되돌릴 수 있게)
                    try { File.WriteAllText(PathOf, MiniJson.Write(_was), new UTF8Encoding(false)); } catch (Exception ex) { Kit.Log("볼륨 기억 실패, 낮추지 않음: " + ex.Message); return; }
                    EachSession((c, v, pid, key) => { if (v != null && todo.Contains(key)) v.SetMasterVolume(Level, IntPtr.Zero); });
                }
            }
            static bool IsExe(int pid, string exe) { try { using (var p = Process.GetProcessById(pid)) return string.Equals(p.ProcessName + ".exe", exe, StringComparison.OrdinalIgnoreCase); } catch { return false; } }
            public void Dispose() { _t.Dispose(); lock (_lock) { if (_done) return; _done = true; } Restore(); }
            /// <summary>적어 둔 볼륨으로 되돌림 (켤 때 · 제거할 때도 부름). 그 앱이 꺼져 있으면 다음에 다시 시도할 수 있게 남겨 둠</summary>
            public static bool Restore()
            {
                try
                {
                    if (!File.Exists(PathOf)) return true; var was = MiniJson.Obj(MiniJson.Parse(File.ReadAllText(PathOf, Encoding.UTF8))); if (was == null) { File.Delete(PathOf); return true; }
                    var left = new HashSet<string>(was.Keys);
                    EachSession((c, v, pid, key) => { if (v != null && was.TryGetValue(key, out var x) && x is double dv) { if (v.GetMasterVolume(out float cur) >= 0 && Math.Abs(cur - Level) < 1e-4) v.SetMasterVolume((float)dv, IntPtr.Zero); left.Remove(key); } });
                    // Windows 는 앱마다 마지막 볼륨을 기억함 → 같은 앱의 새 세션이 낮은 채로 열려도 되돌림
                    EachSession((c, v, pid, key) =>
                    {
                        if (v == null || v.GetMasterVolume(out float cur) < 0 || Math.Abs(cur - Level) > 1e-4) return;
                        string app = AppPart(key); var m = was.FirstOrDefault(kv => AppPart(kv.Key) == app); if (m.Key != null && m.Value is double dv) { v.SetMasterVolume((float)dv, IntPtr.Zero); left.Remove(m.Key); }
                    });
                    if (left.Count == 0) File.Delete(PathOf); else { foreach (var k in was.Keys.ToList()) if (!left.Contains(k)) was.Remove(k); File.WriteAllText(PathOf, MiniJson.Write(was), new UTF8Encoding(false)); }
                    return left.Count == 0;
                }
                catch (Exception ex) { Kit.Log("볼륨 되돌리기 실패: " + ex.Message); return false; }
            }
            // 세션 이름 = {장치}|\Device\…\앱.exe%b{GUID}|번호%b프로세스
            static string AppPart(string key) { int a = key.IndexOf('|'), b = key.IndexOf("%b", StringComparison.Ordinal); return a >= 0 && b > a ? key.Substring(a + 1, b - a - 1).ToLowerInvariant() : key; }
        }
    }
}
