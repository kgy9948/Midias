// 앱의 가운데: 이 폰의 재생 + 연결된 기기들의 재생을 한 목록으로, 명령을 알맞은 기기로, 이어 듣기 · MusiConnect · 자동화
package com.namulabs.midias

import android.content.Context
import android.media.AudioAttributes
import android.media.AudioFocusRequest
import android.media.AudioManager
import android.media.projection.MediaProjection
import android.os.Build
import android.os.Handler
import android.os.Looper
import android.provider.Settings
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableIntStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.setValue
import com.namulabs.midias.core.*
import com.namulabs.midias.media.ArtStore
import com.namulabs.midias.media.Local
import com.namulabs.midias.media.Opener
import com.namulabs.midias.media.TrackMap
import com.namulabs.midias.sync.JamGuest
import com.namulabs.midias.sync.JamHost
import com.namulabs.midias.sync.Pkt
import kotlinx.coroutines.*
import org.json.JSONArray
import org.json.JSONObject
import java.net.DatagramPacket
import java.net.InetSocketAddress
import java.util.concurrent.ConcurrentHashMap
import java.util.concurrent.atomic.AtomicInteger
import kotlin.concurrent.thread
import kotlin.math.abs

class Dev(val id: String, val name: String, val kind: String, val me: Boolean, val online: Boolean, val s: DevState, val peer: Peer? = null, val link: Link? = null)
/** code null = 됨 */
class Outcome(val code: String?) { val ok get() = code == null }

object Hub {
    lateinit var node: Node; private set
    var jam: JamHost? = null; private set
    var guest: JamGuest? = null; private set
    /** 무엇이든 바뀔 때마다 1씩 */
    var rev by mutableIntStateOf(0); private set
    var toast by mutableStateOf<String?>(null)
    @Volatile var running = false; private set
    val scope = CoroutineScope(SupervisorJob() + Dispatchers.Default); private val main = Handler(Looper.getMainLooper()); private lateinit var ctx: Context
    var onChange: () -> Unit = {}                          // 알림 갱신
    val myName get() = Kv.str("device.name").ifEmpty { Settings.Global.getString(ctx.contentResolver, Settings.Global.DEVICE_NAME) ?: Build.MODEL }
    fun has(p: String) = ctx.checkSelfPermission(p) == android.content.pm.PackageManager.PERMISSION_GRANTED
    val tablet get() = ctx.resources.configuration.smallestScreenWidthDp >= 600

    fun start(c: Context) {
        if (running) return; running = true; ctx = c.applicationContext
        val id = Kv.str("device.id").ifEmpty { Cr.hex(Cr.rand(8)).also { Kv.set("device.id", it) } }; Wire.appVersion = BuildConfig.VERSION_NAME
        node = Node(ctx, DevInfo(id, myName, if (tablet) "tablet" else "phone", BuildConfig.VERSION_NAME)).apply {
            changed = ::fire; message = ::onMessage; guestToken = { tid -> jam?.token?.takeIf { Wire.tokenId(it) == tid } }; pairedWith = { say(t("${it.name} 와 연결했습니다", "Connected to ${it.name}")) }
            up = { l -> if (!l.guest) { l.send(local().json()); Night.onUp(l.id); jam?.back(l) } else jam?.let { l.send(it.info()) } }; down = ::onDown
        }
        Local.init(ctx); Local.changed = ::poke; Local.watch(::onCall, ::onHeadphones, ::onOutput); Sleeper.restore(); Night.load(); node.start()
        node.udp?.let { u -> thread(name = "mn-udp", isDaemon = true) { android.os.Process.setThreadPriority(android.os.Process.THREAD_PRIORITY_URGENT_AUDIO); val b = ByteArray(4096); while (running) try { val d = DatagramPacket(b, b.size); u.receive(d); val at = Mono.now; val n = d.length; if (n < Pkt.HEAD + 16) continue; val from = d.socketAddress as InetSocketAddress; if (b[0].toInt() == Pkt.AUDIO || b[0].toInt() == Pkt.PONG) guest?.onPacket(b, n, from, at) else jam?.onPacket(b, n, from, at) } catch (_: java.net.SocketException) { if (!running) return@thread } catch (e: Exception) { Log.err("소리 받기", e) } } }
        scope.launch { while (running) { delay(2000); runCatching { slow() } } }
    }
    fun say(s: String) { main.post { toast = s } }
    private fun fire() { main.removeCallbacks(tell); main.postDelayed(tell, 60) }
    private val tell = Runnable { rev++; onChange() }
    private val pushR = Runnable { scope.launch { push() } }
    internal fun touch() { poke(); fire() }
    internal fun pauseAll() { cmd(null, "pauseall", null) }
    internal suspend fun query(l: Link, m: JSONObject, ms: Long) = ask(l, m, ms)
    /** 그 기기의 지금 상태. 답이 없으면 null */
    internal suspend fun askState(dev: String): DevState? { if (dev == node.me.id) return local(); val l = node.linkOf(dev) ?: return null; return ask(l, obj("t" to "now?"), 5000)?.optJSONObject("state")?.let(DevState::from) }
    private fun poke() { main.removeCallbacks(pushR); main.postDelayed(pushR, 120) }

    // ── 이 기기의 상태 ──
    @Volatile private var vol = -1; @Volatile private var mute = false; @Volatile private var outs: List<OutDev> = emptyList(); private var n = 0
    fun local() = DevState(Local.plays().onEach { TrackMap.see(it.t); Keep.Touch.fill(it) }.map { jam?.heard(it) ?: it }, vol, mute, outs, false, Sleeper.monoAt, if (Opener.direct) "yes" else "tap", !Local.allowed, DevState.MINE, Sleeper.id, Sleeper.fading)
    private suspend fun slow() {
        Sleeper.tick(); if (jam != null) poke(); val mp = Local.plays().firstOrNull { it.playing }; Rules.note(mp); Loud.see(outs.firstOrNull { it.on }, vol, mute, mp != null)
        if (Cap.on) Cap.step(Local.volume).let { if (it >= 0) Local.setVolume(it) }
        if (node.allLinks.isNotEmpty() || MainActivity.visible || n == 0) { val v = Local.volume; val m = Local.muted; val o = if (n % 4 == 0) Local.outputs() else outs; if (v != vol || m != mute || o.map { it.id to it.on } != outs.map { it.id to it.on }) { vol = v; mute = m; outs = o; push() } }; n++
    }
    private var lastKey = ""; private var lastPos: Map<String, Pair<Double, Long>> = emptyMap(); private var was: Set<String> = emptySet(); private val pl = Any()
    private fun push() {
        Keep.Touch.look()
        synchronized(pl) {
            val s = local(); val now = Mono.now; val k = s.plays.joinToString(";") { it.sid + it.t.key + it.t.art + it.t.yt + it.playing + it.like + it.hasQueue + it.t.dur + it.rate + it.hold + it.can + it.loopA + "-" + it.loopB } + s.vol + s.mute + s.outs.joinToString { it.id + it.on } + s.sleepAt / 2_000_000_000L + s.night + s.fading + s.open + s.needAccess; Rules.note(s.main); History.see("me", myName, s.main)
            val jump = s.plays.any { p -> lastPos[p.sid]?.let { (o, at) -> abs(o + (if (p.playing && !p.hold) (now - at) / 1e9 * p.rate else 0.0) - p.now) > 0.15 } == true }; if (k == lastKey && !jump) return; lastKey = k; lastPos = s.plays.associate { it.sid to (it.now to now) }
            val on = s.plays.filter { it.playing }.map { it.sid }.toSet(); val j = s.json(); if ((on - was).isNotEmpty()) j.put("started", true); was = on; node.allLinks.forEach { if (!it.guest) it.send(j) }
        }
        fire()
    }

    // ── 기기 목록 ──
    fun devs(): List<Dev> = if (!running) emptyList() else listOf(Dev(node.me.id, myName, node.me.kind, true, true, local())) + node.allPeers.map { p -> val l = node.linkOf(p.id); Dev(p.id, p.name, p.kind, false, l != null, l?.state ?: DevState(), p, l) }
    /** 알림 · 잠금 화면에서 다룰 다른 기기 (재생 중인 것 먼저) */
    fun remote(): Pair<Dev, Play>? { val l = devs().filter { !it.me && it.online }; return l.firstNotNullOfOrNull { d -> d.s.plays.firstOrNull { it.playing }?.let { d to it } } ?: l.firstNotNullOfOrNull { d -> d.s.main?.let { d to it } } }

    // ── 명령 ──
    private val req = AtomicInteger(); private val wait = ConcurrentHashMap<Int, CompletableDeferred<JSONObject>>(); private val stages = ConcurrentHashMap<Int, (String) -> Unit>()
    private suspend fun ask(l: Link, m: JSONObject, ms: Long, stage: ((String) -> Unit)? = null): JSONObject? { val id = req.incrementAndGet(); m.put("id", id); val d = CompletableDeferred<JSONObject>(); wait[id] = d; if (stage != null) stages[id] = stage; try { return if (l.send(m)) withTimeoutOrNull(ms) { d.await() } else null } finally { wait.remove(id); stages.remove(id) } }
    suspend fun run(dev: String, sid: String?, c: String, v: Any? = null): Outcome {
        if (dev == node.me.id) return Outcome(if (cmd(sid, c, v)) null else "no"); val l = node.linkOf(dev) ?: return Outcome("offline")
        val r = ask(l, obj("t" to "cmd", "sid" to sid, "c" to c, "v" to v), 8000) ?: return Outcome("timeout"); return Outcome(if (r.bool("ok")) null else r.str("err") ?: "no")
    }
    /** 화면에서: 결과가 나쁘면 한 줄로 알림 */
    fun tap(dev: String, sid: String?, c: String, v: Any? = null) { scope.launch { val r = run(dev, sid, c, v); if (!r.ok) say(why(r.code!!)) } }
    private fun cmd(sid0: String?, c0: String, v: Any?): Boolean {
        val num = (v as? Number)?.toDouble() ?: 0.0
        when (c0) {
            "vol" -> { Local.setVolume(Cap.limit(num.toInt())); vol = Local.volume; mute = Local.muted; poke(); return true }
            "mute" -> { Local.setMute(v == true); mute = Local.muted; poke(); return true }
            "out" -> return outPanel()
            "sleep" -> { Sleeper.set(num); poke(); return true }
            "night" -> { val g = Night.got(v); poke(); return g }
            "cap" -> { val g = Cap.set(v as? JSONObject); poke(); return g }
            "pauseall" -> { Local.plays().filter { it.playing }.forEach { Local.cmd(it.sid, "pause", null) }; return true }
        }
        val l = Local.plays(); val sid = sid0?.ifEmpty { null } ?: (if (c0 == "play") l.firstOrNull() else l.firstOrNull { it.playing } ?: l.firstOrNull())?.sid ?: return false
        if (c0 == "loop") { val j = v as? JSONObject ?: return false; return Keep.Touch.loop(l.firstOrNull { it.sid == sid }, j.num("a"), j.num("b")) }
        val c = if (c0 == "toggle") (if (l.firstOrNull { it.sid == sid }?.playing == true) "pause" else "play") else c0; return Local.cmd(sid, c, v)
    }
    /** 소리 낼 장치 고르기 화면 (Android 는 앱이 직접 바꾸지 못하게 함) */
    fun outPanel(): Boolean { if (!Opener.direct) return false; return if (Build.VERSION.SDK_INT >= 34) { main.post { runCatching { android.media.MediaRouter2.getInstance(ctx).showSystemOutputSwitcher() } }; true } else runCatching { ctx.startActivity(android.content.Intent(Settings.ACTION_BLUETOOTH_SETTINGS).addFlags(android.content.Intent.FLAG_ACTIVITY_NEW_TASK)) }.isSuccess }
    suspend fun queue(dev: String, sid: String): List<QueueItem> { if (dev == node.me.id) return Local.queue(sid); val l = node.linkOf(dev) ?: return emptyList(); return ask(l, obj("t" to "queue?", "sid" to sid), 6000)?.optJSONArray("items").objects(200).map(QueueItem::from) }
    private val artAsked = HashSet<String>()
    fun artOf(dev: String, h: String?): ByteArray? { if (h == null) return null; ArtStore.get(h)?.let { return it }; if (dev == node.me.id) return null; val l = node.linkOf(dev) ?: return null; synchronized(artAsked) { if (!artAsked.add(h)) return null }; l.send(obj("t" to "art?", "h" to h)); main.postDelayed({ synchronized(artAsked) { artAsked.remove(h) } }, 15000); return null }

    // ── 이어 듣기 ──
    /** from 기기의 재생을 to 기기에서 같은 초부터. stage: choose(받는 기기에서 곡을 눌러야 함) · tap(알림을 눌러야 함) */
    suspend fun transfer(from: String, sid: String?, to: String, link: Track? = null, stage: (String) -> Unit = {}): Outcome {
        var src = devs().find { it.id == from } ?: return Outcome("offline"); if (from == to) return Outcome("same")
        src.link?.let { l -> ask(l, obj("t" to "now?"), 1500)?.optJSONObject("state")?.let { l.state = DevState.from(it); src = devs().find { d -> d.id == from } ?: src } }
        val p = (if (sid.isNullOrEmpty()) src.s.main else src.s.plays.find { it.sid == sid }) ?: return Outcome("nothing"); val t = p.t.copy(); if (link != null) { t.yt = link.yt ?: t.yt; t.spotify = link.spotify ?: t.spotify; t.video = link.video } else TrackMap.fill(t); val on = p.playing
        val r = openOn(to, t, p.now, on, p.app, stage); if (r.ok && on) run(from, p.sid, "pause"); return r
    }
    suspend fun openOn(to: String, t: Track, pos: Double, adv: Boolean, app: String, stage: (String) -> Unit = {}): Outcome {
        if (to == node.me.id) return Outcome(Opener.open(t, pos, adv, app, stage).also { if (it == null) Loud.apply() }); val l = node.linkOf(to) ?: return Outcome("offline")
        val r = ask(l, obj("t" to "open", "tr" to t.json(), "pos" to pos, "adv" to adv, "app" to app), 180_000, stage) ?: return Outcome("timeout"); return Outcome(if (r.bool("ok")) null else r.str("err") ?: "failed")
    }
    fun wait(s: Int) = if (s < 60) t("${s}초", "$s s") else if (s % 60 == 0) t("${s / 60}분", "${s / 60} min") else t("${s / 60}분 ${s % 60}초", "${s / 60} min ${s % 60} s")
    /** 몇 초 · 몇 번 남았는지까지 알 때의 한 줄 */
    fun why(e: Throwable): String { val n = (e as? WireException)?.num ?: 0; return if (n > 0 && code(e) == "locked") t("코드를 여러 번 틀려 잠시 막혔습니다. ${wait(n)} 뒤에 다시 해 주세요. QR 로는 지금도 연결할 수 있습니다.", "Blocked after several wrong codes. Try again in ${wait(n)}. The QR code still works.") else if (n > 0 && code(e) == "code") t("코드가 다릅니다. 상대 화면의 코드를 다시 확인해 주세요. (남은 횟수 $n)", "Wrong code. Check the other screen again. (tries left: $n)") else why(code(e)) }
    fun why(c: String) = when (c) {
        "offline" -> t("그 기기가 연결돼 있지 않습니다.", "That device isn't connected."); "nothing" -> t("재생 중인 음악이 없습니다.", "Nothing is playing."); "denied" -> t("그 기기가 허용하지 않았습니다.", "That device doesn't allow it."); "no" -> t("그 앱이 받아들이지 않는 조작입니다.", "That app doesn't support this.")
        "timeout" -> t("재생이 시작됐는지 확인하지 못했습니다.", "Couldn't confirm that playback started."); "need-id" -> t("곡 제목도 주소도 알 수 없습니다.", "Neither the title nor the link of this song is known."); "code" -> t("코드가 다릅니다. 상대 화면에 지금 보이는 코드를 넣어 주세요.", "Wrong code. Enter the code the other screen shows now.")
        "closed" -> t("상대 기기의 '기기' 화면에서 QR 과 코드를 먼저 띄워 주세요.", "Show the QR and code on the other device's Devices page first."); "locked" -> t("코드를 여러 번 틀려 잠시 막혔습니다. 조금 뒤에 다시 해 주세요.", "Too many wrong codes. Try again in a while."); "unknown" -> t("상대 기기가 이 기기를 잊었습니다. 다시 연결해 주세요.", "The other device forgot this one. Pair again.")
        "version" -> t("두 기기의 Midias 버전이 맞지 않습니다. 업데이트해 주세요.", "The two Midias versions don't match. Please update."); "busy" -> t("이미 다른 MusiConnect 에 참여하고 있습니다.", "Already in another MusiConnect."); "full" -> t("MusiConnect 에는 8대까지 참여할 수 있습니다.", "MusiConnect takes up to 8 devices."); "same" -> t("같은 기기입니다.", "That's the same device.")
        "dj" -> t("지금은 방장이 아닙니다.", "You're not the DJ right now."); "dj-pick" -> t("제목만 적힌 신청 곡은 주인 기기에서 골라야 합니다.", "A request with only a title has to be picked on the host device."); "dj-files" -> t("주인이 자기 음악 파일을 틀고 있어 링크를 열 수 없습니다.", "The host is playing its own music files, so links can't be opened.")
        else -> t("하지 못했습니다.", "That didn't work.")
    }
    fun code(e: Throwable) = (e as? WireException)?.code?.let { if (it == "proto" || it == "refused") "failed" else it } ?: "offline"

    // ── 다른 기기에서 온 메시지 ──
    private fun onMessage(l: Link, m: JSONObject, bin: ByteArray?) {
        val k = m.str("t") ?: return; if (k.startsWith("mc.")) { jamMessage(l, k, m); return }; if (l.guest) return; val id = m.num("id").toInt()
        fun res(ok: Boolean, err: String? = null) { l.send(obj("t" to "res", "id" to id, "ok" to ok, "err" to err)) }
        when (k) {
            "state" -> { val st = DevState.from(m); st.plays.forEach { if (it.playing && !it.hold && l.rtt > 0) it.pos += minOf(l.rtt, 1000.0) / 2000 * it.rate }; l.state = st; Keep.greet(l); st.plays.forEach { TrackMap.see(it.t) }; History.see(l.id, l.name, st.main); if (m.bool("started") && Kv.bool("auto.single", false)) cmd(null, "pauseall", null); fire() }
            "art?" -> { val h = Track.hash(m.str("h")); ArtStore.get(h)?.let { l.send(obj("t" to "art", "h" to h), it) } }
            "art" -> { val h = Track.hash(m.str("h")); if (h != null && bin != null && bin.size < 1 shl 20 && Cr.hex(Cr.sha(bin), 8) == h) { ArtStore.keep(h, bin); fire() } }
            "keep" -> if (l.peer?.mayControl == true) scope.launch { Keep.got(l, m) }
            "now?" -> l.send(obj("t" to "res", "id" to id, "ok" to true, "state" to local().json()))
            "today?" -> scope.launch { l.send(if (l.peer?.mayControl == true) Today.mine(id) else obj("t" to "res", "id" to id, "ok" to false, "err" to "denied")) }
            "queue?" -> l.send(obj("t" to "res", "id" to id, "ok" to true, "items" to JSONArray(Local.queue(m.str("sid")).let { q -> q.drop(if (q.size <= 100) 0 else maxOf(0, minOf(q.size - 100, q.indexOfFirst { it.now } - 10))).take(100) }.map { it.json() })))
            "cmd" -> if (l.peer?.mayControl != true) res(false, "denied") else scope.launch { val ok = runCatching { cmd(m.str("sid"), m.str("c") ?: "", m.opt("v").takeIf { it != JSONObject.NULL }) }.getOrDefault(false); res(ok, if (ok) null else "no") }
            "open" -> if (l.peer?.mayOpen != true) res(false, "denied") else scope.launch { val e = runCatching { Opener.open(Track.from(m.optJSONObject("tr")), m.num("pos"), m.bool("adv"), m.txt("app", 160)) { s -> l.send(obj("t" to "res", "id" to id, "stage" to s)) } }.getOrElse { Log.err("이어 듣기", it); "failed" }; res(e == null, e); if (e == null) Loud.apply() }
            "res" -> { val s = m.str("stage"); if (s != null) stages[id]?.invoke(s) else wait[id]?.complete(m) }
            "ev" -> { val on = m.bool("on"); if (m.str("e") == "call" && Kv.bool("auto.call", false) && l.peer?.mayControl == true) pauseFor(on); if (m.str("e") == "headphones" && on && Kv.bool("auto.headphones", false)) Local.plays().firstOrNull { it.playing }?.let { p -> scope.launch { transfer(node.me.id, p.sid, l.id) } } }
        }
    }
    private val paused = ArrayList<String>()
    private fun pauseFor(on: Boolean) { if (on) { val l = Local.plays().filter { it.playing }.map { it.sid }; paused.clear(); paused += l; l.forEach { Local.cmd(it, "pause", null) } } else { paused.forEach { Local.cmd(it, "play", null) }; paused.clear() } }
    private fun onCall(on: Boolean) = node.allLinks.forEach { if (!it.guest) it.send(obj("t" to "ev", "e" to "call", "on" to on)) }
    /** 이 기기의 규칙이 직접 가져올 때는 알리지 않음 (상대의 '넘기기' 설정과 겹쳐 두 번 열리지 않게) */
    private fun onHeadphones() { main.postDelayed({ if (!Rules.takes(Local.outputs().firstOrNull { it.on })) node.allLinks.forEach { if (!it.guest) it.send(obj("t" to "ev", "e" to "headphones", "on" to true)) } }, 700) }
    private fun onOutput(was: OutDev, now: OutDev) = Rules.changed(was, now)

    // ── MusiConnect ──
    /** 물어봐야 할 초대 (기기, 세션, 이름) */
    var invited by mutableStateOf<Triple<Link, String, String>?>(null)
    @Volatile private var joining: String? = null
    private fun jamMessage(l: Link, k: String, m: JSONObject) {
        val sid = m.str("sid") ?: return; val g = guest
        if (g != null && g.host === l) { if (k == "mc.end" && sid == g.sid) { leave(false); say(t("MusiConnect 가 끝났습니다", "MusiConnect has ended")); return }; if (g.onMessage(m)) { fire(); return } }
        when (k) {
            "mc.invite" -> if (jam != null || l.guest) l.send(obj("t" to "mc.no", "sid" to sid, "why" to "busy")) else if (Kv.bool("mc.auto", true) && l.peer?.mayOpen == true) accept(l, sid) else { main.post { invited = Triple(l, sid, m.txt("name", 60)) }; MusiService.askJoin(l.name) }
            "mc.start" -> { if (joining != sid || jam != null) return; leave(); try { guest = JamGuest(node, l, m, ::fire) { tr, app, pos, play -> scope.launch { Opener.follow(tr, app, pos + maxOf(0.0, l.rtt) / 2000, play) } }; if (guest?.own == false) focus(true) } catch (e: Exception) { Log.err("MusiConnect 참여", e); guest = null; l.send(obj("t" to "mc.leave", "sid" to sid)) }; fire() }
            "mc.info" -> if (guest == null && l.guest && joining == null) accept(l, sid)
            else -> { val j = jam; if (j != null) j.onMessage(l, m) else if (k == "mc.join") l.send(obj("t" to "mc.end", "sid" to sid)) }
        }
    }
    /** 방장이 시킨 일 (주인 쪽). null = 됨 */
    private suspend fun djControl(j: JamHost, c: String, v: Any?): String? {
        if (c == "ask") { val a = j.askList.find { it.id == v } ?: return null; val x = Links.parse(a.link) ?: return "dj-pick"; val r = openOn(node.me.id, x, 0.0, false, ""); if (r.ok) j.dropAsk(a.id); return r.code }
        val p = j.nowPlay() ?: return "nothing"; return if (cmd(p.sid, c, v)) null else "no"
    }
    fun accept(l: Link, sid: String) { joining = sid; l.send(obj("t" to "mc.join", "sid" to sid, "feat" to JSONArray(listOf("dj")))); main.post { invited = null } }
    fun decline(l: Link, sid: String) { l.send(obj("t" to "mc.no", "sid" to sid, "why" to "no")); invited = null }
    fun joinUri(uri: String) { if (jam != null) throw WireException("busy"); leave(); joining = null; node.joinGuest(uri) }
    @Synchronized fun leave(tell: Boolean = true) { val g = guest ?: return; guest = null; joining = null; focus(false); scope.launch(Dispatchers.IO) { if (tell) g.leave() else g.close(); if (g.host.guest) { delay(400); g.host.ch.close() } }; fire() }
    fun startJam(mp: MediaProjection?, devs: Collection<String>) { leave(); stopJam(); val j = JamHost(node, mp, { Local.plays().let { l -> l.firstOrNull { it.playing } ?: l.firstOrNull() } }, ::fire); j.control = { c, v -> djControl(j, c, v) }; jam = j; if (mp != null && Kv.bool("mc.quiet", true)) { quiet = Local.volume; Local.lowest(); quietSet = true }; devs.forEach { d -> node.linkOf(d)?.let { j.invite(it) } }; fire() }
    private var quiet = -1; private var quietSet = false
    @Synchronized fun stopJam() { val j = jam ?: return; jam = null; if (quietSet) { quietSet = false; if (Local.isLowest) Local.setVolume(quiet) }; scope.launch(Dispatchers.IO) { j.close(); delay(400); node.allLinks.filter { it.guest }.forEach { it.ch.close() } }; fire() }
    private fun onDown(l: Link) { if (!l.guest) History.see(l.id, l.name, null); jam?.linkDown(l); if (guest?.host === l) { leave(false); say(t("MusiConnect 연결이 끊겼습니다", "MusiConnect lost its connection")) } }
    private var fr: AudioFocusRequest? = null
    /** 이어폰이 빠져 함께 듣던 소리를 멈춰 둠 (폰 스피커에서 갑자기 크게 나오지 않게). '다시 듣기' 를 누르면 이어짐 */
    @Volatile var unplugged = false; private set
    private val noisy = object : android.content.BroadcastReceiver() { override fun onReceive(c: Context, i: android.content.Intent) { val s = guest?.speaker ?: return; s.focusMute = true; unplugged = true; say(t("이어폰이 빠져 소리를 멈췄습니다.", "Headphones came off, so the sound is muted.")); fire() } }
    fun hearAgain() { unplugged = false; guest?.speaker?.focusMute = false; focus(false); focus(true); fire() }
    /** 함께 듣는 동안 이 폰의 다른 음악은 멈추고, 전화가 오면 이쪽이 조용해짐 */
    private fun focus(on: Boolean) {
        val am = ctx.getSystemService(AudioManager::class.java)
        if (on) { val r = AudioFocusRequest.Builder(AudioManager.AUDIOFOCUS_GAIN).setAudioAttributes(AudioAttributes.Builder().setUsage(AudioAttributes.USAGE_MEDIA).setContentType(AudioAttributes.CONTENT_TYPE_MUSIC).build()).setOnAudioFocusChangeListener({ f -> guest?.speaker?.focusMute = unplugged || f == AudioManager.AUDIOFOCUS_LOSS || f == AudioManager.AUDIOFOCUS_LOSS_TRANSIENT }, main).build(); fr = r; am.requestAudioFocus(r); runCatching { ctx.registerReceiver(noisy, android.content.IntentFilter(AudioManager.ACTION_AUDIO_BECOMING_NOISY)) }; if (BuildConfig.DEBUG && Build.VERSION.SDK_INT >= 33) runCatching { ctx.registerReceiver(noisy, android.content.IntentFilter(ctx.packageName + ".NOISY"), Context.RECEIVER_EXPORTED) } }      // 디버그판: 이어폰이 없는 에뮬레이터에서 시험
        else { fr?.let { am.abandonAudioFocusRequest(it); runCatching { ctx.unregisterReceiver(noisy) } }; fr = null; unplugged = false }
    }
}
