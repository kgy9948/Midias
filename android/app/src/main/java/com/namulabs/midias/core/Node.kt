// 이 기기의 연결점: 찾기(UDP) · 받기(TCP) · 짝지은 기기에 자동으로 다시 연결 · 메시지 나누기 (PC src/Core/Node.cs 와 같은 규칙)
//   포트 47640 (TCP: 기기 연결, UDP: MusiConnect 소리) · 47641 (UDP: 찾기, 멀티캐스트 239.255.76.41)
package com.namulabs.midias.core

import android.content.Context
import android.net.ConnectivityManager
import android.net.Network
import android.net.NetworkCapabilities
import android.net.NetworkRequest
import android.net.wifi.WifiManager
import com.namulabs.midias.Kv
import com.namulabs.midias.Log
import com.namulabs.midias.Vault
import org.json.JSONArray
import org.json.JSONObject
import java.io.IOException
import java.net.*
import java.util.concurrent.Executors
import java.util.concurrent.LinkedBlockingQueue
import java.util.concurrent.ScheduledFuture
import java.util.concurrent.TimeUnit
import kotlin.concurrent.thread

class Peer(val id: String, @Volatile var name: String, @Volatile var kind: String, @Volatile var key: ByteArray) {
    val addrs = ArrayList<String>()                      // "ip:포트", 최근에 된 것 먼저
    @Volatile var mayControl = true; @Volatile var mayOpen = true
    @Volatile var offsetMs = 0.0; @Volatile var groupVol = 100
    @Volatile var lastError: String? = null; @Volatile internal var fails = 0; @Volatile internal var nextTry = 0L; @Volatile internal var trying = false
}

class Link(val ch: Channel, val peer: Peer?, val guest: Boolean) {
    val who get() = ch.remote; val id get() = who.id; val name get() = peer?.name ?: who.name; val kind get() = who.kind
    @Volatile var state = DevState(); @Volatile var lastRx = Mono.now; @Volatile var rtt = -1.0
    /** 곡 손질 · 갈피를 이 연결로 이미 보냈는지 */ @Volatile internal var kept = false
    private val out = LinkedBlockingQueue<Pair<JSONObject, ByteArray?>>(400)
    internal fun start() = thread(name = "mn-send", isDaemon = true) { try { while (!ch.closed) { val m = out.poll(20, TimeUnit.SECONDS) ?: continue; ch.send(m.first, m.second) } } catch (_: Exception) { ch.close() } }
    fun send(m: JSONObject, bin: ByteArray? = null): Boolean = !ch.closed && out.offer(m to bin)
}

class Found(val id: String, val name: String, val kind: String, val addr: String, val at: Long)

class Node(private val ctx: Context, override val me: DevInfo) : Door {
    companion object {
        const val PORT = 47640; private const val DISC = PORT + 1
        private val GROUP: InetAddress = InetAddress.getByName("239.255.76.41")
        fun split(a0: String): Pair<String, Int> { val a = a0.trim(); val i = a.lastIndexOf(':'); if (i > 0 && a.indexOf(':') == i) a.substring(i + 1).toIntOrNull()?.takeIf { it in 1..65535 }?.let { return a.substring(0, i) to it }; return a to PORT }
        fun query(uri0: String, what: String): Map<String, String> {
            val uri = uri0.trim(); val pre = "midias://$what?"; if (!uri.startsWith(pre, true) || uri.length > 2000) throw WireException("proto")
            return uri.substring(pre.length).split('&').mapNotNull { val i = it.indexOf('='); if (i > 0) it.substring(0, i) to URLDecoder.decode(it.substring(i + 1).replace("+", "%2B"), "UTF-8") else null }.toMap()
        }
    }
    var port = 0; private set
    var udp: DatagramSocket? = null; private set
    var error: String? = null; private set
    var changed: () -> Unit = {}; var up: (Link) -> Unit = {}; var down: (Link) -> Unit = {}; var message: (Link, JSONObject, ByteArray?) -> Unit = { _, _, _ -> }; var pairedWith: (DevInfo) -> Unit = {}
    var guestToken: (String) -> ByteArray? = { null }
    private var tcp: ServerSocket? = null; private var disc: MulticastSocket? = null; @Volatile private var stop = false
    private val lock = Any(); private val links = HashMap<String, Link>(); private val peers = ArrayList<Peer>(); private val found = HashMap<String, Found>()
    private val pool = Executors.newCachedThreadPool { Thread(it, "mn-node").apply { isDaemon = true } }; private val clock = Executors.newSingleThreadScheduledExecutor { Thread(it, "mn-tick").apply { isDaemon = true } }
    private val cm = ctx.getSystemService(ConnectivityManager::class.java); private val wifi = ctx.applicationContext.getSystemService(WifiManager::class.java)

    // ── 짝지은 기기 저장 ──
    /** 지금은 열쇠를 풀지 못한 기기 (키 저장소가 잠깐 답하지 않을 때가 있음): 버리지 않고 그대로 다시 적음 */
    private val sealed = ArrayList<JSONObject>()
    init { load() }
    private fun load() {
        val a = runCatching { JSONArray(Kv.str("devices", "[]")) }.getOrNull() ?: return
        for (o in a.objects(100)) { val key = Cr.unB64(Vault.open(o.txt("key", 400))) ?: run { Log.add("기기 열쇠를 읽지 못함"); sealed += o; null } ?: continue; peers += Peer(o.txt("id", 40), o.txt("name", 60), o.txt("kind", 12), key).also { p -> p.mayControl = o.bool("control", true); p.mayOpen = o.bool("open", true); p.offsetMs = o.num("offset"); p.groupVol = o.num("gvol", 100.0).toInt(); val l = o.optJSONArray("addrs"); for (i in 0 until (l?.length() ?: 0)) p.addrs += l!!.getString(i) } }
    }
    fun save() { val a = synchronized(lock) { JSONArray(peers.map { p -> obj("id" to p.id, "name" to p.name, "kind" to p.kind, "key" to Vault.seal(Cr.b64(p.key)), "addrs" to JSONArray(p.addrs), "control" to p.mayControl, "open" to p.mayOpen, "offset" to p.offsetMs, "gvol" to p.groupVol) } + sealed.filter { o -> peers.none { it.id == o.txt("id", 40) } }) }; Kv.set("devices", a.toString()) }
    val allPeers get() = synchronized(lock) { peers.toList() }
    fun find(id: String) = synchronized(lock) { peers.find { it.id == id } }
    val allLinks get() = synchronized(lock) { links.values.toList() }
    fun linkOf(id: String?) = synchronized(lock) { links[id] }
    val nearby get() = synchronized(lock) { val old = Mono.now - 40_000_000_000L; found.values.filter { f -> f.at > old && peers.none { it.id == f.id } }.sortedBy { it.name } }
    fun forget(id: String) { val l = synchronized(lock) { peers.removeAll { it.id == id }; links[id] }; if (l != null) { l.send(obj("t" to "forget")); clock.schedule({ l.ch.close() }, 300, TimeUnit.MILLISECONDS) }; save(); changed() }

    // ── 시작 · 멈춤 ──
    fun start() {
        for (i in 0 until 6) { val p = Kv.int("port", PORT) + i * 10
            try { val s = ServerSocket().apply { reuseAddress = true; bind(InetSocketAddress(p), 16) }; val u = try { DatagramSocket(p) } catch (e: IOException) { s.close(); throw e }; runCatching { u.receiveBufferSize = 1 shl 20; u.sendBufferSize = 1 shl 20; u.trafficClass = 0xB8 }; tcp = s; udp = u; port = p; error = null; break } catch (e: IOException) { error = e.message } }
        tcp?.let { s -> thread(name = "mn-accept", isDaemon = true) { while (!stop) { val c = try { s.accept() } catch (_: IOException) { if (stop) return@thread; Thread.sleep(100); continue }; knocked(c); pool.execute { serve(c) } } } }
        startDisc(); clock.scheduleWithFixedDelay({ runCatching { tick() }.onFailure { Log.err("연결 관리", it) } }, 300, 3000, TimeUnit.MILLISECONDS)
        runCatching { cm.registerNetworkCallback(NetworkRequest.Builder().removeCapability(NetworkCapabilities.NET_CAPABILITY_NOT_VPN).build(), net) }
        Log.add("연결점 시작: 포트 $port")
    }
    private var netJob: ScheduledFuture<*>? = null
    private val net = object : ConnectivityManager.NetworkCallback() {
        override fun onAvailable(n: Network) = again(); override fun onLost(n: Network) = again()
        private fun again() { synchronized(lock) { netJob?.cancel(false); netJob = clock.schedule({ allPeers.forEach { it.fails = 0; it.nextTry = 0 }; startDisc(); announce() }, 1200, TimeUnit.MILLISECONDS) } }
    }
    fun close() { stop = true; runCatching { cm.unregisterNetworkCallback(net) }; clock.shutdownNow(); runCatching { tcp?.close() }; runCatching { disc?.close() }; allLinks.forEach { it.ch.close() }; runCatching { udp?.close() }; look(false) }

    // ── 찾기 ──
    private var mlock: WifiManager.MulticastLock? = null
    /** 화면을 보는 동안만 다른 기기의 '여기 있어요' 를 받음 (늘 켜 두면 배터리를 씀) */
    fun look(on: Boolean) { synchronized(lock) { if (on) { if (mlock == null) mlock = wifi.createMulticastLock("midias").apply { setReferenceCounted(false) }; runCatching { mlock?.acquire() } } else runCatching { mlock?.release() } }; if (on) pool.execute { announce() } }
    private fun startDisc() {
        if (stop) return; runCatching { disc?.close() }
        try { val u = MulticastSocket(null as SocketAddress?).apply { reuseAddress = true; bind(InetSocketAddress(DISC)); broadcast = true }; nets().forEach { (ni, _) -> runCatching { u.joinGroup(InetSocketAddress(GROUP, DISC), ni) } }; disc = u; thread(name = "mn-find", isDaemon = true) { discLoop(u) } } catch (e: IOException) { Log.err("찾기 포트 열기 실패", e) }
    }
    private fun discLoop(u: MulticastSocket) {
        val b = ByteArray(1400)
        while (!stop && disc === u) try {
            val d = DatagramPacket(b, b.size); u.receive(d); val j = parse(String(b, 0, d.length, Charsets.UTF_8)); val id = j.str("id") ?: continue; val p0 = j.num("port").toInt()
            if (j.str("app") != "midias" || id == me.id || id.length > 40 || p0 !in 1..65535) continue; val addr = d.address.hostAddress + ":" + p0; val p = find(id)
            if (p != null) { // 찾기 꾸러미는 누구나 흉내 낼 수 있음 → 마지막으로 정말 연결된 주소(맨 앞)는 밀어내지 않고, 이번에 한해 새 주소부터 걸어 봄
                synchronized(lock) { if (addr !in p.addrs) { p.addrs.add(minOf(1, p.addrs.size), addr); while (p.addrs.size > 8) p.addrs.removeAt(8) } }; if (linkOf(id) == null) { p.nextTry = 0; p.fails = 0; pool.execute { tryPeer(p, addr) } } }
            else if (j.txt("name", 60).isNotBlank()) { val fresh = synchronized(lock) { if (found.size > 100) found.clear(); found.put(id, Found(id, j.txt("name", 60), j.txt("kind", 12), addr, Mono.now)) == null }; if (fresh) changed() }
            if (j.str("t") == "hi" && (p != null || visible)) sendDisc(u, "here", d.socketAddress)
        } catch (_: SocketException) { if (stop || disc !== u) return; Thread.sleep(300) } catch (_: Exception) { }
    }
    /** 연결하지 않은 기기에도 이름을 알릴지: '기기' 화면을 열었거나 설정에서 켠 동안 */
    val visible get() = pairingOpen || Kv.bool("net.visible", true)
    private fun sendDisc(u: DatagramSocket, t: String, to: SocketAddress) { val b = Cr.u(obj("t" to t, "app" to "midias", "id" to me.id, "name" to (if (visible) me.name else null), "kind" to me.kind, "port" to port, "ver" to Wire.appVersion).toString()); runCatching { u.send(DatagramPacket(b, b.size, to)) } }
    fun announce() { val u = disc ?: return; if (port == 0) return; for ((ni, a) in nets()) { runCatching { u.networkInterface = ni; sendDisc(u, "hi", InetSocketAddress(GROUP, DISC)) }; a.broadcast?.let { sendDisc(u, "hi", InetSocketAddress(it, DISC)) } } }
    private fun nets(): List<Pair<NetworkInterface, InterfaceAddress>> = runCatching { NetworkInterface.getNetworkInterfaces().toList().filter { it.isUp && !it.isLoopback && !it.name.startsWith("rmnet") && !it.name.startsWith("ccmni") && !it.name.startsWith("dummy") }.flatMap { n -> n.interfaceAddresses.filter { it.address is Inet4Address && !it.address.isLinkLocalAddress }.map { n to it } } }.getOrDefault(emptyList())
    private fun rank(a: InetAddress): Int { val b = a.address.map { it.toInt() and 255 }; return if (b[0] == 192 && b[1] == 168) 0 else if (b[0] == 10) 1 else if (b[0] == 100 && b[1] in 64..127) 2 else if (b[0] == 172) 3 else 4 }
    fun myAddrs() = nets().map { it.second.address }.sortedBy(::rank).take(5).map { it.hostAddress + ":" + port }

    // ── 짝짓기 문 ──
    private val pl = Any(); private var code = -1; private var qr: ByteArray? = null; @Volatile private var until = 0L; private var wrong = 0; private var locks = 0; private var lockUntil = 0L
    private fun wall() = System.currentTimeMillis()
    val pairingOpen get() = wall() < until
    // 코드와 QR 은 함께 바뀜. 바뀌는 때는 셋뿐: 연결에 성공함 · 코드를 다섯 번 틀림 · 사용자가 '새 코드' 를 누름 (PC Node.cs 와 같음)
    private fun fresh() { code = Cr.code(); qr = Cr.rand(16); wrong = 0 }
    /** 연결 받기 (10분). 이미 받는 중이면 코드는 그대로 두고 시간만 늘림 */
    fun openPairing() { val f = synchronized(pl) { val f = code < 0 || !pairingOpen; if (f) fresh(); until = wall() + 600_000; f }; if (f) { changed(); pool.execute { announce() } } }
    /** 화면이 보이는 동안: 받는 중일 때만 시간을 늘림 */
    fun keepPairing() { synchronized(pl) { if (code >= 0 && pairingOpen) until = wall() + 600_000 } }
    fun newCode() { synchronized(pl) { fresh(); until = wall() + 600_000 }; changed() }
    fun closePairing() { synchronized(pl) { if (code < 0) return; code = -1; qr = null; until = 0 }; changed() }
    /** 코드를 너무 많이 틀려 막힌 동안 남은 초 (QR 은 막히지 않음) */
    val pairLock get() = synchronized(pl) { ((lockUntil - wall()).coerceIn(0, 3_600_000) + 999).toInt() / 1000 }
    val pairCode get() = synchronized(pl) { if (code < 0 || !pairingOpen) null else "%06d".format(code) }
    val pairUri get() = synchronized(pl) { qr?.takeIf { pairingOpen }?.let { "midias://pair?id=" + me.id + "&n=" + Links.enc(me.name) + "&k=" + Cr.b64(it) + "&a=" + myAddrs().joinToString(",") } }
    override fun pairKey(id: String) = find(id)?.key
    override fun token(mode: String, tid: String?): ByteArray? { if (mode == "guest") return tid?.let(guestToken); return synchronized(pl) { qr?.takeIf { pairingOpen && tid == Wire.tokenId(it) } } }
    override fun takeToken(tid: String?): Boolean { synchronized(pl) { val q = qr; if (q == null || !pairingOpen || tid != Wire.tokenId(q)) return false; fresh() }; changed(); return true }
    override fun pinCode(): Int = synchronized(pl) { if (code < 0 || !pairingOpen) throw WireException("closed"); if (pairLock > 0) throw WireException("locked", pairLock); code }
    /** 여러 연결을 한꺼번에 열어 두고 답을 내도 여기서 한 줄로 세움: 코드 하나에 다섯 번까지. 그사이 코드가 바뀌었거나 막혔으면 맞았는지도 알려 주지 않음 */
    override fun pinProof(code: Int, ok: Boolean) {
        val e = synchronized(pl) {
            if (this.code < 0 || !pairingOpen) throw WireException("closed"); if (pairLock > 0) throw WireException("locked", pairLock); if (code != this.code) throw WireException("code")
            if (ok) { locks = 0; fresh(); null } else if (++wrong < 5) WireException("code", 5 - wrong)
            else { lockUntil = wall() + minOf(10, 1 shl minOf(locks++, 4)) * 60_000L; this.code = Cr.code(); wrong = 0; WireException("locked", pairLock) }   // 1 · 2 · 4 · 8 · 10분. QR 은 그대로
        }
        if (e?.code != "code") changed(); if (e != null) throw e
    }
    override fun paired(who: DevInfo, key: ByteArray) = addPeer(who, key, null)
    private fun addPeer(who: DevInfo, key: ByteArray, addr: String?) {
        synchronized(lock) { val p = peers.find { it.id == who.id } ?: Peer(who.id, who.name, who.kind, key).also { peers += it }; p.key = key; p.name = who.name; p.kind = who.kind; p.fails = 0; p.lastError = null; if (addr != null) { p.addrs.remove(addr); p.addrs.add(0, addr) }; found.remove(who.id) }
        save(); changed(); pairedWith(who)
    }
    fun pairByCode(addr: String, code0: String): Link { val c = code0.filter { it.isDigit() }; if (c.length != 6) throw WireException("code"); val s = dial(split(addr), 6000); val ch = try { Wire.connect(s, me, "pake", null, c.toInt()) } catch (e: Exception) { s.close(); throw e }; return afterPair(ch, addr) }
    fun pairByUri(uri: String): Link { val q = query(uri, "pair"); val key = Cr.unB64(q["k"]); if (key?.size != 16) throw WireException("proto"); return each(q["a"]) { s, a -> afterPair(Wire.connect(s, me, "qr", key, -1) { if (it.id != q["id"]) throw WireException("refused") }, a) } }
    /** MusiConnect 초대 링크로 손님 연결 */
    fun joinGuest(uri: String): Link { val q = query(uri, "join"); val key = Cr.unB64(q["k"]) ?: throw WireException("proto"); return each(q["a"]) { s, _ -> adopt(Wire.connect(s, me, "guest", key)) } }
    private fun each(addrs: String?, f: (Socket, String) -> Link): Link {
        var last: Exception = WireException("proto")
        for (a in (addrs ?: "").split(',').filter { it.isNotBlank() }.take(6)) { var s: Socket? = null; try { s = dial(split(a), 2500); return f(s, a) } catch (e: WireException) { s?.close(); if (e.code != "refused") throw e; last = e } catch (e: Exception) { s?.close(); last = e } }
        throw last
    }
    private fun afterPair(c: Channel, addr: String): Link { val (h, p) = split(addr); addPeer(c.remote, c.newKey!!, "$h:$p"); return adopt(c) }
    private fun dial(a: Pair<String, Int>, ms: Int): Socket {
        val to = InetSocketAddress(a.first, a.second); if (to.isUnresolved) throw UnknownHostException()
        try { val s = Socket(); try { s.connect(to, ms); return s } catch (e: IOException) { s.close(); throw e } } catch (e: IOException) {
            // 인터넷이 안 되는 Wi-Fi 에 붙어 있으면 Android 가 모바일 데이터로 보내려 함 → Wi-Fi 로 직접
            @Suppress("DEPRECATION") val w = cm.allNetworks.firstOrNull { n -> n != cm.activeNetwork && cm.getNetworkCapabilities(n)?.hasTransport(NetworkCapabilities.TRANSPORT_WIFI) == true } ?: throw e
            val s = w.socketFactory.createSocket(); try { s.connect(to, ms); return s } catch (x: IOException) { s.close(); throw x }
        }
    }

    // ── 받기 ──
    /** 누구인지 아직 말하지 않은 연결. 자리가 모자라면 가장 많이 두드린 주소의 가장 오래된 것을, 20초가 지나면 모두 내보냄 (PC Node.cs 와 같음) */
    private class Knock(val c: Socket) { val from: String = c.inetAddress?.hostAddress ?: ""; val at = Mono.now }
    private val knocks = ArrayList<Knock>()
    /** 온 차례대로(받는 스레드에서) 셈: 몰아친 연결들 뒤에 온 내 기기가 먼저 밀려나지 않게 */
    private fun knocked(c: Socket) { val out = synchronized(knocks) { knocks += Knock(c); if (knocks.size > 24) knocks.groupBy { it.from }.values.maxBy { it.size }.minBy { it.at }.also { knocks.remove(it) } else null }; runCatching { out?.c?.close() } }
    private fun known(c: Socket) { synchronized(knocks) { knocks.removeAll { it.c === c } } }
    private fun dropSlow() { val old = Mono.now - 20_000_000_000L; val l = synchronized(knocks) { knocks.filter { it.at < old }.also { knocks.removeAll(it.toSet()) } }; l.forEach { runCatching { it.c.close() } } }
    private fun serve(c: Socket) {
        var mine = false
        try { c.soTimeout = 8000; if (String(Wire.readAll(c.getInputStream(), 4), Charsets.US_ASCII) == "MUS1") { val ch = Wire.accept(c, this); mine = true; known(c); adopt(ch) } }
        catch (e: WireException) { Log.add("연결 거절: " + e.code) } catch (_: Throwable) { } finally { known(c); if (!mine) runCatching { c.close() } }
    }
    private fun adopt(c: Channel): Link {
        val guest = c.mode == "guest"; val p = if (guest) null else find(c.remote.id); if (!guest && p == null) { c.close(); throw WireException("unknown") }
        val l = Link(c, p, guest); val key = if (guest) "guest:" + c.remote.id else c.remote.id; var old: Link?
        synchronized(lock) {
            old = links[key]; val o = old
            // 양쪽이 동시에 걸어 두 개가 되면: 번호가 작은 기기가 건 쪽을 남김 (양쪽이 같은 결론)
            if (o != null && !o.ch.closed && c.initiator != o.ch.initiator && Mono.now - o.lastRx < 8_000_000_000L) { val keepMine = me.id < c.remote.id; if (o.ch.initiator == keepMine) { c.close(); return o } }
            links[key] = l
        }
        old?.ch?.close(); if (p != null) { p.name = c.remote.name; p.kind = c.remote.kind; p.fails = 0; p.lastError = null; save() }
        c.readTimeout(100_000); l.start(); thread(name = "mn-read", isDaemon = true) { readLoop(l, key) }
        l.send(obj("t" to "hi", "ver" to Wire.appVersion, "addrs" to JSONArray(if (guest) emptyList<String>() else myAddrs()))); Log.add("연결됨: " + l.kind + (if (guest) " (손님)" else "") + if (c.initiator) " →" else " ←")
        runCatching { up(l) }.onFailure { Log.err("연결 처리", it) }; changed(); return l
    }
    private fun readLoop(l: Link, key: String) {
        var why = ""
        try {
            while (!stop) {
                val (m, bin) = l.ch.read(); l.lastRx = Mono.now
                when (val t = m.str("t")) {
                    "ping" -> { l.send(obj("t" to "pong", "x" to m.num("x"))); continue }
                    "pong" -> { l.rtt = (Mono.now - m.num("x")) / 1e6; continue }
                    "forget" -> if (l.peer != null) { synchronized(lock) { peers.removeAll { it.id == l.id } }; save(); why = "forget"; break }
                    "hi" -> l.peer?.let { p -> val a = m.optJSONArray("addrs"); synchronized(lock) { var at = minOf(1, p.addrs.size); for (i in 0 until minOf(6, a?.length() ?: 0)) (a!!.opt(i) as? String)?.let { x -> if (split(x).first.matches(Regex("[0-9.]{7,15}")) && x !in p.addrs) p.addrs.add(at++, x) }; while (p.addrs.size > 10) p.addrs.removeAt(10) }; save() }
                    else -> { }
                }
                runCatching { message(l, m, bin) }.onFailure { Log.err("메시지 처리 (${m.str("t")})", it) }
            }
        } catch (e: Exception) { why = (e as? WireException)?.code ?: e.javaClass.simpleName }
        l.ch.close(); val gone = synchronized(lock) { if (links[key] === l) { links.remove(key); true } else false }
        if (gone) { Log.add("연결 끊김: " + l.kind + " " + why); l.peer?.nextTry = Mono.now + 2_000_000_000L; runCatching { down(l) }; changed() }
    }

    // ── 끊긴 기기 다시 잇기 ──
    private var n = 0
    private fun tick() {
        dropSlow(); n++; if (n == 1 || n == 2 || n == 4 || pairingOpen || n % 40 == 0) announce(); val now = Mono.now
        for (l in allLinks) { if (now - l.lastRx > 95_000_000_000L) { l.ch.close(); continue }; if (now - l.lastRx > 45_000_000_000L || l.rtt < 0) l.send(obj("t" to "ping", "x" to now.toDouble())) }
        for (p in allPeers) if (linkOf(p.id) == null && !p.trying && now >= p.nextTry && p.addrs.isNotEmpty()) pool.execute { tryPeer(p) }
    }
    fun retry(id: String) { val p = find(id) ?: return; p.fails = 0; p.nextTry = 0; pool.execute { announce(); tryPeer(p) } }
    fun retryAll() = allPeers.forEach { if (linkOf(it.id) == null) { it.fails = 0; it.nextTry = 0 } }
    private fun tryPeer(p: Peer, first: String? = null) {
        synchronized(p) { if (p.trying || linkOf(p.id) != null || stop) return; p.trying = true }
        try {
            for (a in synchronized(lock) { p.addrs.sortedByDescending { it == first } }) { var s: Socket? = null
                try { s = dial(split(a), 2500); val c = Wire.connect(s, me, "auth", p.key, -1) { if (it.id != p.id) throw WireException("refused") }; synchronized(lock) { p.addrs.remove(a); p.addrs.add(0, a) }; adopt(c); return }
                catch (e: WireException) { s?.close(); p.lastError = e.code } catch (_: Exception) { runCatching { s?.close() } } }
            p.fails++; p.nextTry = Mono.now + intArrayOf(5, 10, 20, 40, 60, 120, 300)[minOf(p.fails - 1, 6)] * 1_000_000_000L
        } finally { p.trying = false }
    }
}
