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
private val portalCredits=setOf("glados","ellenmclain","jonathancoulton","portal2","aperturesciencepsychoacousticlaboratories","valve")
private data class Hit(val artist: String, val diff: Double, val text: String, val timed: Boolean, val korean: Boolean, val original: Boolean)
private fun lookup(title: String, artist: String, dur: Double, original: Boolean, provider: Int = 0): List<Caption> {
    if (title.isBlank() || !Kv.bool("lyrics.online", false)) return emptyList()
    fun enc(s: String) = URLEncoder.encode(s, "UTF-8")
    if (provider!=0 && !Kv.bool("lyrics.multi",false)) return emptyList()
    val portal = normName(title)=="wantyougone" && normName(artist) in portalCredits
    val query = "track_name=" + enc(title) + if (missing(artist)||portal) "" else "&artist_name=" + enc(artist)
    if(provider==2 && (missing(artist) || title in listOf(".","..") || artist in listOf(".",".."))) return emptyList()
    val url=when(provider){
        1 -> "https://www.karalyr.com/api/search?$query"
        2 -> "https://api.lyrics.ovh/v1/"+enc(artist).replace("+","%20")+"/"+enc(title).replace("+","%20")
        else -> "https://lrclib.net/api/search?$query"
    }
    val c = URL(url).openConnection() as HttpURLConnection
    val json = try {
        c.connectTimeout = 5000
        c.readTimeout = 8000
        c.instanceFollowRedirects = false
        c.setRequestProperty("User-Agent", "Midias/0.13.1")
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
            if(provider==2) {
                val obj=org.json.JSONObject(b.toString())
                if(obj.isNull("lyrics")) return emptyList()
                return parseCaptions(obj.optString("lyrics")).map{it.copy(time= -1.0)}
            }
            JSONArray(b.toString())
        }
    } finally { c.disconnect() }
    val options = mutableListOf<Hit>()
    for (i in 0 until json.length()) {
        val v = json.optJSONObject(i) ?: continue
        val singer = v.optString("artistName")
        if (normName(v.optString("trackName")) != normName(title) || missing(singer)) continue
        if (!missing(artist) && normName(artist) != normName(singer) && !(portal && normName(singer) in portalCredits)) continue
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
    var multi by remember { mutableStateOf(Kv.bool("lyrics.multi", false)) }
    var mood by remember { mutableStateOf(Kv.bool("lyrics.mood", false)) }
    val title = p.t.title
    val artist = p.t.artist.removeSuffix(" - Topic")
    val duration = p.t.dur
    var lines by remember(title, artist, duration, enabled, multi) { mutableStateOf<List<Caption>?>(null) }
    var error by remember(title, artist, enabled) { mutableStateOf(false) }
    LaunchedEffect(title, artist, duration, enabled, mode, multi) {
        if (!enabled || mode != "lyrics" || lines != null) return@LaunchedEffect
        error = false
        try {
            lines = withContext(Dispatchers.IO) {
                val split = title.split(Regex("""\s+[-–—]\s+"""),limit=2)
                val hasCredit = split.size==2 && (Regex("""(?i)ost|가사|lyrics|feat\.|歌詞""").containsMatchIn(title) ||
                    normName(split[0])==normName(artist) || split[0].contains("米津玄師"))
                val name = (if(hasCredit) split[1] else title).replace(Regex("""(?i)\s*(?:\[[^]]*(?:ost|가사|lyrics|歌詞)[^]]*]|\s+feat\..*)"""),"").trim()
                val who = if(hasCredit) split[0].trim() else artist
                val pair = when {
                    normName(name)=="kickback" && ("米津玄師" in who || "kenshiyonezu" in normName(who)) -> "KICK BACK" to "Kenshi Yonezu"
                    normName(name)=="시작" && ("가호" in who || "gaho" in normName(who)) -> "시작" to "Gaho"
                    else -> name to who
                }
                val queries = mutableListOf(pair)
                if(multi) when(pair){
                    "시작" to "Gaho" -> queries.add("Start Over" to "Gaho")
                    "KICK BACK" to "Kenshi Yonezu" -> queries.add("KICK BACK" to "米津玄師")
                    "Tetoris" to "Hiiragi Magnetite" -> queries.add("テトリス" to "柊マグネタイト")
                }
                val lists = queries.flatMap { (song,credit) -> (0..(if(multi) 2 else 0)).map { source ->
                    async {
                        try { lookup(song,credit,duration,false,source) }
                        catch(e:CancellationException){throw e}
                        catch(_:Exception){null}
                    }
                } }.awaitAll()
                if(lists.all{it==null}) throw java.io.IOException()
                val exact = lists.filterNotNull().filter{it.isNotEmpty()}.maxByOrNull { l ->
                    (if(l.any{it.time>=0}) 2 else 0)+(if(l.any{it.body.any{c->c in '가'..'힣'}}) 1 else 0)
                }.orEmpty()
                val base = suffix.replace(pair.first,"").trim()
                if (exact.isEmpty() && base != pair.first && base.isNotEmpty() && !missing(pair.second)) lookup(base,pair.second,duration,true) else exact
            }
        } catch (e: CancellationException) { throw e } catch (_: Exception) { error = true }
    }
    val design = remember(title,artist,p.t.album,mood) {
        val tags = (title+" "+p.t.album).lowercase()
        val id = normName(title.substringBefore("(").substringBefore("["))
        val who = normName(artist)
        when {
            !mood -> ""
            Regex("""(?:persona|페르소나|ペルソナ|\bp)\s*3(?!\d)""").containsMatchIn(tags) || id in listOf("coloryournight","itsgoingdownnow","burnmydread","キミの記憶") -> "p3"
            Regex("""(?:persona|페르소나|ペルソナ|\bp)\s*4(?!\d)""").containsMatchIn(tags) || id in listOf("reachouttothetruth","pursuingmytrueself","timetomakehistory","heartbeatheartbreak") -> "p4"
            Regex("""(?:persona|페르소나|ペルソナ|\bp)\s*5(?!\d)""").containsMatchIn(tags) || id in listOf("lifewillchange","lastsurprise","beneaththemask","riversinthedesert","wakeupgetupgetoutthere") -> "p5"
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
        "pixel","game","p4" -> FontFamily.Monospace
        "cinema","jazz","soft" -> FontFamily.Serif
        "" -> MaterialTheme.typography.bodyLarge.fontFamily
        else -> FontFamily.SansSerif
    }
    val ink = when(design) {
        "p3" -> if(look.dark) Color(0xFF6AEEFF) else Color(0xFF004E89)
        "p4" -> if(look.dark) Color(0xFFFFE12C) else Color(0xFF583A00)
        "p5" -> if(look.dark) Color(0xFFFF6477) else Color(0xFFA50023)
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
                    if(enabled) NowToggle(t("다중 검색","Multi-source search"),t("Karalyr와 lyrics.ovh에도 곡명과 가수를 보냅니다","Also sends title and artist to Karalyr and lyrics.ovh"),multi) { multi=it; Kv.set("lyrics.multi",it) }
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
                            Text(line.body, Modifier.fillMaxWidth().background(if(mood && i==current) ink.copy(alpha=.13f) else Color.Transparent).padding(vertical=9.dp), textAlign=if(design=="game" || design=="energy" || design=="p5") TextAlign.Start else TextAlign.Center,
                                fontWeight=if(design=="meme" || design=="mono" || design=="p5") FontWeight.Black else null,
                                color=if (i==current || line.time < 0 && mood) ink else look.text,
                                fontFamily=face,
                                fontSize=if(i==current && design in listOf("meme","mono","pixel","p3","p4","p5")) 23.sp else 18.sp, lineHeight=30.sp)
                        }
                    }
                }
            }
        }
    }
}
