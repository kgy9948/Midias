// 아주 작은 웹 서버 (기기 연결과 같은 포트): 앱이 없는 기기의 '브라우저로 듣기' 페이지와, 이 PC 브라우저의 Midias 확장 프로그램
//   /listen · /ws : MusiConnect 에서 '브라우저로도 듣기' 를 켰을 때만, 같은 네트워크(사설 주소 · VPN)에서만. 초대 토큰은 주소의 # 뒤에 있어 서버 기록에 남지 않음
//   /ext          : 이 PC(127.0.0.1)의 확장 프로그램에서만, 토큰이 맞아야
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using Midias.Sync;
using NowKit;
using J = System.Collections.Generic.Dictionary<string, object>;

namespace Midias
{
    public sealed class Ws : IDisposable
    {
        readonly TcpClient _c; readonly NetworkStream _s; readonly object _w = new object(); public volatile bool Closed; int _queued;
        public Ws(TcpClient c, string key) { _c = c; _s = c.GetStream(); c.NoDelay = true; c.SendTimeout = 4000; string acc; using (var h = SHA1.Create()) acc = Convert.ToBase64String(h.ComputeHash(Encoding.ASCII.GetBytes(key + "258EAFA5-E914-47DA-95CA-C5AB0DC85B11"))); var b = Encoding.ASCII.GetBytes("HTTP/1.1 101 Switching Protocols\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Accept: " + acc + "\r\n\r\n"); _s.Write(b, 0, b.Length); }
        void Frame(int op, byte[] d, int n)
        {
            var h = n < 126 ? new[] { (byte)(0x80 | op), (byte)n } : n < 65536 ? new byte[] { (byte)(0x80 | op), 126, (byte)(n >> 8), (byte)n } : new byte[] { (byte)(0x80 | op), 127, 0, 0, 0, 0, (byte)(n >> 24), (byte)(n >> 16), (byte)(n >> 8), (byte)n };
            var o = new byte[h.Length + n]; Buffer.BlockCopy(h, 0, o, 0, h.Length); Buffer.BlockCopy(d, 0, o, h.Length, n); lock (_w) { if (Closed) return; try { _s.Write(o, 0, o.Length); } catch { Dispose(); } }
        }
        public void Text(J j) => Frame(1, Cr.U(MiniJson.Write(j)), Encoding.UTF8.GetByteCount(MiniJson.Write(j)));
        /// <summary>소리: 느린 상대가 주인을 붙잡지 않게 따로 보내고, 밀리면 버림</summary>
        public void BinSoon(byte[] d) { if (Interlocked.Increment(ref _queued) > 100) { Interlocked.Decrement(ref _queued); return; } lock (_bq) { _bq.Enqueue(d); if (_bt == null) { _bt = new Thread(Pump) { IsBackground = true, Name = "mn-ws" }; _bt.Start(); } Monitor.Pulse(_bq); } }
        readonly Queue<byte[]> _bq = new Queue<byte[]>(); Thread _bt;
        void Pump() { while (!Closed) { byte[] d; lock (_bq) { while (_bq.Count == 0) { if (!Monitor.Wait(_bq, 2000) && Closed) return; } d = _bq.Dequeue(); } Interlocked.Decrement(ref _queued); Frame(2, d, d.Length); } }
        /// <summary>누구인지 알기 전에는 작은 것만</summary>
        public int Limit = 4096; public Action Known;
        public void Trusted() { Limit = 512 * 1024; Known?.Invoke(); }
        /// <summary>다음 글 메시지 (닫히면 null)</summary>
        public J Read()
        {
            var all = new MemoryStream();
            while (!Closed)
            {
                try
                {
                    var h = new byte[2]; Channel.ReadAll(_s, h, 2); int op = h[0] & 15; bool fin = (h[0] & 128) != 0, mask = (h[1] & 128) != 0; long n = h[1] & 127;
                    if (n == 126) { var e = new byte[2]; Channel.ReadAll(_s, e, 2); n = e[0] << 8 | e[1]; } else if (n == 127) { var e = new byte[8]; Channel.ReadAll(_s, e, 8); n = 0; foreach (var x in e) n = n << 8 | x; }
                    if (!mask || n < 0 || n + all.Length > Limit) { Dispose(); return null; }
                    var k = new byte[4]; Channel.ReadAll(_s, k, 4); var d = new byte[n]; Channel.ReadAll(_s, d, (int)n); for (int i = 0; i < d.Length; i++) d[i] ^= k[i & 3];
                    if (op == 8) { Dispose(); return null; } if (op == 9) { Frame(10, d, d.Length); continue; } if (op == 10) continue; if (op == 2) continue;
                    all.Write(d, 0, d.Length); if (!fin) continue; var j = MiniJson.Obj(MiniJson.Parse(Encoding.UTF8.GetString(all.ToArray()))); if (j != null) return j; all.SetLength(0);
                }
                catch { Dispose(); return null; }
            }
            return null;
        }
        public void Timeout(int ms) { try { _c.ReceiveTimeout = ms; } catch { } }
        public void Dispose() { if (Closed) return; Closed = true; try { _c.Close(); } catch { } }
    }

    public static class Http
    {
        static string _page;
        static string Page() { if (_page == null) using (var r = new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("web.listen.html"), Encoding.UTF8)) _page = r.ReadToEnd(); return _page; }
        static bool Near(IPAddress a) { if (IPAddress.IsLoopback(a)) return true; if (a.IsIPv4MappedToIPv6) a = a.MapToIPv4(); var b = a.GetAddressBytes(); return b.Length == 4 && (b[0] == 10 || b[0] == 192 && b[1] == 168 || b[0] == 172 && b[1] >= 16 && b[1] < 32 || b[0] == 100 && b[1] >= 64 && b[1] < 128 || b[0] == 169 && b[1] == 254); }

        /// <summary>처음 4바이트는 이미 읽음. 연결을 맡았으면 true</summary>
        public static bool Serve(TcpClient c, byte[] first, Func<JamHost> jam, ExtBridge ext, Action<TcpClient> known = null)
        {
            var from = ((IPEndPoint)c.Client.RemoteEndPoint).Address; if (first[0] != 'G' || first[1] != 'E' || first[2] != 'T' || !Near(from)) return false;
            var s = c.GetStream(); var sb = new StringBuilder("GET "); var one = new byte[1]; while (sb.Length < 8192) { if (s.Read(one, 0, 1) <= 0) return false; sb.Append((char)one[0]); if (sb.Length > 4 && sb[sb.Length - 1] == '\n' && sb[sb.Length - 3] == '\n') break; }
            var lines = sb.ToString().Split(new[] { "\r\n" }, StringSplitOptions.None); var path = lines[0].Split(' ')[1].Split('?')[0]; var hd = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); foreach (var l in lines.Skip(1)) { int i = l.IndexOf(':'); if (i > 0) hd[l.Substring(0, i)] = l.Substring(i + 1).Trim(); }
            hd.TryGetValue("Origin", out var org); hd.TryGetValue("Host", out var host); bool ws = hd.TryGetValue("Upgrade", out var up) && up.Equals("websocket", StringComparison.OrdinalIgnoreCase) && hd.ContainsKey("Sec-WebSocket-Key");
            if (path == "/ext" && ws)
            {
                if (!IPAddress.IsLoopback(from) || org == null || !(org.StartsWith("chrome-extension://") || org.StartsWith("moz-extension://"))) { Reply(s, "403 Forbidden", "text/plain", ""); return false; }
                var w = new Ws(c, hd["Sec-WebSocket-Key"]) { Known = () => known?.Invoke(c) }; ext.Run(w); return true;
            }
            var j = jam(); if (j == null || !j.WebOk) { Reply(s, "404 Not Found", "text/plain; charset=utf-8", "Midias"); return false; }
            if (path == "/ws" && ws)
            {
                if (org != null && org != "http://" + host) { Reply(s, "403 Forbidden", "text/plain", ""); return false; }
                Listen(new Ws(c, hd["Sec-WebSocket-Key"]) { Known = () => known?.Invoke(c) }, j, from); return true;
            }
            if (path == "/" || path == "/listen") { Reply(s, "200 OK", "text/html; charset=utf-8", Page()); return false; }
            Reply(s, "404 Not Found", "text/plain", ""); return false;
        }
        static void Reply(Stream s, string st, string type, string body)
        {
            var b = Cr.U(body); var h = Encoding.ASCII.GetBytes("HTTP/1.1 " + st + "\r\nContent-Type: " + type + "\r\nContent-Length: " + b.Length + "\r\nCache-Control: no-store\r\nX-Content-Type-Options: nosniff\r\nReferrer-Policy: no-referrer\r\nContent-Security-Policy: default-src 'none'; script-src 'unsafe-inline'; style-src 'unsafe-inline'; img-src data: blob:; connect-src ws: 'self'\r\nConnection: close\r\n\r\n");
            s.Write(h, 0, h.Length); s.Write(b, 0, b.Length); s.Flush(); Thread.Sleep(50);
        }

        // 브라우저로 듣기: {t:join,k,name} → {t:start,t0,buf} · 시계 {t:ping,a} ↔ {t:pong,a,b} · 소리 = [번호 f64 LE][16비트 스테레오 960]
        static void Listen(Ws w, JamHost j, IPAddress from)
        {
            Member m = null; Action<J, byte[]> tap = null;
            try
            {
                w.Timeout(20000); var h = w.Read(); if (h == null || MiniJson.Str(h, "t") != "join") return;
                if (!Cr.Same(Cr.UnB64(MiniJson.Str(h, "k")), j.Token)) { Thread.Sleep(500); w.Text(MiniJson.O("t", "no", "why", "token")); return; }
                w.Trusted();
                string id = "web:" + Cr.Hex(Cr.Rand(5)), name = Track.S(h, "name", 30).Trim(); if (name == "") name = "브라우저";
                m = j.AddWeb(id, name, (q, s) => { var b = new byte[8 + 3840]; Buffer.BlockCopy(BitConverter.GetBytes((double)(q * 960)), 0, b, 0, 8); for (int i = 0; i < 1920; i++) { int v = (int)(s[i] * 32767f); v = v > 32767 ? 32767 : v < -32768 ? -32768 : v; b[8 + i * 2] = (byte)v; b[9 + i * 2] = (byte)(v >> 8); } w.BinSoon(b); });
                if (m == null) { w.Text(MiniJson.O("t", "no", "why", "full")); return; }
                void Start() => w.Text(MiniJson.O("t", "start", "id", id, "t0", j.C0 + j.BufMs * 1e6, "buf", j.BufMs, "vol", m.Vol * j.Master / 100.0, "mute", m.Mute, "offset", m.OffsetMs));
                Start(); w.Text(j.Info()); int lb = j.BufMs; string last = "";
                tap = (x, _) => { if (MiniJson.Str(x, "t") == "mc.end") { w.Text(x); w.Dispose(); return; } string k = m.Vol + "|" + m.Mute + "|" + m.OffsetMs + "|" + j.Master + "|" + j.BufMs; if (k != last) { last = k; Start(); } w.Text(x); if (j.Get(id) == null) w.Dispose(); }; j.Tap += tap;
                for (J x; (x = w.Read()) != null;)
                {
                    m.At = Mono.True; if (j.Get(id) == null) break;
                    switch (MiniJson.Str(x, "t"))
                    {
                        case "ping": w.Text(MiniJson.O("t", "pong", "a", MiniJson.Num(x, 0, "a"), "b", (double)Mono.Now)); break;
                        case "stat": m.Err = MiniJson.Num(x, 0, "err"); m.Rtt = MiniJson.Num(x, -1, "rtt"); m.Buf = MiniJson.Num(x, 0, "buf"); m.Lat = MiniJson.Num(x, 0, "lat"); m.Lost = (long)MiniJson.Num(x, 0, "lost"); m.Playing = MiniJson.Bool(x, false, "playing"); break;
                        case "vol": j.SetMember(id, vol: (int)MiniJson.Num(x, 100, "vol")); break;
                        case "suggest": var t = Track.S(x, "text", 200); var l = Links.Parse(t); j.AddSuggestion(name, t, l == null ? null : Links.Share(l)); break;
                    }
                }
            }
            finally { if (tap != null) j.Tap -= tap; if (m != null) j.Drop(m.Id, "gone"); w.Dispose(); }
        }
    }

    /// <summary>브라우저 확장 프로그램: 유튜브 · 유튜브 뮤직 탭의 곡 주소 · 위치 · 대기열을 알려 주고, 이어 듣기 때 그 탭에서 바로 엶. 이 PC 안에서만 오감</summary>
    public sealed class ExtBridge
    {
        public sealed class Tab { public string Key; public Play P; public List<QueueItem> Q = new List<QueueItem>(); public bool Music; public long At; }
        readonly List<KeyValuePair<string, Ws>> _w = new List<KeyValuePair<string, Ws>>(); readonly Dictionary<string, Tab> _tabs = new Dictionary<string, Tab>(); readonly object _l = new object(); public event Action Changed;
        public static string Token { get { var t = Kit.Get("ext.token"); if (t.Length < 20) Kit.Set("ext.token", t = Cr.B64(Cr.Rand(24))); return t; } }
        public bool On { get { lock (_l) return _w.Count > 0; } }
        public List<Tab> Tabs { get { lock (_l) return _tabs.Values.ToList(); } }
        public void Run(Ws w)
        {
            w.Timeout(20000); var h = w.Read(); if (h == null || !Cr.Same(Cr.U(MiniJson.Str(h, "k") ?? ""), Cr.U(Token))) { w.Dispose(); return; }
            w.Trusted(); string who = Cr.Hex(Cr.Rand(3)); w.Timeout(90000); w.Text(MiniJson.O("t", "ok")); lock (_l) _w.Add(new KeyValuePair<string, Ws>(who, w)); Changed?.Invoke();
            try
            {
                for (J j; (j = w.Read()) != null;)
                {
                    string t = MiniJson.Str(j, "t"), key = who + ":" + (int)MiniJson.Num(j, 0, "tab"); if (t == "ping") { w.Text(MiniJson.O("t", "pong")); continue; }
                    if (t == "gone") { lock (_l) _tabs.Remove(key); Changed?.Invoke(); continue; }
                    if (t == "hold") { lock (_l) if (_tabs.TryGetValue(key, out var x)) { x.P.Pos = x.P.Now; x.P.At = Mono.Now; x.P.Hold = true; } Changed?.Invoke(); continue; }   // 광고: 곡의 위치는 멈춰 있음
                    if (t != "tab") continue; var p = Play.From(MiniJson.Get(j, "play")); if (p.T.Yt == null) continue; p.Sid = key; bool music = MiniJson.Bool(j, false, "music"); p.T.Video = !music;
                    var q = (MiniJson.Arr(MiniJson.Get(j, "queue")) ?? new List<object>()).Take(60).Select(QueueItem.From).ToList(); lock (_l) { if (_tabs.Count > 60) _tabs.Clear(); _tabs[key] = new Tab { Key = key, P = p, Q = q, Music = music, At = Mono.True }; } Changed?.Invoke();
                }
            }
            finally { lock (_l) { _w.RemoveAll(x => x.Value == w); foreach (var k in _tabs.Keys.Where(k => k.StartsWith(who + ":")).ToList()) _tabs.Remove(k); } w.Dispose(); Changed?.Invoke(); }
        }
        /// <summary>유튜브 뮤직 탭이 있으면 그 탭에서, 없으면 새 탭으로. 브라우저가 여럿이면 가장 최근 것 하나에만</summary>
        public bool Open(string id, bool video, double pos, bool play) { Ws w; lock (_l) w = _w.LastOrDefault().Value; if (w == null) return false; w.Text(MiniJson.O("t", "open", "id", id, "video", video, "pos", pos, "play", play)); return !w.Closed; }
        public bool Cmd(string key, string c, object v) { int i = key.IndexOf(':'); if (i < 0) return false; Ws w; lock (_l) w = _w.FirstOrDefault(x => x.Key == key.Substring(0, i)).Value; if (w == null) return false; w.Text(MiniJson.O("t", "cmd", "tab", int.Parse(key.Substring(i + 1)), "c", c, "v", v)); return true; }
        /// <summary>같은 곡을 알리는 탭 (Windows 미디어 세션과 짝 맞추기)</summary>
        /// <summary>유튜브 뮤직 검색 화면 열기 (주소는 확장 프로그램이 만듦)</summary>
        public bool Search(string q) { Ws w; lock (_l) w = _w.LastOrDefault().Value; if (w == null) return false; w.Text(MiniJson.O("t", "open", "q", q)); return !w.Closed; }
        public Tab Match(Track t) { lock (_l) return _tabs.Values.Where(x => x.P.T.Key == t.Key || Track.Norm(x.P.T.Title) == Track.Norm(t.Title) && t.Title != "").OrderByDescending(x => x.P.Playing).ThenByDescending(x => x.At).FirstOrDefault(); }
    }
}
