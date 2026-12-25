// MusiConnect 세션 (메시지 규칙은 PC src/Sync/Jam.cs 와 같음)
//  share : 주인의 소리를 모두에게.  own : 각자 자기 앱으로 같은 곡을 열고 위치만 맞춤
package com.namulabs.midias.sync

import android.media.projection.MediaProjection
import com.namulabs.midias.Kv
import com.namulabs.midias.Log
import com.namulabs.midias.core.*
import org.json.JSONArray
import org.json.JSONObject
import java.net.InetSocketAddress
import kotlin.concurrent.thread
import kotlinx.coroutines.launch
import kotlin.math.abs

class Member(val id: String, val name: String, val kind: String, val guest: Boolean = false, val me: Boolean = false) {
    @Volatile var state = "wait"; @Volatile var vol = 100; @Volatile var mute = false; @Volatile var offsetMs = 0.0; @Volatile var err = 0.0; @Volatile var rtt = -1.0; @Volatile var buf = 0.0; @Volatile var lat = 0.0; @Volatile var lost = 0L; @Volatile var playing = false; @Volatile var note: String? = null; @Volatile var out: String? = null; @Volatile var left: Double? = null
    @Volatile var canDj = false; internal var link: Link? = null; internal var rx: Receiver? = null; /** 스스로 나간 것이 아니라 연결이 끊겨 빠짐 */ @Volatile internal var fell = false
    fun json() = obj("id" to id, "name" to name, "kind" to kind, "guest" to guest, "state" to state, "vol" to vol, "mute" to mute, "offset" to offsetMs, "err" to err, "rtt" to rtt, "buf" to buf, "lost" to lost, "lat" to lat, "playing" to playing, "note" to note)
    companion object { fun from(j: JSONObject) = Member(j.txt("id", 60), j.txt("name", 60), j.txt("kind", 12), j.bool("guest")).apply { state = j.txt("state", 8); vol = j.num("vol", 100.0).toInt(); mute = j.bool("mute"); offsetMs = j.num("offset"); err = j.num("err"); rtt = j.num("rtt", -1.0); playing = j.bool("playing"); note = j.str("note"); left = if (j.has("left") && !j.isNull("left")) j.num("left") else null } }
}
val lab get() = Kv.bool("lab.sync", false)
fun micOk() = com.namulabs.midias.Hub.has(android.Manifest.permission.RECORD_AUDIO)

class Ask(val id: String, val by: String, val text: String, val link: String?) { fun json() = obj("id" to id, "by" to by, "text" to text, "link" to link); companion object { fun from(j: JSONObject) = Ask(j.txt("id", 20), j.txt("by", 60), j.txt("text", 200), Links.web(j.str("link"))) } }

/** 내가 주인인 세션. mp 가 있으면 이 폰의 소리를 보내고, 없으면 own 방식 */
class JamHost(private val node: Node, private val mp: MediaProjection?, private val follow: () -> Play?, private val changed: () -> Unit) {
    val sid = Cr.hex(Cr.rand(6)); val mode = if (mp != null) "share" else "own"; val token = Cr.rand(16); val name get() = node.me.name; var suggest = Kv.bool("mc.suggest", true)
    @Volatile var bufMs = Kv.int("mc.buffer", 500).coerceIn(100, 2000); private set
    private val codec = if (Kv.str("mc.codec", "opus") == "pcm") Codec("pcm") else Codec("opus", Kv.int("mc.kbps", 192)); private val m = ArrayList<Member>(); val asks = ArrayList<Ask>(); private val lock = Any()
    private val ring = Ring(); private val c0 = Mono.now.toDouble(); private var front = 0L; @Volatile private var stop = false; private var cap: PhoneCapture? = null; private val cl = CaptureLock(48000.0); private var quietSince = 0L; @Volatile var blocked = false
    private val sh = if (mp != null) StreamHost(node.udp!!, codec, ring) else null; private val t0 get() = c0 + bufMs * 1e6
    init {
        m += Member(node.me.id, node.me.name, node.me.kind, me = true).apply { state = "on" }
        if (mp != null && android.os.Build.VERSION.SDK_INT >= 29) { cap = PhoneCapture(mp) { s, n, t -> synchronized(cl) { cl.push(s, n, t) } }; thread(name = "mn-jam", isDaemon = true) { android.os.Process.setThreadPriority(android.os.Process.THREAD_PRIORITY_AUDIO); loop() } } else thread(name = "mn-own", isDaemon = true) { ownLoop() }
    }
    // ── 방장: 한 사람에게 재생 조작과 신청 곡을 맡김 (이 세션 안에서만, 주인이 언제든 되찾음) ──
    @Volatile var dj: String? = null; private set; @Volatile var control: (suspend (String, Any?) -> String?)? = null
    fun giveDj(id: String?): Boolean { if (id != null) { val x = get(id); if (x == null || x.me || x.state != "on" || !x.canDj) return false }; if (dj != id) { dj = id; sendInfo(); changed() }; return true }
    private fun ctl(x: Member, j: JSONObject) {
        val c = j.txt("c", 10); fun res(e: String?) { x.link?.send(obj("t" to "mc.ctlr", "sid" to sid, "c" to c, "err" to e)) }; if (x.id != dj) { res("dj"); return }; if (c == "back") { giveDj(null); return }; if (c == "drop") { dropAsk(j.str("v") ?: return); return }
        val f = control; if (f == null || c !in setOf("play", "pause", "next", "prev", "seek", "ask")) { res("no"); return }; val v = j.opt("v").takeIf { it != JSONObject.NULL }; com.namulabs.midias.Hub.scope.launch { res(runCatching { f(c, v) }.getOrElse { Log.err("방장 조작", it); "failed" }) }
    }
    val members get() = synchronized(lock) { m.toList() }; fun get(id: String) = synchronized(lock) { m.find { it.id == id } }
    val error get() = cap?.error; val streamId get() = sh?.id ?: 0
    fun onPacket(b: ByteArray, n: Int, from: InetSocketAddress, at: Long) { if (sh != null && Pkt.r32(b, 1) == sh.id) sh.onPacket(b, n, from, at) }

    private fun loop() {
        val quiet = FloatArray(Ring.BLOCK * 2); var nextStat = 0L; var k = 0; val began = Mono.now
        while (!stop) try {
            val now = ((Mono.now - c0) * 48e-6).toLong(); if (now - front > 48000) front = now / Ring.BLOCK * Ring.BLOCK - 4800
            front = synchronized(cl) { cl.pull(front, c0, now) { i, s, n -> ring.write(i, s, 0, n) } }
            while (now - front > 48 * 120) { ring.write(front, quiet, 0, Ring.BLOCK); front += Ring.BLOCK }      // 소리가 없는 동안은 무음으로 시간을 이어 감
            sh!!.advance(front); val t = Mono.now - began
            if (t > nextStat) { nextStat = t + 1_000_000_000L; val silent = (cap?.peak ?: 0f) < 1e-6f && follow()?.playing == true; if (!silent) { quietSince = 0; blocked = false } else if (quietSince == 0L) quietSince = Mono.now else if (Mono.now - quietSince > 6_000_000_000L) blocked = true; if (++k % 2 == 0) sendInfo(); changed() }
            Thread.sleep(5)
        } catch (e: Exception) { if (stop) return; Log.err("MusiConnect", e); Thread.sleep(50) }
    }
    private fun ownLoop() {
        var last: String? = null; var next = 0L; var lp = 0.0; var la = 0L; var lplay = false; val began = Mono.now
        while (!stop) {
            runCatching { val p = follow(); val now = Mono.now - began; if (p != null) { val k = p.t.yt ?: p.t.spotify ?: p.t.key; val exp = lp + if (lplay) (now - la) / 1e9 else 0.0; val jump = abs(p.now - exp) > 1.5 || p.playing != lplay
                if (k != last || jump || now > next) { val fresh = k != last; last = k; lp = p.now; la = now; lplay = p.playing; next = now + 4_000_000_000L; val j = obj("t" to "mc.own", "sid" to sid, "tr" to p.t.json(), "app" to p.app, "pos" to p.now, "play" to p.playing, "fresh" to fresh); members.forEach { if (it.state == "on") it.link?.send(j) }; sendInfo(); changed() } } }.onFailure { Log.err("위치 맞추기", it) }
            Thread.sleep(500)
        }
    }

    fun invite(l: Link, tell: Boolean = true): String? {
        synchronized(lock) { val old = m.find { it.id == l.id }; if (old != null && old.state != "gone" && old.state != "no") return null; if (m.count { !it.me && it.state != "gone" && it.state != "no" } >= 8) return "full"
            val x = old ?: Member(l.id, l.name, l.kind, l.guest).also { it.offsetMs = l.peer?.offsetMs ?: 0.0; it.vol = l.peer?.groupVol ?: 100; m += it }; x.link = l; x.state = "wait"; x.note = null; x.fell = false }
        if (tell) l.send(obj("t" to "mc.invite", "sid" to sid, "name" to name, "mode" to mode, "ask" to false)); changed(); return null
    }
    fun drop(id: String, state: String? = null) { if (id == dj) dj = null; val x = synchronized(lock) { val x = m.find { it.id == id && !it.me } ?: return; if (state == null) m.remove(x) else x.state = state; x }; sh?.remove(id); x.rx = null; if (state == null) x.link?.send(obj("t" to "mc.end", "sid" to sid)); sendInfo(); changed() }
    fun linkDown(l: Link) { val x = get(l.id); if (x == null || x.link !== l) return; val was = x.state == "on" || x.state == "wait"; drop(x.id, "gone"); x.fell = was && !x.guest }
    /** Wi-Fi 가 잠깐 끊겼던 기기가 돌아오면 다시 부름 (스스로 나간 기기는 부르지 않음). 끊긴 줄 알기 전에 새 연결이 먼저 오기도 함 */
    fun back(l: Link) { val x = get(l.id) ?: return; if ((x.state == "on" || x.state == "wait") && x.link != null && x.link !== l) drop(x.id, "gone") else if (!x.fell || x.state != "gone") return; x.fell = false; invite(l) }
    fun onMessage(l: Link, j: JSONObject) {
        if (j.str("sid") != sid) return; var x = get(l.id)
        when (j.str("t")) {
            "mc.join" -> { if (x == null || x.state == "gone" || x.state == "no") { if (invite(l, false) == "full") { l.send(obj("t" to "mc.end", "sid" to sid, "why" to "full")); return }; x = get(l.id) }; x!!.link = l; x.state = "on"; x.note = null; x.canDj = j.optJSONArray("feat")?.let { a -> (0 until a.length()).any { a.opt(it) == "dj" } } == true
                if (sh != null) { val r = sh.add(x.id, x.name); x.rx = r; l.send(obj("t" to "mc.start", "sid" to sid, "name" to name, "stream" to (sh.id.toLong() and 0xffffffffL), "key" to Cr.b64(sh.key), "codec" to codec.name, "slot" to r.slot, "t0" to t0, "buf" to bufMs, "port" to node.port, "vol" to x.vol, "mute" to x.mute, "offset" to x.offsetMs, "master" to master)) } else l.send(obj("t" to "mc.start", "sid" to sid, "name" to name, "own" to true)); sendInfo(); changed() }
            "mc.no" -> { x ?: return; drop(x.id, "no"); x.note = j.txt("why", 40) }
            "mc.leave" -> x?.let { drop(it.id, "gone"); it.fell = false }; "mc.ctl" -> x?.let { ctl(it, j) }
            "mc.stat" -> x?.apply { err = j.num("err"); rtt = j.num("rtt", -1.0); buf = j.num("buf"); lost = j.num("lost").toLong(); lat = j.num("lat"); playing = j.bool("playing"); note = j.str("note"); outNow(this, j.txt("out", 160)) }
            "mc.suggest" -> { val text = j.txt("text", 200).trim(); val link = Links.web(j.str("link")); if (suggest && x != null && (text != "" || link != null)) { synchronized(lock) { if (asks.size < 50 && asks.count { it.by == x.name } < 10) asks += Ask(Cr.hex(Cr.rand(4)), x.name, text, link) }; sendInfo(); changed() } }
            "mc.adj" -> x?.let { setMember(it.id, offset = it.offsetMs + j.num("d").coerceIn(-50.0, 50.0)) }
            "mc.vol" -> x?.let { setMember(it.id, vol = j.num("vol", it.vol.toDouble()).toInt()) }
        }
    }
    fun dropAsk(id: String) { synchronized(lock) { asks.removeAll { it.id == id } }; sendInfo(); changed() }
    val askList get() = synchronized(lock) { asks.toList() }
    var master = 100; private set
    fun setMaster(v: Int) { master = v.coerceIn(0, 100); members.forEach(::sendSet); changed() }
    fun setMember(id: String, vol: Int? = null, mute: Boolean? = null, offset: Double? = null) { val x = get(id) ?: return; vol?.let { x.vol = it.coerceIn(0, 100) }; mute?.let { x.mute = it }; offset?.let { x.offsetMs = Math.round(it.coerceIn(-500.0, 1500.0) * 10) / 10.0; x.out?.let { o -> if (!x.guest) Kv.set("so|" + x.id + "|" + o, x.offsetMs.toString()) } }; sendSet(x); x.link?.peer?.let { it.groupVol = x.vol; it.offsetMs = x.offsetMs; node.save() }; changed() }
    /** 완벽한 싱크: 그 기기가 소리 내는 장치가 바뀌면 그 장치에 기억해 둔 값으로 */
    private fun outNow(x: Member, o: String) { if (o == "" || o == x.out) return; val first = x.out == null; x.out = o; if (!lab) return; val v = Kv.str("so|" + x.id + "|" + o, "").toDoubleOrNull(); val want = v ?: if (first) return else 0.0; if (abs(want - x.offsetMs) > .04) setMember(x.id, offset = want) }
    /** 귀로 맞추기: 다른 기기들이 1초마다 같은 순간에 '딸깍' (이 폰은 자기 소리를 늦출 수 없어 빠짐) */
    @Volatile var clicking = false; private set
    fun clicks(on: Boolean) {
        if (on == clicking || sh == null) return; clicking = on; val quiet = { v: Boolean -> members.forEach { if (it.state == "on") it.link?.send(obj("t" to "mc.quiet", "sid" to sid, "on" to v)) } }; if (!on) { quiet(false); changed(); return }
        thread(name = "mn-click", isDaemon = true) { val lead = 900 + (members.maxOfOrNull { maxOf(0.0, it.offsetMs) + maxOf(0.0, it.lat) } ?: 0.0); var at = Mono.now + lead * 1e6; var k = 0; while (clicking && !stop && k++ < 300) { members.forEach { if (it.state == "on") it.link?.send(obj("t" to "mc.chirp", "sid" to sid, "at" to at, "click" to true)) }; at += 1e9; Thread.sleep(maxOf(100L, ((at - Mono.now) / 1e6 - lead).toLong())) }; if (clicking) clicks(false) }; changed()
    }
    private fun sendSet(x: Member) { x.link?.send(obj("t" to "mc.set", "sid" to sid, "vol" to x.vol, "mute" to x.mute, "offset" to x.offsetMs, "master" to master)) }
    fun setBuffer(ms: Int) { bufMs = ms.coerceIn(100, 2000); members.forEach { it.link?.send(obj("t" to "mc.time", "sid" to sid, "t0" to t0, "buf" to bufMs)) }; changed() }
    fun nowPlay(): Play? { val f = follow() ?: return null; if (mode != "share") return f; return heard(f) }
    /** 앱이 말하는 위치 → 이 세션에서 모두에게 들리는 위치 */
    fun heard(p: Play): Play = if (mode != "share" || !p.playing || p.hold) p else Play.from(p.json()).also { it.pos = maxOf(0.0, p.now - bufMs / 1000.0 * p.rate) }
    fun info() = obj("t" to "mc.info", "sid" to sid, "name" to name, "mode" to mode, "suggest" to suggest, "buf" to bufMs, "master" to master, "members" to JSONArray(members.filter { it.state == "on" || it.state == "wait" }.map { it.json() }), "asks" to JSONArray(askList.map { it.json() })).also { j -> nowPlay()?.let { j.put("now", it.json()) }; dj?.let { j.put("dj", it) } }
    private fun sendInfo() { val j = info(); members.forEach { if (it.state == "on") it.link?.send(j) } }
    fun joinUri() = "midias://join?id=" + node.me.id + "&n=" + Links.enc(name) + "&k=" + Cr.b64(token) + "&a=" + node.myAddrs().joinToString(",")
    fun close() { if (stop) return; stop = true; clicking = false; members.forEach { it.link?.send(obj("t" to "mc.end", "sid" to sid)) }; cap?.close(); runCatching { mp?.stop() } }
}

/** 내가 참여한 세션 (소리 받기) */
class JamGuest(node: Node, val host: Link, j: JSONObject, private val changed: () -> Unit, private val onOwn: (Track, String, Double, Boolean) -> Unit) {
    val sid = j.str("sid") ?: ""; @Volatile var name = j.txt("name", 60); val own = j.bool("own"); @Volatile var info: JSONObject? = null; @Volatile var vol = 100; @Volatile var mute = false; @Volatile var offsetMs = 0.0
    val stream: StreamClient?; val speaker: Speaker?; @Volatile private var stop = false
    init {
        if (own) { stream = null; speaker = null } else {
            val key = Cr.unB64(j.str("key")); if (key?.size != 32) throw WireException("proto"); val t0 = j.num("t0")
            stream = StreamClient(node.udp!!, InetSocketAddress(host.ch.address, j.num("port").toInt()), j.num("stream").toLong().toInt(), key, j.num("slot").toInt(), Codec(if (j.str("codec") == "pcm") "pcm" else "opus"), t0, j.num("buf", 500.0).toInt())
            speaker = Speaker(stream.ring, stream.clock::toRemote, { stream.clock.ready }, t0); set(j); speaker.start()
            thread(name = "mn-stat", isDaemon = true) { while (!stop) { Thread.sleep(1000); if (stop) break; host.send(obj("t" to "mc.stat", "sid" to sid, "err" to speaker.errMs, "rtt" to stream.clock.rttMs, "buf" to stream.bufferedMs, "lost" to stream.lost, "jumps" to speaker.jumps, "lat" to speaker.latencyMs, "drift" to speaker.driftPpm, "playing" to (speaker.peak > 1e-5f), "note" to speaker.error, "out" to speaker.out)); changed() } }
        }
    }
    private fun set(j: JSONObject) { vol = j.num("vol", 100.0).toInt(); mute = j.bool("mute"); offsetMs = j.num("offset"); speaker?.let { it.volume = vol; it.mute = mute; it.offsetMs = offsetMs; it.master = j.num("master", 100.0).toInt() } }
    fun onMessage(j: JSONObject): Boolean {
        if (j.str("sid") != sid) return false
        when (j.str("t")) {
            "mc.info" -> { info = j; name = j.txt("name", 60) }
            "mc.set" -> set(j)
            "mc.time" -> stream?.let { s -> s.t0 = j.num("t0"); s.bufMs = j.num("buf", 500.0).toInt(); speaker?.t0 = s.t0 }
            "mc.ctlr" -> j.str("err")?.let { com.namulabs.midias.Hub.say(com.namulabs.midias.Hub.why(it)) }
            "mc.quiet" -> speaker?.calib(j.bool("on"))
            "mc.chirp" -> speaker?.addChirp(j.num("at"), j.bool("click"))
            "mc.watch" -> { val on = j.bool("on"); speaker?.markK = if (on) j.num("k", -1.0).toInt() else -1; watch?.close(); watch = null; val a = j.optJSONArray("ks"); if (on && a != null && stream != null) { val why = micWhy(); if (why != null) host.send(obj("t" to "mc.mark", "sid" to sid, "err" to why)) else watch = Watch(IntArray(minOf(Mark.KINDS, a.length())) { a.optInt(it).coerceIn(0, Mark.KINDS - 1) }, stream.clock::toRemote, { watch = null; host.send(obj("t" to "mc.mark", "sid" to sid, "err" to "mic")); changed() }) { from, r -> host.send(obj("t" to "mc.mark", "sid" to sid, "from" to from, "r" to nums(r))) } } }
            "mc.mic" -> { val why = micWhy(); if (why != null || stream == null) host.send(obj("t" to "mc.heard", "sid" to sid, "err" to (why ?: "mic"))) else thread(name = "mn-ear", isDaemon = true) {
                listening = true; changed(); val m = try { obj("t" to "mc.heard", "sid" to sid, "r" to nums(Ear.listen(j.num("at"), j.num("gap", 1.2e9), j.num("n").toInt().coerceIn(1, 64), stream.clock::toRemote))) } catch (e: Exception) { Log.err("마이크로 재기", e); obj("t" to "mc.heard", "sid" to sid, "err" to "mic") }; listening = false; host.send(m); changed() } }
            "mc.own" -> onOwn(Track.from(j.optJSONObject("tr")), j.txt("app", 160), j.num("pos"), j.bool("play"))
            else -> return false
        }
        changed(); return true
    }
    @Volatile private var watch: Watch? = null; @Volatile private var listening = false; val micOn get() = watch != null || listening
    /** 이 폰의 마이크를 쓸 수 없는 까닭. 짝지은 내 기기가 부탁하고, 여기서 '완벽한 싱크' 를 켜고, 화면에 떠 있을 때만 */
    private fun micWhy() = if (host.peer == null || !lab || !micOk()) "mic-off" else if (!com.namulabs.midias.MainActivity.visible) "mic-bg" else null
    private fun nums(r: List<DoubleArray>) = JSONArray(r.map { JSONArray(it.toList()) })
    /** 내 소리를 d ms 앞당김 (주인이 기억함) */
    fun adjust(d: Double) { host.send(obj("t" to "mc.adj", "sid" to sid, "d" to d)) }
    fun myVolume(v: Int) { vol = v; speaker?.volume = v; host.send(obj("t" to "mc.vol", "sid" to sid, "vol" to v)) }
    /** 주인이 나에게 방장을 맡겼는지 */
    val isDj get() = info?.str("dj") == com.namulabs.midias.Hub.node.me.id
    fun ctl(c: String, v: Any? = null) { host.send(obj("t" to "mc.ctl", "sid" to sid, "c" to c, "v" to v)) }
    fun suggest(text: String) { host.send(obj("t" to "mc.suggest", "sid" to sid, "text" to text, "link" to Links.parse(text)?.let(Links::share))) }
    fun onPacket(b: ByteArray, n: Int, from: InetSocketAddress, at: Long) { if (stream != null && Pkt.r32(b, 1) == stream.id) stream.onPacket(b, n, from, at) }
    fun leave() { host.send(obj("t" to "mc.leave", "sid" to sid)); close() }
    fun close() { stop = true; watch?.close(); watch = null; stream?.close(); speaker?.close() }
}
