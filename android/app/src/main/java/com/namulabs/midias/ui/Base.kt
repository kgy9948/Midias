// 화면 바깥 틀과 작은 조각들. 색 · 모양은 모두 공용 테마(LocalLook)에서
package com.namulabs.midias.ui

import android.graphics.BitmapFactory
import androidx.activity.compose.BackHandler
import androidx.compose.foundation.*
import androidx.compose.foundation.gestures.detectHorizontalDragGestures
import androidx.compose.foundation.gestures.detectTapGestures
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.outlined.*
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.geometry.CornerRadius
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.geometry.Size
import androidx.compose.ui.graphics.asImageBitmap
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.input.pointer.pointerInput
import androidx.compose.ui.layout.ContentScale
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.semantics.*
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import com.namulabs.midias.*
import com.namulabs.midias.core.*
import com.namulabs.theme.*
import kotlinx.coroutines.delay
import kotlinx.coroutines.launch

object Ui {
    var tab by mutableStateOf("now"); var wizard by mutableStateOf(!Kv.bool("setup.done", false)); var link by mutableStateOf<String?>(null); var tick by mutableIntStateOf(0)
    /** 공유로 받은 곡 (곡, 지금 이 폰에서 재생 중이면 그 세션) */
    var shared by mutableStateOf<Pair<Track, String?>?>(null)
    fun time(s: Double): String { val x = s.toInt(); return if (x >= 3600) "%d:%02d:%02d".format(x / 3600, x / 60 % 60, x % 60) else "%d:%02d".format(x / 60, x % 60) }
    fun icon(kind: String): ImageVector = when (kind) { "phone" -> Icons.Outlined.Smartphone; "tablet" -> Icons.Outlined.TabletAndroid; "web" -> Icons.Outlined.Language; else -> Icons.Outlined.Computer }
    fun kind(kind: String) = when (kind) { "phone" -> t("폰", "Phone"); "tablet" -> t("태블릿", "Tablet"); "web" -> t("브라우저", "Browser"); else -> "PC" }
}

@Composable fun Small(s: String, modifier: Modifier = Modifier, lines: Int = 10) = Text(s, modifier, color = LocalLook.current.sub, fontSize = 13.sp, lineHeight = 18.sp, maxLines = lines, overflow = TextOverflow.Ellipsis)

@Composable
fun Root() {
    val ctx = LocalContext.current; val items = listOf(NavItem("now", Icons.Outlined.MusicNote, t("지금 재생", "Playing")), NavItem("connect", Icons.Outlined.SpeakerGroup, "MusiConnect", if (Hub.rev >= 0 && (Hub.jam != null || Hub.guest != null)) "" else null), NavItem("devices", Icons.Outlined.Devices, t("기기", "Devices")), NavItem("settings", Icons.Outlined.Settings, t("설정", "Settings")))
    BackHandler(Ui.tab != "now") { Ui.tab = "now" }
    Box(Modifier.fillMaxSize().imePadding()) {
        NowScaffold(items, if (Ui.tab == "today") "now" else Ui.tab, { Ui.tab = it }, hide = WindowInsets.ime.getBottom(androidx.compose.ui.platform.LocalDensity.current) > 0) { when (Ui.tab) { "connect" -> ConnectScreen(); "today" -> TodayScreen(); "devices" -> DevicesScreen(); "settings" -> SettingsScreen(); else -> NowScreen() } }
        Hub.toast?.let { s -> LaunchedEffect(s) { delay(4200); if (Hub.toast == s) Hub.toast = null }; val l = LocalLook.current
            Box(Modifier.align(Alignment.BottomCenter).navigationBarsPadding().padding(start = 20.dp, end = 20.dp, bottom = 164.dp).widthIn(max = 520.dp).clip(l.btn).background(l.text).clickable { Hub.toast = null }.semantics { liveRegion = LiveRegionMode.Polite }.padding(horizontal = 18.dp, vertical = 13.dp)) { Text(s, color = l.window, fontSize = 14.sp, lineHeight = 19.sp) } }
    }
    Ui.link?.let { LinkDialog(it) }; Ui.shared?.let { ShareDialog(it.first, it.second) }
    Hub.invited?.let { (l, sid, name) -> AlertDialog({ Hub.decline(l, sid) }, title = { Text("MusiConnect", fontSize = 20.sp) }, text = { Text(t("$name 에서 음악을 함께 듣자고 합니다.", "$name invites you to listen together.")) }, confirmButton = { NowBtn(t("함께 듣기", "Join"), kind = Kind.FILL) { Hub.accept(l, sid); Ui.tab = "connect" } }, dismissButton = { NowBtn(t("거절", "Decline"), kind = Kind.QUIET) { Hub.decline(l, sid) } }) }
    LaunchedEffect(Unit) { delay(1500); Updater.quiet() }; UpdateDialog()
    LaunchedEffect(Unit) { if (android.os.Build.VERSION.SDK_INT >= 33 && !Kv.bool("asked.notify", false) && Kv.bool("setup.done", false)) { Kv.set("asked.notify", true); (ctx as? android.app.Activity)?.requestPermissions(arrayOf(android.Manifest.permission.POST_NOTIFICATIONS), 5) } }
}

/** 연결 링크 · 초대 링크를 열었을 때: 무엇이 일어나는지 보여 주고 물어봄 */
@Composable
private fun LinkDialog(u: String) {
    val pair = u.startsWith("midias://pair", true); val name = runCatching { Node.query(u, if (pair) "pair" else "join")["n"] }.getOrNull(); val close = { Ui.link = null }; val sc = rememberCoroutineScope(); var busy by remember { mutableStateOf(false) }; var err by remember { mutableStateOf<String?>(null) }
    AlertDialog(close, title = { Text(if (name == null) t("열 수 없는 링크", "Can't open this link") else if (pair) t("$name 와 연결할까요?", "Connect to $name?") else t("$name 의 음악을 함께 들을까요?", "Listen together with $name?"), fontSize = 20.sp) },
        text = { Text(err ?: if (name == null) t("Midias 의 연결 · 초대 링크가 아니거나 잘렸습니다.", "This isn't a Midias link, or part of it is missing.") else if (pair) t("연결하면 서로 재생 중인 음악을 보고 조작할 수 있습니다.", "Both devices will be able to see and control each other's music.") else t("같은 네트워크에 있어야 들립니다.", "Both devices must be on the same network."), color = if (err != null) LocalLook.current.danger else LocalLook.current.text) },
        confirmButton = { if (name == null) NowBtn(t("닫기", "Close"), kind = Kind.QUIET, onClick = close) else NowBtn(if (busy) t("연결하는 중…", "Connecting…") else if (pair) t("연결", "Connect") else t("참여", "Join"), kind = Kind.FILL, enabled = !busy) { busy = true; sc.launch { val e = net { if (pair) Hub.node.pairByUri(u) else Hub.joinUri(u) }; busy = false; if (e == null) { close(); Ui.tab = if (pair) "now" else "connect" } else err = e } } },
        dismissButton = { if (name != null) NowBtn(t("취소", "Cancel"), kind = Kind.QUIET, onClick = close) })
}
/** 네트워크 일을 뒤에서. null = 됨, 아니면 이유 */
suspend fun net(f: () -> Unit): String? = kotlinx.coroutines.withContext(kotlinx.coroutines.Dispatchers.IO) { runCatching(f).fold({ null }, { Hub.why(it) }) }

@Composable
private fun ShareDialog(tr: Track, sid: String?) {
    val close = { Ui.shared = null }; val l = LocalLook.current
    AlertDialog(close, title = { Text(t("어디서 들을까요?", "Where do you want to listen?"), fontSize = 20.sp) }, text = { Column(Modifier.verticalScroll(rememberScrollState()), Arrangement.spacedBy(8.dp)) {
        if (tr.title != "") Text(tr.title + if (tr.artist != "") " · " + tr.artist else "", color = l.text, fontWeight = FontWeight.SemiBold); Small(if (sid != null) t("지금 위치 그대로 이어집니다.", "It continues from the current position.") else t("곡을 처음부터 재생합니다.", "It plays from the start."))
        val ds = Hub.rev.let { Hub.devs().filter { !it.me } }; if (ds.isEmpty()) Text(t("먼저 '기기' 화면에서 다른 기기를 연결해 주세요.", "Connect another device on the Devices page first."))
        ds.forEach { d -> NowBox(onClick = if (!d.online) null else { { close(); if (sid != null) move(Hub.node.me.id, sid, d, tr) else Hub.scope.launch { Hub.say(t("${d.name}에서 여는 중…", "Opening on ${d.name}…")); val r = Hub.openOn(d.id, tr, 0.0, false, ""); Hub.say(if (r.ok) t("${d.name}에서 재생합니다.", "Playing on ${d.name}.") else Hub.why(r.code!!)) } } }, pad = 12.dp) { Row(verticalAlignment = Alignment.CenterVertically) { Icon(Ui.icon(d.kind), null, tint = l.sub); Spacer(Modifier.width(12.dp)); Text(d.name, Modifier.weight(1f), color = if (d.online) l.text else l.sub); if (!d.online) Small(t("연결 안 됨", "Offline")) } } }
    } }, confirmButton = { NowBtn(t("닫기", "Close"), kind = Kind.QUIET, onClick = close) })
}

/** 이어 듣기를 하고 지금 무엇을 해야 하는지 한 줄로 알려 줌 */
fun move(from: String, sid: String?, to: Dev, link: Track? = null) {
    Hub.say(t("${to.name}에서 이어서 재생하는 중…", "Continuing on ${to.name}…"))
    Hub.scope.launch {
        val r = Hub.transfer(from, sid, to.id, link) { s -> Hub.say(if (s == "tap") t("${to.name} 화면에 뜬 알림을 누르면 이어집니다.", "Tap the notification on ${to.name} to continue.") else t("${to.name}에 연 검색 화면에서 이 곡을 누르면 같은 위치로 맞춥니다.", "Pick this song on the search page opened on ${to.name}; it will jump to the same position.")) }
        Hub.say(if (r.ok) t("${to.name}에서 이어서 재생합니다.", "Now playing on ${to.name}.") else if (r.code == "timeout") t("재생이 시작됐는지 확인하지 못해, 원래 기기는 멈추지 않았습니다.", "Couldn't confirm that playback started, so the first device keeps playing.") else Hub.why(r.code!!))
    }
}

@Composable
fun Art(dev: String, h: String?, size: Dp, modifier: Modifier = Modifier) {
    val l = LocalLook.current; val rev = Hub.rev; val b = remember(h, if (h != null && com.namulabs.midias.media.ArtStore.get(h) == null) rev else 0) { Hub.artOf(dev, h)?.let { runCatching { BitmapFactory.decodeByteArray(it, 0, it.size).asImageBitmap() }.getOrNull() } }; val sh = RoundedCornerShape(minOf(l.cardRadius, 12.dp))
    Box(modifier.size(size).clip(sh).background(l.surface2), Alignment.Center) { if (b != null) Image(b, null, Modifier.fillMaxSize(), contentScale = ContentScale.Crop) else Icon(Icons.Outlined.MusicNote, null, Modifier.size(size * .36f), tint = l.sub) }
}

/** 얇은 막대 (위치 · 볼륨). 놓을 때 한 번만 알림 */
@Composable
fun Bar(value: Float, name: String, enabled: Boolean, modifier: Modifier = Modifier, moving: (Float?) -> Unit = {}, say: (Float) -> String = { "${(it * 100).toInt()}%" }, commit: (Float) -> Unit) {
    val l = LocalLook.current; var drag by remember { mutableStateOf<Float?>(null) }; val v = (drag ?: value).coerceIn(0f, 1f); val go by rememberUpdatedState(commit); val mv by rememberUpdatedState(moving)
    Canvas(modifier.height(36.dp).semantics(true) { contentDescription = name; stateDescription = say(v); progressBarRangeInfo = ProgressBarRangeInfo(v, 0f..1f); if (enabled) setProgress { go(it); true } else disabled() }
        .then(if (!enabled) Modifier else Modifier.pointerInput(Unit) { detectTapGestures { go(((it.x - 7.dp.toPx()) / (size.width - 14.dp.toPx())).coerceIn(0f, 1f)) } }.pointerInput(Unit) {
            fun at(x: Float) = ((x - 7.dp.toPx()) / (size.width - 14.dp.toPx())).coerceIn(0f, 1f)
            detectHorizontalDragGestures({ drag = at(it.x); mv(drag) }, { drag?.let(go); drag = null; mv(null) }, { drag = null; mv(null) }) { c, _ -> c.consume(); drag = at(c.position.x); mv(drag) } })) {
        val p = 7.dp.toPx(); val h = 4.dp.toPx(); val w = size.width - 2 * p; val y = size.height / 2; drawRoundRect(l.ctl.copy(alpha = .38f), Offset(p, y - h / 2), Size(w, h), CornerRadius(h)); if (v > 0) drawRoundRect(if (enabled) l.fill else androidx.compose.ui.graphics.SolidColor(l.sub), Offset(p, y - h / 2), Size(w * v, h), CornerRadius(h)); if (enabled) drawCircle(l.accent, (if (drag != null) 8 else 6).dp.toPx(), Offset(p + w * v, y))
    }
}

@Composable
fun RoundBtn(icon: ImageVector, name: String, enabled: Boolean = true, solid: Boolean = false, on: Boolean = false, size: Dp = 48.dp, onClick: () -> Unit) {
    val l = LocalLook.current; Box(Modifier.size(size).clip(CircleShape).then(if (solid) Modifier.background(if (enabled) l.fill else androidx.compose.ui.graphics.SolidColor(l.surface2)) else Modifier).clickable(enabled, name, Role.Button, onClick).semantics { contentDescription = name; selected = on }, Alignment.Center) { Icon(icon, null, Modifier.size(if (solid) 28.dp else 24.dp), tint = if (!enabled) l.sub.copy(alpha = .45f) else if (solid) l.onAccent else if (on) l.accent else l.text) }
}
