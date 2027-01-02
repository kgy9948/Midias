// 지금 재생: 모든 기기에서 나오는 음악을 한눈에 보고 조작
package com.namulabs.midias.ui

import android.content.Intent
import android.provider.Settings
import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.automirrored.outlined.VolumeOff
import androidx.compose.material.icons.automirrored.outlined.VolumeUp
import androidx.compose.material.icons.outlined.*
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.platform.LocalConfiguration
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import com.namulabs.midias.*
import com.namulabs.midias.core.*
import com.namulabs.midias.media.Local
import com.namulabs.midias.media.TrackMap
import com.namulabs.theme.*
import kotlinx.coroutines.delay
import kotlin.math.ceil

@Composable
fun NowScreen() {
    val ds = Hub.rev.let { Ui.tick; Hub.devs() }; val ctx = LocalContext.current; val playing = ds.filter { d -> d.online && d.s.plays.any { it.playing } }
    var tick by remember { mutableIntStateOf(0) }; LaunchedEffect(Unit) { while (true) { delay(500); tick++ } }
    val line = when (playing.size) { 0 -> t("지금은 모든 기기가 조용합니다.", "All your devices are quiet right now."); 1 -> t("${playing[0].name}에서 재생 중입니다.", "Playing on ${playing[0].name}."); else -> t("기기 ${playing.size}대에서 재생 중입니다.", "Playing on ${playing.size} devices.") }
    NowPage(t("지금 재생", "Now playing"), line) {
        TopRow(tick)
        if (!Local.allowed) NowSection(t("이 기기의 음악도 보려면", "To see this device's music"), t("Android 의 '알림 접근' 을 허용해야 어떤 앱이 무엇을 재생하는지 알 수 있습니다. Midias 는 알림 내용을 받지 않고 재생 정보만 봅니다.", "Allow Android's “notification access” so Midias can see which app is playing what. It doesn't receive your notifications, only playback info.")) { NowBtn(t("허용 화면 열기", "Open the setting"), kind = Kind.FILL) { access(ctx) } }
        val rows = ds.flatMap { d -> if (d.online && d.s.plays.isNotEmpty()) d.s.plays.take(4).map { d to it } else listOf(d to null) }.sortedBy { (d, p) -> if (p?.playing == true) 0 else if (p != null) 1 else if (d.online) 2 else 3 }
        val one = @Composable { (d, p): Pair<Dev, Play?> -> key(d.id, p?.sid) { if (p != null) PlayerCard(d, p, tick) else QuietCard(d) } }
        if (LocalConfiguration.current.screenWidthDp >= 1000 && rows.size > 1) Row(horizontalArrangement = Arrangement.spacedBy(12.dp)) { for (k in 0..1) Column(Modifier.weight(1f), Arrangement.spacedBy(12.dp)) { rows.filterIndexed { i, _ -> i % 2 == k }.forEach { one(it) } } }
        else Column(verticalArrangement = Arrangement.spacedBy(12.dp)) { rows.forEach { one(it) } }
        if (ds.size == 1) NowSection(t("다른 기기 연결하기", "Connect another device"), t("같은 Wi-Fi 에 있는 PC · 폰 · 태블릿에 Midias 를 설치하고 한 번 연결하면, 여기에서 모두 보고 조작할 수 있습니다.", "Install Midias on a PC, phone or tablet on the same Wi-Fi and pair once. Then you can see and control them all here.")) { NowBtn(t("기기 연결", "Connect a device"), kind = Kind.FILL, icon = Icons.Outlined.Add) { Ui.tab = "devices" } }
    }
}
fun access(ctx: android.content.Context) { val c = android.content.ComponentName(ctx, com.namulabs.midias.media.Watcher::class.java).flattenToString(); runCatching { if (android.os.Build.VERSION.SDK_INT >= 30) ctx.startActivity(Intent(Settings.ACTION_NOTIFICATION_LISTENER_DETAIL_SETTINGS).putExtra(Settings.EXTRA_NOTIFICATION_LISTENER_COMPONENT_NAME, c)) else error("") }.onFailure { runCatching { ctx.startActivity(Intent(Settings.ACTION_NOTIFICATION_LISTENER_SETTINGS)) } } }

@Composable
private fun QuietCard(d: Dev) = NowBox(pad = 12.dp) {
    val l = LocalLook.current
    Row(verticalAlignment = Alignment.CenterVertically) { Icon(Ui.icon(d.kind), null, tint = if (d.online) l.text else l.sub); Spacer(Modifier.width(14.dp)); Column(Modifier.weight(1f)) { Text(d.name, color = l.text, fontWeight = FontWeight.SemiBold, maxLines = 1, overflow = TextOverflow.Ellipsis); Small(if (!d.online) offline(d) else if (d.s.needAccess && !d.me) t("그 기기에서 '알림 접근' 을 허용하면 음악이 보입니다", "Allow notification access on that device to see its music") else t("재생 중인 음악 없음", "Nothing playing")) }
        if (!d.online) RoundBtn(Icons.Outlined.Refresh, t("다시 연결해 보기", "Try to reconnect")) { Hub.node.retry(d.id) } }
}
fun offline(d: Dev) = when (d.peer?.lastError) { "unknown" -> t("상대 기기가 이 기기를 잊었습니다 — 다시 연결해 주세요", "That device forgot this one — pair again"); "version" -> t("Midias 버전이 서로 맞지 않습니다", "The Midias versions don't match"); else -> t("꺼져 있거나 다른 네트워크에 있습니다", "Off, or on another network") }

@Composable
private fun PlayerCard(d: Dev, p: Play, tick: Int) = NowBox(pad = 14.dp) {
    val l = LocalLook.current; var drag by remember { mutableStateOf<Float?>(null) }; var menu by remember { mutableStateOf(false) }; var sheet by remember { mutableStateOf<String?>(null) }; val pos = tick.let { p.now }; val dur = p.t.dur
    val left = if (d.s.sleepAt != 0L && d.s.sleepAt - Mono.now > 0) ceil((d.s.sleepAt - Mono.now) / 60e9).toInt() else 0
    Row(verticalAlignment = Alignment.CenterVertically) {
        Icon(Ui.icon(d.kind), null, Modifier.size(18.dp), tint = l.sub); Spacer(Modifier.width(7.dp))
        Column(Modifier.weight(1f)) { Text(d.name, color = l.text, fontSize = 14.sp, fontWeight = FontWeight.SemiBold, maxLines = 1, overflow = TextOverflow.Ellipsis); Small(listOfNotNull(p.appName, d.s.out?.name?.ifEmpty { null }, p.quality, if (p.loopB > 0) t("${Ui.time(p.loopA)}~${Ui.time(p.loopB)} 되풀이", "repeating ${Ui.time(p.loopA)}–${Ui.time(p.loopB)}") else null, if (left > 0) t("${left}분 뒤 멈춤", "stops in $left min") else null).joinToString(" · "), lines = 1) }
        Box { RoundBtn(Icons.Outlined.MoreVert, t("더 보기", "More")) { menu = true }; CardMenu(menu, { menu = false }, d, p) { sheet = it } }
    }
    Row(verticalAlignment = Alignment.CenterVertically) { Art(d.id, p.t.art, 72.dp); Spacer(Modifier.width(14.dp)); Column(Modifier.weight(1f)) { Text(p.t.title, color = l.text, fontSize = 17.sp, lineHeight = 22.sp, fontWeight = FontWeight.Bold, maxLines = 2, overflow = TextOverflow.Ellipsis); Small(listOf(p.t.artist, p.t.album).filter { it.isNotBlank() }.joinToString(" · "), lines = 1) } }
    Row(verticalAlignment = Alignment.CenterVertically) {
        Small(Ui.time(drag?.times(dur) ?: pos), Modifier.widthIn(min = 38.dp)); if (dur > 0) Bar((pos / dur).toFloat(), t("재생 위치", "Position"), "seek" in p.can, Modifier.weight(1f), { drag = it }, { Ui.time(it * dur) + " / " + Ui.time(dur) }) { f -> p.pos = f * dur; p.at = Mono.now; Hub.tap(d.id, p.sid, "seek", f * dur) } else Spacer(Modifier.weight(1f)); Text(if (dur > 0) Ui.time(dur) else "", Modifier.widthIn(min = 38.dp), color = l.sub, fontSize = 13.sp, textAlign = TextAlign.End)
    }
    Row(Modifier.fillMaxWidth(), Arrangement.Center, Alignment.CenterVertically) {
        if (p.shuffle != null || "shuffle" in p.can) RoundBtn(Icons.Outlined.Shuffle, t("섞어 듣기", "Shuffle"), "shuffle" in p.can, on = p.shuffle == true) { Hub.tap(d.id, p.sid, "shuffle", p.shuffle != true) }
        RoundBtn(Icons.Outlined.SkipPrevious, t("이전 곡", "Previous"), "prev" in p.can) { Hub.tap(d.id, p.sid, "prev") }; Spacer(Modifier.width(6.dp))
        RoundBtn(if (p.playing) Icons.Outlined.Pause else Icons.Outlined.PlayArrow, if (p.playing) t("일시 정지", "Pause") else t("재생", "Play"), (if (p.playing) "pause" else "play") in p.can, solid = true, size = 56.dp) { Hub.tap(d.id, p.sid, if (p.playing) "pause" else "play") }; Spacer(Modifier.width(6.dp))
        RoundBtn(Icons.Outlined.SkipNext, t("다음 곡", "Next"), "next" in p.can) { Hub.tap(d.id, p.sid, "next") }
        if (p.repeat != null || "repeat" in p.can) RoundBtn(if (p.repeat == "one") Icons.Outlined.RepeatOne else Icons.Outlined.Repeat, t("반복", "Repeat"), "repeat" in p.can, on = p.repeat == "one" || p.repeat == "all") { Hub.tap(d.id, p.sid, "repeat", if (p.repeat == "all") "one" else if (p.repeat == "one") "off" else "all") }
        if ("like" in p.can) RoundBtn(if (p.like == 1) Icons.Outlined.Favorite else Icons.Outlined.FavoriteBorder, t("좋아요", "Like"), on = p.like == 1) { Hub.tap(d.id, p.sid, "like", p.like != 1) }
    }
    if (d.s.vol >= 0) Row(verticalAlignment = Alignment.CenterVertically) { RoundBtn(if (d.s.mute) Icons.AutoMirrored.Outlined.VolumeOff else Icons.AutoMirrored.Outlined.VolumeUp, if (d.s.mute) t("소리 켜기", "Unmute") else t("음소거", "Mute")) { Hub.tap(d.id, null, "mute", !d.s.mute) }; Bar(d.s.vol / 100f, t("볼륨", "Volume"), true, Modifier.weight(1f)) { Hub.tap(d.id, null, "vol", Math.round(it * 100)) } }
    if (!d.me) NowBtn(t("여기서 이어 듣기", "Continue here"), Modifier.fillMaxWidth(), Kind.FILL) { move(d.id, p.sid, Hub.devs().first()) } else NowBtn(t("다른 기기로 넘기기", "Send to another device"), Modifier.fillMaxWidth()) { sheet = "to" }
    if (sheet == "captions") CaptionPanel(d, p, pos) { sheet = null }
    when (sheet) { "night" -> NightDialog { sheet = null }; "song" -> SongDialog(d, p) { sheet = null }; "loop" -> LoopDialog(d, p) { sheet = null }; "mark" -> MarkDialog(d, p) { sheet = null }; "queue" -> QueueDialog(d, p) { sheet = null }; "address" -> AddressDialog(p.t) { sheet = null }; "to" -> TargetDialog(d, p) { sheet = null } }
}

@Composable
private fun CardMenu(open: Boolean, close: () -> Unit, d: Dev, p: Play, sheet: (String) -> Unit) = DropdownMenu(open, close) {
    var sub by remember(open) { mutableStateOf("") }
    @Composable fun item(s: String, on: Boolean = true, stay: Boolean = false, a: () -> Unit) = DropdownMenuItem({ Text(s) }, { if (!stay) close(); a() }, enabled = on)
    when (sub) {
        "sleep" -> { listOf(10, 20, 30, 45, 60, 90).forEach { n -> item(t("${n}분 뒤에 멈춤", "Stop in $n minutes")) { Hub.tap(d.id, null, "sleep", n) } }; item(t("취침 타이머 끄기", "Turn the timer off"), d.s.sleepAt != 0L) { Hub.tap(d.id, null, "sleep", 0) }; item(t("여러 기기를 함께 (자기 전)", "Several devices together (Bedtime)")) { sheet("night") } }
        "out" -> { d.s.outs.forEach { o -> item((if (o.on) "✓ " else "") + o.name, d.s.canOut) { Hub.tap(d.id, null, "out", o.id) } }; if (!d.s.canOut && d.kind != "pc") item(t("고르는 화면 열기", "Open the output chooser")) { Hub.tap(d.id, null, "out", "panel") } }
        else -> {
            item(t("가사와 컨트롤러", "Lyrics and controls")) { sheet("captions") }
            item(t("다른 기기에서 이어 듣기", "Continue on another device")) { sheet("to") }; if (p.hasQueue) item(t("대기열", "Queue")) { sheet("queue") }; item(t("취침 타이머", "Sleep timer"), stay = true) { sub = "sleep" }; if (d.s.outs.isNotEmpty()) item(t("소리 낼 장치", "Output device"), stay = true) { sub = "out" }
            item(t("갈피 꽂기", "Bookmark this spot")) { sheet("mark") }; item(t("곡 손질", "Song touch-up")) { sheet("song") }; if (d.me || "loop" in d.s.feats) item(t("구간 되풀이", "Repeat a part"), "seek" in p.can) { sheet("loop") }
            p.extra.forEach { (id, n) -> item(n) { Hub.tap(d.id, p.sid, "extra", id) } }; item(t("곡 주소 직접 넣기", "Set the song link")) { sheet("address") }; item(t("여러 기기에서 함께 (MusiConnect)", "Play together (MusiConnect)")) { Ui.tab = "connect" }
        }
    }
}

@Composable
private fun TargetDialog(d: Dev, p: Play, close: () -> Unit) {
    val l = LocalLook.current; val ds = Hub.devs().filter { it.id != d.id }
    AlertDialog(close, title = { Text(t("어디서 이어 들을까요?", "Continue where?"), fontSize = 20.sp) }, text = { Column(verticalArrangement = Arrangement.spacedBy(8.dp)) {
        if (ds.isEmpty()) { Text(t("연결한 기기가 없습니다.", "No device is connected yet.")); NowBtn(t("기기 연결", "Connect a device")) { close(); Ui.tab = "devices" } }
        ds.forEach { x -> val ok = x.online && x.s.open != "no"; NowBox(onClick = if (ok) { { close(); move(d.id, p.sid, x) } } else null, pad = 12.dp) { Row(verticalAlignment = Alignment.CenterVertically) { Icon(Ui.icon(x.kind), null, tint = l.sub); Spacer(Modifier.width(12.dp)); Column(Modifier.weight(1f)) { Text(x.name + if (x.me) t(" (이 기기)", " (this device)") else "", color = if (ok) l.text else l.sub); if (!x.online) Small(t("연결 안 됨", "Offline")) else if (x.s.open == "tap" && !x.me) Small(t("그 기기에서 알림을 눌러야 이어집니다", "Needs a tap on that device")) } } } }
    } }, confirmButton = { NowBtn(t("닫기", "Close"), kind = Kind.QUIET, onClick = close) })
}

@Composable
private fun QueueDialog(d: Dev, p: Play, close: () -> Unit) {
    val l = LocalLook.current; val q by produceState<List<QueueItem>?>(null) { value = Hub.queue(d.id, p.sid) }
    AlertDialog(close, title = { Text(t("대기열", "Queue"), fontSize = 20.sp) }, text = { val x = q; if (x == null) NowDots() else if (x.isEmpty()) Text(t("이 앱은 대기열을 알려 주지 않습니다.", "This app doesn't share its queue.")) else LazyColumn(Modifier.heightIn(max = 420.dp)) { items(x) { i -> Column(Modifier.fillMaxWidth().clip(l.btn).background(if (i.now) l.marker else Color.Transparent).clickable("item" in p.can) { Hub.tap(d.id, p.sid, "item", i.id); close() }.padding(horizontal = 10.dp, vertical = 8.dp)) { Text(i.title, color = if (i.now) l.accent else l.text, maxLines = 1, overflow = TextOverflow.Ellipsis); if (i.artist != "") Small(i.artist, lines = 1) } } } }, confirmButton = { NowBtn(t("닫기", "Close"), kind = Kind.QUIET, onClick = close) })
}

@Composable
private fun AddressDialog(tr: Track, close: () -> Unit) {
    var s by remember { mutableStateOf(Links.share(tr) ?: "") }; val x = Links.parse(s); val ok = x?.yt != null || x?.spotify != null
    AlertDialog(close, title = { Text(t("곡 주소 넣기", "Set the song link"), fontSize = 20.sp) }, text = { Column(verticalArrangement = Arrangement.spacedBy(10.dp)) { Text(t("'${tr.title}' 의 유튜브 뮤직 · 유튜브 · 스포티파이 주소를 넣으면, 다음부터 이 곡은 고르지 않아도 바로 이어집니다. 음악 앱의 '공유' 에서 Midias 를 골라도 됩니다.", "Paste the YouTube Music, YouTube or Spotify link of “${tr.title}” and this song will continue right away next time. Sharing it to Midias from the music app works too.")); NowField(s, { s = it }, Modifier.fillMaxWidth(), singleLine = true, isError = s.isNotBlank() && !ok) } }, confirmButton = { NowBtn(t("기억하기", "Remember"), kind = Kind.FILL, enabled = ok) { TrackMap.learn(tr, x!!.yt ?: x.spotify!!); Hub.say(t("이 곡의 주소를 기억했습니다.", "The link of this song is saved.")); close() } }, dismissButton = { NowBtn(t("취소", "Cancel"), kind = Kind.QUIET, onClick = close) })
}
