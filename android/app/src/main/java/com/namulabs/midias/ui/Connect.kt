// MusiConnect: 시작하기 · 진행 중(주인) · 참여 중(손님)
package com.namulabs.midias.ui

import android.app.Activity
import android.content.Intent
import android.media.projection.MediaProjectionConfig
import android.media.projection.MediaProjectionManager
import android.os.Build
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.selection.selectable
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.outlined.*
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import com.namulabs.midias.*
import com.namulabs.midias.core.*
import com.namulabs.midias.sync.JamGuest
import com.namulabs.midias.sync.JamHost
import com.namulabs.midias.sync.Member
import com.namulabs.theme.*
import kotlin.math.abs

@Composable
fun ConnectScreen() { Hub.rev; val j = Hub.jam; val g = Hub.guest; if (g != null) GuestPage(g) else if (j != null) HostPage(j) else StartPage() }

@Composable
private fun StartPage() {
    val ctx = LocalContext.current; val ds = Hub.devs().filter { !it.me }; val off = remember { mutableStateMapOf<String, Boolean>() }; var own by remember { mutableStateOf(Build.VERSION.SDK_INT < 29) }; var join by remember { mutableStateOf(false) }; val pick = ds.filter { it.online && off[it.id] != true }.map { it.id }
    val shot = rememberLauncherForActivityResult(ActivityResultContracts.StartActivityForResult()) { r -> val d = r.data; if (r.resultCode == Activity.RESULT_OK && d != null) MusiService.capture(ctx, d, pick.toTypedArray()) }
    val ask = { val m = ctx.getSystemService(MediaProjectionManager::class.java); shot.launch(if (Build.VERSION.SDK_INT >= 34) m.createScreenCaptureIntent(MediaProjectionConfig.createConfigForDefaultDisplay()) else m.createScreenCaptureIntent()) }
    val mic = rememberLauncherForActivityResult(ActivityResultContracts.RequestPermission()) { ok -> if (ok) ask() else Hub.say(t("이 권한이 없으면 Android 가 다른 앱의 소리를 넘겨주지 않습니다.", "Without this permission Android doesn't hand over other apps' sound.")) }
    NowPage("MusiConnect", t("같은 음악을 여러 기기에서 같은 순간에 재생합니다.", "The same music on several devices at the same moment."), dock = { NowDock { NowBtn(t("초대로 참여", "Join")) { join = true }; NowBtn(t("함께 듣기 시작", "Start"), kind = Kind.FILL, icon = Icons.Outlined.PlayArrow) { if (own) Hub.startJam(null, pick) else if (ctx.checkSelfPermission(android.Manifest.permission.RECORD_AUDIO) == android.content.pm.PackageManager.PERMISSION_GRANTED) ask() else mic.launch(android.Manifest.permission.RECORD_AUDIO) } } }) {
        NowSection(t("무엇을 함께 들을까요", "What to listen to")) {
            Choice(!own, Build.VERSION.SDK_INT >= 29, t("이 기기에서 나는 소리", "The sound of this device"), if (Build.VERSION.SDK_INT < 29) t("Android 10 이상에서 할 수 있습니다", "Needs Android 10 or later") else t("시작하면 Android 가 화면 공유처럼 허락을 묻습니다. 소리만 쓰고 화면은 보내지 않습니다. 소리 나누기를 막아 둔 앱은 무음으로 들립니다.", "Android asks for permission as if sharing the screen. Only sound is used, never the picture. Apps that block audio capture stay silent.")) { own = false }
            Choice(own, true, t("각자 자기 앱으로 같은 곡", "Each device plays its own copy"), t("소리를 보내지 않고, 모든 기기가 자기 앱에서 같은 곡을 열어 위치만 맞춥니다. 0.5초쯤 어긋날 수 있습니다.", "No sound is sent. Every device opens the song in its own app and only the position is aligned, so it can be off by about half a second.")) { own = true }
        }
        NowSection(t("어느 기기에서", "Where to play")) { if (ds.isEmpty()) Small(t("아직 연결한 기기가 없습니다. 연결하지 않은 사람도 시작한 뒤 초대 QR 로 들어올 수 있습니다.", "No paired device yet. Others can also join with the invitation QR after you start.")); ds.forEach { d -> NowToggle(d.name, if (d.online) null else t("연결 안 됨", "Offline"), d.online && off[d.id] != true, d.online) { off[d.id] = !it } } }
        Small(t("소리는 이 네트워크 안에서만 오가고 암호화됩니다.", "Sound stays on this network and is encrypted."))
    }
    if (join) JoinDialog { join = false }
}
@Composable
private fun Choice(on: Boolean, enabled: Boolean, title: String, sub: String, pick: () -> Unit) { val l = LocalLook.current; Row(Modifier.fillMaxWidth().selectable(on, enabled, Role.RadioButton, pick).padding(vertical = 6.dp), Arrangement.spacedBy(10.dp)) { RadioButton(on, null, Modifier.padding(top = 2.dp), enabled = enabled); Column { Text(title, color = if (enabled) l.text else l.sub, fontWeight = FontWeight.Medium); Small(sub) } } }

@Composable
private fun JoinDialog(close: () -> Unit) {
    var s by remember { mutableStateOf("") }; var scan by remember { mutableStateOf(false) }; if (scan) { QrDialog({ scan = false }) { u -> scan = false; close(); Ui.link = u }; return }
    AlertDialog(close, title = { Text(t("초대로 참여", "Join with an invitation")) }, text = { Column(verticalArrangement = Arrangement.spacedBy(10.dp)) { NowBtn(t("초대 QR 찍기", "Scan the invitation QR"), icon = Icons.Outlined.QrCodeScanner) { scan = true }; NowField(s, { s = it }, Modifier.fillMaxWidth(), singleLine = true, label = { Text(t("또는 초대 링크", "Or the invitation link")) }) } }, confirmButton = { NowBtn(t("참여", "Join"), kind = Kind.FILL, enabled = s.trim().startsWith("midias://join", true)) { close(); Ui.link = s.trim() } }, dismissButton = { NowBtn(t("취소", "Cancel"), kind = Kind.QUIET, onClick = close) })
}

@Composable
private fun NowCard(p: Play?, dev: String) { val l = LocalLook.current; if (p == null) { Small(t("주인 기기에서 음악을 재생하면 여기에 보입니다.", "Play some music on the host and it shows up here.")); return }; Row(verticalAlignment = Alignment.CenterVertically) { Art(dev, p.t.art, 56.dp); Spacer(Modifier.width(14.dp)); Column { Text(p.t.title, color = l.text, fontWeight = FontWeight.Bold, maxLines = 1, overflow = TextOverflow.Ellipsis); Small(p.t.artist, lines = 1) } } }
private fun ms(v: Double) = "%.1f".format(abs(v))
private fun off(v: Double) = if (v == Math.rint(v)) v.toInt().toString() else "%.1f".format(v)

@Composable
private fun HostPage(j: JamHost) {
    val ctx = LocalContext.current; val l = LocalLook.current; var inv by remember { mutableStateOf(false) }; val on = j.members.count { !it.me && it.state == "on" }
    NowPage("MusiConnect", if (on == 0) t("아직 함께 듣는 기기가 없습니다.", "Nobody has joined yet.") else t("${on}대가 함께 듣고 있습니다.", if (on == 1) "1 device is listening along." else "$on devices are listening along."), dock = { NowDock { NowBtn(t("초대", "Invite"), icon = Icons.Outlined.QrCode2) { inv = true }; NowBtn(t("끝내기", "End"), kind = Kind.DANGER) { Hub.stopJam() } } }) {
        NowSection(t("지금 나오는 음악", "Now playing")) {
            NowCard(j.nowPlay(), Hub.node.me.id)
            if (j.error != null) Text(t("소리를 받지 못했습니다. 끝내고 다시 시작해 주세요.", "Couldn't capture the sound. End this and start again."), color = l.danger) else if (j.blocked) Text(t("재생 중인 앱에서 소리가 오지 않습니다. 이 앱이 소리 나누기를 막아 둔 것 같습니다. '각자 자기 앱으로' 방식을 써 보세요.", "No sound is coming from the playing app; it probably blocks audio capture. Try “Each device plays its own copy”."), color = l.warn)
            if (j.mode == "share" && Kv.bool("mc.quiet", true)) Small(t("이 기기의 볼륨은 가장 작게 줄여 두었고, 끝나면 되돌립니다. 이 기기의 소리는 다른 기기보다 먼저 나기 때문입니다.", "This device's volume is set to the lowest step and restored at the end, because its own sound comes earlier than on the others."))
        }
        NowSection(t("기기", "Devices")) {
            if (j.mode == "share") Bar2(t("모두의 볼륨", "Volume for all"), j.master) { j.setMaster(it) }
            j.members.filter { !it.me }.forEach { m -> HorizontalDivider(color = l.line); MemberRow(j, m) }
            if (j.mode == "share" && on > 1 && Kv.bool("lab.sync", false)) { NowBtn(if (j.clicking) t("딸깍 소리 멈추기", "Stop the clicks") else t("딸깍 소리로 견주기", "Compare with clicks")) { j.clicks(!j.clicking) }; Small(t("음악을 잠시 멈추고 다른 기기들이 1초마다 같은 순간에 딸깍 소리를 냅니다. 하나로 들릴 때까지 1 ms 씩 맞추세요.", "The music pauses and the other devices click at the same moment every second. Adjust in 1 ms steps until you hear a single click.")) }
            Hub.devs().filter { d -> !d.me && d.online && j.members.none { it.id == d.id && (it.state == "on" || it.state == "wait") } }.forEach { d -> NowBtn(t("${d.name} 부르기", "Invite ${d.name}"), kind = Kind.QUIET, icon = Icons.Outlined.Add) { d.link?.let { j.invite(it) } } }
        }
        val asks = j.askList
        if (asks.isNotEmpty()) NowSection(t("신청 곡", "Requests")) { asks.forEach { a -> Row(verticalAlignment = Alignment.CenterVertically) { Column(Modifier.weight(1f)) { Text(a.text.ifEmpty { a.link ?: "" }, color = l.text, maxLines = 2, overflow = TextOverflow.Ellipsis); Small(a.by) }; NowBtn(t("찾기", "Find"), kind = Kind.QUIET) { runCatching { ctx.startActivity(Intent(Intent.ACTION_VIEW, android.net.Uri.parse(a.link ?: ("https://music.youtube.com/search?q=" + Links.enc(a.text))))) } }; RoundBtn(Icons.Outlined.Close, t("지우기", "Remove")) { j.dropAsk(a.id) } } } }
        if (j.mode == "share") NowSection(t("버퍼", "Buffer"), t("길수록 끊김이 적고, 짧을수록 바로 들립니다.", "Longer means fewer dropouts, shorter means less delay.")) { NowChips(listOf(200, 500, 1000, 2000).map { "$it" to t("${it / 1000.0}초", "${it / 1000.0} s") }, "${j.bufMs}") { Kv.set("mc.buffer", it.toInt()); j.setBuffer(it.toInt()) } }
    }
    if (inv) AlertDialog({ inv = false }, title = { Text(t("초대하기", "Invite")) }, text = { val u = remember { j.joinUri() }; Column(horizontalAlignment = Alignment.CenterHorizontally, verticalArrangement = Arrangement.spacedBy(10.dp)) { Qr(u); Small(t("같은 네트워크에 있는 사람이 Midias 로 이 QR 을 찍으면 이번 세션에만 들어옵니다. 내 기기를 조작하지는 못합니다.", "Someone on the same network can scan this with Midias to join this session only. They can't control your devices.")); NowBtn(t("링크 보내기", "Share the link")) { runCatching { ctx.startActivity(Intent.createChooser(Intent(Intent.ACTION_SEND).setType("text/plain").putExtra(Intent.EXTRA_TEXT, u), null)) } } } }, confirmButton = { NowBtn(t("닫기", "Close"), kind = Kind.QUIET) { inv = false } })
}
@Composable private fun Bar2(name: String, v: Int, set: (Int) -> Unit) { Row(verticalAlignment = Alignment.CenterVertically) { Text(name, Modifier.weight(.8f), color = LocalLook.current.text); Bar(v / 100f, name, true, Modifier.weight(1.2f)) { set(Math.round(it * 100)) } } }
@Composable
private fun MemberRow(j: JamHost, m: Member) {
    val l = LocalLook.current
    val state = when (m.state) { "on" -> if (j.mode == "own") t("자기 앱으로 재생", "Plays its own copy") else if (m.note != null) t("소리 장치에 문제가 있습니다", "Audio device problem") else if (m.playing) t("맞춰서 재생 중 · 오차 ${ms(m.err)} ms", "In sync · ${ms(m.err)} ms off") else t("조용함", "Silent"); "wait" -> t("답을 기다리는 중", "Waiting for an answer"); "no" -> if (m.note == "busy") t("다른 세션에 참여 중", "In another session") else t("거절함", "Declined"); else -> t("나감", "Left") }
    Row(verticalAlignment = Alignment.CenterVertically) { Icon(Ui.icon(m.kind), null, tint = l.sub); Spacer(Modifier.width(10.dp)); Column(Modifier.weight(1f)) { Text(m.name, color = l.text, maxLines = 1, overflow = TextOverflow.Ellipsis); Small(state) }; if (m.state == "on") NowBtn(if (j.dj == m.id) t("방장 되찾기", "Take back DJ") else t("방장 맡기기", "Make DJ"), kind = Kind.QUIET, enabled = m.canDj) { if (j.dj == m.id) j.giveDj(null) else if (j.giveDj(m.id)) Hub.say(t("${m.name}에 방장을 맡겼습니다. 재생 조작과 신청 곡을 다룰 수 있습니다.", "${m.name} is the DJ now and can control playback and requests.")) }; RoundBtn(Icons.Outlined.Close, t("내보내기", "Remove")) { j.drop(m.id) } }
    val step = if (Kv.bool("lab.sync", false)) 1 else 10
    if (m.state == "on" && j.mode == "share") { Bar2(t("볼륨", "Volume"), m.vol) { j.setMember(m.id, vol = it) }; Row(verticalAlignment = Alignment.CenterVertically) { Small(t("소리가 늦게 나면 앞당기기: ${off(m.offsetMs)} ms", "If it sounds late, play earlier: ${off(m.offsetMs)} ms"), Modifier.weight(1f)); RoundBtn(Icons.Outlined.Remove, t("$step ms 늦추기", "$step ms later")) { j.setMember(m.id, offset = m.offsetMs - step) }; RoundBtn(Icons.Outlined.Add, t("$step ms 앞당기기", "$step ms earlier")) { j.setMember(m.id, offset = m.offsetMs + step) } } }
}

@Composable
private fun GuestPage(g: JamGuest) {
    val l = LocalLook.current; var s by remember { mutableStateOf("") }; val i = g.info; val p = i?.optJSONObject("now")?.let(Play::from); val sp = g.speaker; val st = g.stream
    NowPage("MusiConnect", t("${g.name}의 음악을 함께 듣고 있습니다.", "Listening along with ${g.name}."), dock = { NowDock { NowBtn(t("나가기", "Leave"), kind = Kind.DANGER) { Hub.leave() } } }) {
        NowSection(t("지금 나오는 음악", "Now playing")) {
            NowCard(p, g.host.id)
            if (sp != null && st != null) {
                Small(if (sp.error != null) t("이 기기의 소리 장치를 열지 못했습니다. 계속 다시 해 봅니다.", "Couldn't open the audio device. Still trying.") else if (!st.clock.ready || st.got == 0L) t("소리를 기다리는 중입니다…", "Waiting for sound…") else t("맞춰서 재생 중 · 오차 ${ms(sp.errMs)} ms · 버퍼 ${st.bufferedMs.toInt()} ms", "In sync · ${ms(sp.errMs)} ms off · ${st.bufferedMs.toInt()} ms buffered"))
                Bar2(t("이 기기의 볼륨", "Volume here"), g.vol) { g.myVolume(it) }
                if (Kv.bool("lab.sync", false)) Row(verticalAlignment = Alignment.CenterVertically) { Column(Modifier.weight(1f)) { Text(t("이 기기 소리 앞당기기", "Play earlier here"), color = l.text); Small("${off(g.offsetMs)} ms") }; RoundBtn(Icons.Outlined.Remove, t("1 ms 늦추기", "1 ms later")) { g.adjust(-1.0) }; RoundBtn(Icons.Outlined.Add, t("1 ms 앞당기기", "1 ms earlier")) { g.adjust(1.0) } }
                if (g.micOn) Text(t("소리가 맞는지 재느라 이 기기의 마이크를 쓰고 있습니다. Midias 를 화면에 띄워 두세요.", "This device's microphone is on to measure the sync. Keep Midias on the screen."), color = l.warn)
                if (sp.focusMute) { Text(if (Hub.unplugged) t("이어폰이 빠져 소리를 멈춰 두었습니다.", "Muted because the headphones came off.") else t("이 기기에서 다른 소리가 나와 조용히 해 두었습니다.", "Muted because something else is playing on this device."), color = l.warn); NowBtn(t("다시 듣기", "Listen again")) { Hub.hearAgain() } }
            } else Small(t("이 기기의 음악 앱으로 같은 곡을 재생하고 위치만 맞춥니다.", "The same song plays in this device's own app; only the position is aligned."))
        }
        if (g.isDj) NowSection(t("방장", "DJ"), t("${g.name} 대신 재생을 맡고 있습니다. 제목만 적힌 신청은 주인 기기에서 골라야 합니다.", "You're in charge of the music for ${g.name}. Requests with only a title have to be picked on the host device.")) {
            Row(Modifier.fillMaxWidth(), Arrangement.Center, Alignment.CenterVertically) { RoundBtn(Icons.Outlined.SkipPrevious, t("이전 곡", "Previous"), p != null && "prev" in p.can) { g.ctl("prev") }; Spacer(Modifier.width(6.dp)); RoundBtn(if (p?.playing == true) Icons.Outlined.Pause else Icons.Outlined.PlayArrow, if (p?.playing == true) t("일시 정지", "Pause") else t("재생", "Play"), p != null, solid = true, size = 56.dp) { g.ctl(if (p?.playing == true) "pause" else "play") }; Spacer(Modifier.width(6.dp)); RoundBtn(Icons.Outlined.SkipNext, t("다음 곡", "Next"), p != null && "next" in p.can) { g.ctl("next") } }
            i?.optJSONArray("asks").objects(30).map { com.namulabs.midias.sync.Ask.from(it) }.forEach { a -> Row(verticalAlignment = Alignment.CenterVertically) { Column(Modifier.weight(1f)) { Text(a.text.ifEmpty { a.link ?: "" }, color = l.text, maxLines = 2, overflow = TextOverflow.Ellipsis); Small(a.by) }; NowBtn(t("틀기", "Play"), kind = Kind.QUIET, enabled = a.link != null) { g.ctl("ask", a.id) }; RoundBtn(Icons.Outlined.Close, t("지우기", "Remove")) { g.ctl("drop", a.id) } } }
            NowBtn(t("방장 돌려주기", "Give the DJ role back")) { g.ctl("back") }
        }
        val ms = i?.optJSONArray("members").objects(12).map(Member::from); if (ms.isNotEmpty()) NowSection(t("함께 듣는 기기", "Listening together")) { ms.forEach { m -> Row(verticalAlignment = Alignment.CenterVertically) { Icon(Ui.icon(m.kind), null, Modifier.size(20.dp), tint = l.sub); Spacer(Modifier.width(10.dp)); Column { Text(m.name, color = l.text); m.left?.let { if (Kv.bool("lab.sync", false)) Small(t("잰 차이 ${"%.1f".format(it)} ms", "Measured ${"%.1f".format(it)} ms apart")) } } } } }
        if (i?.bool("suggest") == true) NowSection(t("곡 신청", "Request a song")) { NowField(s, { s = it }, Modifier.fillMaxWidth(), singleLine = true, label = { Text(t("제목이나 링크", "Title or link")) }); NowBtn(t("신청 보내기", "Send"), enabled = s.isNotBlank()) { g.suggest(s.trim()); s = ""; Hub.say(t("신청을 보냈습니다.", "Request sent.")) } }
    }
}
