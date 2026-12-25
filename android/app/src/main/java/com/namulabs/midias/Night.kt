// 자기 전: 정한 시간에 소리를 서서히 줄이고 멈춤 (PC src/App/Night.cs 와 같은 약속).
//  Sleeper : 이 폰의 타이머. 화면이 꺼져 잠들어 있던 시간까지 세는 시계(elapsedRealtime)를 쓰고, 음악이 나오는 동안은 CPU 가 잠들지 않게 붙잡아 둠. 네트워크가 없어도 스스로 멈춤
//  Night   : 여러 기기에 부탁하고, 누가 답했는지와 정말 멈췄는지를 확인
package com.namulabs.midias

import android.app.AlarmManager
import android.app.PendingIntent
import android.content.BroadcastReceiver
import android.content.Context
import android.content.Intent
import android.os.PowerManager
import android.os.SystemClock
import com.namulabs.midias.core.*
import com.namulabs.midias.media.Local
import kotlinx.coroutines.*
import org.json.JSONArray
import org.json.JSONObject
import java.text.SimpleDateFormat
import java.util.Date
import java.util.Locale
import java.util.concurrent.atomic.AtomicInteger
import kotlin.math.ceil

object Sleeper {
    const val PLAIN = 6; private const val BUMP = 3
    private val clock get() = SystemClock.elapsedRealtime()                 // 화면이 꺼져 CPU 가 자는 동안에도 가는 시계 (ms)
    @Volatile private var at = 0L; @Volatile private var fade = PLAIN; @Volatile var id: String? = null; private set; @Volatile var by: String? = null; @Volatile var fading = false; private set
    private val run = AtomicInteger(); private var wl: PowerManager.WakeLock? = null; private var job: Job? = null
    val armed get() = at != 0L
    /** 끝나는 때를 Mono 시계로 (0 = 꺼짐) */
    val monoAt get() = at.let { if (it == 0L) 0L else Mono.now + (it - clock) * 1_000_000 }
    val leftMin get() = maxOf(0.0, (at - clock) / 60000.0)

    @Synchronized fun set(min: Double, fadeSec: Int = PLAIN, nid: String? = null) {
        run.incrementAndGet(); fading = false; at = if (min <= 0) 0 else clock + (minOf(min, 1440.0) * 60000).toLong(); fade = fadeSec.coerceIn(0, 600); id = if (min <= 0) null else nid
        Kv.set("sleep.keep", if (at == 0L) null else obj("until" to System.currentTimeMillis() + (at - clock), "fade" to fade, "id" to id).toString()); alarm(); hold(); undo(); watch()
    }
    fun more(nid: String?, min: Double): Boolean { if (nid == null || id != nid) return false; set(leftMin + min.coerceIn(1.0, 120.0), fade, nid); return true }
    /** 앱이 다시 켜졌을 때 남은 약속을 이어 감 */
    fun restore() { runCatching { val s = Kv.str("sleep.keep"); if (s != "") { val j = JSONObject(s); val m = (j.num("until") - System.currentTimeMillis()) / 60000.0; if (m > .05 && m < 1440) set(m, j.num("fade", 6.0).toInt(), j.str("id")) else Kv.set("sleep.keep", null) } }; undo() }
    /** 줄이다가 끝까지 못 간 볼륨이 남아 있으면 조용할 때 되돌림 */
    private fun undo() { val b = Kv.int("fade.back", -1); if (b > 0 && !fading && !playing()) { Kv.set("fade.back", null); Local.setVolume(b) } }
    private fun playing() = Local.plays().any { it.playing }
    fun curve(x0: Double): Double { val x = x0.coerceIn(0.0, 1.0); return 1 - x * x * (3 - 2 * x) }

    private val fadeOn get() = if (id != null || Kv.bool("sleep.fade", true)) fade else 0
    private fun pi() = PendingIntent.getBroadcast(Kv.ctx, 41, Intent(Kv.ctx, SleepAlarm::class.java), PendingIntent.FLAG_UPDATE_CURRENT or PendingIntent.FLAG_IMMUTABLE)
    /** 타이머가 도는 스레드가 늦게 깨어날 때를 위한 두 번째 줄 */
    private fun alarm() { runCatching { val am = Kv.ctx.getSystemService(AlarmManager::class.java); am.cancel(pi()); if (at != 0L) am.setAndAllowWhileIdle(AlarmManager.ELAPSED_REALTIME_WAKEUP, at - fadeOn * 1000L, pi()) } }
    /** 음악이 나오는(또는 함께 듣는) 동안에만 CPU 를 깨워 둠. 2초마다도 불림 */
    @Synchronized fun hold() {
        val want = fading || at != 0L && (playing() || Hub.guest != null || Hub.jam != null || at - clock < 60_000)
        if (want && wl == null) wl = runCatching { Kv.ctx.getSystemService(PowerManager::class.java).newWakeLock(PowerManager.PARTIAL_WAKE_LOCK, "Midias:sleep").apply { setReferenceCounted(false); acquire(maxOf(60_000L, at - clock) + 180_000L) } }.getOrNull() else if (!want && wl != null) { runCatching { wl?.release() }; wl = null }
    }
    private fun watch() { job?.cancel(); if (at == 0L) return; job = Hub.scope.launch { while (isActive && at != 0L) { val d = at - fadeOn * 1000L - clock; if (d <= 0) { begin(); return@launch }; delay(minOf(d, 5000)) } } }
    /** 알람 · 2초 시계 · 기다리던 일 가운데 먼저 온 것이 시작 */
    @Synchronized fun tick() { if (at == 0L) { if (!fading) undo(); return }; hold(); if (!fading && clock >= at - fadeOn * 1000L) begin() }
    @Synchronized private fun begin() { if (fading || at == 0L) return; fading = true; hold(); val r = run.get(); Hub.touch(); Hub.scope.launch { runCatching { down(r) }.onFailure { Log.err("취침 타이머", it) } } }
    private suspend fun down(r: Int) {
        val f = fadeOn; val nid = id; val end = at; val from = end - f * 1000L; val v0 = Local.volume; var last = v0
        if ((playing() || Hub.guest != null) && f > 0 && v0 > 1 && clock < end) {
            Kv.set("fade.back", v0)
            while (clock < end) {
                delay((f * 50L).coerceIn(100, 1000)); if (r != run.get()) { Kv.set("fade.back", null); Local.setVolume(v0); return }
                val now = Local.volume; if (now > last + BUMP) { awake(r, nid, now); return }                 // 줄어드는 소리를 사람이 다시 올림 = 아직 안 잠
                val v = maxOf(1, Math.round(v0 * curve((clock - from).toDouble() / maxOf(1, end - from))).toInt()); if (v < now) Local.setVolumeSoft(v); last = Local.volume
            }
        } else while (clock < end) { delay(200); if (r != run.get()) return }
        if (r != run.get()) return; if (Hub.guest != null) Hub.leave()
        for (i in 0 until 6) { if (!playing()) break; Hub.pauseAll(); for (k in 0 until 10) { if (!playing()) break; delay(200) } }
        if (nid != null && Hub.jam != null) Hub.stopJam(); delay(700)
        synchronized(this) { if (r != run.get()) { fading = false; return }; at = 0; id = null; fading = false; Kv.set("sleep.keep", null) }
        if (!playing()) undo() else Log.add("취침 타이머: 멈추지 않는 앱이 있어 볼륨을 낮춘 채로 둠"); alarm(); hold(); Hub.touch()
    }
    private fun awake(r: Int, nid: String?, vol: Int) { if (r != run.get()) return; Kv.set("fade.back", null); fading = false; at = clock; if (nid != null) Night.more(10.0, nid) else set(10.0, fade); Local.setVolume(vol); Hub.say(t("소리를 다시 올려서 10분 뒤로 미뤘습니다.", "You turned the volume up, so stopping is put off by 10 minutes.")); Hub.touch() }
}
/** 화면이 꺼져 깊이 잠들어 있을 때 깨우는 알람 */
class SleepAlarm : BroadcastReceiver() { override fun onReceive(c: Context, i: Intent) { Sleeper.tick() } }

object Night {
    /** ask · ok(약속함) · none(답이 없음) · off(연결 안 됨) · denied · stopped(확인함) · lost(약속했지만 끝난 뒤 답이 없음) · still(계속 재생 중) */
    class Who(val id: String, val name: String, @Volatile var state: String = "ask", @Volatile var got: Boolean = false)
    class Group(val id: String, @Volatile var until: Long, val fade: Int, val l: List<Who>, @Volatile var done: Boolean = false) { val left get() = (until - System.currentTimeMillis()) / 60000.0; val bad get() = l.any { it.state in BAD } }
    val BAD = setOf("none", "off", "denied", "lost", "still"); const val FEAT = "night"
    @Volatile var g: Group? = null; private set; private var job: Job? = null

    fun start(min: Double, fade: Int, devs: Collection<String>) { Hub.scope.launch {
        val old = g; if (old != null && !old.done) tell(old, 0.0); val all = Hub.devs(); val x = Group(Cr.hex(Cr.rand(4)), System.currentTimeMillis() + (min * 60000).toLong(), minOf(fade, (min * 60).toInt()), devs.mapNotNull { d -> all.find { it.id == d }?.let { Who(it.id, it.name) } })
        g = x; save(); Hub.touch(); tell(x, min); watch(x) } }
    private suspend fun tell(x: Group, min: Double) { coroutineScope { x.l.forEach { w -> launch { one(x, w, min) } } }; save(); Hub.touch() }
    private suspend fun one(x: Group, w: Who, min: Double) {
        val d = Hub.devs().find { it.id == w.id }; if (d == null || !d.online) { w.state = "off"; return }; if (min > 0) w.state = "ask"
        val r = if (d.me || FEAT in d.s.feats) Hub.run(w.id, null, "night", obj("id" to x.id, "min" to min, "fade" to x.fade, "by" to Hub.node.me.id)) else Hub.run(w.id, null, "sleep", min)
        if (min > 0) { if (r.ok) w.got = true; w.state = if (r.ok) "ok" else when (r.code) { "offline" -> "off"; "denied" -> "denied"; else -> "none" } }
    }
    fun cancel() { val x = g ?: return; job?.cancel(); g = null; save(); Hub.touch(); if (!x.done) Hub.scope.launch { tell(x, 0.0); if (g === x) g = null; save() } }
    fun more(min: Double, nid: String? = null) {
        val x = g; if (x != null && !x.done && (nid == null || x.id == nid)) { x.until = maxOf(x.until, System.currentTimeMillis()) + (min * 60000).toLong(); watch(x); Hub.scope.launch { tell(x, x.left) }; return }
        nid ?: return; val by = Sleeper.by; Sleeper.more(nid, min); var ls = Hub.node.allLinks.filter { !it.guest && FEAT in it.state.feats }; if (ls.any { it.id == by }) ls = ls.filter { it.id == by }; ls.forEach { l -> Hub.scope.launch { Hub.run(l.id, null, "night", obj("id" to nid, "more" to min)) } }
    }
    /** 이 폰이 받은 부탁 */
    fun got(v: Any?): Boolean {
        val j = v as? JSONObject ?: return false; val nid = j.str("id")?.takeIf { it.length <= 40 } ?: return false; val more = j.num("more"); if (more > 0) { val x = g; if (x != null && x.id == nid && !x.done) { more(minOf(120.0, more), nid); return true }; return Sleeper.more(nid, more) }
        val min = j.num("min"); if (min.isNaN() || min < 0) return false; if (min == 0.0 && Sleeper.id != nid) return true; Sleeper.by = j.str("by"); Sleeper.set(min, j.num("fade", 6.0).toInt(), nid); return true
    }
    /** 약속을 못 받은 기기가 다시 연결되면 남은 시간으로 부탁 */
    fun onUp(id: String) { val x = g ?: return; val w = x.l.find { it.id == id } ?: return; if (x.done || w.got || x.left < .05) return; Hub.scope.launch { delay(1200); if (g !== x || x.done || x.left < .05) return@launch; one(x, w, x.left); save(); Hub.touch() } }
    private fun watch(x: Group) { job?.cancel(); job = Hub.scope.launch { while (System.currentTimeMillis() < x.until + 8000) delay(minOf(5000L, x.until + 8001 - System.currentTimeMillis()).coerceAtLeast(50)); end(x) } }
    private suspend fun end(x: Group) {
        coroutineScope { x.l.forEach { w -> launch {
            for (i in 0..1) {
                for (k in 0 until 24) { if (!w.got || w.id == Hub.node.me.id || Hub.node.linkOf(w.id) != null) break; delay(500) }      // 막 끊겼으면 12초까지 기다려 봄
                val s = Hub.askState(w.id); if (s == null) { w.state = if (w.got) "lost" else if (w.state == "denied" || w.state == "off") w.state else "none"; break }
                if (s.plays.none { it.playing }) { w.state = "stopped"; break }; w.state = "still"; if (i == 0 && w.got) { Hub.run(w.id, null, "pauseall"); delay(1500) }
            } } } }
        if (g !== x) return; x.done = true; save(); Hub.touch()
    }
    private fun save() { val x = g; Kv.set("night", x?.let { obj("id" to it.id, "until" to it.until, "fade" to it.fade, "done" to it.done, "devices" to JSONArray(it.l.map { w -> obj("id" to w.id, "name" to w.name, "state" to w.state, "got" to w.got) })).toString() }) }
    fun load() { runCatching {
        val s = Kv.str("night"); if (s == "") return; val j = JSONObject(s); val until = j.num("until").toLong(); if (System.currentTimeMillis() - until > 20 * 3600_000L) { Kv.set("night", null); return }
        val x = Group(j.txt("id", 40), until, j.num("fade").toInt(), j.optJSONArray("devices").objects(20).map { Who(it.txt("id", 60), it.txt("name", 60), it.txt("state", 10), it.bool("got")) }, j.bool("done")); g = x; if (!x.done) { if (x.left > -10) watch(x) else { x.l.forEach { if (it.state == "ok" || it.state == "ask") it.state = "lost" }; x.done = true; save() } } } }

    /** 한 줄씩 (글, 눈여겨볼 것인지) */
    fun parts(x: Group): List<Pair<String, Boolean>> {
        val r = ArrayList<Pair<String, Boolean>>(); fun n(vararg s: String) = x.l.filter { it.state in s }.joinToString(", ") { it.name }.ifEmpty { null }
        if (!x.done) {
            val m = ceil(maxOf(0.0, x.left)).toInt(); n("ok")?.let { r += (if (m == 0) t("곧 멈춥니다: $it", "Stopping soon: $it") else t("${m}분 뒤에 멈춥니다: $it", "Stops in $m min: $it")) to false }; n("ask")?.let { r += t("답을 기다리는 중: $it", "Waiting for an answer: $it") to false }
            n("none")?.let { r += t("답이 없는 기기: $it", "Didn't answer: $it") to true }; n("off")?.let { r += t("연결되지 않은 기기: $it (다시 연결되면 부탁합니다)", "Not connected: $it (asked as soon as it's back)") to true }
        } else {
            val h = SimpleDateFormat("HH:mm", Locale.US).format(Date(x.until)); n("stopped")?.let { r += t("${h}에 멈췄습니다: $it", "Stopped at $h: $it") to false }; n("lost")?.let { r += t("타이머는 걸었지만 끝난 뒤 답이 없는 기기: $it", "Timer was set, but no answer afterwards: $it") to true }; n("still")?.let { r += t("멈추지 않은 기기: $it", "Didn't stop: $it") to true }; n("none", "off", "ask")?.let { r += t("끝까지 답이 없던 기기: $it", "Never answered: $it") to true }
        }
        n("denied")?.let { r += t("조작을 허용하지 않은 기기: $it", "Doesn't allow control: $it") to true }; return r
    }
}
