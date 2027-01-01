// 곡 손질 · 갈피 · 구간 되풀이 · 모두 멈춤 · 밤 소리 한도. PC src/App/Keep.cs 와 같은 규칙 (바꾸면 양쪽을 함께)
//  손질과 갈피는 짝지은 기기끼리 맞춰 둠(나중에 고친 것이 이김). 건너뛰고 되풀이하는 일은 재생하는 기기가 스스로 함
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
import kotlin.math.roundToInt

/** from: 여기부터 시작 · to: 여기에서 다음 곡 · skip: 나오면 건너뜀 */
class SongNote(val title: String, val artist: String, val dur: Double, val from: Double = 0.0, val to: Double = 0.0, val skip: Boolean = false, var at: Long = 0, val gone: Boolean = false) {
    val key get() = Track.norm(title) + "|" + Track.norm(artist); val empty get() = from <= 0 && to <= 0 && !skip
    /** 같은 제목이라도 길이가 다르면 다른 음원이라 자리가 맞지 않음 */
    fun fits(t: Track) = dur <= 0 || t.dur <= 0 || abs(dur - t.dur) <= 3
    fun json() = obj("title" to title, "artist" to artist, "dur" to dur, "at" to at).also { if (from > 0) it.put("from", from); if (to > 0) it.put("to", to); if (skip) it.put("skip", true); if (gone) it.put("gone", true) }
    fun say() = if (skip) t("나오면 건너뜀", "skipped when it comes up") else listOfNotNull(if (from > 0) t("${com.namulabs.midias.ui.Ui.time(from)}부터", "from ${com.namulabs.midias.ui.Ui.time(from)}") else null, if (to > 0) t("${com.namulabs.midias.ui.Ui.time(to)}에서 다음 곡", "next song at ${com.namulabs.midias.ui.Ui.time(to)}") else null).joinToString(" · ")
    companion object { fun of(j: JSONObject): SongNote? { val f = j.num("from").coerceIn(0.0, 864000.0); val e = j.num("to").coerceIn(0.0, 864000.0); return SongNote(j.txt("title", 300), j.txt("artist", 300), j.num("dur").coerceIn(0.0, 864000.0), f, if (e > 0 && e < f + 1) 0.0 else e, j.bool("skip"), j.num("at").coerceIn(0.0, 4e12).toLong(), j.bool("gone")).takeIf { it.key.length >= 3 } } }
}
class Bookmark(val id: String, val t: Track, val pos: Double, val where: String, val note: String, var at: Long, val made: Long, val gone: Boolean = false) {
    fun json() = obj("id" to id, "tr" to t.copy(art = null).json(), "pos" to pos, "where" to where, "at" to at, "made" to made).also { if (note != "") it.put("note", note); if (gone) it.put("gone", true) }
    companion object { fun of(j: JSONObject) = Bookmark(j.txt("id", 24), Track.from(j.optJSONObject("tr")), j.num("pos").coerceIn(0.0, 864000.0), j.txt("where", 60), j.txt("note", 200), j.num("at").coerceIn(0.0, 4e12).toLong(), j.num("made").coerceIn(0.0, 4e12).toLong(), j.bool("gone")).takeIf { it.id.length >= 6 && !it.t.empty } }
}

object Keep {
    const val FEAT = "keep"; private const val SONGS = 1500; private const val MARKS = 500; private val f by lazy { File(Kv.ctx.filesDir, "songs.json") }; private val lock = Any()
    private val s = HashMap<String, SongNote>(); private val m = HashMap<String, Bookmark>(); private var loaded = false; private fun now() = System.currentTimeMillis()
    private fun load() {
        if (loaded) return; loaded = true; if (!f.exists()) return
        runCatching { val j = JSONObject(f.readText()); j.optJSONArray("songs").objects(SONGS * 2).forEach { SongNote.of(it)?.let { n -> s[n.key] = n } }; j.optJSONArray("marks").objects(MARKS * 2).forEach { Bookmark.of(it)?.let { b -> m[b.id] = b } } }.onFailure { Log.err("곡 손질 읽기", it); f.renameTo(File(f.path + ".broken")) }
    }
    private fun save() {
        val old = now() - 180L * 86400000; s.values.removeAll { it.gone && it.at < old }; m.values.removeAll { it.gone && it.at < old }; if (s.size > SONGS) s.values.sortedBy { it.at }.take(s.size - SONGS).forEach { s.remove(it.key) }; if (m.size > MARKS) m.values.sortedBy { it.at }.take(m.size - MARKS).forEach { m.remove(it.id) }
        runCatching { val t = File(f.path + ".tmp"); t.writeText(obj("songs" to JSONArray(s.values.map { it.json() }), "marks" to JSONArray(m.values.map { it.json() })).toString()); t.renameTo(f) }.onFailure { Log.err("곡 손질 저장", it) }
    }
    val songs get() = synchronized(lock) { load(); s.values.filter { !it.gone }.sortedByDescending { it.at } }
    val marks get() = synchronized(lock) { load(); m.values.filter { !it.gone }.sortedByDescending { it.made } }
    fun song(t: Track): SongNote? { val k = t.key; return if (k.length < 3) null else synchronized(lock) { load(); s[k]?.takeIf { !it.gone } } }
    internal val any get() = synchronized(lock) { load(); s.values.any { !it.gone } }

    /** 바꾸고 다른 기기에도 알림. 끝이 시작보다 앞이면 false */
    fun set(t: Track, from: Double? = null, to: Double? = null, skip: Boolean? = null): Boolean {
        val k = t.key; if (k.length < 3) return false
        val n = synchronized(lock) { load(); val o = s[k]; val keep = o?.takeIf { !it.gone && it.fits(t) }; val a = from ?: keep?.from ?: 0.0; val b = to ?: keep?.to ?: 0.0; val c = skip ?: (o?.takeIf { !it.gone }?.skip ?: false); if (b > 0 && b < a + 1) return false; val x = SongNote(t.title, t.artist, if (t.dur > 0) t.dur else o?.dur ?: 0.0, a, b, c, maxOf(now(), (o?.at ?: 0) + 1)); SongNote(x.title, x.artist, x.dur, a, b, c, x.at, x.empty).also { s[k] = it; save() } }
        tell(listOf(n), emptyList()); Touch.look(); Hub.touch(); return true
    }
    fun mark(t: Track, pos: Double, where: String, note: String = ""): Bookmark? { if (t.empty) return null; val b = Bookmark(Cr.hex(Cr.rand(6)), t.copy().also(TrackMap::fill), maxOf(0.0, pos), where, note.trim().take(200), now(), now()); synchronized(lock) { load(); m[b.id] = b; save() }; tell(emptyList(), listOf(b)); Hub.touch(); return b }
    fun edit(id: String, note: String? = null, gone: Boolean = false) { val b = synchronized(lock) { load(); val o = m[id] ?: return; Bookmark(o.id, o.t, o.pos, o.where, note?.trim()?.take(200) ?: o.note, maxOf(now(), o.at + 1), o.made, gone).also { m[id] = it; save() } }; tell(emptyList(), listOf(b)); Hub.touch() }
    suspend fun go(b: Bookmark, to: String, stage: (String) -> Unit = {}) = Hub.openOn(to, b.t.copy().also(TrackMap::fill), b.pos, false, "", stage)

    private fun msg(a: Collection<SongNote>, b: Collection<Bookmark>) = obj("t" to "keep", "now" to now(), "songs" to JSONArray(a.map { it.json() }), "marks" to JSONArray(b.map { it.json() }))
    private fun tell(a: Collection<SongNote>, b: Collection<Bookmark>, but: String? = null) { if (!Hub.running) return; val j = msg(a, b); Hub.node.allLinks.forEach { if (!it.guest && it.id != but && FEAT in it.state.feats) it.send(j) } }
    /** 그 기기가 이것을 할 줄 안다고 처음 알려 왔을 때: 가진 것을 모두 보냄 (서로) */
    fun greet(l: Link) { if (l.kept || l.guest || FEAT !in l.state.feats) return; l.kept = true; val j = synchronized(lock) { load(); if (s.isEmpty() && m.isEmpty()) return; msg(s.values, m.values) }; l.send(j) }
    fun got(l: Link, j: JSONObject) {
        var skew = now() - j.num("now", now().toDouble()).toLong(); if (abs(skew) < 3000) skew = 0
        fun fix(at: Long) = minOf(now() + 1000, at + skew)
        val give = if (skew == 0L) 0 else 2000; val a = ArrayList<SongNote>(); val b = ArrayList<Bookmark>()
        synchronized(lock) {
            load(); j.optJSONArray("songs").objects(SONGS).forEach { x -> SongNote.of(x)?.let { n -> n.at = fix(n.at); val o = s[n.key]; if (o == null || o.at < n.at - give) { s[n.key] = n; a += n } } }
            j.optJSONArray("marks").objects(MARKS).forEach { x -> Bookmark.of(x)?.let { n -> n.at = fix(n.at); val o = m[n.id]; if (o == null || o.at < n.at - give) { m[n.id] = n; b += n } } }
            if (a.isEmpty() && b.isEmpty()) return; save()
        }
        tell(a, b, l.id); Touch.look(); Hub.touch()
    }

    /** 이 기기에서 나오는 곡에 손질과 되풀이를 실제로 적용 */
    object Touch {
        private class Run(var key: String, val born: Long) { var wait = 0L; var lastT = 0L; var last = -1.0; var started = false; var skipped = false
            /** 사람이 옮긴 것이 아니라 재생이 흘러서 여기까지 왔는지 */ fun flow(at: Double, rate: Double, now: Long) = last >= 0 && abs(at - last - (now - lastT) / 1e9 * rate) < 1.2 }
        private class Loop(val sid: String, val key: String, val a: Double, val b: Double)
        private val runs = HashMap<String, Run>(); private var loop: Loop? = null; private var job: Job? = null; private val skips = ArrayDeque<Long>(); private const val SEC = 1_000_000_000L
        /** 되풀이 (b 가 0 이하면 끔). 곡이 바뀌면 저절로 꺼짐 */
        fun loop(p: Play?, a0: Double, b0: Double): Boolean {
            synchronized(this) { if (b0 <= 0) { val was = loop != null; loop = null; if (was) Hub.touch(); return true }; if (p == null || "seek" !in p.can || a0.isNaN() || b0.isNaN()) return false; val a = maxOf(0.0, a0); val b = if (p.t.dur > 0) minOf(b0, p.t.dur - .6) else b0; if (b - a < 1) return false; loop = Loop(p.sid, p.t.key, a, b); val go = p.now > b || p.now < a; runs[p.sid] = Run(p.t.key + "|" + p.t.dur.roundToInt(), Mono.now).also { if (go) it.wait = Mono.now + SEC * 12 / 10 }; if (go) Local.cmd(p.sid, "seek", a) }
            look(); Hub.touch(); return true
        }
        fun fill(p: Play) { val x = synchronized(this) { loop }; if (x != null && x.sid == p.sid && x.key == p.t.key) { p.loopA = x.a; p.loopB = x.b } else { p.loopA = 0.0; p.loopB = 0.0 } }
        private fun one(p: Play, r: Run, now: Long): Double? {
            val at = p.now; val rate = maxOf(.1, p.rate); if (now < r.wait) return (r.wait - now) / 1e9; val x = loop
            if (x != null && x.sid == p.sid) { if (at >= x.b - .03) { if (at < x.b + 1.5 || r.flow(at, rate, now)) { Local.cmd(p.sid, "seek", x.a); r.wait = now + SEC * 12 / 10; r.last = -1.0; return 1.2 }; loop = null; Hub.touch(); return null }; r.last = at; r.lastT = now; return (x.b - at) / rate }
            val n = song(p.t); if (n == null) { r.last = at; return null }
            if (n.skip) { if (!r.skipped && "next" in p.can) { r.skipped = true; while (skips.isNotEmpty() && now - skips.first() > 20 * SEC) skips.removeFirst(); if (skips.size < 12) { skips.addLast(now); Local.cmd(p.sid, "next", null) } }; return null }
            if (!n.fits(p.t)) return null; var due: Double? = null; fun due(d: Double) { due = minOf(due ?: d, d) }
            if (n.from > 0 && !r.started) { if (at < minOf(8.0, n.from - .7) && now - r.born < 20 * SEC) { r.started = true; if ("seek" in p.can) { Local.cmd(p.sid, "seek", n.from); r.wait = now + SEC; r.last = -1.0; return 1.0 } } else if (now - r.born > 4 * SEC) r.started = true else due(.5) }
            if (n.to > 0) { if (at >= n.to - .03) { if (r.last >= 0 && r.last < n.to - .03 && r.flow(at, rate, now)) { if (p.repeat == "one" && "seek" in p.can) Local.cmd(p.sid, "seek", n.from) else Local.cmd(p.sid, if ("next" in p.can) "next" else "pause", null); r.wait = now + 2 * SEC; r.last = -1.0; return 2.0 } } else due((n.to - at) / rate) }
            r.last = at; r.lastT = now; return due
        }
        /** 재생 상태가 바뀔 때 불리고, 지켜볼 자리가 있는 동안만 스스로 다시 불림 */
        fun look() {
            synchronized(this) {
                job?.cancel(); job = null; if (loop == null && !any) { runs.clear(); return }; val now = Mono.now; var due: Double? = null; val l = Local.plays()
                for (p in l) {
                    val k = p.t.key + "|" + p.t.dur.roundToInt(); var r = runs[p.sid]; if (r == null || r.key != k) { if (r != null && r.key.startsWith(p.t.key + "|")) r.key = k else { r = Run(k, now); runs[p.sid] = r } }
                    loop?.let { if (it.sid == p.sid && it.key != p.t.key) { loop = null; Hub.touch() } }; if (!p.playing || p.hold) { r.last = -1.0; continue }; one(p, r, now)?.let { d -> due = minOf(due ?: d, d) }
                }
                runs.keys.retainAll(l.map { it.sid }.toSet()); loop?.let { x -> if (l.none { it.sid == x.sid }) { loop = null; Hub.touch() } }
                due?.let { d -> job = Hub.scope.launch { delay(((if (d > 1) d - .5 else d) * 1000).toLong().coerceIn(15, 5000)); job = null; look() } }
            }
        }
    }
}

/** 모든 기기를 한 번에 멈추고, 나중에 그때 나오던 것만 다시 재생 */
object Hush {
    private var l: List<Triple<String, String, String>> = emptyList(); private var at = 0L
    val waiting get() = if (l.isNotEmpty() && Mono.now - at < 6 * 3600 * 1_000_000_000L) l.size else 0
    suspend fun all(): Int = coroutineScope { val n = Hub.devs().filter { it.online }.flatMap { d -> d.s.plays.filter { it.playing }.map { Triple(d.id, it.sid, it.t.key) } }; val ok = n.map { x -> async { x to Hub.run(x.first, x.second, "pause").ok } }.awaitAll().filter { it.second }.map { it.first }; if (n.isNotEmpty()) { l = ok; at = Mono.now }; Hub.touch(); ok.size }
    suspend fun back(): Int = coroutineScope { val x = if (waiting > 0) l else emptyList(); l = emptyList(); val ds = Hub.devs(); val r = x.filter { (d, sid, k) -> ds.any { it.id == d && it.online && it.s.plays.any { p -> p.sid == sid && !p.playing && p.t.key == k } } }.map { async { Hub.run(it.first, it.second, "play").ok } }.awaitAll().count { it }; Hub.touch(); r }
    fun forget() { l = emptyList(); Hub.touch() }
}

/** 정한 시간대에는 이 기기의 볼륨이 한도를 넘지 않게. 넘으면 서서히 낮춤 */
object Cap {
    val on get() = Kv.bool("cap.on", false); val vol get() = Kv.int("cap.vol", 35).coerceIn(5, 100); val from get() = Kv.int("cap.h1", 23) % 24; val to get() = Kv.int("cap.h2", 7) % 24
    fun inside(h: Int, a: Int, b: Int) = a == b || if (a < b) h in a until b else h >= a || h < b
    val active get() = on && inside(Calendar.getInstance().get(Calendar.HOUR_OF_DAY), from, to)
    fun limit(v: Int) = if (active) minOf(v, vol) else v
    /** 기기의 볼륨 칸이 성겨서, 한 칸씩 내려감. 그대로 둘 때는 -1 */
    fun step(v: Int) = if (active && v > vol + 3 && !Sleeper.fading) maxOf(vol, v - 7) else -1
    fun set(j: JSONObject?): Boolean { if (j == null) return false; Kv.set("cap.on", j.bool("on")); if (j.has("vol")) Kv.set("cap.vol", j.num("vol", 35.0).toInt().coerceIn(5, 100)); if (j.has("h1")) Kv.set("cap.h1", j.num("h1").toInt().coerceIn(0, 23)); if (j.has("h2")) Kv.set("cap.h2", j.num("h2").toInt().coerceIn(0, 23)); return true }
}
