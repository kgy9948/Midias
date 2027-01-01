// 기기 사이 연결 (TCP). 형식과 까닭은 PC src/Core/Wire.cs · docs/DESIGN.md 에 — 바꾸면 양쪽을 함께
package com.namulabs.midias.core

import org.json.JSONArray
import org.json.JSONObject
import java.io.DataInputStream
import java.io.EOFException
import java.io.IOException
import java.io.InputStream
import java.io.OutputStream
import java.net.Socket

fun obj(vararg kv: Pair<String, Any?>) = JSONObject().apply { for ((k, v) in kv) put(k, v ?: JSONObject.NULL) }
/** 밖에서 온 글은 꼭 이것으로: 깊이 겹친 JSON 은 풀다가 스택이 넘쳐 앱이 꺼짐 */
fun parse(s: String): JSONObject {
    var deep = 0; var q = false; var i = 0
    while (i < s.length) { when (s[i]) { '\\' -> if (q) i++; '"' -> q = !q; '{', '[' -> if (!q && ++deep > 200) throw org.json.JSONException("too deep"); '}', ']' -> if (!q) deep-- }; i++ }
    return JSONObject(s)
}
fun JSONObject.str(k: String): String? = opt(k) as? String
fun JSONObject.num(k: String, d: Double = 0.0): Double = (opt(k) as? Number)?.toDouble() ?: d
fun JSONObject.bool(k: String, d: Boolean = false): Boolean = opt(k) as? Boolean ?: d
fun JSONObject.txt(k: String, max: Int): String = (str(k) ?: "").take(max)
fun JSONArray?.objects(max: Int = 1000): List<JSONObject> = if (this == null) emptyList() else (0 until minOf(length(), max)).mapNotNull { opt(it) as? JSONObject }

class DevInfo(var id: String = "", var name: String = "", var kind: String = "phone", var ver: String = "")
/** unknown · closed · locked · code · version · proto · refused */
class WireException(val code: String, /** locked: 풀릴 때까지 초 · code: 남은 횟수 (모르면 0) */ val num: Int = 0) : IOException(code)

interface Door {
    val me: DevInfo
    fun pairKey(id: String): ByteArray?
    fun token(mode: String, tid: String?): ByteArray?
    /** QR 의 열쇠를 정말 가진 기기가 확인됐을 때: 한 번만 true */
    fun takeToken(tid: String?): Boolean
    fun pinCode(): Int
    /** 상대가 답을 냈음. 맞았으면 코드를 쓴 것으로 하고, 틀렸으면 세고 code · locked 를 던짐 */
    fun pinProof(code: Int, ok: Boolean)
    fun paired(who: DevInfo, key: ByteArray)
}

class Channel(private val sock: Socket, tx: ByteArray, rx: ByteArray) {
    private val tx = Gcm(tx); private val rx = Gcm(rx); private var nt = 0L; private var nr = 0L
    private val out: OutputStream = sock.getOutputStream(); private val inp = DataInputStream(sock.getInputStream().buffered(65536)); private val lock = Any()
    lateinit var remote: DevInfo; var mode = ""; var initiator = false; var newKey: ByteArray? = null
    @Volatile var closed = false; private set
    /** 상대가 열쇠를 가졌는지 모르는 동안은 작은 것만 */
    private var limit = 4096; internal fun trusted() { limit = 6 shl 20 }
    val address get() = sock.inetAddress
    private fun nonce(n: Long) = ByteArray(12).also { for (i in 0 until 8) it[11 - i] = (n ushr (8 * i)).toByte() }

    fun send(m: JSONObject, bin: ByteArray? = null) {
        val j = Cr.u(m.toString()); val pt: ByteArray
        if (bin == null) { pt = ByteArray(1 + j.size); j.copyInto(pt, 1) } else { pt = ByteArray(5 + j.size + bin.size); pt[0] = 1; put32(pt, 1, j.size); j.copyInto(pt, 5); bin.copyInto(pt, 5 + j.size) }
        val o = ByteArray(4 + pt.size + 16); put32(o, 0, pt.size + 16)
        synchronized(lock) { if (closed) throw IOException("closed"); tx.seal(nonce(nt++), pt, 0, pt.size, null, 0, o, 4); try { out.write(o); out.flush() } catch (e: IOException) { close(); throw e } }
    }
    fun read(): Pair<JSONObject, ByteArray?> {
        val len = inp.readInt(); if (len < 17 || len > limit) throw WireException("proto")
        val ct = ByteArray(len); inp.readFully(ct); val pt = rx.open(nonce(nr++), ct, 0, len) ?: throw WireException("refused")
        try {
            if (pt[0].toInt() == 0) return parse(String(pt, 1, pt.size - 1, Charsets.UTF_8)) to null
            val jl = if (pt.size < 5) -1 else get32(pt, 1); if (pt[0].toInt() != 1 || jl < 2 || jl > pt.size - 5) throw WireException("proto")
            return parse(String(pt, 5, jl, Charsets.UTF_8)) to pt.copyOfRange(5 + jl, pt.size)
        } catch (_: org.json.JSONException) { throw WireException("proto") }
    }
    fun readTimeout(ms: Int) { runCatching { sock.soTimeout = ms } }
    fun close() { if (closed) return; closed = true; runCatching { sock.close() } }
    companion object {
        fun put32(b: ByteArray, o: Int, v: Int) { b[o] = (v ushr 24).toByte(); b[o + 1] = (v ushr 16).toByte(); b[o + 2] = (v ushr 8).toByte(); b[o + 3] = v.toByte() }
        fun get32(b: ByteArray, o: Int) = (b[o].toInt() and 255 shl 24) or (b[o + 1].toInt() and 255 shl 16) or (b[o + 2].toInt() and 255 shl 8) or (b[o + 3].toInt() and 255)
    }
}

object Wire {
    const val VERSION = 1
    var appVersion = "1.0.0"
    fun readAll(s: InputStream, n: Int): ByteArray { val b = ByteArray(n); var o = 0; while (o < n) { val r = s.read(b, o, n - o); if (r <= 0) throw EOFException(); o += r }; return b }
    private fun writeHello(s: OutputStream, j: ByteArray, magic: Boolean) { s.write((if (magic) Cr.u("MUS1") else ByteArray(0)) + byteArrayOf((j.size shr 8).toByte(), j.size.toByte()) + j); s.flush() }
    private fun readHello(s: InputStream): ByteArray { val h = readAll(s, 2); val n = (h[0].toInt() and 255 shl 8) or (h[1].toInt() and 255); if (n < 2 || n > 4096) throw WireException("proto"); return readAll(s, n) }
    private fun js(b: ByteArray) = try { parse(String(b, Charsets.UTF_8)) } catch (_: Exception) { throw WireException("proto") }
    private fun clean(s: String?, max: Int) = (s ?: "").filter { !it.isISOControl() }.take(max).trim()
    private fun info(j: JSONObject) = DevInfo(clean(j.str("id"), 40), clean(j.str("name"), 60), clean(j.str("kind"), 12), clean(j.str("ver"), 20))
    fun tokenId(t: ByteArray) = Cr.hex(Cr.hmac(t, Cr.u("midias tid")), 8)
    private fun keys(psk: ByteArray, z: ByteArray, ch: ByteArray, sh: ByteArray): Pair<ByteArray, ByteArray> { val prk = Cr.hmac(psk, z, Cr.sha(ch, sh)); return Cr.hmac(prk, Cr.u("c2s")) to Cr.hmac(prk, Cr.u("s2c")) }
    // 코드 방식 (pake): 거는 쪽이 먼저 증거를 보내고, 받는 쪽은 그것을 본 뒤에만 답함 (PC Wire.cs 의 설명)
    private fun pakeKey(w: ByteArray, common: ByteArray) = Cr.sha(Cr.u("midias pake key"), w, common)
    private fun proof(psk: ByteArray, z: ByteArray, ch: ByteArray, sh: ByteArray) = Cr.hmac(psk, Cr.u("midias pake proof"), z, Cr.sha(ch, sh))
    private fun refused(r: JSONObject, mode: String): Nothing { val e = clean(r.str("err"), 20); throw WireException(if (e == "") "refused" else if (e == "proto" && mode == "pake") "version" else e, r.num("num").toInt().coerceIn(0, 3600)) }   // 0.9.0 은 pake 를 모름

    fun connect(sock: Socket, me: DevInfo, mode: String, psk0: ByteArray?, code: Int = -1, expect: (DevInfo) -> Unit = {}): Channel {
        sock.tcpNoDelay = true; sock.soTimeout = 15000; val s = sock.getOutputStream(); val i = sock.getInputStream(); val k = Ecdh()
        val hj = obj("v" to VERSION, "id" to me.id, "name" to me.name, "kind" to me.kind, "ver" to appVersion, "mode" to mode, "e" to Cr.b64(k.pub), "n" to Cr.b64(Cr.rand(16))); if (mode == "qr" || mode == "guest") hj.put("tid", tokenId(psk0!!))
        val pin = mode == "pake"; val w = if (pin) Pake.w(code) else ByteArray(0); val sec = if (pin) Pake.secret() else w; if (pin) hj.put("p", Cr.b64(Pake.share(sec, w, true)))
        val ch = Cr.u(hj.toString()); writeHello(s, ch, true); val sh = readHello(i); val r = js(sh); if (!r.bool("ok")) refused(r, mode)
        val who = info(r); expect(who); val e2 = Cr.unB64(r.str("e")); val z = try { k.derive(e2) } catch (_: Exception) { throw WireException("proto") }
        val psk = if (pin) pakeKey(w, try { Pake.common(sec, w, Cr.unB64(r.str("p")), true) } catch (_: IllegalArgumentException) { throw WireException("proto") }) else psk0!!
        if (pin) { s.write(proof(psk, z, ch, sh)); s.flush(); val a = js(readHello(i)); if (!a.bool("ok")) refused(a, mode) }
        val (c2s, s2c) = keys(psk, z, ch, sh); val c = Channel(sock, c2s, s2c).also { it.remote = who; it.mode = mode; it.initiator = true }
        try { c.send(obj("t" to "ok")); val m = c.read().first; if (m.str("t") != "ok") throw WireException("proto"); if (mode == "pake" || mode == "qr") { c.newKey = Cr.unB64(m.str("key")); if (c.newKey?.size != 32) throw WireException("proto") }; c.trusted(); return c } catch (e: Exception) { c.close(); throw e }
    }

    /** "MUS1" 은 이미 읽었음 */
    fun accept(sock: Socket, door: Door): Channel {
        sock.tcpNoDelay = true; sock.soTimeout = 15000; val s = sock.getOutputStream(); val i = sock.getInputStream(); val ch = readHello(i); val hj = js(ch); val who = info(hj); val mode = hj.str("mode") ?: ""
        fun fail(e: String, num: Int = 0): Nothing { writeHello(s, Cr.u(obj("v" to VERSION, "ok" to false, "err" to e, "num" to num).toString()), false); throw WireException(e, num) }
        if (hj.num("v").toInt() != VERSION) fail("version"); if (who.id.length < 8 || who.id == door.me.id) fail("proto"); var code = -1
        val w: ByteArray; val sec: ByteArray; var share: ByteArray? = null
        val psk = when (mode) { "auth" -> door.pairKey(who.id) ?: fail("unknown"); "qr", "guest" -> door.token(mode, hj.str("tid")) ?: fail("closed"); "pake" -> { code = try { door.pinCode() } catch (e: WireException) { fail(e.code, e.num) }; w = Pake.w(code); sec = Pake.secret(); share = Pake.share(sec, w, false); pakeKey(w, try { Pake.common(sec, w, Cr.unB64(hj.str("p")), false) } catch (_: IllegalArgumentException) { fail("proto") }) }; "pin" -> fail("version"); else -> fail("proto") }
        val k = Ecdh(); val me = door.me; val sh = Cr.u(obj("v" to VERSION, "ok" to true, "id" to me.id, "name" to me.name, "kind" to me.kind, "ver" to appVersion, "e" to Cr.b64(k.pub), "n" to Cr.b64(Cr.rand(16))).apply { share?.let { put("p", Cr.b64(it)) } }.toString()); writeHello(s, sh, false)
        val e1 = Cr.unB64(hj.str("e")); val z = try { k.derive(e1) } catch (_: Exception) { throw WireException("proto") }
        if (mode == "pake") { val p = readAll(i, 32); try { door.pinProof(code, Cr.same(p, proof(psk, z, ch, sh))) } catch (e: WireException) { fail(e.code, e.num) }; writeHello(s, Cr.u(obj("ok" to true).toString()), false) }
        val (c2s, s2c) = keys(psk, z, ch, sh); val c = Channel(sock, s2c, c2s).also { it.remote = who; it.mode = mode }
        try { if (c.read().first.str("t") != "ok") throw WireException("proto"); if (mode == "qr" && !door.takeToken(hj.str("tid"))) throw WireException("closed"); val ok = obj("t" to "ok"); if (mode == "pake" || mode == "qr") { c.newKey = Cr.rand(32); ok.put("key", Cr.b64(c.newKey!!)); door.paired(who, c.newKey!!) }; c.send(ok); c.trusted(); return c } catch (e: Exception) { c.close(); throw e }
    }
}
