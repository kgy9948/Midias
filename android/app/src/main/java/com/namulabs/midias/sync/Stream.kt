// MusiConnect 소리 나르기 (UDP + AES-256-GCM). 형식은 PC src/Sync/Stream.cs 와 같음
//   토막 = [종류 1][스트림 4][자리 1][순번 8] + 암호문 + 인증 16.  1 소리 · 2 시계 묻기 · 3 시계 답 · 4 빠진 것 다시
package com.namulabs.midias.sync

import com.namulabs.midias.Log
import com.namulabs.midias.core.Cr
import com.namulabs.midias.core.Gcm
import com.namulabs.midias.core.Mono
import io.github.jaredmdobson.concentus.OpusApplication
import io.github.jaredmdobson.concentus.OpusDecoder
import io.github.jaredmdobson.concentus.OpusEncoder
import io.github.jaredmdobson.concentus.OpusSignal
import java.net.DatagramPacket
import java.net.DatagramSocket
import java.net.InetSocketAddress
import kotlin.concurrent.thread
import kotlin.math.abs
import kotlin.math.floor
import kotlin.math.roundToInt

object Pkt {
    const val HEAD = 14; const val AUDIO = 1; const val PING = 2; const val PONG = 3; const val NACK = 4
    private fun nonce(h: ByteArray) = ByteArray(12).also { it[0] = h[0]; it[1] = h[5]; h.copyInto(it, 4, 6, 14) }
    fun seal(g: Gcm, type: Int, stream: Int, slot: Int, seq: Long, body: ByteArray): ByteArray { val o = ByteArray(HEAD + body.size + 16); o[0] = type.toByte(); w32(o, 1, stream); o[5] = slot.toByte(); w64(o, 6, seq); g.seal(nonce(o), body, 0, body.size, o, HEAD, o, HEAD); return o }
    fun open(g: Gcm, b: ByteArray, n: Int): ByteArray? { if (n < HEAD + 16) return null; return g.open(nonce(b), b, HEAD, n - HEAD, b, HEAD) }
    fun w32(b: ByteArray, o: Int, v: Int) { for (i in 0 until 4) b[o + i] = (v ushr (24 - 8 * i)).toByte() }
    fun r32(b: ByteArray, o: Int): Int { var v = 0; for (i in 0 until 4) v = v shl 8 or (b[o + i].toInt() and 255); return v }
    fun w64(b: ByteArray, o: Int, v: Long) { for (i in 0 until 8) b[o + i] = (v ushr (56 - 8 * i)).toByte() }
    fun r64(b: ByteArray, o: Int): Long { var v = 0L; for (i in 0 until 8) v = v shl 8 or (b[o + i].toLong() and 255); return v }
}

/** opus = 20 ms, pcm = 5 ms (16비트 원음) */
class Codec(val name: String = "opus", val kbps: Int = 192) { val frame get() = if (name == "pcm") 240 else 960 }

class FrameEncoder(private val c: Codec) {
    private val e = if (c.name == "pcm") null else OpusEncoder(48000, 2, OpusApplication.OPUS_APPLICATION_AUDIO).apply { bitrate = c.kbps * 1000; useVBR = true; complexity = 5; signalType = OpusSignal.OPUS_SIGNAL_MUSIC }
    val delay = e?.lookahead ?: 0; private val s = ShortArray(c.frame * 2); private val o = ByteArray(4000)
    fun encode(r: Ring, index: Long): ByteArray {
        for (i in 0 until c.frame) { s[i * 2] = sh(r.l(index + delay + i)); s[i * 2 + 1] = sh(r.r(index + delay + i)) }
        if (e == null) return ByteArray(c.frame * 4) { i -> val v = s[i / 2].toInt(); (if (i and 1 == 0) v else v shr 8).toByte() }
        return o.copyOf(e.encode(s, 0, c.frame, o, 0, o.size))
    }
    private fun sh(f: Float) = (f * 32767f).roundToInt().coerceIn(-32768, 32767).toShort()
}

class FrameDecoder(private val c: Codec) {
    private val d = if (c.name == "pcm") null else OpusDecoder(48000, 2); private val f = FloatArray(c.frame * 2); private val s = ShortArray(c.frame * 2); private var hold = 0f
    /** len < 0 = 끝내 안 온 토막 → 자연스럽게 메움 */
    fun decode(b: ByteArray?, off: Int, len: Int): FloatArray {
        val n = c.frame
        if (d == null) { if (b != null && len == n * 4) { for (i in 0 until n * 2) f[i] = ((b[off + i * 2].toInt() and 255) or (b[off + i * 2 + 1].toInt() shl 8)).toShort() / 32767f; hold = 1f } else { for (i in 0 until n) { val g = hold * (1 - i / n.toFloat()); f[i * 2] *= g; f[i * 2 + 1] *= g }; hold = 0f }; return f }
        val got = runCatching { if (b != null) d!!.decode(b, off, len, s, 0, n, false) else d!!.decode(null, 0, 0, s, 0, n, false) }.getOrDefault(0)
        for (i in 0 until n * 2) f[i] = if (i < got * 2) s[i] / 32768f else 0f; return f
    }
}

class Receiver(val id: String, val name: String, val slot: Int) { @Volatile var ep: InetSocketAddress? = null; var seq = 0L; @Volatile var lastRx = Mono.now; var resent = 0L }

private fun DatagramSocket.put(b: ByteArray, to: InetSocketAddress) { runCatching { send(DatagramPacket(b, b.size, to)) } }

/** 주인: 시간줄을 토막으로 만들어 모두에게 보내고, 시계 물음 · 다시 보내기 요청에 답함 */
class StreamHost(private val sock: DatagramSocket, val codec: Codec, private val ring: Ring) {
    val key = Cr.rand(32); val id = Pkt.r32(Cr.rand(4), 0) or 1; private val g = Gcm(key); private val enc = FrameEncoder(codec); private val sent = arrayOfNulls<ByteArray>(1024); private val sentSeq = LongArray(1024) { -1 }
    private val rx = ArrayList<Receiver>(); private var next = -1L; private var slot = 0; @Volatile var bytes = 0L
    @Synchronized fun add(id: String, name: String): Receiver { rx.removeAll { it.id == id }; check(slot < 254); return Receiver(id, name, ++slot).also { rx += it } }
    @Synchronized fun remove(id: String) { rx.removeAll { it.id == id } }
    fun advance(front: Long) {
        val f = codec.frame; if (next < 0) next = maxOf(0, front / f - 1); if (front - next * f > ring.capacity / 2) next = front / f - 1
        while ((next + 1) * f + enc.delay <= front) {
            val b = Pkt.seal(g, Pkt.AUDIO, id, 0, next, byteArrayOf(0) + enc.encode(ring, next * f)); val to: List<InetSocketAddress>
            synchronized(this) { val i = (next and 1023).toInt(); sent[i] = b; sentSeq[i] = next; to = rx.mapNotNull { it.ep } }
            to.forEach { sock.put(b, it); bytes += b.size }; next++
        }
    }
    fun onPacket(b: ByteArray, n: Int, from: InetSocketAddress, at: Long) {
        val sl = b[5].toInt() and 255; val r = synchronized(this) { rx.find { it.slot == sl } } ?: return; val m = Pkt.open(g, b, n) ?: return
        // 엿들은 토막을 다시 보내도 무시 (순번은 앞으로만)
        if (b[0].toInt() == Pkt.PING && m.size >= 8) { val q = Pkt.r64(b, 6); synchronized(this) { if (q <= r.seq) return; r.seq = q }; r.lastRx = Mono.now; r.ep = from; val o = ByteArray(24); m.copyInto(o, 0, 0, 8); Pkt.w64(o, 8, at); Pkt.w64(o, 16, Mono.now); sock.put(Pkt.seal(g, Pkt.PONG, id, sl, q, o), from) }
        else if (b[0].toInt() == Pkt.NACK) r.ep?.let { ep -> for (i in 0 until minOf(m.size / 8, 64)) { val q = Pkt.r64(m, i * 8); val s = synchronized(this) { if (q >= 0 && sentSeq[(q and 1023).toInt()] == q) sent[(q and 1023).toInt()] else null }; if (s != null) { sock.put(s, ep); r.resent++ } } }
    }
}

/** 받는 쪽: 토막을 모아 순서대로 풀어 시간줄에 얹음 + 주인 시계와 맞추기 */
class StreamClient(private val sock: DatagramSocket, private val host: InetSocketAddress, val id: Int, key: ByteArray, private val slot: Int, val codec: Codec, @Volatile var t0: Double, @Volatile var bufMs: Int) {
    val ring = Ring(); val clock = ClockSync(); private val g = Gcm(key); private val dec = FrameDecoder(codec); private val pk = HashMap<Long, ByteArray>(); private val asked = HashMap<Long, Long>(); private val lock = Any()
    private var max = -1L; private var next = -1L; private var seq = 0L; @Volatile private var stop = false; @Volatile var lost = 0L; @Volatile var got = 0L
    init { thread(name = "mn-stream", isDaemon = true) { android.os.Process.setThreadPriority(android.os.Process.THREAD_PRIORITY_AUDIO); loop() } }
    fun onPacket(b: ByteArray, n: Int, from: InetSocketAddress, at: Long) {
        if (stop || from.address != host.address) return; val m = Pkt.open(g, b, n) ?: return; val q = Pkt.r64(b, 6); val type = b[0].toInt()
        if (type == Pkt.PONG && m.size == 24) { clock.add(Pkt.r64(m, 0).toDouble(), Pkt.r64(m, 8).toDouble(), Pkt.r64(m, 16).toDouble(), at.toDouble()); return }
        if (type != Pkt.AUDIO || q < 0) return
        synchronized(lock) { got++; if (max >= 0 && q < max - 4096) return; if (max >= 0 && q - max > 4096) { pk.clear(); asked.clear(); next = -1; max = q }; if (next >= 0 && q < next) return; pk[q] = m; if (q > max) max = q }
    }
    fun indexAt(local: Double) = (clock.toRemote(local) - t0) * (Ring.RATE / 1e9)
    private fun loop() {
        var nextPing = 0L; var pings = 0; var nextNack = 0L; val f = codec.frame; val start = Mono.now
        while (!stop) try {
            Thread.sleep(5); val now = Mono.now - start
            if (now >= nextPing) { val b = ByteArray(8); Pkt.w64(b, 0, Mono.now); sock.put(Pkt.seal(g, Pkt.PING, id, slot, ++seq, b), host); pings++; nextPing = now + if (pings < 12) 25_000_000L else if (pings < 40) 250_000_000L else 500_000_000L }
            if (!clock.ready) continue
            val play = indexAt(Mono.now.toDouble()); val lead = minOf(bufMs * 0.4, 80.0) * 48; if (now >= nextNack) { nextNack = now + 10_000_000L; askMissing(play / f, now) }
            val due = floor((play + lead) / f).toLong()
            while (true) {
                var p: ByteArray?; val q: Long
                synchronized(lock) {
                    if (next < 0 && pk.isNotEmpty()) { next = maxOf(pk.keys.min(), floor(play / f).toLong()); pk.keys.removeAll { it < next } }
                    if (next >= 0 && next * f < play - 48000) { next = (play / f).toLong(); pk.keys.removeAll { it < next } }
                    q = next; p = pk[q]; val go = next >= 0 && !(if (p != null) q > due + 48000L * 3 / f else q > due || q > max)
                    if (!go) p = null else { pk.remove(q); asked.remove(q); next++; if (p == null) lost++ }
                    if (!go) return@synchronized null else Unit
                } ?: break
                val x = p; ring.write(q * f, if (x != null) dec.decode(x, 1, x.size - 1) else dec.decode(null, 0, 0), 0, f)
            }
        } catch (_: InterruptedException) { return } catch (e: Exception) { if (stop) return; Log.err("스트림", e); Thread.sleep(50) }
    }
    private fun askMissing(playFrame: Double, now: Long) {
        val miss = ArrayList<Long>()
        synchronized(lock) { if (next < 0) return; var q = maxOf(next, playFrame.toLong()); while (q < max && miss.size < 48) { if (!pk.containsKey(q)) { val t = asked[q]; if (t == null || now - t >= 40_000_000L) { asked[q] = now; miss += q } }; q++ }; if (asked.size > 2000) asked.clear() }
        if (miss.isEmpty()) return; val b = ByteArray(miss.size * 8); miss.forEachIndexed { i, q -> Pkt.w64(b, i * 8, q) }; sock.put(Pkt.seal(g, Pkt.NACK, id, slot, ++seq, b), host)
    }
    val bufferedMs get() = synchronized(lock) { if (max < 0) 0.0 else (max * codec.frame - indexAt(Mono.now.toDouble())) / 48 }
    fun close() { stop = true }
}
