// 들은 기록(이 기기에만) · 오늘의 줄 · 기기별 소리 기억. PC src/Media/Extras.cs · Today.cs · src/App/Loud.cs 와 같은 규칙
package com.namulabs.midias

import com.namulabs.midias.core.*
import com.namulabs.midias.media.Local
import com.namulabs.midias.media.TrackMap
import kotlinx.coroutines.*
import org.json.JSONArray
import org.json.JSONObject
import java.io.File
import java.util.Calendar
import kotlin.math.abs

/** at · 초 단위 시각(epoch). heard: 실제로 들은 초, pos: 멈춘 자리 */
class Heard(val at: Long, val dev: String, val name: String, val app: String, val pkg: String, val t: Track, val heard: Double, val pos: Double, val live: Boolean = false) {
    val resume get() = if (pos > 5 && (t.dur <= 0 || pos < t.dur - 15)) pos else 0.0
    fun json() = obj("at" to at, "dev" to dev, "name" to name, "app" to app, "pkg" to pkg, "tr" to t.copy(art = null).json(), "heard" to heard, "pos" to pos).also { if (live) it.put("live", true) }
    companion object { fun from(j: JSONObject, dev: String? = null, nm: String? = null, skew: Long = 0) = Heard(j.num("at").coerceIn(0.0, 4e9).toLong() + skew, dev ?: j.txt("dev", 60), nm ?: j.txt("name", 60), j.txt("app", 80), j.txt("pkg", 160), Track.from(j.optJSONObject("tr")), j.num("heard").coerceIn(0.0, 864000.0), j.num("pos").coerceIn(0.0, 864000.0), j.bool("live")) }
}

object History {
    private class Cur(val key: String, var t: Track, val app: String, val pkg: String, val name: String, val start: Long, var last: Long) { var heard = 0.0; var pos = 0.0; var rate = 1.0; var playing = true }
    private val f by lazy { File(Kv.ctx.filesDir, "history.jsonl") }; private val now = HashMap<String, Cur>(); private var rows: ArrayList<Heard>? = null
    val on get() = Kv.bool("history", true)
    private fun list(): ArrayList<Heard> = rows ?: ArrayList<Heard>().also { l -> runCatching { if (f.exists()) f.readLines().takeLast(3000).forEach { s -> runCatching { l += Heard.from(JSONObject(s)) } } }; rows = l }
    /** 기기의 재생이 바뀔 때마다. 30초(짧은 곡은 절반) 넘게 들은 것만 남김 */
    @Synchronized fun see(dev: String, name: String, p: Play?) {
        val n = android.os.SystemClock.elapsedRealtime(); var c = now[dev]; if (c != null) { if (c.playing) { val s = minOf(3600.0, (n - c.last) / 1000.0); c.heard += s; c.pos += s * c.rate }; c.last = n }
        val k = p?.let { it.t.key + "@" + it.app }; if (c != null && c.key != k) { close(dev, c); now.remove(dev); c = null }; if (p == null || !on) return
        if (c == null) { if (!p.playing) return; c = Cur(k!!, p.t.copy(), p.appName, p.app, name, System.currentTimeMillis() / 1000, n); now[dev] = c }
        c.playing = p.playing; c.pos = p.now; c.rate = if (p.hold) 0.0 else p.rate; if (p.t.dur > 0 || p.t.yt != null || p.t.spotify != null) c.t = p.t.copy()
    }
    private fun make(dev: String, c: Cur, live: Boolean = false): Heard { val x = if (live) minOf(3600.0, (android.os.SystemClock.elapsedRealtime() - c.last) / 1000.0) else 0.0; val p = c.pos + x * c.rate; return Heard(c.start, dev, c.name, c.app, c.pkg, c.t, Math.round(c.heard + x).toDouble(), Math.round(if (c.t.dur > 0) minOf(c.t.dur, p) else p).toDouble(), live) }
    private fun close(dev: String, c: Cur) { val need = if (c.t.dur > 0) minOf(30.0, c.t.dur / 2) else 30.0; if (c.heard < need || !on) return; val r = make(dev, c); val l = list(); l += r; runCatching { if (f.length() > 1_500_000) f.writeText(l.takeLast(2000).joinToString("") { it.json().toString() + "\n" }) else { val torn = f.length() > 0 && java.io.RandomAccessFile(f, "r").use { it.seek(it.length() - 1); it.read() != 10 }; f.appendText((if (torn) "\n" else "") + r.json().toString() + "\n") } }.onFailure { Log.err("기록 저장", it) } }
    @Synchronized fun all(): List<Heard> = list() + now.filter { it.value.playing }.map { make(it.key, it.value, true) }
    @Synchronized fun flush() { now.forEach { (d, c) -> if (c.playing) c.heard += (android.os.SystemClock.elapsedRealtime() - c.last) / 1000.0; close(d, c) }; now.clear() }
    @Synchronized fun clear() { rows = ArrayList(); now.clear(); f.delete() }
}

object Today {
    const val FEAT = "today"; private const val MAX = 200; private val peer = HashMap<String, List<Heard>>()
    /** 다른 기기가 물었을 때: 이 기기에서 들은 지난 24시간뿐 */
    fun mine(id: Int): JSONObject { val n = System.currentTimeMillis() / 1000; return obj("t" to "res", "id" to id, "ok" to true, "now" to n, "rows" to JSONArray(if (!History.on) emptyList<Any>() else History.all().filter { it.dev == "me" && it.at > n - 86400 }.sortedByDescending { it.at }.take(MAX).map { r -> r.json().also { it.remove("dev"); it.remove("name") } })) }
    fun parse(m: JSONObject, dev: String, name: String): List<Heard> { val n = System.currentTimeMillis() / 1000; var skew = n - m.num("now", n.toDouble()).toLong(); if (abs(skew) < 3) skew = 0; return m.optJSONArray("rows").objects(MAX).map { Heard.from(it, dev, name, skew) }.filter { it.t.title != "" } }
    suspend fun fetch() = coroutineScope { Hub.node.allLinks.filter { !it.guest && FEAT in it.state.feats }.forEach { l -> launch { Hub.query(l, obj("t" to "today?"), 5000)?.takeIf { it.bool("ok") }?.let { m -> val r = parse(m, l.id, l.name); synchronized(peer) { peer[l.id] = r } } } } }
    fun merge(mine: List<Heard>, theirs: List<Heard>): List<Heard> { val by = theirs.groupBy { it.dev + "|" + it.t.key }; return mine.filter { r -> by[r.dev + "|" + r.t.key].orEmpty().none { o -> o.at < r.at + r.heard + 90 && r.at < o.at + o.heard + 90 } } + theirs }
    fun rows(ago: Int): List<Heard> {
        val c = Calendar.getInstance().apply { set(Calendar.HOUR_OF_DAY, 0); set(Calendar.MINUTE, 0); set(Calendar.SECOND, 0); set(Calendar.MILLISECOND, 0); add(Calendar.DAY_OF_YEAR, -ago) }; val from = c.timeInMillis / 1000; c.add(Calendar.DAY_OF_YEAR, 1); val to = c.timeInMillis / 1000
        val th = synchronized(peer) { peer.filterKeys { k -> Hub.node.allPeers.any { it.id == k } }.values.flatten() }; return merge(History.all(), th).filter { it.at in from until to }.sortedByDescending { it.at }
    }
    suspend fun resume(r: Heard, to: String, start: Boolean, stage: (String) -> Unit) = Hub.openOn(to, r.t.copy().also(TrackMap::fill), if (start) 0.0 else r.resume, false, r.pkg, stage)
}

/** 스피커 · 이어폰마다, 낮과 밤을 나눠 늘 듣는 볼륨 */
object Loud {
    val on get() = Kv.bool("vol.memory", true); private fun night() = Calendar.getInstance().get(Calendar.HOUR_OF_DAY).let { it >= 22 || it < 7 }
    private fun key(o: OutDev, n: Boolean) = "vol|" + (if (n) "night|" else "day|") + o.kind + "|" + (if (o.kind == "speaker" || o.kind == "head") "" else o.name); private var k = ""; private var since = 0L; private var job: Job? = null
    /** 같은 볼륨으로 1분을 이어 들으면 '늘 듣는 소리' */
    fun see(o: OutDev?, vol: Int, mute: Boolean, playing: Boolean) { if (!on || o == null || vol < 1 || mute || !playing || Sleeper.fading) { k = ""; return }; val x = key(o, night()); val e = android.os.SystemClock.elapsedRealtime(); if ("$x|$vol" != k) { k = "$x|$vol"; since = e } else if (e - since > 60_000) { since = e; if (Kv.int(x, -1) != vol) Kv.set(x, vol) } }
    fun apply() {
        if (!on || Hub.guest != null || Hub.jam != null || Sleeper.fading) return; val o = Local.outputs().firstOrNull { it.on } ?: return; val to = Kv.int(key(o, night()), -1); val v = Local.volume; if (to < 1 || abs(to - v) < 4) return; job?.cancel()
        job = Hub.scope.launch { if (to < v) Local.setVolume(to) else { var last = v; for (i in 1..10) { delay(300); if (abs(Local.volume - last) > 3) return@launch; Local.setVolume(v + (to - v) * i / 10); last = Local.volume } }; Hub.say(t("${o.name}에서 늘 듣던 볼륨에 맞췄습니다.", "Set to your usual volume on ${o.name}.")); Hub.touch() }
    }
    fun count() = Kv.keys("vol|").size; fun clear() = Kv.keys("vol|").forEach { Kv.set(it, null) }
}
