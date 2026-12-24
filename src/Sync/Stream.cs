// MusiConnect 소리 나르기 (UDP + AES-256-GCM). 토막 = [종류 1][스트림 4][자리 1][순번 8] + 암호문 + 인증 16
//   1 소리 (주인 → 모두)  · 2 시계 묻기 (받는 쪽 → 주인) · 3 시계 답 · 4 빠진 것 다시 (받는 쪽 → 주인)
// Android sync/Stream.kt 와 같은 형식
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using Concentus;
using Concentus.Enums;

namespace Midias.Sync
{
    public static class Pkt
    {
        public const int Head = 14, Audio = 1, Ping = 2, Pong = 3, Nack = 4;
        static byte[] Nonce(byte[] h) { var n = new byte[12]; n[0] = h[0]; n[1] = h[5]; Buffer.BlockCopy(h, 6, n, 4, 8); return n; }
        public static byte[] Seal(Gcm g, int type, uint stream, int slot, ulong seq, byte[] body, int len)
        {
            var o = new byte[Head + len + 16]; o[0] = (byte)type; W32(o, 1, stream); o[5] = (byte)slot; W64(o, 6, seq);
            lock (g) g.Encrypt(Nonce(o), body, 0, len, o, 0, Head, o, Head);
            return o;
        }
        public static byte[] Open(Gcm g, byte[] b, int n)
        {
            if (n < Head + 16) return null; var pt = new byte[n - Head - 16];
            lock (g) return g.Decrypt(Nonce(b), b, Head, n - Head, b, 0, Head, pt, 0) ? pt : null;
        }
        public static void W32(byte[] b, int o, uint v) { b[o] = (byte)(v >> 24); b[o + 1] = (byte)(v >> 16); b[o + 2] = (byte)(v >> 8); b[o + 3] = (byte)v; }
        public static uint R32(byte[] b, int o) => (uint)(b[o] << 24 | b[o + 1] << 16 | b[o + 2] << 8 | b[o + 3]);
        public static void W64(byte[] b, int o, ulong v) { W32(b, o, (uint)(v >> 32)); W32(b, o + 4, (uint)v); }
        public static ulong R64(byte[] b, int o) => (ulong)R32(b, o) << 32 | R32(b, o + 4);
    }

    /// <summary>소리 형식: opus = 20 ms, pcm = 5 ms (16비트 원음)</summary>
    public sealed class Codec
    {
        public string Name = "opus"; public int Kbps = 192;
        public int Frame => Name == "pcm" ? 240 : 960;
    }

    public sealed class FrameEncoder
    {
        readonly Codec _c; readonly IOpusEncoder _e; float[] _f; readonly byte[] _o = new byte[4000];
        /// <summary>Opus 부호기가 늦추는 샘플 수. 이만큼 앞당겨 넣어서, 풀면 제자리에 놓임</summary>
        public int Delay { get; private set; }
        public FrameEncoder(Codec c)
        {
            _c = c; if (c.Name == "pcm") return;
            _e = OpusCodecFactory.CreateEncoder(48000, 2, OpusApplication.OPUS_APPLICATION_AUDIO); _e.Bitrate = c.Kbps * 1000; _e.UseVBR = true; _e.Complexity = 7; _e.SignalType = OpusSignal.OPUS_SIGNAL_MUSIC;
            Delay = _e.Lookahead;
        }
        /// <summary>index 부터 한 프레임을 Ring 에서 읽어 부호화</summary>
        public byte[] Encode(Ring r, long index)
        {
            int n = _c.Frame; if (_f == null) _f = new float[n * 2];
            for (int i = 0; i < n; i++) r.Get(index + Delay + i, out _f[i * 2], out _f[i * 2 + 1]);
            if (_c.Name == "pcm") { var b = new byte[n * 4]; for (int i = 0; i < n * 2; i++) { int v = (int)Math.Round(_f[i] * 32767f); v = v > 32767 ? 32767 : v < -32768 ? -32768 : v; b[i * 2] = (byte)v; b[i * 2 + 1] = (byte)(v >> 8); } return b; }
            int len = _e.Encode(_f.AsSpan(), n, _o.AsSpan(), _o.Length); var x = new byte[len]; Buffer.BlockCopy(_o, 0, x, 0, len); return x;
        }
    }

    public sealed class FrameDecoder
    {
        readonly Codec _c; readonly IOpusDecoder _d; readonly float[] _f; float _hold = 0;
        public FrameDecoder(Codec c) { _c = c; _f = new float[c.Frame * 2]; if (c.Name != "pcm") _d = OpusCodecFactory.CreateDecoder(48000, 2); }
        /// <summary>data 가 null 이면 (끝내 안 온 토막) 자연스럽게 메움</summary>
        public float[] Decode(byte[] data, int off, int len)
        {
            int n = _c.Frame;
            if (_d == null)
            {
                if (data != null && len == n * 4) { for (int i = 0; i < n * 2; i++) _f[i] = (short)(data[off + i * 2] | data[off + i * 2 + 1] << 8) / 32767f; _hold = 1; }
                else { for (int i = 0; i < n; i++) { float g = _hold * (1 - i / (float)n); _f[i * 2] *= g; _f[i * 2 + 1] *= g; } _hold = 0; }
                return _f;
            }
            try
            {
                int got = data != null ? _d.Decode(new ReadOnlySpan<byte>(data, off, len), _f.AsSpan(), n, false) : _d.Decode(ReadOnlySpan<byte>.Empty, _f.AsSpan(), n, false);
                if (got < n) Array.Clear(_f, got * 2, (n - got) * 2);
            }
            catch { Array.Clear(_f, 0, _f.Length); }
            return _f;
        }
    }

    /// <summary>보내기. 시험용으로 일부러 잃고 늦출 수 있음 (MIDIAS_TEST_NET=잃는 %:흔들림 ms:기본 지연 ms)</summary>
    public sealed class Net
    {
        readonly UdpClient _u; readonly double _loss, _jit, _delay; readonly Random _r = new Random(7); readonly bool _bad; long _n;
        readonly SortedDictionary<long, KeyValuePair<byte[], IPEndPoint>> _q = new SortedDictionary<long, KeyValuePair<byte[], IPEndPoint>>();
        public Net(UdpClient u, string spec = null)
        {
            _u = u; spec = spec ?? Mono.Env("MIDIAS_TEST_NET"); if (string.IsNullOrEmpty(spec)) return;
            var p = spec.Split(':').Select(x => double.Parse(x, System.Globalization.CultureInfo.InvariantCulture)).ToArray(); _loss = p[0]; _jit = p[1]; _delay = p.Length > 2 ? p[2] : 0; _bad = true;
            new Thread(Pump) { IsBackground = true, Name = "mn-badnet" }.Start();
        }
        public void Send(byte[] b, IPEndPoint to)
        {
            if (!_bad) { try { _u.Send(b, b.Length, to); } catch { } return; }
            lock (_q)
            {
                if (_r.NextDouble() * 100 < _loss) return;
                double j = _r.NextDouble(); j = j < 0.9 ? j * _jit * 0.5 : _jit * (0.5 + (j - 0.9) * 5);   // 대개 조금, 가끔 많이
                long at = (Mono.True + (long)((_delay + j) * 1e6)) / 1000 * 1000 + _n++ % 1000;           // 같은 시각이 겹치지 않게
                _q[at] = new KeyValuePair<byte[], IPEndPoint>(b, to);
            }
        }
        void Pump()
        {
            while (true)
            {
                Thread.Sleep(1);
                while (true)
                {
                    KeyValuePair<byte[], IPEndPoint> x;
                    lock (_q) { if (_q.Count == 0) break; var f = _q.First(); if (f.Key > Mono.True) break; x = f.Value; _q.Remove(f.Key); }
                    try { _u.Send(x.Key, x.Key.Length, x.Value); } catch { }
                }
            }
        }
    }

    public sealed class Receiver
    {
        public string Id, Name; public int Slot; public IPEndPoint Ep; public long LastRx; public ulong Seq;   // Seq = 마지막 시계 물음의 순번
        public Action<long, float[]> Web;    // 브라우저: 20 ms 원음을 WebSocket 으로
        public long Resent;
    }

    /// <summary>주인: 시간줄을 토막으로 만들어 모두에게 보내고, 시계 물음 · 다시 보내기 요청에 답함</summary>
    public sealed class StreamHost : IDisposable
    {
        public readonly uint Id; public readonly byte[] Key; public readonly Codec Codec; public readonly Ring Ring;
        readonly Gcm _g; readonly Net _net; readonly FrameEncoder _enc; readonly byte[][] _sent = new byte[1024][]; readonly long[] _sentSeq = new long[1024];
        readonly object _lock = new object(); readonly List<Receiver> _rx = new List<Receiver>(); long _next = -1, _webNext = -1; int _slot;
        public long Packets, Bytes;
        public StreamHost(Net net, Codec c, Ring ring)
        {
            _net = net; Codec = c; Ring = ring; Key = Cr.Rand(32); Id = BitConverter.ToUInt32(Cr.Rand(4), 0) | 1; _g = new Gcm(Key); _enc = new FrameEncoder(c);
            for (int i = 0; i < _sentSeq.Length; i++) _sentSeq[i] = -1;
        }
        public List<Receiver> Receivers { get { lock (_lock) return _rx.ToList(); } }
        public Receiver Add(string id, string name) { lock (_lock) { _rx.RemoveAll(r => r.Id == id); if (_slot >= 254) throw new InvalidOperationException("too many"); var x = new Receiver { Id = id, Name = name, Slot = ++_slot, LastRx = Mono.True }; _rx.Add(x); return x; } }
        public void Remove(string id) { lock (_lock) _rx.RemoveAll(r => r.Id == id); }

        /// <summary>시간줄이 frontier 앞까지 채워졌음: 꽉 찬 프레임을 보냄</summary>
        public void Advance(long frontier)
        {
            int f = Codec.Frame;
            if (_next < 0) _next = Math.Max(0, frontier / f - 1);
            if (frontier - _next * f > Ring.Capacity / 2) _next = frontier / f - 1;   // 오래 멈췄다 깨어남
            while ((_next + 1) * f + _enc.Delay <= frontier)
            {
                var p = _enc.Encode(Ring, _next * f); var body = new byte[p.Length + 1]; Buffer.BlockCopy(p, 0, body, 1, p.Length);
                var b = Pkt.Seal(_g, Pkt.Audio, Id, 0, (ulong)_next, body, body.Length);
                lock (_lock)
                {
                    int i = (int)(_next & 1023); _sent[i] = b; _sentSeq[i] = _next;
                    foreach (var r in _rx) if (r.Ep != null) { _net.Send(b, r.Ep); Packets++; Bytes += b.Length; }
                }
                _next++;
            }
            List<Receiver> web; lock (_lock) web = _rx.Where(r => r.Web != null).ToList();
            if (web.Count == 0) { _webNext = -1; return; }
            if (_webNext < 0 || frontier - _webNext * 960 > Ring.Capacity / 2) _webNext = Math.Max(0, frontier / 960 - 1);
            while ((_webNext + 1) * 960 <= frontier)
            {
                var s = new float[1920]; for (int i = 0; i < 960; i++) Ring.Get(_webNext * 960 + i, out s[i * 2], out s[i * 2 + 1]);
                foreach (var r in web) try { r.Web(_webNext, s); } catch { }
                _webNext++;
            }
        }

        public void OnPacket(byte[] b, IPEndPoint from, long at)
        {
            int slot = b[5]; Receiver r; lock (_lock) r = _rx.FirstOrDefault(x => x.Slot == slot); if (r == null) return;
            var m = Pkt.Open(_g, b, b.Length); if (m == null) return;
            if (b[0] == Pkt.Ping && m.Length >= 8)
            {
                // 엿들은 토막을 다시 보내도 무시: 같은 순번으로 두 번 답하면 암호가 약해지고, 소리가 그 주소로 가 버림
                ulong q = Pkt.R64(b, 6); lock (_lock) { if (q <= r.Seq) return; r.Seq = q; } r.LastRx = Mono.True;
                r.Ep = from; var o = new byte[24]; Buffer.BlockCopy(m, 0, o, 0, 8); Pkt.W64(o, 8, (ulong)at); Pkt.W64(o, 16, (ulong)Mono.Now);
                _net.Send(Pkt.Seal(_g, Pkt.Pong, Id, slot, q, o, 24), from);
            }
            else if (b[0] == Pkt.Nack && r.Ep != null)
            {
                for (int i = 0; i + 8 <= m.Length && i < 8 * 64; i += 8)
                {
                    long q = (long)Pkt.R64(m, i); byte[] s = null; lock (_lock) if (q >= 0 && _sentSeq[(int)(q & 1023)] == q) s = _sent[(int)(q & 1023)];
                    if (s != null) { _net.Send(s, r.Ep); r.Resent++; }
                }
            }
        }
        public void Dispose() { lock (_g) _g.Dispose(); }
    }

    /// <summary>받는 쪽: 토막을 모아 순서대로 풀어 시간줄에 얹음 + 주인 시계와 맞추기</summary>
    public sealed class StreamClient : IDisposable
    {
        public readonly uint Id; public readonly Codec Codec; public readonly Ring Ring = new Ring(); public readonly ClockSync Clock = new ClockSync();
        readonly int _slot; readonly Gcm _g; readonly Net _net; readonly IPEndPoint _host; readonly FrameDecoder _dec;
        readonly Dictionary<long, byte[]> _pk = new Dictionary<long, byte[]>(); readonly Dictionary<long, long> _asked = new Dictionary<long, long>(); readonly object _lock = new object();
        long _max = -1, _next = -1; ulong _seq; volatile bool _stop; readonly Thread _t;
        public double T0;                        // 0번 샘플이 나와야 할 시각 (주인 시계 ns)
        public long Got, Lost, Late, Asked; public int BufMs = 500; public long LastAudio;
        public StreamClient(Net net, IPEndPoint host, uint id, byte[] key, int slot, Codec c, double t0, int bufMs)
        {
            _net = net; _host = host; Id = id; _slot = slot; Codec = c; T0 = t0; BufMs = bufMs; _g = new Gcm(key); _dec = new FrameDecoder(c);
            _t = new Thread(Loop) { IsBackground = true, Name = "mn-stream", Priority = ThreadPriority.AboveNormal }; _t.Start();
        }
        public void OnPacket(byte[] b, IPEndPoint from, long at)
        {
            if (_stop || !from.Address.Equals(_host.Address)) return;
            var m = Pkt.Open(_g, b, b.Length); if (m == null) return; long q = (long)Pkt.R64(b, 6);
            if (b[0] == Pkt.Pong && m.Length == 24) { Clock.Add(Pkt.R64(m, 0), Pkt.R64(m, 8), Pkt.R64(m, 16), at); return; }
            if (b[0] != Pkt.Audio || q < 0) return;
            lock (_lock)
            {
                Got++; LastAudio = Mono.True;
                if (_max >= 0 && q < _max - 4096) { Late++; return; }   // 순번은 앞으로만 감 (옛 토막을 다시 보낸 것)
                if (_max >= 0 && q - _max > 4096) { _pk.Clear(); _asked.Clear(); _next = -1; _max = q; }   // 주인이 멈췄다 이어 감
                if (_next >= 0 && q < _next) { Late++; return; }
                _pk[q] = m; if (q > _max) _max = q;
            }
        }
        /// <summary>지금 나와야 할 샘플 번호</summary>
        public double IndexAt(double localNs) => (Clock.ToRemote(localNs) - T0) * (Ring.Rate / 1e9);
        void Loop()
        {
            long nextPing = 0; int pings = 0; long nextNack = 0;
            while (!_stop)
            {
                Thread.Sleep(4); long now = Mono.True;
                try
                {
                    if (now >= nextPing)
                    {
                        var b = new byte[8]; Pkt.W64(b, 0, (ulong)Mono.Now); _net.Send(Pkt.Seal(_g, Pkt.Ping, Id, _slot, ++_seq, b, 8), _host);
                        pings++; nextPing = now + (pings < 12 ? 25_000_000L : pings < 40 ? 250_000_000L : 500_000_000L);
                    }
                    if (!Clock.Ready) continue;
                    int f = Codec.Frame; double play = IndexAt(Mono.Now); double lead = Math.Min(BufMs * 0.4, 80) * 48;
                    if (now >= nextNack) { nextNack = now + 10_000_000L; AskMissing(play / f, now); }
                    // 나올 시각이 lead 안으로 들어온 프레임을 푼다 (그때까지 안 온 것은 메움)
                    long due = (long)Math.Floor((play + lead) / f);
                    while (true)
                    {
                        byte[] p; long q;
                        lock (_lock)
                        {
                            if (_next < 0)
                            {
                                if (_pk.Count == 0) break;
                                _next = Math.Max(_pk.Keys.Min(), (long)Math.Floor(play / f));
                                foreach (var k in _pk.Keys.Where(k => k < _next).ToList()) _pk.Remove(k);
                            }
                            if (_next * f < play - 48000) { _next = (long)(play / f); foreach (var k in _pk.Keys.Where(k => k < _next).ToList()) _pk.Remove(k); }
                            q = _next; bool has = _pk.TryGetValue(q, out p);
                            if (has ? q > due + 48000L * 3 / f : q > due || q > _max) break;
                            _pk.Remove(q); _asked.Remove(q); _next++; if (!has) Lost++;
                        }
                        var s = _dec.Decode(p, 1, p == null ? 0 : p.Length - 1); Ring.Write(q * f, s, 0, f);
                    }
                }
                catch (ObjectDisposedException) { return; }
                catch (Exception ex) { NowKit.Kit.Log("스트림 오류: " + ex.Message); Thread.Sleep(50); }
            }
            lock (_g) _g.Dispose();
        }
        void AskMissing(double playFrame, long now)
        {
            List<long> miss = null;
            lock (_lock)
            {
                if (_next < 0) return;
                for (long q = Math.Max(_next, (long)playFrame); q < _max && (miss == null || miss.Count < 48); q++)
                {
                    if (_pk.ContainsKey(q)) continue;
                    if (_asked.TryGetValue(q, out long t) && now - t < 40_000_000L) continue;
                    _asked[q] = now; (miss = miss ?? new List<long>()).Add(q);
                }
                if (_asked.Count > 2000) _asked.Clear();
            }
            if (miss == null) return; Asked += miss.Count;
            var b = new byte[miss.Count * 8]; for (int i = 0; i < miss.Count; i++) Pkt.W64(b, i * 8, (ulong)miss[i]);
            _net.Send(Pkt.Seal(_g, Pkt.Nack, Id, _slot, ++_seq, b, b.Length), _host);
        }
        public double BufferedMs { get { lock (_lock) return _max < 0 ? 0 : (_max * Codec.Frame - IndexAt(Mono.Now)) / 48; } }
        public void Dispose() { _stop = true; }
    }
}
