// 재생 정보 모델과 JSON (PC src/Core/Model.cs 와 같은 이름) · 공식 링크
package com.namulabs.midias.core

import org.json.JSONArray
import org.json.JSONObject
import java.net.URLEncoder
import java.text.Normalizer

object Mono { val now get() = System.nanoTime() }

data class Track(
    var title: String = "", var artist: String = "", var album: String = "", var dur: Double = 0.0, var yt: String? = null, var spotify: String? = null, var url: String? = null, var video: Boolean = false, var art: String? = null) {
    val key get() = norm(title) + "|" + norm(artist)
    val empty get() = title.isBlank() && yt == null && spotify == null && url == null
    fun same(o: Track?) = o != null && ((yt != null && yt == o.yt) || (spotify != null && spotify == o.spotify) || (key.length > 1 && key == o.key))
    fun json() = obj("title" to title, "artist" to artist, "album" to album, "dur" to dur).also { j -> yt?.let { j.put("yt", it) }; if (video) j.put("video", true); spotify?.let { j.put("sp", it) }; url?.let { j.put("url", it) }; art?.let { j.put("art", it) } }
    companion object {
        private val HASH = Regex("[0-9a-f]{16}")
        fun hash(h: String?) = h?.takeIf { HASH.matches(it) }
        fun from(j: JSONObject?) = if (j == null) Track() else Track(j.txt("title", 300), j.txt("artist", 300), j.txt("album", 300), j.num("dur").coerceIn(0.0, 864000.0), Links.ytId(j.str("yt")), Links.spotifyUri(j.str("sp")), Links.web(j.str("url")), j.bool("video"), hash(j.str("art")))
        fun norm(s: String?): String {
            if (s.isNullOrEmpty()) return ""; val b = StringBuilder(); var d = 0
            for (c in Normalizer.normalize(s, Normalizer.Form.NFKC).lowercase()) when { c == '(' || c == '[' || c == '{' -> d++; c == ')' || c == ']' || c == '}' -> d = maxOf(0, d - 1); d == 0 && c.isLetterOrDigit() -> b.append(c) }
            var r = b.toString(); if (r.endsWith("topic") && r.length > 5) r = r.dropLast(5); return r.ifEmpty { s.filter { it.isLetterOrDigit() }.lowercase() }
        }
    }
}

class Play(
    var sid: String = "", var app: String = "", var appName: String = "", var t: Track = Track(), var pos: Double = 0.0, var at: Long = Mono.now, var rate: Double = 1.0, var playing: Boolean = false, var shuffle: Boolean? = null, var repeat: String? = null,
    var like: Int = -1, var quality: String? = null, val can: MutableSet<String> = sortedSetOf(), val extra: MutableList<Pair<String, String>> = mutableListOf(), var hasQueue: Boolean = false, /** 재생 중이지만 불러오느라 위치가 멈춰 있음 */ var hold: Boolean = false, /** 구간 되풀이 중이면 loopB > 0 (초) */ var loopA: Double = 0.0, var loopB: Double = 0.0) {
    val now: Double get() { var p = if (playing && !hold) pos + (Mono.now - at) / 1e9 * rate else pos; if (t.dur > 0) p = minOf(p, t.dur); return maxOf(0.0, p) }
    fun json() = obj("sid" to sid, "app" to app, "name" to appName, "tr" to t.json(), "pos" to now, "rate" to rate, "play" to playing, "can" to JSONArray(can.toList())).also { j ->
        shuffle?.let { j.put("shuffle", it) }; repeat?.let { j.put("repeat", it) }; if (like >= 0) j.put("like", like == 1); quality?.let { j.put("quality", it) }; if (hasQueue) j.put("queue", true); if (hold) j.put("hold", true); if (loopB > 0) j.put("loop", JSONArray(listOf(loopA, loopB))); if (extra.isNotEmpty()) j.put("extra", JSONArray(extra.map { obj("id" to it.first, "name" to it.second) }))
    }
    companion object {
        fun from(j: JSONObject) = Play(j.txt("sid", 120), j.txt("app", 160), j.txt("name", 80), Track.from(j.optJSONObject("tr")), j.num("pos").coerceIn(0.0, 864000.0), Mono.now, j.num("rate", 1.0).let { if (it <= 0 || it > 4) 1.0 else it }, j.bool("play"), j.opt("shuffle") as? Boolean,
            j.str("repeat")?.takeIf { it == "off" || it == "one" || it == "all" }, when (j.opt("like")) { true -> 1; false -> 0; else -> -1 }, j.txt("quality", 60).ifEmpty { null }, hasQueue = j.bool("queue"), hold = j.bool("hold")).also { p ->
            j.optJSONArray("loop")?.let { a -> val x = a.optDouble(0, -1.0); val y = a.optDouble(1, -1.0); if (x >= 0 && y > x && y < 864000) { p.loopA = x; p.loopB = y } }
            j.optJSONArray("can")?.let { a -> for (i in 0 until minOf(a.length(), 30)) (a.opt(i) as? String)?.takeIf { it.length < 20 }?.let(p.can::add) }; j.optJSONArray("extra").objects(12).forEach { p.extra += it.txt("id", 200) to it.txt("name", 60) }
        }
    }
}

class OutDev(val id: String, val name: String, val kind: String = "speaker", val on: Boolean = false) {
    fun json() = obj("id" to id, "name" to name, "kind" to kind, "on" to on)
    companion object { fun from(j: JSONObject) = OutDev(j.txt("id", 200), j.txt("name", 100), j.txt("kind", 12), j.bool("on")) }
}
class QueueItem(val id: String, val title: String, val artist: String, val now: Boolean = false) {
    fun json() = obj("id" to id, "title" to title, "artist" to artist, "now" to now)
    companion object { fun from(j: JSONObject) = QueueItem(j.txt("id", 200), j.txt("title", 300), j.txt("artist", 300), j.bool("now")) }
}
class DevState(val plays: List<Play> = emptyList(), val vol: Int = -1, val mute: Boolean = false, val outs: List<OutDev> = emptyList(), val canOut: Boolean = false, val sleepAt: Long = 0, val open: String = "yes", val needAccess: Boolean = false,
    /** 0.10 부터: 그 기기가 할 줄 아는 것 (night · today · dj). 0.9.x 는 보내지 않아 비어 있음 */ val feats: Set<String> = emptySet(), val night: String? = null, val fading: Boolean = false) {
    val main get() = plays.firstOrNull { it.playing } ?: plays.firstOrNull()
    val out get() = outs.firstOrNull { it.on } ?: outs.firstOrNull()
    fun json() = obj("t" to "state", "plays" to JSONArray(plays.map { it.json() }), "vol" to vol, "mute" to mute, "outs" to JSONArray(outs.map { it.json() }), "canout" to canOut, "open" to open).also { val l = (sleepAt - Mono.now) / 1e9; if (sleepAt != 0L && l > 0) it.put("sleep", l); if (needAccess) it.put("access", false); if (feats.isNotEmpty()) it.put("feat", JSONArray(feats.sorted())); night?.let { n -> it.put("night", n) }; if (fading) it.put("fading", true) }
    companion object { fun from(j: JSONObject) = DevState(j.optJSONArray("plays").objects(12).map(Play::from), j.num("vol", -1.0).toInt(), j.bool("mute"), j.optJSONArray("outs").objects(20).map(OutDev::from), j.bool("canout"), j.num("sleep").coerceIn(0.0, 86400.0).let { if (it > 0) Mono.now + (it * 1e9).toLong() else 0 }, j.txt("open", 5).ifEmpty { "yes" }, !j.bool("access", true), j.optJSONArray("feat")?.let { a -> (0 until minOf(30, a.length())).mapNotNull { a.opt(it) as? String }.filter { it.length < 20 }.toSet() } ?: emptySet(), j.txt("night", 40).ifEmpty { null }, j.bool("fading"))
        val MINE = setOf("night", "today", "dj", "keep", "loop") }
}

object Links {
    private val ID = Regex("[A-Za-z0-9_-]{11}")
    private val YT = listOf(Regex("^https?://(?:[a-z0-9-]+\\.)?(?:youtube\\.com|youtube-nocookie\\.com)/(?:watch\\?(?:[^#]*&)?v=|shorts/|embed/|live/|v/)([A-Za-z0-9_-]{11})(?:[?&#/]|$)", RegexOption.IGNORE_CASE), Regex("^https?://youtu\\.be/([A-Za-z0-9_-]{11})(?:[?&#/]|$)", RegexOption.IGNORE_CASE), Regex("^https?://i\\d?\\.ytimg\\.com/(?:vi|vi_webp)/([A-Za-z0-9_-]{11})/", RegexOption.IGNORE_CASE))
    private val SP = Regex("^spotify:(track|episode):([A-Za-z0-9]{22})$"); private val SPU = Regex("^https?://open\\.spotify\\.com/(?:intl-[a-z]+/)?(track|episode)/([A-Za-z0-9]{22})(?:[?#/]|$)", RegexOption.IGNORE_CASE)
    fun ytId(s0: String?): String? { val s = s0?.trim() ?: return null; if (ID.matches(s)) return s; return YT.firstNotNullOfOrNull { it.find(s)?.groupValues?.get(1) } }
    fun spotifyUri(s0: String?): String? { val s = s0?.trim() ?: return null; if (SP.matches(s)) return s; return SPU.find(s)?.let { "spotify:${it.groupValues[1].lowercase()}:${it.groupValues[2]}" } }
    fun web(s: String?): String? { val x = s?.trim() ?: return null; return x.takeIf { it.length < 2000 && (it.startsWith("https://", true) || it.startsWith("http://", true)) && runCatching { java.net.URI(it).host != null }.getOrDefault(false) } }
    fun parse(text: String?): Track? {
        for (w in (text ?: "").split(' ', '\n', '\r', '\t')) { if (w.length < 12 || !(w.startsWith("http") || w.startsWith("spotify:"))) continue; ytId(w)?.let { return Track(yt = it, video = !w.contains("music.youtube.com", true)) }; spotifyUri(w)?.let { return Track(spotify = it) }; web(w)?.let { return Track(url = it) } }
        return null
    }
    fun ytMusic(id: String, pos: Double) = "https://music.youtube.com/watch?v=$id" + if (pos >= 1) "&t=${pos.toInt()}" else ""
    fun ytWatch(id: String, pos: Double) = "https://www.youtube.com/watch?v=$id" + if (pos >= 1) "&t=${pos.toInt()}s" else ""
    fun query(t: Track) = (t.title + " " + t.artist).trim()
    fun ytMusicSearch(t: Track) = "https://music.youtube.com/search?q=" + enc(query(t))
    fun share(t: Track): String? = t.yt?.let { if (t.video) ytWatch(it, 0.0) else ytMusic(it, 0.0) } ?: t.spotify?.let { "https://open.spotify.com/" + it.drop(8).replace(':', '/') } ?: t.url
    fun enc(s: String): String = URLEncoder.encode(s, "UTF-8").replace("+", "%20")
}
