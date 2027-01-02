package com.namulabs.midias.ui

import androidx.compose.foundation.layout.*
import androidx.compose.foundation.background
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.graphics.lerp
import androidx.compose.foundation.lazy.*
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.outlined.*
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.text.font.FontFamily
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.unit.*
import androidx.compose.ui.window.Dialog
import androidx.compose.ui.window.DialogProperties
import com.namulabs.midias.*
import com.namulabs.midias.core.*
import com.namulabs.theme.*
import kotlinx.coroutines.*
import org.json.JSONArray
import java.net.HttpURLConnection
import java.net.URL
import java.net.URLEncoder
import kotlin.math.abs

internal data class Caption(val time: Double, val body: String)
private val stamp = Regex("""\[(\d{1,3}):(\d{1,2})(?:[.:](\d{1,3}))?]""")
internal fun parseCaptions(s: String): List<Caption> {
    val lines = s.lines().filterNot { it.trim().matches(Regex("""\[[a-zA-Z]+:.*]""")) }
    val timed = lines.flatMap { line ->
        stamp.findAll(line).map { m ->
            val (_, min, sec, frac) = m.groupValues
            Caption(min.toDouble()*60 + sec.toDouble() + ("0.$frac".toDoubleOrNull() ?: 0.0), stamp.replace(line, "").trim())
        }.toList()
    }
    return if (timed.size >= 2) timed.sortedBy { it.time }
    else lines.map { Caption(-1.0, stamp.replace(it,"").trim()) }.filter { it.body.isNotEmpty() }
}

private fun normName(s: String) = s.lowercase().filter { it.isLetterOrDigit() }
private fun missing(s: String) = normName(s) in listOf("", "release", "unknown", "unknownartist", "variousartists", "알수없음")
private val suffix = Regex("""(?i)(?:\s*[\[(（]|\s+[-–—]\s+)[^\[\]()（）]*(?:\b(?:live|remix|remastered|version|acoustic|edit|cover|mv|official video)\b|라이브|리믹스|버전|커버)[^\[\]()（）]*[\])）]?\s*$""")
private data class Hit(val artist: String, val diff: Double, val text: String, val timed: Boolean, val korean: Boolean, val original: Boolean)
private fun lookup(title: String, artist: String, dur: Double, original: Boolean): List<Caption> {
    if (title.isBlank() || !Kv.bool("lyrics.online", false)) return emptyList()
    fun enc(s: String) = URLEncoder.encode(s, "UTF-8")
    val query = "track_name=" + enc(title) + if (missing(artist)) "" else "&artist_name=" + enc(artist)
    val c = URL("https://lrclib.net/api/search?$query").openConnection() as HttpURLConnection
    val json = try {
        c.connectTimeout = 5000
        c.readTimeout = 8000
        c.instanceFollowRedirects = false
        c.setRequestProperty("User-Agent", "Midias/0.12.0")
        if (c.responseCode != 200) return emptyList()
        c.inputStream.bufferedReader().use { reader ->
            val b = StringBuilder()
            val buf = CharArray(4096)
            while (true) {
                val n = reader.read(buf)
                if (n < 0) break
                require(b.length + n <= 4 * 1024 * 1024)
                b.append(buf, 0, n)
            }
            JSONArray(b.toString())
        }
    } finally { c.disconnect() }
    val options = mutableListOf<Hit>()
    for (i in 0 until json.length()) {
        val v = json.optJSONObject(i) ?: continue
        val singer = v.optString("artistName")
        if (normName(v.optString("trackName")) != normName(title) || missing(singer)) continue
        if (!missing(artist) && normName(artist) != normName(singer)) continue
        val diff = abs(v.optDouble("duration", 0.0) - dur)
        if (missing(artist) && (dur <= 0 || diff > 2.5)) continue
        for (field in listOf("syncedLyrics", "plainLyrics")) {
            if (v.isNull(field)) continue
            val text = v.optString(field)
            if (text.isBlank()) continue
            val body = text.replace(Regex("""\[[^\]\r\n]*]"""), "")
            val ko = body.count { it in '가'..'힣' }
            options += Hit(singer, diff, text, field == "syncedLyrics", ko > 0 && ko * 11 >= body.count { it.isLetter() }, original || (dur > 0 && diff > 15))
        }
    }
    if (missing(artist) && options.map { normName(it.artist) }.distinct().size != 1) return emptyList()
    val best = options.minWithOrNull(compareBy<Hit> { it.original }.thenBy { dur > 0 && it.diff > 2.5 }
        .thenByDescending { it.korean }.thenByDescending { it.timed }.thenBy { if (dur > 0) it.diff else 0.0 }) ?: return emptyList()
    val result = parseCaptions(best.text)
    return if (best.original) result.map { it.copy(time = -1.0) } else result
}

@Composable
internal fun CaptionPanel(d: Dev, p: Play, pos: Double, close: () -> Unit) {
    val look = LocalLook.current
    var mode by remember { mutableStateOf("control") }
    var enabled by remember { mutableStateOf(Kv.bool("lyrics.online", false)) }
    var mood by remember { mutableStateOf(Kv.bool("lyrics.mood", false)) }
    val title = p.t.title
    val artist = p.t.artist.removeSuffix(" - Topic")
    val duration = p.t.dur
    var lines by remember(title, artist, duration, enabled) { mutableStateOf<List<Caption>?>(null) }
    var error by remember(title, artist, enabled) { mutableStateOf(false) }
    LaunchedEffect(title, artist, duration, enabled, mode) {
        if (!enabled || mode != "lyrics" || lines != null) return@LaunchedEffect
        error = false
        try {
            lines = withContext(Dispatchers.IO) {
                val exact = lookup(title, artist, duration, false)
                val base = suffix.replace(title,"").trim()
                if (exact.isEmpty() && base != title && base.isNotEmpty() && !missing(artist)) lookup(base,artist,duration,true) else exact
            }
        } catch (e: CancellationException) { throw e } catch (_: Exception) { error = true }
    }
    val design = remember(title,artist,p.t.album,mood) {
        val tags = (title+" "+p.t.album).lowercase()
        val id = normName(title.substringBefore("(").substringBefore("["))
        val who = normName(artist)
        when {
            !mood -> ""
            id in listOf("nyancat","nyanyanyanyanyanyanya","caramelldansen","runninginthe90s") -> "pixel"
            id in listOf("badapple","coffindance") || id=="astronomia" && ("vicetone" in who || "tonyigy" in who) -> "mono"
            id in listOf("nevergonnagiveyouup","rickroll","gangnamstyle","강남스타일","trololo","wearenumberone","bakamitai","ばかみたい") ||
                id=="allstar" && "smashmouth" in who || id=="sandstorm" && "darude" in who || id=="shootingstars" && "bagraiders" in who -> "meme"
            Regex("""\b(bgm|game music|game ost|battle|djmax|persona [345]|undertale|minecraft)\b|게임 음악|게임 ost|페르소나|원신""").containsMatchIn(tags) ||
                id in listOf("lifewillchange","lastsurprise") && "lyn" in who || id=="kakera" && ("clth" in who || missing(artist) && kotlin.math.abs(duration-147.0)<=1) -> "game"
            Regex("""\b(ost|soundtrack|dmrv|anime|drama)\b|사운드트랙|주제가|드라마""").containsMatchIn(tags) -> "cinema"
            Regex("""\b(piano|acoustic|ballad|chill)\b|발라드|피아노""").containsMatchIn(tags) -> "soft"
            Regex("""\b(jazz|blues|swing)\b|재즈""").containsMatchIn(tags) -> "jazz"
            Regex("""\b(pop|kpop|idol)\b|케이팝""").containsMatchIn(tags) -> "pop"
            Regex("""\b(edm|rock|dance|remix|metal|rap)\b|리믹스|댄스|힙합""").containsMatchIn(tags) -> "energy"
            else -> "night"
        }
    }
    val face = when(design) {
        "pixel","game" -> FontFamily.Monospace
        "cinema","jazz","soft" -> FontFamily.Serif
        "" -> MaterialTheme.typography.bodyLarge.fontFamily
        else -> FontFamily.SansSerif
    }
    val ink = when(design) {
        "meme" -> if(look.dark) Color(0xFFFFE336) else Color(0xFF832E00)
        "mono" -> if(look.dark) Color.White else Color.Black
        "pixel","pop" -> if(look.dark) Color(0xFFFF96DE) else Color(0xFF922175)
        "game" -> if(look.dark) Color(0xFF65E6DC) else Color(0xFF006561)
        "cinema","jazz" -> if(look.dark) Color(0xFFFFD98C) else Color(0xFF7B4C00)
        "soft" -> if(look.dark) Color(0xFFC0C9FF) else Color(0xFF454897)
        "energy" -> if(look.dark) Color(0xFFFF98B4) else Color(0xFFAA1849)
        "night" -> if(look.dark) Color(0xFF91D6FF) else Color(0xFF19437D)
        else -> look.accent
    }
    Dialog(onDismissRequest = close, properties = DialogProperties(usePlatformDefaultWidth = false)) {
        Surface(Modifier.fillMaxSize(), color = if(mood) lerp(look.window,ink,.10f) else look.window, contentColor = look.text) {
            Column(Modifier.safeDrawingPadding().padding(16.dp), horizontalAlignment = Alignment.CenterHorizontally) {
                Row(verticalAlignment = Alignment.CenterVertically) {
                    Box(Modifier.weight(1f)) {
                        NowChips(listOf("lyrics" to t("가사", "Lyrics"), "mini" to t("최소", "Mini"), "control" to t("제어", "Control")), mode) { mode = it }
                    }
                    IconButton(onClick = close) { Icon(Icons.Outlined.Close, t("닫기", "Close")) }
                }
                if (mode != "lyrics") {
                    Spacer(Modifier.weight(1f))
                    Text(title, fontFamily=face, color=if(mood) ink else look.text, fontSize = 24.sp, lineHeight = 30.sp, textAlign = TextAlign.Center, maxLines = 2)
                    Text("$artist   ·   " + Ui.time(pos) + " / " + Ui.time(duration), color = look.sub)
                    Spacer(Modifier.height(16.dp))
                    if (mode == "control") {
                        Row(verticalAlignment = Alignment.CenterVertically) {
                            RoundBtn(Icons.Outlined.SkipPrevious, t("이전 곡","Previous"), "prev" in p.can, size = 56.dp) { Hub.tap(d.id,p.sid,"prev") }
                            val action = if (p.playing) "pause" else "play"
                            RoundBtn(if (p.playing) Icons.Outlined.Pause else Icons.Outlined.PlayArrow, if (p.playing) t("일시 정지","Pause") else t("재생","Play"), action in p.can, solid = true, size = 72.dp) { Hub.tap(d.id,p.sid,action) }
                            RoundBtn(Icons.Outlined.SkipNext, t("다음 곡","Next"), "next" in p.can, size = 56.dp) { Hub.tap(d.id,p.sid,"next") }
                        }
                    }
                    Spacer(Modifier.weight(1f))
                } else {
                    NowToggle(t("인터넷에서 가사 찾기","Look up lyrics"),t("곡명과 가수를 LRCLIB에 보냅니다","Sends title and artist to LRCLIB"),enabled) { enabled = it; Kv.set("lyrics.online", it) }
                    NowToggle(t("곡에 맞춰 가사 꾸미기","Match lyrics to the track mood"),on=mood) { mood=it; Kv.set("lyrics.mood", it) }
                    val data = lines.orEmpty()
                    if (enabled && data.isEmpty()) Text(when {
                        error -> t("가사를 불러오지 못했습니다","Could not load lyrics")
                        lines == null -> t("가사를 찾는 중…","Looking for lyrics…")
                        else -> t("일치하는 가사가 없습니다","No matching lyrics")
                    })
                    val state = rememberLazyListState()
                    val current = data.indexOfLast { it.time >= 0 && it.time <= pos }
                    LaunchedEffect(data,current) {
                        if (current >= 0) state.animateScrollToItem(current, -state.layoutInfo.viewportSize.height / 3)
                        else if (data.isNotEmpty()) state.scrollToItem(0)
                    }
                    LazyColumn(Modifier.fillMaxWidth().weight(1f),state) {
                        itemsIndexed(data) { i,line ->
                            Text(line.body, Modifier.fillMaxWidth().background(if(mood && i==current) ink.copy(alpha=.13f) else Color.Transparent).padding(vertical=9.dp), textAlign=if(design=="game" || design=="energy") TextAlign.Start else TextAlign.Center,
                                fontWeight=if(design=="meme" || design=="mono") FontWeight.Black else null,
                                color=if (i==current || line.time < 0 && mood) ink else look.text,
                                fontFamily=face,
                                fontSize=if(i==current) 23.sp else 18.sp, lineHeight=30.sp)
                        }
                    }
                }
            }
        }
    }
}
