// 기기별 소리 기억: 이 PC 에서 장치마다, 낮과 밤을 나눠 늘 듣는 볼륨을 기억해 두었다가 다른 기기에서 이어 들을 때 그 소리로 맞춤
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using NowKit;

namespace Midias
{
    public static class Loud
    {
        static Dictionary<string, object> _d; static readonly object L = new object(); static string PathOf => Path.Combine(Kit.DataDir, "volumes.json");
        static Dictionary<string, object> D { get { if (_d == null) try { _d = File.Exists(PathOf) ? MiniJson.Obj(MiniJson.Parse(File.ReadAllText(PathOf, Encoding.UTF8))) : null; } catch { } return _d ?? (_d = new Dictionary<string, object>()); } }
        static void Write() { try { File.WriteAllText(PathOf, MiniJson.Write(D), new UTF8Encoding(false)); } catch (Exception ex) { Kit.Log("소리 기억 저장 실패: " + ex.Message); } }
        public static bool On => Kit.GetBool("vol.memory", true); public static bool IsNight(DateTime t) => t.Hour >= 22 || t.Hour < 7;
        static string Key(OutDev o, bool night) => (night ? "night|" : "day|") + o.Kind + "|" + o.Name;
        public static int? Get(OutDev o, bool night) { if (o == null) return null; lock (L) return D.TryGetValue(Key(o, night), out var v) && v != null ? (int)Math.Max(1, Math.Min(100, MiniJson.Num(v, 0, "v"))) : (int?)null; }
        public static void Put(OutDev o, bool night, int vol) { if (o == null || vol < 1) return; lock (L) { if (Get(o, night) == vol) return; if (D.Count > 200) D.Clear(); D[Key(o, night)] = MiniJson.O("v", (double)vol, "name", o.Name, "kind", o.Kind, "night", night); Write(); } }
        public static void Clear() { lock (L) { D.Clear(); Write(); } }
        public sealed class Item { public string Name, Kind; public int? Day, Night; }
        public static List<Item> All() { lock (L) return D.Values.GroupBy(v => MiniJson.Str(v, "kind") + "|" + MiniJson.Str(v, "name")).Select(g => { int? V(bool n) => g.Where(x => MiniJson.Bool(x, false, "night") == n).Select(x => (int?)MiniJson.Num(x, 0, "v")).FirstOrDefault(); return new Item { Name = MiniJson.Str(g.First(), "name"), Kind = MiniJson.Str(g.First(), "kind"), Day = V(false), Night = V(true) }; }).OrderBy(x => x.Name).ToList(); }

        // 같은 볼륨으로 1분을 이어 들으면 '늘 듣는 소리' 로 봄
        static string _k; static long _since; static readonly long Need = Mono.Test ? 3_000_000_000L : 60_000_000_000L;
        public static void See(OutDev o, int vol, bool mute, bool playing)
        {
            if (!On || o == null || vol < 1 || mute || !playing || Sleeper.Fading) { _k = null; return; } bool n = IsNight(DateTime.Now); string k = Key(o, n) + "|" + vol; if (k != _k) { _k = k; _since = Mono.Now; return; } if (Mono.Now - _since > Need) { _since = Mono.Now; Put(o, n, vol); }
        }
        static int _run;
        /// <summary>이어 듣기가 이 PC 에서 시작됐을 때. 크게 할 때는 3초에 걸쳐 올려 놀라지 않게</summary>
        public static void Apply()
        {
            if (!On || Hub.Guest != null || Hub.Jam != null || Sleeper.Fading) return; var o = Hub.OutNow; int? w = Get(o, IsNight(DateTime.Now)); int v = Hub.VolGet(); if (w == null || v < 0 || Math.Abs(w.Value - v) < 4) return; int id = Interlocked.Increment(ref _run), to = w.Value;
            new Thread(() =>
            {
                int last = v; if (to < v) Hub.VolSet(to); else for (int i = 1; i <= 15; i++) { Thread.Sleep(200); if (id != _run || Math.Abs(Hub.VolGet() - last) > 2 || Hub.OutNow?.Id != o.Id) return; last = v + (to - v) * i / 15; Hub.VolSet(last); }     // 그사이 사람이 바꾸면 그만둠
                Hub.Tell(null, I18n.F("{0}에서 늘 듣던 볼륨 {1}에 맞췄습니다.", o.Name, to));
            }) { IsBackground = true, Name = "mn-vol" }.Start();
        }
    }
}
