package com.namulabs.midias

import com.namulabs.midias.core.*
import com.namulabs.midias.sync.*
import org.junit.Assert.*
import org.junit.Test
import java.net.ServerSocket
import java.net.Socket
import java.util.Random
import kotlin.concurrent.thread
import kotlin.math.PI
import kotlin.math.abs
import kotlin.math.floor
import kotlin.math.sin

class CoreTest {
    @Test fun links() {
        assertEquals("abcdefghijk", Links.ytId("https://music.youtube.com/watch?v=abcdefghijk&list=RD")); assertEquals("abcdefghijk", Links.ytId("https://i.ytimg.com/vi/abcdefghijk/hq.jpg")); assertNull(Links.ytId("https://evil.example/watch?v=abcdefghijk")); assertNull(Links.ytId("https://youtube.com.evil.example/watch?v=abcdefghijk"))
        assertEquals("spotify:track:0123456789012345678901", Links.spotifyUri("https://open.spotify.com/intl-ko/track/0123456789012345678901?si=x")); assertNull(Links.web("javascript:alert(1)")); assertNull(Links.web("intent://x")); assertEquals("abcdefghijk", Links.parse("이 노래! https://youtu.be/abcdefghijk")?.yt); assertTrue(Track("Blue Sky (Official Video)", "Band - Topic").same(Track("blue  sky", "band")))
    }
    @Test fun versions() { assertTrue(UpdateCore.newer("0.10.0", "0.9.5")); assertFalse(UpdateCore.newer("0.9.5", "0.10.0")); assertTrue(UpdateCore.newer("0.10.1", "0.10.0")); assertFalse(UpdateCore.newer("0.10.0", "0.10.0")) }
    @Test fun night() {
        assertEquals(1.0, Sleeper.curve(0.0), 0.0); assertEquals(0.0, Sleeper.curve(1.0), 0.0); assertEquals(.5, Sleeper.curve(.5), 1e-12); var p = 1.0; for (i in 0..120) { val c = Sleeper.curve(i / 100.0); assertTrue(c <= p); p = c }
        val old = DevState.from(org.json.JSONObject("""{"t":"state","plays":[],"vol":30,"sleep":60}""")); assertTrue(old.feats.isEmpty()); assertNull(old.night); assertEquals(30, old.vol)
        val r = DevState.from(org.json.JSONObject(DevState(vol = 5, sleepAt = Mono.now + 90_000_000_000L, feats = DevState.MINE, night = "ab", fading = true).json().toString())); assertEquals(DevState.MINE, r.feats); assertEquals("ab", r.night); assertTrue(r.fading); assertTrue((r.sleepAt - Mono.now) / 1e9 > 85)
    }
    @Test fun rules() {
        val bt = OutDev("1", "헤드폰", "bt"); val l = listOf(Rule("plug", "take"), Rule("plug", "take", "bt|헤드폰", "d1", 22, 7), Rule("unplug", "give", "", "d2", 18, 22), Rule("plug", "take", "head|x", use = false)); assertSame(l[1], Rules.pick(l, "plug", bt, 23)); assertSame(l[1], Rules.pick(l, "plug", bt, 3)); assertSame(l[0], Rules.pick(l, "plug", bt, 12)); assertSame(l[2], Rules.pick(l, "unplug", bt, 19)); assertNull(Rules.pick(l, "unplug", bt, 22))
        assertEquals(l[1], Rule.from(org.json.JSONObject(l[1].json().toString()))); assertNull(Rule.from(org.json.JSONObject("""{"on":"unplug","act":"give"}"""))); assertEquals("서울로", Rule.ro("서울")); assertEquals("거실 태블릿으로", Rule.ro("거실 태블릿")); assertEquals("이어폰을", Rule.eul("이어폰")); assertEquals("PC로", Rule.ro("PC"))
    }
    @Test fun today() {
        fun h(dev: String, at: Long, title: String, heard: Double, pos: Double = 0.0) = Heard(at, dev, dev, "", "", Track(title, "a", dur = 200.0), heard, pos)
        assertEquals(80.0, h("me", 0, "x", 60.0, 80.0).resume, 0.0); assertEquals(0.0, h("me", 0, "x", 60.0, 190.0).resume, 0.0)
        val m = Today.merge(listOf(h("me", 600, "one", 200.0), h("p", 1200, "Two (Live)", 200.0), h("p", 3600, "two", 200.0)), listOf(h("p", 1230, "Two", 180.0, 180.0), h("p", 300, "outside", 60.0))); assertEquals(4, m.size); assertEquals(180.0, m.single { it.t.title == "Two" }.pos, 0.0); val r = Heard.from(org.json.JSONObject(h("p", 1230, "Two", 180.0, 77.0).json().toString())); assertEquals(77.0, r.pos, 0.0); assertEquals("Two", r.t.title)
    }
    @Test fun loudness() { val rec = FloatArray(60000); for (i in 0 until Chirp.LEN) rec[20000 + i] = (Chirp.at(i.toDouble()) * .2).toFloat(); val r = Ear.find(rec, 10000, 40000)!!; assertEquals(20000.0, r[0], .1); assertEquals(.2, r[2], .002) }
    @Test fun packets() { val g = Gcm(Cr.rand(32)); val body = Cr.rand(700); val p = Pkt.seal(g, Pkt.AUDIO, -77, 3, 9, body); assertArrayEquals(body, Pkt.open(g, p, p.size)); for (i in listOf(0, 2, 5, 9, 20, p.size - 1)) { val q = p.copyOf(); q[i] = (q[i].toInt() xor 4).toByte(); assertNull(Pkt.open(g, q, q.size)) } }
    private class D(var code: Int) : Door { override val me = DevInfo("bbbbbbbbbbbbbbbb", "B"); var ok: Boolean? = null; var key: ByteArray? = null; override fun pairKey(id: String) = key; override fun token(mode: String, tid: String?): ByteArray? = null; override fun pinCode() = code; override fun takeToken(tid: String?) = false; override fun pinProof(code: Int, ok: Boolean) { this.ok = ok; if (!ok) throw WireException("code", 4) }; override fun paired(who: DevInfo, key: ByteArray) { this.key = key } }
    private fun pair(d: D, mode: String, psk: ByteArray?, code: Int): Channel { val ss = ServerSocket(0); val t = thread { runCatching { val c = ss.accept(); Wire.readAll(c.getInputStream(), 4); val ch = Wire.accept(c, d); ch.send(obj("t" to "echo", "x" to "한글"), byteArrayOf(1, 2, 3)) } }; try { return Wire.connect(Socket("127.0.0.1", ss.localPort), DevInfo("aaaaaaaaaaaaaaaa", "A"), mode, psk, code) } finally { t.join(3000); ss.close() } }
    @Test fun pairing() {
        val d = D(123456); val c = pair(d, "pake", null, 123456); assertArrayEquals(d.key, c.newKey); val (m, b) = c.read(); assertEquals("한글", m.str("x")); assertArrayEquals(byteArrayOf(1, 2, 3), b); assertEquals("echo", pair(d, "auth", d.key, -1).read().first.str("t"))
        try { pair(D(123456), "pake", null, 123457); fail() } catch (e: WireException) { assertEquals("code", e.code); assertEquals(4, e.num) }; val x = D(1).also { it.key = Cr.rand(32) }; try { pair(x, "auth", Cr.rand(32), -1); fail() } catch (_: java.io.IOException) { }
    }
    private fun hex(s: String) = s.chunked(2).map { it.toInt(16).toByte() }.toByteArray()
    /** RFC 9382 부록 B 의 첫 P-256 예 */
    @Test fun pake() {
        val w = hex("2ee57912099d31560b3a44b1184b9b4866e904c49d12ac5042c97dca461b1a5f"); val x = hex("43dd0fd7215bdcb482879fca3220c6a968e66d70b1356cac18bb26c84a78d729"); val y = hex("dcb60106f276b02606d8ef0a328c02e4b629f84f89786af5befb0bc75b6e66be"); val pa = hex("a56fa807caaa53a4d28dbb9853b9815c61a411118a6fe516a8798434751470f9010153ac33d0d5f2047ffdb1a3e42c9b4e6be662766e1eeb4116988ede5f912c"); val pb = hex("06557e482bd03097ad0cbaa5df82115460d951e3451962f1eaf4367a420676d09857ccbc522686c83d1852abfa8ed6e4a1155cf8f1543ceca528afb591a1e0b7"); val k = hex("12af7e89717850671913e6b469ace67bd90a4df8ce45c2af19010175e37eed69f75897996d539356e2fa6a406d528501f907e04d97515fbe83db277b715d3325")
        assertArrayEquals(pa, Pake.share(x, w, true)); assertArrayEquals(pb, Pake.share(y, w, false)); assertArrayEquals(k, Pake.common(x, w, pb, true)); assertArrayEquals(k, Pake.common(y, w, pa, false))
        for (b in listOf(pa.copyOf().also { it[63] = (it[63].toInt() xor 1).toByte() }, ByteArray(64), ByteArray(63), null)) try { Pake.common(y, w, b, false); fail() } catch (_: IllegalArgumentException) { }
    }
    /** 40 ppm 빠른 시계 + 흔들리는 왕복 시간 */
    @Test fun clock() { val r = Random(5); val c = ClockSync(); var worst = 0.0; for (i in 0 until 600) { val t = i * 0.5e9; fun far(x: Double) = x * 1.00004 + 7e9
        val a = 1e6 + r.nextDouble() * r.nextDouble() * 12e6; val b = 1e6 + r.nextDouble() * r.nextDouble() * 12e6; c.add(t, far(t + a), far(t + a + 2e5), t + a + b + 2e5); if (i > 40) worst = maxOf(worst, abs(c.toRemote(t) - far(t)) / 1e6) }; assertTrue("worst $worst ms", worst < 2.5) }
    @Test fun opus() {
        for (name in listOf("opus", "pcm")) { val cd = Codec(name); val r = Ring(); val e = FrameEncoder(cd); val d = FrameDecoder(cd); val n = 48000 / Ring.BLOCK * Ring.BLOCK; val s = FloatArray(n * 2) { (0.3 * sin(2 * PI * 440 * (it / 2) / 48000)).toFloat() }; r.write(0, s, 0, n)
            var err = 0.0; var pw = 0.0; for (q in 0L until (48000 / cd.frame - 3)) { val p = e.encode(r, q * cd.frame); val o = d.decode(p, 0, p.size); if (q > 5) for (i in 0 until cd.frame) { val w = s[((q * cd.frame + i) * 2).toInt()]; err += (o[i * 2] - w) * (o[i * 2] - w).toDouble(); pw += w * w } }; assertTrue("$name ${err / pw}", err / pw < 0.01) }
    }
    @Test fun slave() { val r = Ring(); val n = 96000; r.write(0, FloatArray(n * 2) { sin(2 * PI * 440 * (it / 2) / 48000).toFloat() }, 0, n); val s = Slave(); val o = FloatArray(960); var worst = 0.0; for (k in 0 until 180) { val want = 1000.25 + k * 480 * 1.00005; val from = s.position; s.read(r, o, 0, 480, want, 1.0); val inc = (s.position - from) / 480; if (k > 5) for (i in 0 until 480) worst = maxOf(worst, abs(o[i * 2] - sin(2 * PI * 440 * (from + i * inc) / 48000))); assertTrue("off by ${s.errMs} ms", abs(s.errMs) < 0.15) }; assertTrue("worst $worst", worst < 0.003); assertEquals(0, s.jumps) }
    /** PC 의 단위 시험(ear · mark · glide)과 같은 것 */
    @Test fun ear() { val r = java.util.Random(4); val late = doubleArrayOf(3.3, 187.25, 395.5); val m = FloatArray(48000 * 11) { (r.nextGaussian() * .03).toFloat() }; val per = 1 / (48000 * 1.0002)
        for (k in 0 until 9) for (i in m.indices) { val p = (i * per - late[k % 3] / 1000 - 1 - k) * 48000; if (p > 0 && p < Chirp.LEN + 300) { m[i] += (Chirp.at(p) * .2).toFloat(); m[i] += (Chirp.at(p - 200) * .24).toFloat() } }
        val x = Ear.measure(m, { 7e9 + it * per * 1e9 }, 8e9, 1e9, 9); for (k in 0 until 9) { assertTrue("q ${x[k][1]}", x[k][1] > 5); assertEquals(late[k % 3], x[k][0], .1) }; val l = Ear.line(List(900) { it * 480.0 }, List(900) { 5e9 + it * 480 * per * 1e9 + if (it % 90 == 0) 2e7 else 0.0 }); assertEquals(per * 1e9, l[1], 1e-3) }
    @Test fun mark() { val a = Mark.of(3); assertEquals(-0.53923f, a[0], 2e-4f); assertEquals(-0.93317f, a[1000], 2e-4f); assertEquals(-0.24671f, a[32767], 2e-4f)
        val r = java.util.Random(5); val f = Folder(); val b = FloatArray(480); val s = 1 / 1.0002; val m0 = Mark.of(0); val m1 = Mark.of(1); fun at(m: FloatArray, p: Double): Double { val i = floor(p).toLong(); val k = Math.floorMod(i, 32768L).toInt(); return m[k] + (m[(k + 1) % 32768] - m[k]) * (p - i) }
        var y = 0.0; for (c in 0 until 1600) { for (i in 0 until 480) { val p = (c * 480 + i) * s; y += (r.nextGaussian() - y) * .3; b[i] = (y * .5 + .01 * at(m0, p - 158.4) + .01 * at(m1, p - 158.4 - 612.3)).toFloat() }; f.add(b, 480, c * 480 * s, s) }
        val p0 = Mark.find(f.data, 0); val p1 = Mark.find(f.data, 1); assertTrue("${p0[1]} ${p1[1]}", p0[1] > 7 && p1[1] > 7 && Mark.find(f.data, 9)[1] < 7); assertEquals(612.3, p1[0] - p0[0], 4.0) }
    @Test fun glide() { for (jump in listOf(48.0, 1440.0, 8640.0)) { val r = Ring(); val n = 200000 / 120 * 120; r.write(0, FloatArray(n * 2) { (.5 * sin(2 * PI * 300 * (it / 2) / 48000)).toFloat() }, 0, n); val s = Slave(); val o = FloatArray(960); var last = 0f; var max = 0f
        for (k in 0 until 380) { s.read(r, o, 0, 480, 2000 + k * 480 * 1.0002 + if (k >= 40) jump else 0.0, 1.0); for (i in 0 until 480) { if (k > 5) max = maxOf(max, abs(o[i * 2] - last)); last = o[i * 2] } }; assertTrue("$jump $max", max < .5 * 2 * PI * 300 / 48000 * 1.6) }
        val q = Slave().apply { gain = 0f }; val r = Ring(); val o = FloatArray(960); for (k in 0 until 20) q.read(r, o, 0, 480, 2000.0 + k * 480, 1.0); q.read(r, o, 0, 480, 2000.0 + 20 * 480 + 1000, 1.0); assertEquals(2000.0 + 21 * 480 + 1000, q.position, 1.0); assertEquals(0, q.jumps) }
}
