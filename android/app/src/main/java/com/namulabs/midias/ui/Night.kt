// 자기 전 · 오늘의 줄 · 이어 듣기 규칙 화면
package com.namulabs.midias.ui

import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.selection.selectable
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.outlined.*
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.draw.drawBehind
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import com.namulabs.midias.*
import com.namulabs.midias.core.*
import com.namulabs.midias.media.Local
import com.namulabs.theme.*
import kotlinx.coroutines.launch
import java.text.SimpleDateFormat
import java.util.Date
import java.util.Locale

/** '지금 재생' 머리글 아래: 자기 전 · 오늘의 줄, 걸어 둔 약속과 지난 결과, 규칙이 옮긴 까닭 */
@Composable
fun TopRow(tick: Int) {
    val l = LocalLook.current; var box by remember { mutableStateOf(false) }
    FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp), verticalArrangement = Arrangement.spacedBy(8.dp)) { NowBtn(t("자기 전", "Bedtime"), icon = Icons.Outlined.Bedtime) { box = true }; NowBtn(t("오늘의 줄", "Today's line"), icon = Icons.Outlined.History) { Ui.tab = "today" }; NowBtn(t("갈피", "Bookmarks"), icon = Icons.Outlined.BookmarkBorder) { Ui.tab = "marks" }; HushBtn(tick) }
    val g = tick.let { Night.g }; if (g != null) NowBox(pad = 14.dp) {
        Night.parts(g).forEach { (s, bad) -> Text(s, color = if (bad) l.warn else l.text, fontSize = 15.sp, lineHeight = 21.sp) }; Spacer(Modifier.height(8.dp))
        FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp)) { if (g.done) NowBtn(t("확인", "OK")) { Night.cancel() } else { NowBtn(t("10분 더", "10 more minutes")) { Night.more(10.0) }; NowBtn(t("끄기", "Turn off"), kind = Kind.QUIET) { Night.cancel() } } }
    }
    val m = tick.let { Rules.fresh }; if (m != null) NowBox(pad = 14.dp) { Row(verticalAlignment = Alignment.CenterVertically) { Text(m.why, Modifier.weight(1f), color = l.text, fontSize = 15.sp, lineHeight = 21.sp); Spacer(Modifier.width(8.dp)); NowBtn(t("되돌리기", "Undo")) { Rules.undo() } } }
    if (box) NightDialog { box = false }
}

@Composable
fun NightDialog(close: () -> Unit) {
    var min by remember { mutableIntStateOf(Kv.int("night.min", 30)) }; var fade by remember { mutableIntStateOf(Kv.int("night.fade", 180)) }; val ds = Hub.rev.let { Hub.devs() }; val skip = remember { mutableStateListOf<String>().apply { addAll(Kv.str("night.skip").split(',')) } }; val l = LocalLook.current; val pick = ds.filter { it.id !in skip }.map { it.id }
    AlertDialog(close, title = { Text(t("자기 전", "Bedtime"), fontSize = 20.sp) }, text = { Column(Modifier.verticalScroll(rememberScrollState()), Arrangement.spacedBy(10.dp)) {
        Small(t("고른 기기의 소리를 서서히 줄이다가 함께 멈춥니다. 시간은 기기마다 스스로 재기 때문에, 화면이 꺼지거나 연결이 끊겨도 멈춥니다.", "The chosen devices fade out and stop together. Each one keeps its own clock, so it stops even with the screen off or without a connection."))
        Text(t("멈추는 때", "Stop"), color = l.text, fontWeight = FontWeight.SemiBold); NowChips(listOf(10, 20, 30, 45, 60, 90).map { "$it" to t("${it}분 뒤", "$it min") }, "$min") { min = it.toInt() }
        Text(t("소리 줄이기", "Fade out"), color = l.text, fontWeight = FontWeight.SemiBold); NowChips(listOf(0, 60, 180, 600).map { "$it" to if (it == 0) t("바로", "None") else t("${it / 60}분 동안", "${it / 60} min") }, "$fade") { fade = it.toInt() }
        Text(t("어느 기기", "Which devices"), color = l.text, fontWeight = FontWeight.SemiBold)
        ds.forEach { d -> NowToggle(d.name + if (d.me) t(" (이 기기)", " (this device)") else "", if (!d.online) t("연결되면 부탁합니다", "Asked when it connects") else if (!d.me && Night.FEAT !in d.s.feats) t("예전 버전이라 끝에서 짧게 줄입니다", "Older version: short fade") else null, d.id !in skip) { if (it) skip.remove(d.id) else skip += d.id } }
        Small(t("줄어드는 동안 어느 기기에서든 볼륨을 올리면 아직 안 자는 것으로 보고 모두 10분 미룹니다. 멈춘 뒤 볼륨은 원래대로 돌려 놓습니다.", "Turn the volume up on any of them during the fade and all of them wait 10 more minutes. The volume goes back to normal after stopping."))
    } }, confirmButton = { NowBtn(t("시작", "Start"), kind = Kind.FILL, enabled = pick.isNotEmpty()) { Kv.set("night.min", min); Kv.set("night.fade", fade); Kv.set("night.skip", skip.filter { it != "" }.joinToString(",")); Night.start(min.toDouble(), fade, pick); close() } }, dismissButton = { NowBtn(t("취소", "Cancel"), kind = Kind.QUIET, onClick = close) })
}

/** 하루를 위(지금)에서 아래(아침)로. 곡을 누르면 듣던 자리부터 이어 들음 */
@Composable
fun TodayScreen() {
    val l = LocalLook.current; var ago by remember { mutableIntStateOf(0) }; var got by remember { mutableIntStateOf(0) }; var open by remember { mutableStateOf<Heard?>(null) }; LaunchedEffect(Unit) { Today.fetch(); got++ }; val rows = remember(ago, got, Hub.rev) { Today.rows(ago) }; val hm = remember { SimpleDateFormat("HH:mm", Locale.US) }
    NowPage(t("오늘의 줄", "Today's line"), t("어디서 무엇을 들었는지 보고, 듣던 자리부터 이어 듣습니다.", "What you heard where, and on from where you left off."), onBack = { Ui.tab = "now" }) {
        NowSegments(listOf(t("오늘", "Today"), t("어제", "Yesterday")), ago) { ago = it }
        if (!History.on) Small(t("설정에서 들은 곡 남기기를 꺼 두었습니다.", "Keeping a history is turned off in Settings.")) else if (rows.isEmpty()) Small(if (ago == 0) t("오늘은 아직 남은 곡이 없습니다. 30초 넘게 들은 곡부터 보입니다.", "Nothing yet today. Songs show up after 30 seconds of listening.") else t("어제 남은 곡이 없습니다.", "Nothing was recorded yesterday."))
        Column { rows.forEachIndexed { i, r ->
            val kind = if (r.dev == "me") Hub.node.me.kind else Hub.node.allPeers.find { it.id == r.dev }?.kind ?: "pc"
            Row(Modifier.fillMaxWidth().height(IntrinsicSize.Min).clip(l.btn).clickable(role = Role.Button) { open = r }) {
                Text(hm.format(Date(r.at * 1000)), Modifier.width(50.dp).padding(top = 12.dp), color = l.sub, fontSize = 13.sp)
                Box(Modifier.width(26.dp).fillMaxHeight().drawBehind { val x = size.width / 2; drawLine(l.line, Offset(x, if (i == 0) 20.dp.toPx() else 0f), Offset(x, if (i == rows.lastIndex) 20.dp.toPx() else size.height), 2.dp.toPx()) }, Alignment.TopCenter) { Box(Modifier.padding(top = 14.dp).size(if (r.live) 14.dp else 11.dp).clip(CircleShape).background(if (r.live) l.accent else l.ctl)) }
                Column(Modifier.weight(1f).padding(start = 8.dp, top = 9.dp, bottom = 11.dp)) { Text(r.t.title, color = l.text, fontWeight = FontWeight.SemiBold, maxLines = 1, overflow = TextOverflow.Ellipsis); Small(listOf(r.t.artist, if (r.live) t("지금 듣는 중", "playing now") else if (r.resume > 0) t("${Ui.time(r.pos)}까지 들음", "up to ${Ui.time(r.pos)}") else "").filter { it != "" }.joinToString(" · "), lines = 1); Row(Modifier.padding(top = 3.dp), verticalAlignment = Alignment.CenterVertically) { Icon(Ui.icon(kind), null, Modifier.size(14.dp), tint = l.sub); Spacer(Modifier.width(5.dp)); Small(r.name + " · " + r.app, lines = 1) } }
            } } }
    }
    open?.let { r -> ResumeDialog(r) { open = null } }
}
@Composable
private fun ResumeDialog(r: Heard, close: () -> Unit) {
    val l = LocalLook.current; var start by remember { mutableStateOf(false) }
    AlertDialog(close, title = { Text(t("어디서 이어 들을까요?", "Continue where?"), fontSize = 20.sp) }, text = { Column(Modifier.verticalScroll(rememberScrollState()), Arrangement.spacedBy(8.dp)) {
        Text(r.t.title + if (r.t.artist != "") " · " + r.t.artist else "", color = l.text, fontWeight = FontWeight.SemiBold); if (r.resume > 0) NowSegments(listOf(t("${Ui.time(r.resume)}부터", "From ${Ui.time(r.resume)}"), t("처음부터", "From the start")), if (start) 1 else 0) { start = it == 1 }
        Hub.rev.let { Hub.devs() }.forEach { d -> val ok = d.online && d.s.open != "no"; NowBox(onClick = if (!ok) null else { { close(); Hub.scope.launch { Hub.say(t("${d.name}에서 여는 중…", "Opening on ${d.name}…")); val x = Today.resume(r, d.id, start) { s -> Hub.say(if (s == "tap") t("${d.name} 화면에 뜬 알림을 누르면 이어집니다.", "Tap the notification on ${d.name} to continue.") else t("${d.name}에 연 검색 화면에서 이 곡을 누르면 같은 위치로 맞춥니다.", "Pick this song on the search page opened on ${d.name}; it will jump to the same position.")) }; Hub.say(if (x.ok) t("${d.name}에서 이어서 재생합니다.", "Now playing on ${d.name}.") else Hub.why(x.code!!)) } } }, pad = 12.dp) { Row(verticalAlignment = Alignment.CenterVertically) { Icon(Ui.icon(d.kind), null, tint = l.sub); Spacer(Modifier.width(12.dp)); Text(d.name + if (d.me) t(" (이 기기)", " (this device)") else "", Modifier.weight(1f), color = if (ok) l.text else l.sub); if (!d.online) Small(t("연결 안 됨", "Offline")) } } }
    } }, confirmButton = { NowBtn(t("닫기", "Close"), kind = Kind.QUIET, onClick = close) })
}

@Composable
fun RulePane() {
    val l = LocalLook.current; Kv.tick; val rs = Rules.all; var add by remember { mutableStateOf(false) }
    if (rs.isEmpty()) Small(t("예: 무선 이어폰으로 듣기 시작하면 PC 에서 듣던 곡을 이 기기로 가져오고, 이어폰을 빼면 거실 태블릿으로 보냅니다. 옮긴 까닭은 '지금 재생' 에 보이고 2분 동안 되돌릴 수 있습니다.", "Example: start listening on wireless earphones and the song from the PC comes here; take them off and it moves to the living room tablet. “Playing” shows why it moved, and you can undo it for 2 minutes."))
    rs.forEach { r -> Row(verticalAlignment = Alignment.CenterVertically) { Box(Modifier.weight(1f)) { NowToggle(r.say { id -> Hub.node.allPeers.find { it.id == id }?.name }, null, r.use) { on -> Rules.all = Rules.all.map { if (it.id == r.id) it.copy(use = on) else it } } }; RoundBtn(Icons.Outlined.Close, t("규칙 지우기", "Remove rule")) { Rules.all = Rules.all.filter { it.id != r.id } } } }
    NowBtn(t("규칙 더하기", "Add a rule"), icon = Icons.Outlined.Add) { add = true }
    if (add) {
        val outs = remember { Local.outputs().filter(Rules::head).map { it.kind + "|" + it.name }.distinct() }; val ps = Hub.node.allPeers; var plug by remember { mutableStateOf(true) }; var out by remember { mutableStateOf("") }; var dev by remember { mutableStateOf("") }; var time by remember { mutableStateOf("0-24") }
        @Composable fun one(s: String, on: Boolean, a: () -> Unit) = Row(Modifier.fillMaxWidth().selectable(on, true, Role.RadioButton, a).padding(vertical = 6.dp), Arrangement.spacedBy(10.dp), Alignment.CenterVertically) { RadioButton(on, null); Text(s, color = l.text) }
        AlertDialog({ add = false }, title = { Text(t("이어 듣기 규칙", "Continue rule"), fontSize = 20.sp) }, text = { Column(Modifier.verticalScroll(rememberScrollState()), Arrangement.spacedBy(8.dp)) {
            NowSegments(listOf(t("이어폰으로 듣기 시작하면", "Headphones on"), t("이어폰을 빼면", "Headphones off")), if (plug) 0 else 1) { plug = it == 0; dev = "" }
            if (outs.isNotEmpty()) NowChips(listOf("" to t("아무 이어폰이나", "Any headphones")) + outs.map { it to it.substringAfter('|') }, out) { out = it }
            NowChips(listOf("0-24" to t("언제나", "Always"), "6-18" to t("낮 (6~18시)", "Day (6–18)"), "18-24" to t("저녁 (18~24시)", "Evening (18–24)"), "22-7" to t("밤 (22~7시)", "Night (22–7)")), time) { time = it }
            one(if (plug) t("재생 중인 기기의 음악 가져오기", "Take over from whichever device is playing") else t("이 기기의 음악 멈추기", "Pause this device"), dev == "") { dev = "" }; ps.forEach { p -> one(if (plug) t("${p.name}의 음악 가져오기", "Take over from ${p.name}") else t("${Rule.ro(p.name)} 보내기", "Send to ${p.name}"), dev == p.id) { dev = p.id } }
        } }, confirmButton = { NowBtn(t("더하기", "Add"), kind = Kind.FILL) { val (a, b) = time.split('-').map { it.toInt() }; Rules.all = Rules.all + Rule(if (plug) "plug" else "unplug", if (plug) "take" else if (dev == "") "pause" else "give", out, dev, a, b); add = false } }, dismissButton = { NowBtn(t("취소", "Cancel"), kind = Kind.QUIET) { add = false } })
    }
}
