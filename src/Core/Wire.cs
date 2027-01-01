// 기기 사이 연결 (TCP): 첫인사 → 열쇠 만들기 → 암호화한 토막들.  Android 는 core/Wire.kt 가 같은 규칙을 씀 (docs/DESIGN.md)
//   첫인사 = "MUS1" + u16 길이 + JSON {v,id,name,kind,mode,e,n,tid}  ↔  u16 길이 + JSON {v,ok,id,name,kind,e,n | err}
//   방식(mode): auth = 이미 짝지은 기기의 열쇠 · qr = QR 안의 한 번 쓰는 토큰 · guest = 세션 초대 토큰 · pin = 화면의 6자리 코드
//   pin 은 블루투스 LE 보안 연결의 '암호 키 입력' 과 같은 방식: 코드 20비트를 한 비트씩 약속(HMAC) → 공개. 끼어든 쪽이 맞힐 확률 1/1,048,576, 코드는 한 번만 씀
//   열쇠 = HMAC(psk, ECDH 비밀 || 두 첫인사의 해시) → 방향마다 따로. 토막 = u32 길이 + AES-256-GCM(순번 nonce)
using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Sockets;
using System.Text;
using NowKit;
using J = System.Collections.Generic.Dictionary<string, object>;

namespace Midias
{
    public sealed class DevInfo
    {
        public string Id = "", Name = "", Kind = "pc", Ver = "";
        public override string ToString() => Name + " (" + Id + ")";
    }

    public class WireException : IOException
    {
        /// <summary>unknown · closed · locked · code · version · proto · refused</summary>
        public readonly string Code;
        /// <summary>locked: 풀릴 때까지 초 · code: 남은 횟수 (모르면 0)</summary>
        public int Num;
        public WireException(string code, string msg = null) : base(msg ?? code) { Code = code; }
        public WireException(string code, int num) : base(code) { Code = code; Num = num; }
    }

    /// <summary>받는 쪽이 결정하는 것들</summary>
    public interface IDoor
    {
        DevInfo Me { get; }
        byte[] PairKey(string id);
        /// <summary>qr · guest 토큰 찾기 (찾기만 해서는 써 버린 것이 되지 않음)</summary>
        byte[] Token(string mode, string tid);
        /// <summary>QR 의 열쇠를 정말 가진 기기가 확인됐을 때: 한 번만 true</summary>
        bool TakeToken(string tid);
        /// <summary>지금 보여 주는 6자리 코드. 연결 화면을 열지 않았으면 closed, 너무 자주 틀렸으면 locked 를 던짐</summary>
        int PinCode();
        /// <summary>상대가 답을 냈음. 맞았으면 코드를 쓴 것으로 하고, 틀렸으면 세고 code · locked 를 던짐</summary>
        void PinProof(int code, bool ok);
        void Paired(DevInfo who, byte[] key);
    }

    public sealed class Channel : IDisposable
    {
        readonly TcpClient _tcp; readonly Stream _s;
        readonly Gcm _tx, _rx; ulong _nt, _nr; readonly object _sendLock = new object();
        public DevInfo Remote; public string Mode; public bool Initiator;
        public byte[] NewKey;                 // 이번 연결로 새로 짝지었으면 그 열쇠
        public string Address = "";
        volatile bool _closed; public bool Closed => _closed;
        const int MaxFrame = 6 << 20; internal int Limit = 4096;      // 상대가 열쇠를 가졌는지 모르는 동안은 작은 것만 (Trusted 뒤에 큰 것까지)
        internal void Trusted() => Limit = MaxFrame;

        internal Channel(TcpClient tcp, Stream s, byte[] txKey, byte[] rxKey) { _tcp = tcp; _s = s; _tx = new Gcm(txKey); _rx = new Gcm(rxKey); try { Address = ((System.Net.IPEndPoint)tcp.Client.RemoteEndPoint).ToString(); } catch { } }

        static byte[] Nonce(ulong n) { var b = new byte[12]; for (int i = 0; i < 8; i++) b[11 - i] = (byte)(n >> (8 * i)); return b; }

        public void Send(J m) => SendRaw(0, Cr.U(MiniJson.Write(m)), null);
        public void Send(J m, byte[] bin) => SendRaw(1, Cr.U(MiniJson.Write(m)), bin);
        void SendRaw(byte type, byte[] j, byte[] bin)
        {
            int n = type == 0 ? 1 + j.Length : 5 + j.Length + bin.Length;
            var pt = new byte[n]; pt[0] = type;
            if (type == 0) Buffer.BlockCopy(j, 0, pt, 1, j.Length);
            else { pt[1] = (byte)(j.Length >> 24); pt[2] = (byte)(j.Length >> 16); pt[3] = (byte)(j.Length >> 8); pt[4] = (byte)j.Length; Buffer.BlockCopy(j, 0, pt, 5, j.Length); Buffer.BlockCopy(bin, 0, pt, 5 + j.Length, bin.Length); }
            var o = new byte[4 + n + 16]; int len = n + 16;
            o[0] = (byte)(len >> 24); o[1] = (byte)(len >> 16); o[2] = (byte)(len >> 8); o[3] = (byte)len;
            lock (_sendLock)
            {
                if (_closed) throw new IOException("closed");
                _tx.Encrypt(Nonce(_nt++), pt, 0, n, null, 0, 0, o, 4);
                try { _s.Write(o, 0, o.Length); } catch { Dispose(); throw; }
            }
        }

        public J Read(out byte[] bin)
        {
            bin = null;
            var h = new byte[4]; ReadAll(_s, h, 4);
            int len = h[0] << 24 | h[1] << 16 | h[2] << 8 | h[3];
            if (len < 17 || len > Limit) throw new WireException("proto");
            var ct = new byte[len]; ReadAll(_s, ct, len);
            var pt = new byte[len - 16];
            if (!_rx.Decrypt(Nonce(_nr++), ct, 0, len, null, 0, 0, pt, 0)) throw new WireException("refused");
            if (pt[0] == 0) return MiniJson.Obj(MiniJson.Parse(Encoding.UTF8.GetString(pt, 1, pt.Length - 1))) ?? throw new WireException("proto");
            int jl = pt.Length < 5 ? -1 : pt[1] << 24 | pt[2] << 16 | pt[3] << 8 | pt[4];
            if (pt[0] != 1 || jl < 2 || jl > pt.Length - 5) throw new WireException("proto");
            bin = new byte[pt.Length - 5 - jl]; Buffer.BlockCopy(pt, 5 + jl, bin, 0, bin.Length);
            return MiniJson.Obj(MiniJson.Parse(Encoding.UTF8.GetString(pt, 5, jl))) ?? throw new WireException("proto");
        }
        internal static void ReadAll(Stream s, byte[] b, int n) { int o = 0; while (o < n) { int r = s.Read(b, o, n - o); if (r <= 0) throw new EndOfStreamException(); o += r; } }

        public void ReadTimeout(int ms) { try { _tcp.ReceiveTimeout = ms; } catch { } }
        public void Dispose()
        {
            if (_closed) return; _closed = true;
            try { _tcp.Close(); } catch { }
        }
        ~Channel() { _tx?.Dispose(); _rx?.Dispose(); }
    }

    public static class Wire
    {
        public const int Version = 1;
        static readonly byte[] Magic = Encoding.ASCII.GetBytes("MUS1");

        static void WriteHello(Stream s, byte[] j, bool magic)
        {
            var b = new byte[(magic ? 4 : 0) + 2 + j.Length]; int o = 0;
            if (magic) { Buffer.BlockCopy(Magic, 0, b, 0, 4); o = 4; }
            b[o] = (byte)(j.Length >> 8); b[o + 1] = (byte)j.Length; Buffer.BlockCopy(j, 0, b, o + 2, j.Length);
            s.Write(b, 0, b.Length);
        }
        static byte[] ReadHello(Stream s)
        {
            var h = new byte[2]; Channel.ReadAll(s, h, 2); int n = h[0] << 8 | h[1];
            if (n < 2 || n > 4096) throw new WireException("proto");
            var j = new byte[n]; Channel.ReadAll(s, j, n); return j;
        }
        static J Js(byte[] b) { try { return MiniJson.Obj(MiniJson.Parse(Encoding.UTF8.GetString(b))) ?? throw new WireException("proto"); } catch (Exception e) when (!(e is WireException)) { throw new WireException("proto"); } }
        static string Clean(string s, int max) { if (s == null) return ""; var sb = new StringBuilder(); foreach (char c in s) if (!char.IsControl(c) && sb.Length < max) sb.Append(c); return sb.ToString().Trim(); }
        static DevInfo Info(J j) => new DevInfo { Id = Clean(MiniJson.Str(j, "id"), 40), Name = Clean(MiniJson.Str(j, "name"), 60), Kind = Clean(MiniJson.Str(j, "kind"), 12), Ver = Clean(MiniJson.Str(j, "ver"), 20) };

        /// <summary>토큰을 알려 주지 않고 어느 토큰인지 가리키는 이름</summary>
        public static string TokenId(byte[] token) => Cr.Hex(Cr.Hmac(token, Cr.U("midias tid")), 8);

        static void Keys(byte[] psk, byte[] z, byte[] ch, byte[] sh, out byte[] c2s, out byte[] s2c)
        {
            var th = Cr.Sha(ch, sh); var prk = Cr.Hmac(psk, z, th);
            c2s = Cr.Hmac(prk, Cr.U("c2s")); s2c = Cr.Hmac(prk, Cr.U("s2c"));
        }

        // 코드 방식 (pake): 양쪽이 SPAKE2 값을 인사에 넣고, 거는 쪽이 먼저 증거를 보냄. 받는 쪽은 증거를 본 뒤에만 답하므로
        // 증거 없이 끊는 연결은 아무것도 알아내지 못하고(세지 않음), 증거 하나는 코드 하나를 짚어 본 것이 됨(셈).
        static byte[] PakeKey(byte[] w, byte[] common) => Cr.Sha(Cr.U("midias pake key"), w, common);
        static byte[] Proof(byte[] psk, byte[] z, byte[] ch, byte[] sh) => Cr.Hmac(psk, Cr.U("midias pake proof"), z, Cr.Sha(ch, sh));
        static void Refused(J r, string mode)
        {
            string e = Clean(MiniJson.Str(r, "err"), 20); if (e == "" || e == "proto" && mode == "pake") e = e == "" ? "refused" : "version";   // 0.9.0 은 pake 를 모름
            throw new WireException(e, (int)Math.Max(0, Math.Min(3600, MiniJson.Num(r, 0, "num"))));
        }

        /// <summary>거는 쪽. pake 방식이면 code, 아니면 psk(짝 열쇠 또는 토큰)</summary>
        public static Channel Connect(TcpClient tcp, DevInfo me, string mode, byte[] psk, int code = -1, Action<DevInfo> expect = null)
        {
            tcp.NoDelay = true; tcp.SendTimeout = 10000; tcp.ReceiveTimeout = 15000;
            var s = tcp.GetStream();
            using (var k = new Ecdh())
            {
                var hj = MiniJson.O("v", Version, "id", me.Id, "name", me.Name, "kind", me.Kind, "ver", Kit.Version, "mode", mode, "e", Cr.B64(k.Pub), "n", Cr.B64(Cr.Rand(16)));
                if (mode == "qr" || mode == "guest") hj["tid"] = TokenId(psk);
                byte[] w = null, sec = null; if (mode == "pake") { w = Pake.W(code); sec = Pake.Secret(); hj["p"] = Cr.B64(Pake.Share(sec, w, true)); }
                var ch = Cr.U(MiniJson.Write(hj)); WriteHello(s, ch, true);
                var sh = ReadHello(s); var r = Js(sh);
                if (!MiniJson.Bool(r, false, "ok")) Refused(r, mode);
                var who = Info(r); expect?.Invoke(who);
                var e2 = Cr.UnB64(MiniJson.Str(r, "e"));
                var z = k.Derive(e2);
                if (mode == "pake")
                {
                    try { psk = PakeKey(w, Pake.Common(sec, w, Cr.UnB64(MiniJson.Str(r, "p")), true)); } catch (System.Security.Cryptography.CryptographicException) { throw new WireException("proto"); }
                    s.Write(Proof(psk, z, ch, sh), 0, 32); var a = Js(ReadHello(s)); if (!MiniJson.Bool(a, false, "ok")) Refused(a, mode);
                }
                Keys(psk, z, ch, sh, out var c2s, out var s2c);
                var c = new Channel(tcp, s, c2s, s2c) { Remote = who, Mode = mode, Initiator = true };
                try
                {
                    c.Send(MiniJson.O("t", "ok"));
                    var m = c.Read(out _);
                    if (MiniJson.Str(m, "t") != "ok") throw new WireException("proto");
                    if (mode == "pake" || mode == "qr") { c.NewKey = Cr.UnB64(MiniJson.Str(m, "key")); if (c.NewKey == null || c.NewKey.Length != 32) throw new WireException("proto"); }
                    c.Trusted(); return c;
                }
                catch { c.Dispose(); throw; }
            }
        }

        /// <summary>받는 쪽. "MUS1" 은 이미 읽었음</summary>
        public static Channel Accept(TcpClient tcp, IDoor door)
        {
            tcp.NoDelay = true; tcp.SendTimeout = 10000; tcp.ReceiveTimeout = 15000;
            var s = tcp.GetStream();
            var ch = ReadHello(s); var hj = Js(ch); var who = Info(hj);
            string mode = MiniJson.Str(hj, "mode"); byte[] psk = null; int code = -1;
            void Fail(string err, int num = 0) { WriteHello(s, Cr.U(MiniJson.Write(MiniJson.O("v", Version, "ok", false, "err", err, "num", num))), false); throw new WireException(err, num); }
            if ((int)MiniJson.Num(hj, 0, "v") != Version) Fail("version");
            if (who.Id.Length < 8 || who.Id == door.Me.Id) Fail("proto");
            if (mode == "auth") { psk = door.PairKey(who.Id); if (psk == null) Fail("unknown"); }
            else if (mode == "qr" || mode == "guest") { psk = door.Token(mode, MiniJson.Str(hj, "tid")); if (psk == null) Fail("closed"); }
            else if (mode == "pake") { try { code = door.PinCode(); } catch (WireException e) { Fail(e.Code, e.Num); } }
            else if (mode == "pin") Fail("version");   // 0.9.0 의 코드 방식 (틀릴 때마다 조금씩 새어서 버림)
            else Fail("proto");
            using (var k = new Ecdh())
            {
                var me = door.Me; var hello = MiniJson.O("v", Version, "ok", true, "id", me.Id, "name", me.Name, "kind", me.Kind, "ver", Kit.Version, "e", Cr.B64(k.Pub), "n", Cr.B64(Cr.Rand(16)));
                if (mode == "pake")
                {
                    byte[] w = Pake.W(code), sec = Pake.Secret();
                    try { psk = PakeKey(w, Pake.Common(sec, w, Cr.UnB64(MiniJson.Str(hj, "p")), false)); } catch (System.Security.Cryptography.CryptographicException) { Fail("proto"); }
                    hello["p"] = Cr.B64(Pake.Share(sec, w, false));
                }
                var sh = Cr.U(MiniJson.Write(hello));
                WriteHello(s, sh, false);
                var e1 = Cr.UnB64(MiniJson.Str(hj, "e")); var z = k.Derive(e1);
                if (mode == "pake")
                {
                    var proof = new byte[32]; Channel.ReadAll(s, proof, 32);
                    try { door.PinProof(code, Cr.Same(proof, Proof(psk, z, ch, sh))); } catch (WireException e) { Fail(e.Code, e.Num); }
                    WriteHello(s, Cr.U(MiniJson.Write(MiniJson.O("ok", true))), false);
                }
                Keys(psk, z, ch, sh, out var c2s, out var s2c);
                var c = new Channel(tcp, s, s2c, c2s) { Remote = who, Mode = mode };
                try
                {
                    if (MiniJson.Str(c.Read(out _), "t") != "ok") throw new WireException("proto");
                    if (mode == "qr" && !door.TakeToken(MiniJson.Str(hj, "tid"))) throw new WireException("closed");
                    var ok = MiniJson.O("t", "ok");
                    if (mode == "pake" || mode == "qr") { c.NewKey = Cr.Rand(32); ok["key"] = Cr.B64(c.NewKey); door.Paired(who, c.NewKey); }
                    c.Send(ok);
                    c.Trusted(); return c;
                }
                catch { c.Dispose(); throw; }
            }
        }
    }
}
