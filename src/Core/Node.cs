// 이 기기의 연결점: 찾기(UDP) · 받기(TCP) · 짝지은 기기에 자동으로 다시 연결 · 메시지 나누기
//   포트 47640 (TCP: 기기 연결 + 브라우저 듣기, UDP: MusiConnect 소리) · 47641 (UDP: 찾기, 멀티캐스트 239.255.76.41)
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using NowKit;
using J = System.Collections.Generic.Dictionary<string, object>;

namespace Midias
{
    public sealed class Peer
    {
        public string Id, Name, Kind = "phone"; public byte[] Key;
        public List<string> Addrs = new List<string>();     // "ip:포트", 최근에 된 것 먼저
        public bool MayControl = true, MayOpen = true;       // 이 기기가 내 재생을 제어 · 여기로 보내기
        public double OffsetMs; public int GroupVol = 100;   // MusiConnect 보정 · 볼륨
        public DateTime Seen; public bool Muted;
        internal int Fails; internal long NextTry; internal bool Trying; public string LastError;
    }

    public sealed class Link
    {
        public Peer Peer; public DevInfo Who; public Channel Ch; public bool Guest;
        public DevState State = new DevState(); public long LastRx = Mono.True; public bool HasState;
        public double Rtt = -1;                              // ms (TCP 왕복)
        internal bool Kept;                                  // 곡 손질 · 갈피를 이 연결로 이미 보냈는지
        readonly BlockingCollection<Action> _out = new BlockingCollection<Action>(400);
        internal void Start(string name)
        {
            var t = new Thread(() =>
            {
                try { foreach (var a in _out.GetConsumingEnumerable()) a(); }
                catch { Ch.Dispose(); }
            }) { IsBackground = true, Name = name };
            t.Start();
        }
        public bool Send(J m) { try { return !Ch.Closed && _out.TryAdd(() => Ch.Send(m)); } catch { return false; } }
        public bool Send(J m, byte[] bin) { try { return !Ch.Closed && _out.TryAdd(() => Ch.Send(m, bin)); } catch { return false; } }
        internal void Close() { try { _out.CompleteAdding(); } catch { } Ch.Dispose(); }
        public string Id => Who.Id; public string Name => Peer?.Name ?? Who.Name; public string Kind => Who.Kind;
    }

    public sealed class Found { public string Id, Name, Kind, Addr; public long At; }

    public sealed class Node : IDoor, IDisposable
    {
        public const int DefaultPort = 47640;
        static readonly IPAddress Group = IPAddress.Parse("239.255.76.41");
        public DevInfo Me { get; }
        public int Port { get; private set; } public int WantPort => _want;
        public UdpClient Udp { get; private set; }           // MusiConnect 소리 · 시계 맞추기 (같은 번호의 UDP)
        public string Error;                                  // 포트를 못 열었을 때
        readonly int _want, _disc; readonly bool _loop;
        TcpListener _tcp; UdpClient _udp; volatile bool _stop; Timer _timer;
        readonly object _lock = new object();
        readonly Dictionary<string, Link> _links = new Dictionary<string, Link>();
        readonly List<Peer> _peers = new List<Peer>();
        readonly Dictionary<string, Found> _found = new Dictionary<string, Found>();

        public event Action Changed;                          // 기기 목록 · 연결 상태
        public event Action<Link> Up, Down;
        public event Action<Link, J, byte[]> Message;
        public event Action<DevInfo> PairedWith;
        /// <summary>누구인지 아직 말하지 않은 연결 (짝짓기 · 인사 · 브라우저). 여기 있는 동안만 수와 시간을 따짐</summary>
        sealed class Knock { public TcpClient C; public string From; public long At; }
        readonly List<Knock> _knocks = new List<Knock>(); public const int MaxKnocks = 24; const long KnockNs = 20_000_000_000L;
        public Func<TcpClient, byte[], bool> Http;            // 브라우저 연결 (MusiConnect 듣기 페이지 · 확장 프로그램)
        public Func<string, byte[]> GuestToken = id => null;
        public Func<J> Hello = () => MiniJson.O("t", "hi");

        public Node(string id, string name)
        {
            Me = new DevInfo { Id = id, Name = name, Kind = "pc" };
            var tp = Mono.Env("MIDIAS_TEST_PORT"); _loop = tp != null;
            _want = tp != null ? int.Parse(tp) : (int)Kit.GetNum("port", DefaultPort);
            _disc = _loop ? int.Parse(Mono.Env("MIDIAS_TEST_DISC") ?? "0") : DefaultPort + 1;
            Load();
        }
        public bool LoopbackOnly => _loop;

        // ── 짝지은 기기 저장 (열쇠는 Windows 사용자 계정으로 잠금) ──
        static string PeerPath => Path.Combine(Kit.DataDir, "devices.json");
        static readonly byte[] Ent = Cr.U("Midias devices");
#if LINUX
        static byte[] Seal(byte[] k) => k; static byte[] Open(byte[] k) => k;      // 리눅스: 나만 읽을 수 있는 파일(600) · 폴더(700)
#else
        static byte[] Seal(byte[] k) => ProtectedData.Protect(k, Ent, DataProtectionScope.CurrentUser); static byte[] Open(byte[] k) => ProtectedData.Unprotect(k, Ent, DataProtectionScope.CurrentUser);
#endif
        void Load()
        {
            try
            {
                foreach (var o in MiniJson.Arr(Store.Read(PeerPath)) ?? new List<object>())
                {
                    byte[] key; try { key = Open(Convert.FromBase64String(MiniJson.Str(o, "key"))); } catch { Kit.Log("기기 열쇠를 읽지 못함 (다른 계정에서 옮겨 온 설정)"); _sealed.Add(o); continue; }
                    var p = new Peer { Id = MiniJson.Str(o, "id"), Name = MiniJson.Str(o, "name"), Kind = MiniJson.Str(o, "kind") ?? "phone", Key = key, MayControl = MiniJson.Bool(o, true, "control"), MayOpen = MiniJson.Bool(o, true, "open"), OffsetMs = MiniJson.Num(o, 0, "offset"), GroupVol = (int)MiniJson.Num(o, 100, "gvol") };
                    if (DateTime.TryParse(MiniJson.Str(o, "seen"), null, System.Globalization.DateTimeStyles.RoundtripKind, out var d)) p.Seen = d;
                    foreach (var a in MiniJson.Arr(MiniJson.Get(o, "addrs")) ?? new List<object>()) if (a is string s) p.Addrs.Add(s);
                    _peers.Add(p);
                }
            }
            catch (Exception ex) { Kit.Log("기기 목록 읽기 실패: " + ex.Message); }
        }
        readonly object _saving = new object(); readonly List<object> _sealed = new List<object>();      // 지금은 열지 못한 기기 (Windows 가 열쇠를 잠깐 못 풀 때가 있음) → 버리지 않고 그대로 다시 적음
        public void Save()
        {
            lock (_saving) try            // 여러 연결이 한꺼번에 저장하면 같은 임시 파일에서 부딪쳐 하나가 사라졌음
            {
                List<object> l; lock (_lock) l = _peers.Select(p => (object)MiniJson.O("id", p.Id, "name", p.Name, "kind", p.Kind, "key", Convert.ToBase64String(Seal(p.Key)), "addrs", p.Addrs.Cast<object>().ToList(), "control", p.MayControl, "open", p.MayOpen, "offset", p.OffsetMs, "gvol", p.GroupVol, "seen", p.Seen.ToString("o"))).Concat(_sealed.Where(o => _peers.All(p => p.Id != MiniJson.Str(o, "id")))).ToList();
                Store.Write(PeerPath, MiniJson.Write(l), true);
            }
            catch (Exception ex) { Kit.Log("기기 목록 저장 실패: " + ex.Message); }
        }
        /// <summary>예시 화면용 기기 (연결하지 않음)</summary>
        internal void DemoPeer(Peer p, DevState s) { lock (_lock) { _peers.Add(p); if (s != null) _links[p.Id] = new Link { Peer = p, Who = new DevInfo { Id = p.Id, Name = p.Name, Kind = p.Kind }, State = s, HasState = true, Rtt = 4 }; } }
        public List<Peer> Peers { get { lock (_lock) return _peers.ToList(); } }
        public Peer Find(string id) { lock (_lock) return _peers.FirstOrDefault(p => p.Id == id); }
        public List<Link> Links { get { lock (_lock) return _links.Values.ToList(); } }
        public Link LinkOf(string id) { lock (_lock) return id != null && _links.TryGetValue(id, out var l) ? l : null; }
        public List<Found> Nearby { get { lock (_lock) { long old = Mono.True - 40_000_000_000L; return _found.Values.Where(f => f.At > old && _peers.All(p => p.Id != f.Id)).OrderBy(f => f.Name).ToList(); } } }
        public void Forget(string id)
        {
            Link l; lock (_lock) { _peers.RemoveAll(p => p.Id == id); _links.TryGetValue(id, out l); }
            if (l != null) { l.Send(MiniJson.O("t", "forget")); Later.Run(300, l.Close); }
            Save(); Changed?.Invoke();
        }

        // ── 시작 · 멈춤 ──
        public void Start()
        {
            for (int i = 0; i < 6; i++)
            {
                int port = _want + (i == 0 ? 0 : i * 10);
                try
                {
                    var ip = _loop ? IPAddress.Loopback : IPAddress.Any;
                    var t = new TcpListener(ip, port); t.Server.ExclusiveAddressUse = true; t.Start(16);
                    UdpClient u; try { u = new UdpClient(new IPEndPoint(ip, port)); } catch { t.Stop(); throw; }
                    try { u.Client.IOControl(unchecked((int)0x9800000C), new byte[4], null); } catch { }   // 닫힌 상대에게 보낸 뒤 받기가 끊기지 않게 (SIO_UDP_CONNRESET)
                    u.Client.ReceiveBufferSize = 1 << 20; u.Client.SendBufferSize = 1 << 20;
                    _tcp = t; Udp = u; Port = port; Error = null; break;
                }
                catch (Exception ex) { Error = ex.Message; }
            }
            if (_tcp == null) { Kit.Log("포트를 열지 못함: " + Error); }
            else new Thread(AcceptLoop) { IsBackground = true, Name = "mn-accept" }.Start();
            StartDiscovery();
            NetworkChange.NetworkAddressChanged += OnNet;
            _timer = new Timer(_ => Tick(), null, 500, 3000);
#if LINUX
            int seen = 0; Changed += () => { int c = Links.Count; if (Interlocked.Exchange(ref seen, c) != c) Kick(); }; PairingChanged += Kick;
#endif
            Kit.Log("연결점 시작: 포트 " + Port);
        }
        public void Dispose()
        {
            _stop = true; NetworkChange.NetworkAddressChanged -= OnNet;
            _timer?.Dispose(); try { _tcp?.Stop(); } catch { } try { _udp?.Close(); } catch { }
            foreach (var l in Links) l.Close();
            try { Udp?.Close(); } catch { }
        }
        void OnNet(object s, EventArgs e)
        {
            foreach (var p in Peers) { p.Fails = 0; p.NextTry = 0; }
            Later.Run(1500, () => { StartDiscovery(); Announce(); });
        }

        // ── 찾기 ──
        void StartDiscovery()
        {
            if (_stop || _disc == 0) return;
            try { _udp?.Close(); } catch { }
            try
            {
                var u = new UdpClient(AddressFamily.InterNetwork) { ExclusiveAddressUse = false };
                u.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
                u.Client.Bind(new IPEndPoint(_loop ? IPAddress.Loopback : IPAddress.Any, _disc));
                try { u.Client.IOControl(unchecked((int)0x9800000C), new byte[4], null); } catch { }
                u.EnableBroadcast = true;
                if (!_loop) foreach (var ip in LocalIps()) try { u.JoinMulticastGroup(Group, ip); } catch { }
                _udp = u;
                new Thread(() => DiscLoop(u)) { IsBackground = true, Name = "mn-find" }.Start();
            }
            catch (Exception ex) { Kit.Log("찾기 포트 열기 실패: " + ex.Message); }
        }
        void DiscLoop(UdpClient u)
        {
            while (!_stop)
            {
                try
                {
                    var ep = new IPEndPoint(IPAddress.Any, 0); var b = u.Receive(ref ep);
                    if (b.Length > 1200) continue;
                    var j = MiniJson.Obj(MiniJson.Parse(Encoding.UTF8.GetString(b)));
                    string id = MiniJson.Str(j, "id"), t = MiniJson.Str(j, "t"); int port = (int)MiniJson.Num(j, 0, "port");
                    if (MiniJson.Str(j, "app") != "midias" || id == null || id == Me.Id || id.Length > 40 || port < 1 || port > 65535) continue;
                    string addr = ep.Address + ":" + port;
                    var p = Find(id);
                    if (p != null)
                    {
                        // 찾기 꾸러미는 누구나 흉내 낼 수 있음 → 마지막으로 정말 연결된 주소(맨 앞)는 밀어내지 않고, 이번에 한해 새 주소부터 걸어 봄
                        lock (_lock) if (!p.Addrs.Contains(addr)) { p.Addrs.Insert(Math.Min(1, p.Addrs.Count), addr); if (p.Addrs.Count > 8) p.Addrs.RemoveRange(8, p.Addrs.Count - 8); }
                        if (LinkOf(id) == null) { p.NextTry = 0; p.Fails = 0; ThreadPool.QueueUserWorkItem(_ => TryPeer(p, addr)); }
                    }
                    else if (Track.S(j, "name", 60).Trim() != "")   // 이름을 숨긴 기기는 목록에 넣지 않음
                    {
                        bool fresh; lock (_lock) { if (_found.Count > 100) _found.Clear(); fresh = !_found.ContainsKey(id); _found[id] = new Found { Id = id, Name = Track.S(j, "name", 60), Kind = Track.S(j, "kind", 12), Addr = addr, At = Mono.True }; }
                        if (fresh) Changed?.Invoke();
                    }
                    if (t == "hi" && (p != null || Visible)) SendDisc(u, "here", ep);
                }
                catch (ObjectDisposedException) { return; }
                catch (SocketException) { if (_stop || _udp != u) return; Thread.Sleep(200); }
                catch { }
            }
        }
        /// <summary>'기기 연결' 을 열었거나 설정에서 켠 동안만 모르는 기기에게도 이름을 알림</summary>
        public bool Visible => PairingOpen || Kit.GetBool("net.visible", true);
        void SendDisc(UdpClient u, string t, IPEndPoint to)
        {
            var b = Cr.U(MiniJson.Write(MiniJson.O("t", t, "app", "midias", "id", Me.Id, "name", Visible ? Me.Name : null, "kind", Me.Kind, "port", Port, "ver", Kit.Version)));
            try { u.Send(b, b.Length, to); } catch { }
        }
        public void Announce()
        {
            var u = _udp; if (u == null || Port == 0) return;
            if (_loop) { foreach (var s in (Mono.Env("MIDIAS_TEST_HI") ?? "").Split(',')) if (int.TryParse(s, out int p)) SendDisc(u, "hi", new IPEndPoint(IPAddress.Loopback, p)); return; }
            foreach (var n in Nets())
            {
                try { u.Client.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.MulticastInterface, n.Key.GetAddressBytes()); SendDisc(u, "hi", new IPEndPoint(Group, _disc)); } catch { }
                if (n.Value != null) SendDisc(u, "hi", new IPEndPoint(n.Value, _disc));
            }
        }
        static IEnumerable<KeyValuePair<IPAddress, IPAddress>> Nets()
        {
            foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.OperationalStatus != OperationalStatus.Up || ni.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                foreach (var a in ni.GetIPProperties().UnicastAddresses)
                {
                    if (a.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                    var ip = a.Address.GetAddressBytes(); if (ip[0] == 169 && ip[1] == 254) continue;
                    IPAddress bc = null; var m = a.IPv4Mask?.GetAddressBytes();
                    if (m != null && m[3] != 255) { var x = new byte[4]; for (int i = 0; i < 4; i++) x[i] = (byte)(ip[i] | ~m[i]); bc = new IPAddress(x); }
                    yield return new KeyValuePair<IPAddress, IPAddress>(a.Address, bc);
                }
            }
        }
        public static List<IPAddress> LocalIps() { try { return Nets().Select(n => n.Key).OrderBy(Rank).ToList(); } catch { return new List<IPAddress>(); } }
        /// <summary>집 안 주소 먼저, Tailscale(100.64/10) 다음, 가상 어댑터 뒤로</summary>
        static int Rank(IPAddress a) { var b = a.GetAddressBytes(); return b[0] == 192 && b[1] == 168 && b[2] != 56 ? 0 : b[0] == 10 ? 1 : b[0] == 100 && b[1] >= 64 && b[1] < 128 ? 2 : b[0] == 172 ? 3 : 4; }
        public List<string> MyAddrs() => _loop ? new List<string> { "127.0.0.1:" + Port } : LocalIps().Take(5).Select(a => a + ":" + Port).ToList();

        // ── 짝짓기 문 ──
        readonly object _pairLock = new object(); int _code = -1; byte[] _qr; DateTime _pairUntil; int _wrong, _locks; DateTime _lockUntil; public const int PinTries = 5;
        public bool PairingOpen => DateTime.UtcNow < _pairUntil;
        public event Action PairingChanged;
        // 코드와 QR 은 함께 만들고 함께 바뀜. 바뀌는 때는 셋뿐: 연결에 성공함 · 코드를 다섯 번 틀림 · 사용자가 '새 코드' 를 누름.
        // 같은 코드를 오래 보여 줘도 되는 까닭은 Pake.cs (한 번 시도 = 코드 하나만 짚어 봄) 와 아래의 횟수 세기
        void Fresh() { _code = Cr.Code(); _qr = Cr.Rand(16); _wrong = 0; }
        /// <summary>연결 받기 (10분). 이미 받는 중이면 코드는 그대로 두고 시간만 늘림 — 화면이 보이는 동안 자꾸 불러도 됨</summary>
        public void OpenPairing()
        {
            bool fresh; lock (_pairLock) { fresh = _code < 0 || !PairingOpen; if (fresh) Fresh(); _pairUntil = DateTime.UtcNow.AddMinutes(10); }
            if (fresh) { PairingChanged?.Invoke(); Announce(); }
        }
        public void NewCode() { lock (_pairLock) { Fresh(); _pairUntil = DateTime.UtcNow.AddMinutes(10); } PairingChanged?.Invoke(); }
        public void ClosePairing() { lock (_pairLock) { if (_code < 0) return; _code = -1; _qr = null; _pairUntil = DateTime.MinValue; } PairingChanged?.Invoke(); }
        /// <summary>코드를 너무 많이 틀려 막힌 동안 남은 초 (QR 은 막히지 않음)</summary>
        public int PairLock { get { lock (_pairLock) return LockLeft(); } }
        int LockLeft() => (int)Math.Ceiling(Math.Max(0, (_lockUntil - DateTime.UtcNow).TotalSeconds));
        public string PairCode { get { lock (_pairLock) return _code < 0 || !PairingOpen ? null : _code.ToString("000000"); } }
        /// <summary>QR 에 넣는 글: midias://pair?id=…&amp;n=이름&amp;k=토큰&amp;a=주소,주소</summary>
        public string PairUri { get { lock (_pairLock) return _qr == null || !PairingOpen ? null : "midias://pair?id=" + Me.Id + "&n=" + Uri.EscapeDataString(Me.Name) + "&k=" + Cr.B64(_qr) + "&a=" + string.Join(",", MyAddrs()); } }

        byte[] IDoor.PairKey(string id) => Find(id)?.Key;
        byte[] IDoor.Token(string mode, string tid)
        {
            if (mode == "guest") return tid == null ? null : GuestToken(tid);
            lock (_pairLock) return _qr == null || !PairingOpen || tid != Wire.TokenId(_qr) ? null : _qr;
        }
        bool IDoor.TakeToken(string tid)
        {
            lock (_pairLock) { if (_qr == null || !PairingOpen || tid != Wire.TokenId(_qr)) return false; Fresh(); }
            ThreadPool.QueueUserWorkItem(_ => PairingChanged?.Invoke()); return true;
        }
        int IDoor.PinCode()
        {
            lock (_pairLock) { if (_code < 0 || !PairingOpen) throw new WireException("closed"); if (LockLeft() > 0) throw new WireException("locked", LockLeft()); return _code; }
        }
        void IDoor.PinProof(int code, bool ok)
        {
            // 여러 연결을 한꺼번에 열어 두고 답을 내도 여기서 한 줄로 세움: 코드 하나에 다섯 번까지. 그사이 코드가 바뀌었거나 막혔으면 맞았는지도 알려 주지 않음
            int left = 0, wait = 0;
            lock (_pairLock)
            {
                if (_code < 0 || !PairingOpen) throw new WireException("closed"); if (LockLeft() > 0) throw new WireException("locked", LockLeft()); if (code != _code) throw new WireException("code");
                if (ok) { _locks = 0; Fresh(); }
                else if (++_wrong < PinTries) left = PinTries - _wrong;
                else { _lockUntil = DateTime.UtcNow.AddMinutes(Math.Min(10, 1 << Math.Min(_locks++, 4))); wait = LockLeft(); _code = Cr.Code(); _wrong = 0; }   // 1 · 2 · 4 · 8 · 10분. QR 은 그대로 (짐작할 수 없음)
            }
            if (ok || wait > 0) ThreadPool.QueueUserWorkItem(_ => PairingChanged?.Invoke());
            if (wait > 0) { Kit.Log("코드를 여러 번 틀려 " + wait + "초 막음"); throw new WireException("locked", wait); }
            if (!ok) throw new WireException("code", left);
        }
        void IDoor.Paired(DevInfo who, byte[] key) => AddPeer(who, key, null);
        void AddPeer(DevInfo who, byte[] key, string addr)
        {
            lock (_lock)
            {
                var p = _peers.FirstOrDefault(x => x.Id == who.Id);
                if (p == null) _peers.Add(p = new Peer { Id = who.Id });
                p.Key = key; p.Name = who.Name; p.Kind = who.Kind; p.Seen = DateTime.UtcNow; p.Fails = 0; p.LastError = null;
                if (addr != null) { p.Addrs.Remove(addr); p.Addrs.Insert(0, addr); }
                _found.Remove(who.Id);
            }
            Save(); Changed?.Invoke(); PairedWith?.Invoke(who);
        }

        /// <summary>코드로 연결 (주소 = "ip" 또는 "ip:포트")</summary>
        public Link PairByCode(string addr, string code)
        {
            code = new string((code ?? "").Where(char.IsDigit).ToArray());
            if (code.Length != 6) throw new WireException("code");
            var tcp = Dial(Split(addr), 6000);
            Channel c; try { c = Wire.Connect(tcp, Me, "pake", null, int.Parse(code)); } catch { tcp.Close(); throw; }
            return AfterPair(c, addr);
        }
        /// <summary>QR · 링크로 연결</summary>
        public Link PairByUri(string uri)
        {
            var q = Query(uri, "pair"); var key = Cr.UnB64(q.TryGetValue("k", out var k) ? k : null);
            if (key == null || key.Length != 16 || !q.ContainsKey("a")) throw new WireException("proto");
            Exception last = new WireException("proto");
            foreach (var a in q["a"].Split(',').Take(6))
            {
                TcpClient tcp = null;
                try { tcp = Dial(Split(a), 2500); return AfterPair(Wire.Connect(tcp, Me, "qr", key, -1, w => { if (w.Id != q["id"]) throw new WireException("refused"); }), a); }
                catch (WireException ex) when (ex.Code != "refused") { tcp?.Close(); throw; }   // 그 주소에 다른 기기가 있으면 다음 주소로
                catch (Exception ex) { tcp?.Close(); last = ex; }
            }
            throw last;
        }
        Link AfterPair(Channel c, string addr) { AddPeer(c.Remote, c.NewKey, Norm(addr)); return Adopt(c); }
        /// <summary>MusiConnect 초대 링크로 손님 연결</summary>
        public Link JoinGuest(string uri)
        {
            var q = Query(uri, "join"); var key = Cr.UnB64(q.TryGetValue("k", out var k) ? k : null);
            if (key == null || !q.ContainsKey("a")) throw new WireException("proto");
            Exception last = new WireException("proto");
            foreach (var a in q["a"].Split(',').Take(6))
            {
                TcpClient tcp = null;
                try { tcp = Dial(Split(a), 2500); return Adopt(Wire.Connect(tcp, Me, "guest", key)); }
                catch (WireException) { tcp?.Close(); throw; }
                catch (Exception ex) { tcp?.Close(); last = ex; }
            }
            throw last;
        }
        public static Dictionary<string, string> Query(string uri, string what)
        {
            uri = (uri ?? "").Trim(); string pre = "midias://" + what + "?";
            if (!uri.StartsWith(pre, StringComparison.OrdinalIgnoreCase) || uri.Length > 2000) throw new WireException("proto");
            var d = new Dictionary<string, string>();
            foreach (var kv in uri.Substring(pre.Length).Split('&')) { int i = kv.IndexOf('='); if (i > 0) d[kv.Substring(0, i)] = Uri.UnescapeDataString(kv.Substring(i + 1)); }
            if (!d.ContainsKey("id")) d["id"] = "";
            return d;
        }
        static string Norm(string a) { var s = Split(a); return s.Key + ":" + s.Value; }
        public static KeyValuePair<string, int> Split(string a)
        {
            a = (a ?? "").Trim(); int i = a.LastIndexOf(':');
            if (i > 0 && a.IndexOf(':') == i && int.TryParse(a.Substring(i + 1), out int p) && p > 0 && p < 65536) return new KeyValuePair<string, int>(a.Substring(0, i), p);
            return new KeyValuePair<string, int>(a, DefaultPort);
        }
        static TcpClient Dial(KeyValuePair<string, int> a, int ms)
        {
            var t = new TcpClient(System.Net.Sockets.AddressFamily.InterNetwork);
            try
            {
                var r = t.BeginConnect(a.Key, a.Value, null, null);
                if (!r.AsyncWaitHandle.WaitOne(ms)) throw new TimeoutException();
                t.EndConnect(r); return t;
            }
            catch { t.Close(); throw; }
        }

        // ── 받기 ──
        void AcceptLoop()
        {
            while (!_stop)
            {
                TcpClient c; try { c = _tcp.AcceptTcpClient(); } catch { if (_stop) return; Thread.Sleep(100); continue; }
                Knocked(c);      // 온 차례대로 여기서 세어야, 몰아친 연결들 뒤에 온 내 기기가 먼저 밀려나지 않고 스레드도 늘지 않음
                new Thread(() => Serve(c)) { IsBackground = true, Name = "mn-serve" }.Start();   // 풀을 쓰면 말없이 매달린 연결들이 앱 전체를 느리게 함 (Knocked 가 24개까지만 남김)
            }
        }
        /// <summary>자리가 모자라면 가장 많이 두드린 주소의 가장 오래된 것을 내보냄: 말없이 매달린 연결이 다른 기기의 자리를 막지 않게</summary>
        void Knocked(TcpClient c)
        {
            string from = ""; try { from = ((IPEndPoint)c.Client.RemoteEndPoint).Address.ToString(); } catch { }
            Knock out1 = null;
            lock (_knocks)
            {
                _knocks.Add(new Knock { C = c, From = from, At = Mono.True });
                if (_knocks.Count > MaxKnocks) { var g = _knocks.GroupBy(k => k.From).OrderByDescending(x => x.Count()).ThenBy(x => x.Min(k => k.At)).First(); out1 = g.OrderBy(k => k.At).First(); _knocks.Remove(out1); }
            }
            if (out1 != null) try { out1.C.Close(); } catch { }
        }
        /// <summary>누구인지 확인됐거나 끝난 연결</summary>
        public void Known(TcpClient c) { lock (_knocks) _knocks.RemoveAll(k => k.C == c); }
        void DropSlow()
        {
            List<Knock> l; long old = Mono.True - KnockNs; lock (_knocks) { l = _knocks.Where(k => k.At < old).ToList(); foreach (var k in l) _knocks.Remove(k); }
            foreach (var k in l) try { k.C.Close(); } catch { }
        }
        void Serve(TcpClient c)
        {
            bool mine = false;
            try
            {
                c.ReceiveTimeout = 8000; var h = new byte[4]; Channel.ReadAll(c.GetStream(), h, 4);
                if (h[0] == 'M' && h[1] == 'U' && h[2] == 'S' && h[3] == '1') { var ch = Wire.Accept(c, this); mine = true; Known(c); Adopt(ch); }
                else if (Http != null) mine = Http(c, h);
            }
            catch (WireException ex) { Kit.Log("연결 거절: " + ex.Code); }
            catch { }
            finally { Known(c); if (!mine) try { c.Close(); } catch { } }
        }

        // ── 연결된 뒤 ──
        Link Adopt(Channel c)
        {
            bool guest = c.Mode == "guest";
            var l = new Link { Ch = c, Who = c.Remote, Guest = guest, Peer = guest ? null : Find(c.Remote.Id) };
            if (!guest && l.Peer == null) { c.Dispose(); throw new WireException("unknown"); }
            string key = guest ? "guest:" + c.Remote.Id : c.Remote.Id;
            Link old = null;
            lock (_lock)
            {
                if (_links.TryGetValue(key, out old) && !old.Ch.Closed)
                {
                    // 양쪽이 동시에 걸어 두 개가 되면: 번호가 작은 기기가 건 쪽을 남김 (양쪽이 같은 결론)
                    bool newMine = c.Initiator, oldMine = old.Ch.Initiator;
                    bool fresh = Mono.True - old.LastRx < 8_000_000_000L;
                    if (newMine != oldMine && fresh)
                    {
                        bool keepMine = string.CompareOrdinal(Me.Id, c.Remote.Id) < 0;
                        if (oldMine == keepMine) { c.Dispose(); return old; }
                    }
                }
                _links[key] = l;
            }
            if (old != null) old.Close();
            if (l.Peer != null)
            {
                l.Peer.Name = c.Remote.Name; l.Peer.Kind = c.Remote.Kind; l.Peer.Seen = DateTime.UtcNow; l.Peer.Fails = 0; l.Peer.LastError = null;
                Save();
            }
            c.ReadTimeout(70000);
            l.Start("mn-send");
            new Thread(() => ReadLoop(l, key)) { IsBackground = true, Name = "mn-read" }.Start();
            var hi = Hello(); hi["addrs"] = guest ? new List<object>() : MyAddrs().Cast<object>().ToList(); l.Send(hi);
            Kit.Log("연결됨: " + l.Who.Kind + (guest ? " (손님)" : "") + (c.Initiator ? " →" : " ←"));
            try { Up?.Invoke(l); } catch (Exception ex) { Kit.Log("연결 처리 오류: " + ex.Message); }
            Changed?.Invoke();
            return l;
        }
        void ReadLoop(Link l, string key)
        {
            string why = "";
            try
            {
                while (!_stop)
                {
                    var m = l.Ch.Read(out var bin); l.LastRx = Mono.True;
                    string t = MiniJson.Str(m, "t");
                    if (t == "ping") { l.Send(MiniJson.O("t", "pong", "x", MiniJson.Num(m, 0, "x"))); continue; }
                    if (t == "pong") { l.Rtt = (Mono.True - MiniJson.Num(m, 0, "x")) / 1e6; continue; }
                    if (t == "forget" && l.Peer != null) { lock (_lock) _peers.RemoveAll(p => p.Id == l.Id); Save(); why = "forget"; break; }
                    if (t == "hi" && l.Peer != null) MergeAddrs(l.Peer, MiniJson.Arr(MiniJson.Get(m, "addrs")));
                    try { Message?.Invoke(l, m, bin); } catch (Exception ex) { Kit.Log("메시지 처리 오류 (" + t + "): " + ex); }
                }
            }
            catch (Exception ex) { why = ex is WireException w ? w.Code : ex.GetType().Name; }
            l.Close();
            bool gone = false;
            lock (_lock) if (_links.TryGetValue(key, out var cur) && cur == l) { _links.Remove(key); gone = true; }
            if (gone) { Kit.Log("연결 끊김: " + l.Who.Kind + " " + why); if (l.Peer != null) l.Peer.NextTry = Mono.True + 2_000_000_000L; try { Down?.Invoke(l); } catch { } Changed?.Invoke(); }
        }
        void MergeAddrs(Peer p, List<object> addrs)
        {
            if (addrs == null) return;
            lock (_lock)
            {
                int at = Math.Min(1, p.Addrs.Count); foreach (var a in addrs.OfType<string>().Take(6)) { var s = Split(a); if (IPAddress.TryParse(s.Key, out var ip) && !IPAddress.IsLoopback(ip) | _loop && !p.Addrs.Contains(a)) p.Addrs.Insert(at++, a); }      // 방금 들은 주소가 옛 주소 열 개에 밀려 버려지지 않게
                if (p.Addrs.Count > 10) p.Addrs.RemoveRange(10, p.Addrs.Count - 10);
            }
            Save();
        }

        // ── 끊긴 기기 다시 잇기 · 살아 있는지 확인 ──
        int _n;
#if LINUX
        /// <summary>할 일이 드물 때는 드물게 깨어남: 연결된 기기가 있거나 찾는 중이면 15초, 아무 기기도 없으면 2분 (연결 · 짝짓기가 바뀌면 바로)</summary>
        void Rest() { if (Mono.Test) return; int k = PairingOpen || _n < 5 ? 1 : Links.Count > 0 || Peers.Any() ? 5 : 40; if (k > 1) { _n -= _n % k; _n += k - 1; } try { _timer.Change(k * 3000, k * 3000); } catch (ObjectDisposedException) { } }
        public void Kick() { try { _timer?.Change(200, 3000); } catch (ObjectDisposedException) { } }
#endif
        void Tick()
        {
            if (_stop) return;
            try
            {
                DropSlow(); _n++;
                if (_n == 1 || _n == 2 || _n == 4 || PairingOpen || _n % 40 == 0) Announce();
                long now = Mono.True;
                foreach (var l in Links)
                {
                    if (now - l.LastRx > 65_000_000_000L) { l.Ch.Dispose(); continue; }
                    if (now - l.LastRx > 20_000_000_000L || _n % 10 == 0) l.Send(MiniJson.O("t", "ping", "x", (double)now));
                }
                foreach (var p in Peers) if (LinkOf(p.Id) == null && !p.Trying && now >= p.NextTry && p.Addrs.Count > 0) ThreadPool.QueueUserWorkItem(_ => TryPeer(p));
            }
            catch (Exception ex) { Kit.Log("연결 관리 오류: " + ex.Message); }
#if LINUX
            Rest();
#endif
        }
        public void Retry(string id) { var p = Find(id); if (p == null) return; p.Fails = 0; p.NextTry = 0; ThreadPool.QueueUserWorkItem(_ => TryPeer(p)); }
        void TryPeer(Peer p, string first = null)
        {
            lock (p) { if (p.Trying || LinkOf(p.Id) != null || _stop) return; p.Trying = true; }
            try
            {
                List<string> addrs; lock (_lock) addrs = p.Addrs.ToList(); if (first != null && addrs.Remove(first)) addrs.Insert(0, first);
                foreach (var a in addrs)
                {
                    TcpClient tcp = null;
                    try
                    {
                        tcp = Dial(Split(a), 2500);
                        var c = Wire.Connect(tcp, Me, "auth", p.Key, -1, w => { if (w.Id != p.Id) throw new WireException("refused"); });
                        lock (_lock) { p.Addrs.Remove(a); p.Addrs.Insert(0, a); }
                        Adopt(c); return;
                    }
                    catch (WireException ex) { tcp?.Close(); p.LastError = ex.Code; if (ex.Code == "unknown") Kit.Log("상대가 이 PC 를 모릅니다 (다시 연결 필요)"); }
                    catch { tcp?.Close(); }
                }
                p.Fails++;
                int[] wait = { 5, 10, 20, 40, 60, 120, 300 };
                p.NextTry = Mono.True + wait[Math.Min(p.Fails - 1, wait.Length - 1)] * 1_000_000_000L;
            }
            finally { p.Trying = false; }
        }
    }
}
