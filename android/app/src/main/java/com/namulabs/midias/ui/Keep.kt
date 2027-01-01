// 곡 손질 · 구간 되풀이 · 갈피 · 모두 멈춤 · 밤 소리 한도 화면
package com.namulabs.midias.ui

import androidx.compose.foundation.layout.*
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.verticalScroll
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.outlined.*
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import com.namulabs.midias.*
import com.namulabs.midias.core.*
import com.namulabs.theme.*
import kotlinx.coroutines.launch
import java.text.SimpleDateFormat
import java.util.Date
import java.util.Locale

/** '지금 재생' 위쪽: 모두 멈춤 ↔ 멈춘 음악 다시 재생 */
@Composable
fun HushBtn(tick: Int) {
    val ds = Hub.rev.let { Hub.devs() }; if (ds.any { d -> d.online && d.s.plays.any { it.playing } }) NowBtn(t("모두 멈춤", "Pause everything"), icon = Icons.Outlined.Pause) { Hub.scope.launch { val n = Hush.all(); Hub.say(if (n == 0) t("멈추지 못했습니다.", "Nothing could be paused.") else t("${n}곳에서 나오던 음악을 멈췄습니다. 같은 자리에서 다시 재생할 수 있습니다.", "Paused the music in $n place(s). You can go on from the same spot.")) } }
    else if (tick.let { Hush.waiting } > 0) NowBtn(t("멈춘 음악 다시 재생", "Play them again"), icon = Icons.Outlined.PlayArrow) { Hub.scope.launch { val n = Hush.back(); Hub.say(if (n == 0) t("그사이 곡이 바뀌었거나 기기가 꺼져 다시 재생할 것이 없습니다.", "The songs have changed or the devices are off, so there is nothing to play again.") else t("${n}곳에서 다시 재생합니다.", "Playing again in $n place(s).")) } }
}

private fun sec(s0: String): Double? { val s = s0.trim(); if (s == "") return 0.0; var n = 0.0; val p = s.split(':'); if (p.size > 3) return null; for (x in p) { val v = x.toDoubleOrNull() ?: return null; if (v < 0 || v.isNaN()) return null; n = n * 60 + v }; return n }
private fun fresh(d: Dev, p: Play) = Hub.devs().find { it.id == d.id }?.s?.plays?.find { it.sid == p.sid } ?: p
@Composable private fun TimeField(name: String, v: String, d: Dev, p: Play, set: (String) -> Unit) = Row(verticalAlignment = Alignment.CenterVertically) { NowField(v, { set(it.take(9)) }, Modifier.weight(1f), singleLine = true, isError = sec(v) == null, label = { Text(name) }, placeholder = { Text("1:05") }); Spacer(Modifier.width(8.dp)); NowBtn(t("지금 자리", "Right here")) { set(Ui.time(fresh(d, p).now)) } }

@Composable
fun SongDialog(d: Dev, p0: Play, close: () -> Unit) {
    val p = remember { p0 }; val n = remember { Keep.song(p.t) }; val fit = n == null || n.fits(p.t); var a by remember { mutableStateOf(if (fit && (n?.from ?: 0.0) > 0) Ui.time(n!!.from) else "") }; var b by remember { mutableStateOf(if (fit && (n?.to ?: 0.0) > 0) Ui.time(n!!.to) else "") }; var skip by remember { mutableStateOf(n?.skip == true) }; val x = sec(a); val y = sec(b); val l = LocalLook.current
    val bad = if (x == null || y == null) t("시각은 1:05 처럼 적어 주세요.", "Write times like 1:05.") else if (y > 0 && y < x + 1) t("끝은 시작보다 1초 넘게 뒤여야 합니다.", "The end must be more than a second after the start.") else if (p.t.dur > 0 && maxOf(x, y) > p.t.dur) t("이 곡은 ${Ui.time(p.t.dur)} 까지입니다.", "This song ends at ${Ui.time(p.t.dur)}.") else null
    AlertDialog(close, title = { Text(t("곡 손질", "Song touch-up"), fontSize = 20.sp) }, text = { Column(Modifier.verticalScroll(rememberScrollState()), Arrangement.spacedBy(10.dp)) {
        Text(p.t.title + if (p.t.artist != "") " — " + p.t.artist else "", color = l.text, fontWeight = FontWeight.SemiBold); TimeField(t("여기부터 시작", "Start here"), a, d, p) { a = it }; TimeField(t("여기에서 다음 곡", "Next song here"), b, d, p) { b = it }
        NowToggle(t("이 곡은 나오면 건너뛰기", "Skip this song when it comes up"), null, skip) { skip = it }; if (bad != null) Text(bad, color = l.warn, fontSize = 14.sp)
        Small(if (fit) t("비워 두면 원래대로입니다. 어떤 앱에서 나오든 적용되고, 연결한 기기에도 함께 적용됩니다.", "Leave a box empty to keep the song as it is. This works in any app and on your paired devices too.") else t("길이가 다른 음원에 해 둔 손질이 있습니다. 여기서 저장하면 이 음원의 것으로 바뀝니다.", "There is a touch-up for a version with a different length. Saving here replaces it with one for this version."))
    } }, confirmButton = { NowBtn(t("저장", "Save"), kind = Kind.FILL, enabled = bad == null) { val ok = Keep.set(p.t, x, y, skip); Hub.say(if (ok) t("저장했습니다.", "Saved.") else t("제목을 모르는 곡은 손질할 수 없습니다.", "A song without a title can't be touched up.")); close() } }, dismissButton = { if (n != null) NowBtn(t("손질 지우기", "Remove touch-up"), kind = Kind.QUIET) { Keep.set(p.t, 0.0, 0.0, false); close() } else NowBtn(t("취소", "Cancel"), kind = Kind.QUIET, onClick = close) })
}

@Composable
fun LoopDialog(d: Dev, p0: Play, close: () -> Unit) {
    val p = remember { p0 }; val on = p.loopB > 0; val at = remember { p.now }; var a by remember { mutableStateOf(Ui.time(if (on) p.loopA else maxOf(0.0, at - 15))) }; var b by remember { mutableStateOf(Ui.time(if (on) p.loopB else at)) }; val x = sec(a); val y = sec(b); val l = LocalLook.current
    val bad = if (x == null || y == null) t("시각은 1:05 처럼 적어 주세요.", "Write times like 1:05.") else if (y < x + 1) t("끝은 시작보다 1초 넘게 뒤여야 합니다.", "The end must be more than a second after the start.") else null
    AlertDialog(close, title = { Text(t("구간 되풀이", "Repeat a part"), fontSize = 20.sp) }, text = { Column(Modifier.verticalScroll(rememberScrollState()), Arrangement.spacedBy(10.dp)) {
        Small(t("${d.name} 에서 고른 구간만 계속 재생합니다. 곡이 바뀌거나 구간 밖으로 멀리 옮기면 저절로 꺼집니다.", "Plays only the chosen part on ${d.name}, over and over. It ends by itself when the song changes or you move well outside the part.")); TimeField(t("처음", "From"), a, d, p) { a = it }; TimeField(t("끝", "To"), b, d, p) { b = it }; if (bad != null) Text(bad, color = l.warn, fontSize = 14.sp)
        Small(t("스트리밍 앱은 자리를 옮길 때마다 다시 불러오느라 되풀이되는 사이가 조금 뜰 수 있습니다.", "Streaming apps may need a moment to load at each jump, so there can be a short pause between rounds."))
    } }, confirmButton = { NowBtn(t("되풀이", "Repeat"), kind = Kind.FILL, enabled = bad == null) { Hub.tap(d.id, p.sid, "loop", obj("a" to x, "b" to y)); close() } }, dismissButton = { if (on) NowBtn(t("되풀이 끄기", "Stop repeating"), kind = Kind.QUIET) { Hub.tap(d.id, p.sid, "loop", obj("a" to 0.0, "b" to 0.0)); close() } else NowBtn(t("취소", "Cancel"), kind = Kind.QUIET, onClick = close) })
}

@Composable
fun MarkDialog(d: Dev, p0: Play, close: () -> Unit) {
    val p = remember { fresh(d, p0) }; val at = remember { p.now }; var s by remember { mutableStateOf("") }
    AlertDialog(close, title = { Text(t("갈피 꽂기", "Bookmark this spot"), fontSize = 20.sp) }, text = { Column(verticalArrangement = Arrangement.spacedBy(10.dp)) { Text(p.t.title + "  ·  " + Ui.time(at), color = LocalLook.current.text, fontWeight = FontWeight.SemiBold); NowField(s, { s = it.take(200) }, Modifier.fillMaxWidth(), singleLine = true, label = { Text(t("메모 (비워 두어도 됩니다)", "Note (optional)")) }) } },
        confirmButton = { NowBtn(t("꽂기", "Bookmark"), kind = Kind.FILL) { Hub.say(if (Keep.mark(p.t, at, d.name, s) == null) t("제목도 주소도 모르는 곡에는 꽂을 수 없습니다.", "A song without a title or link can't be bookmarked.") else t("갈피를 꽂았습니다. '갈피' 화면에서 이어 들을 수 있습니다.", "Bookmarked. Go on from it on the Bookmarks page.")); close() } }, dismissButton = { NowBtn(t("취소", "Cancel"), kind = Kind.QUIET, onClick = close) })
}

@Composable
fun MarksScreen() {
    val l = LocalLook.current; val ms = Hub.rev.let { Keep.marks }; var open by remember { mutableStateOf<Bookmark?>(null) }; val day = remember { SimpleDateFormat("M.d", Locale.US) }
    NowPage(t("갈피", "Bookmarks"), t("꽂아 둔 자리부터 어느 기기에서든 이어 듣습니다.", "Go on from a marked spot on any device."), onBack = { Ui.tab = "now" }) {
        if (ms.isEmpty()) NowEmpty(t("아직 꽂은 갈피가 없습니다. 재생 카드의 더 보기(⋮)에서 듣던 자리에 꽂을 수 있습니다.", "No bookmarks yet. Mark the spot you're at from a player card's ⋮ menu."))
        ms.forEach { m -> NowBox(onClick = { open = m }, pad = 14.dp) { Row(verticalAlignment = Alignment.CenterVertically) { Column(Modifier.weight(1f)) { Text(m.t.title, color = l.text, fontWeight = FontWeight.SemiBold, maxLines = 1, overflow = TextOverflow.Ellipsis); if (m.note != "") Text(m.note, color = l.text, fontSize = 15.sp, maxLines = 2, overflow = TextOverflow.Ellipsis); Small(listOf(m.t.artist, m.where, day.format(Date(m.made))).filter { it != "" }.joinToString(" · "), lines = 1) }; Spacer(Modifier.width(10.dp)); Text(Ui.time(m.pos), color = l.accent, fontWeight = FontWeight.Bold) } } }
    }
    open?.let { m -> AlertDialog({ open = null }, title = { Text(t("어디서 이어 들을까요?", "Continue where?"), fontSize = 20.sp) }, text = { Column(Modifier.verticalScroll(rememberScrollState()), Arrangement.spacedBy(8.dp)) {
        var s by remember(m.id) { mutableStateOf(m.note) }; Text(m.t.title + "  ·  " + Ui.time(m.pos), color = l.text, fontWeight = FontWeight.SemiBold); NowField(s, { s = it.take(200) }, Modifier.fillMaxWidth(), singleLine = true, label = { Text(t("메모", "Note")) }); if (s != m.note) NowBtn(t("메모 저장", "Save note")) { Keep.edit(m.id, s); open = null }
        Hub.rev.let { Hub.devs() }.forEach { d -> val ok = d.online && d.s.open != "no"; NowBox(onClick = if (!ok) null else { { open = null; Hub.scope.launch { Hub.say(t("${d.name}에서 여는 중…", "Opening on ${d.name}…")); val x = Keep.go(m, d.id) { k -> Hub.say(if (k == "tap") t("${d.name} 화면에 뜬 알림을 누르면 이어집니다.", "Tap the notification on ${d.name} to continue.") else t("${d.name}에 연 검색 화면에서 이 곡을 누르면 같은 위치로 맞춥니다.", "Pick this song on the search page opened on ${d.name}; it will jump to the same position.")) }; Hub.say(if (x.ok) t("${d.name}에서 이어서 재생합니다.", "Now playing on ${d.name}.") else Hub.why(x.code!!)) } } }, pad = 12.dp) { Row(verticalAlignment = Alignment.CenterVertically) { Icon(Ui.icon(d.kind), null, tint = l.sub); Spacer(Modifier.width(12.dp)); Text(d.name + if (d.me) t(" (이 기기)", " (this device)") else "", color = if (ok) l.text else l.sub) } } }
    } }, confirmButton = { NowBtn(t("닫기", "Close"), kind = Kind.QUIET) { open = null } }, dismissButton = { NowBtn(t("갈피 빼기", "Remove"), kind = Kind.QUIET) { Keep.edit(m.id, gone = true); open = null } }) }
}

/** 설정: 밤 소리 한도 */
@Composable
fun CapPane() {
    Kv.tick; val l = LocalLook.current; NowToggle(t("정한 시간에는 볼륨이 한도를 넘지 않게", "Keep the volume under a limit during set hours"), t("시간이 되면 서서히 낮추고, 다른 기기에서 올려도 한도까지만 올라갑니다", "Goes down gradually, and other devices can raise it only up to the limit"), Cap.on) { Kv.set("cap.on", it) }; if (!Cap.on) return
    Text(t("가장 큰 볼륨", "Highest volume") + "  " + Cap.vol + " %", color = l.text, fontWeight = FontWeight.SemiBold); NowChips(listOf(10, 20, 30, 40, 50, 60).map { "$it" to "$it" }, "${Cap.vol}") { Kv.set("cap.vol", it.toInt()) }
    Text(t("시간", "Hours"), color = l.text, fontWeight = FontWeight.SemiBold); NowChips((listOf(21 to 6, 22 to 7, 23 to 7, 0 to 8) + (Cap.from to Cap.to)).distinct().map { (a, b) -> "$a-$b" to t("${a}시~${b}시", "$a:00–$b:00") }, "${Cap.from}-${Cap.to}") { val (a, b) = it.split('-').map(String::toInt); Kv.set("cap.h1", a); Kv.set("cap.h2", b) }
}
/** 설정: 손질한 곡 */
@Composable
fun SongsPane() {
    val l = LocalLook.current; val s = Hub.rev.let { Keep.songs }; if (s.isEmpty()) Small(t("노래 앞의 긴 인사말이나 끝의 침묵, 듣고 싶지 않은 곡을 한 번 정해 두면 다음부터 알아서 건너뜁니다. 재생 카드의 더 보기(⋮)에서 '곡 손질' 을 고르세요.", "Mark a long spoken intro, silence at the end or a song you never want to hear once, and Midias skips it from then on. Choose “Song touch-up” from a player card's ⋮ menu."))
    s.take(50).forEach { n -> Row(verticalAlignment = Alignment.CenterVertically) { Column(Modifier.weight(1f)) { Text(n.title + if (n.artist != "") " — " + n.artist else "", color = l.text, maxLines = 1, overflow = TextOverflow.Ellipsis); Small(n.say()) }; RoundBtn(Icons.Outlined.Close, t("손질 지우기", "Remove touch-up")) { Keep.set(Track(n.title, n.artist, dur = n.dur), 0.0, 0.0, false) } } }; if (s.size > 50) Small(t("그 밖에 ${s.size - 50}곡", "And ${s.size - 50} more"))
}
