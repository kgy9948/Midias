// 설정 · 처음 설정
package com.namulabs.midias.ui

import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.lerp
import androidx.compose.ui.text.font.FontFamily
import android.content.Context
import android.content.Intent
import android.net.Uri
import android.os.Build
import android.provider.Settings
import androidx.activity.compose.BackHandler
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.core.app.NotificationManagerCompat
import androidx.core.content.FileProvider
import com.namulabs.midias.*
import com.namulabs.midias.media.Local
import com.namulabs.midias.media.TrackMap
import com.namulabs.theme.*
import java.io.File
import java.util.zip.ZipEntry
import java.util.zip.ZipOutputStream

private fun open(c: Context, u: String) { runCatching { c.startActivity(Intent(Intent.ACTION_VIEW, Uri.parse(u))) }.onFailure { Hub.say(t("열 수 있는 앱이 없습니다.", "No app can open this.")) } }
@Composable private fun Flag(k: String, d: Boolean, title: String, sub: String? = null, then: (Boolean) -> Unit = {}) = NowToggle(title, sub, Kv.tick.let { Kv.bool(k, d) }) { Kv.set(k, it); then(it) }
@Composable private fun Allow(title: String, sub: String, ok: Boolean, go: () -> Unit) { val l = LocalLook.current; Row(verticalAlignment = Alignment.CenterVertically) { Column(Modifier.weight(1f)) { Text(title, color = l.text); Small(sub) }; Spacer(Modifier.width(10.dp)); if (ok) Text(t("켜짐", "On"), color = l.good, fontWeight = FontWeight.SemiBold) else NowBtn(t("켜기", "Turn on"), onClick = go) } }

@Composable
private fun Permissions() {
    val c = LocalContext.current; Ui.tick; val sys = { runCatching { c.startActivity(Intent(Settings.ACTION_APP_NOTIFICATION_SETTINGS).putExtra(Settings.EXTRA_APP_PACKAGE, c.packageName)) }; Unit }; val post = rememberLauncherForActivityResult(ActivityResultContracts.RequestPermission()) { Ui.tick++; if (!it) sys() }
    Allow(t("알림 접근", "Notification access"), t("이 기기에서 재생 중인 음악을 보고 다른 기기에서 조작하는 데 필요합니다", "Needed to see this device's music and control it from others"), Local.allowed) { access(c) }
    Allow(t("알림 보이기", "Show notifications"), t("잠금 화면 조작과 '눌러서 이어 듣기' 에 씁니다", "For lock-screen controls and tap-to-continue"), NotificationManagerCompat.from(c).areNotificationsEnabled()) { if (Build.VERSION.SDK_INT >= 33) post.launch(android.Manifest.permission.POST_NOTIFICATIONS) else sys() }
    Allow(t("화면이 꺼져 있어도 곡 열기", "Open songs with the screen off"), t("Android 의 '다른 앱 위에 표시' 입니다. 꺼 두면 이어 듣기 때 알림을 한 번 눌러야 합니다. Midias 가 화면 위에 무언가를 띄우지는 않습니다.", "This is Android's “display over other apps”. Without it you tap a notification to continue. Midias never draws over other apps."), Settings.canDrawOverlays(c)) { runCatching { c.startActivity(Intent(Settings.ACTION_MANAGE_OVERLAY_PERMISSION, Uri.parse("package:" + c.packageName))) } }
}
@Composable private fun LangPick() = NowChips(listOf("auto" to t("기기 언어", "System"), "ko" to "한국어", "en" to "English"), Kv.lang) { Kv.language(it) }

@Composable
fun SettingsScreen() {
    val c = LocalContext.current; val l = LocalLook.current; Kv.tick; Ui.tick; @Composable fun H(s: String) = Text(s, color = l.text, fontWeight = FontWeight.SemiBold)
    NowPage(t("설정", "Settings"), t("바꾼 것은 바로 저장됩니다.", "Changes are saved right away.")) {
        NowPanes(listOfNotNull(
            Pane(t("이 기기", "This device")) {
                var nm by remember { mutableStateOf(Hub.myName) }; NowField(nm, { nm = it.take(40); if (it.isNotBlank()) { Kv.set("device.name", nm.trim()); Hub.node.me.name = nm.trim() } }, Modifier.fillMaxWidth(), singleLine = true, label = { Text(t("다른 기기에 보이는 이름", "Name shown on other devices")) })
                Flag("stay", true, t("앱을 닫아도 연결 지키기", "Stay connected in the background"), t("알림 하나가 남습니다. 기기를 다시 켜도 이어집니다.", "Keeps one notification and resumes after a restart.")) { if (it) MusiService.start(c) else MusiService.stopIfIdle() }
                Flag("notify.remote", true, t("다른 기기의 음악을 잠금 화면에서 조작", "Control other devices from the lock screen"), t("볼륨 단추도 그 기기의 볼륨을 바꿉니다", "The volume keys then change that device's volume")); Flag("net.visible", true, t("연결하지 않은 기기에도 이름 보이기", "Visible to devices that aren't paired"))
            },
            Pane(t("허용", "Permissions")) { Permissions() },
            Pane(t("화면", "Appearance")) { AppearanceChoices(); ThemeSettings(scan = null); H(t("언어", "Language")); LangPick(); var b by remember { mutableStateOf(NowBoot.wanted(c)) }; NowToggle(t("앱을 열 때 음표 애니메이션", "Note animation when the app opens"), t("누르면 바로 넘어갑니다", "Tap to skip it"), b) { b = it; NowBoot.setWanted(c, it) } },
            Pane(t("자동으로", "Automation")) { Flag("auto.single", false, t("다른 기기에서 재생을 시작하면 여기는 멈추기", "Pause here when another device starts playing")); Flag("auto.headphones", false, t("다른 기기에 이어폰을 연결하면 듣던 곡을 그리로 넘기기", "When headphones connect to another device, move the music there")); Flag("auto.call", false, t("다른 폰에 전화가 오면 여기 음악 멈추기", "Pause here when another phone gets a call")); Flag("sleep.fade", true, t("취침 타이머가 끝날 때 소리를 서서히 줄이기", "Fade out when the sleep timer ends")) },
            Pane(t("이어 듣기 규칙", "Continue rules"), t("이 기기의 이어폰이 바뀔 때 할 일", "What to do when headphones come and go here")) { RulePane() },
            Pane(t("들은 기록과 소리", "History and volume")) {
                Flag("history", true, t("들은 곡을 이 기기에 남기기", "Keep a history on this device"), t("'오늘의 줄' 에 씁니다. 연결한 내 기기가 물어볼 때만 오늘 것을 보여 주고, 다른 곳으로 보내지 않습니다.", "Used for “Today's line”. Only your paired devices can ask for the last day; it goes nowhere else.")); var gone by remember { mutableStateOf(false) }; if (!gone) NowBtn(t("기록 지우기", "Clear history"), kind = Kind.QUIET) { History.clear(); gone = true }
                Flag("vol.memory", true, t("이어 들을 때 여기서 늘 듣던 소리로", "Use your usual volume when music moves here"), t("같은 볼륨으로 1분 넘게 들으면 스피커 · 이어폰마다, 밤(22시~7시)은 따로 기억합니다. 크게 할 때는 천천히 올립니다.", "Listening at one volume for over a minute saves it for that output; nights (22:00–7:00) are kept separately. Raising is gradual.")); if (Kv.tick.let { Loud.count() } > 0) NowBtn(t("기억한 볼륨 지우기", "Forget the volumes"), kind = Kind.QUIET) { Loud.clear() }
            },
            Pane(t("밤 소리 한도", "Night volume limit")) { CapPane() },
            Pane(t("손질한 곡", "Touched-up songs")) { SongsPane() },
            Pane("MusiConnect") {
                Flag("mc.auto", true, t("연결한 기기가 부르면 묻지 않고 함께 재생", "Join paired devices without asking")); Flag("mc.quiet", true, t("이 기기의 소리를 보낼 때 여기는 가장 작게", "Lowest volume here while sending this device's sound")); Flag("mc.suggest", true, t("손님이 곡을 신청할 수 있게", "Guests may request songs")); H(t("보내는 음질", "Quality when sending"))
                NowChips(listOf("128" to "Opus 128", "192" to "Opus 192", "320" to "Opus 320", "pcm" to t("원음", "PCM")), if (Kv.str("mc.codec", "opus") == "pcm") "pcm" else Kv.int("mc.kbps", 192).toString()) { if (it == "pcm") Kv.set("mc.codec", "pcm") else { Kv.set("mc.codec", "opus"); Kv.set("mc.kbps", it.toInt()) } }
            },
            Pane(t("기억한 곡 주소", "Saved song links")) { var n by remember { mutableIntStateOf(TrackMap.count()) }; Small(t("${n}곡의 주소를 이 기기에 기억하고 있습니다. 이어 듣기 때 곡을 다시 고르지 않아도 됩니다.", "The links of $n songs are kept on this device, so you don't have to pick them again.")); if (n > 0) NowBtn(t("지우기", "Clear"), kind = Kind.QUIET) { TrackMap.clear(); n = 0 } },
            if (BuildConfig.SELF_UPDATE) Pane(t("업데이트", "Updates")) { val s = Updater.state; val has = s is Updater.State.Found || s is Updater.State.Getting || s is Updater.State.Ready; Small("Midias " + BuildConfig.VERSION_NAME); NowToggle(t("새 버전이 나오면 알려 주기", "Tell me about new versions"), t("하루에 한 번까지만 확인합니다", "Checked at most once a day"), Updater.auto) { Updater.saveAuto(it) }; run { val cx = androidx.compose.ui.platform.LocalContext.current; val re = androidx.compose.runtime.remember { androidx.compose.runtime.mutableStateOf(com.namulabs.midias.AfterUpdate.on(cx)) }; NowToggle(t("업데이트한 뒤 다시 켜기", "Reopen after updating"), t("Midias 가 바로 열리지 않으면 알림을 누르세요", "If Midias does not open by itself, tap the notification"), re.value) { re.value = it; com.namulabs.midias.AfterUpdate.setOn(cx, it) } }; NowBtn(if (has) t("새 버전 보기", "See the new version") else t("지금 확인", "Check now")) { if (has) Updater.open = true else Updater.check() } } else null,
            Pane(t("실험실", "Labs"), t("아직 다듬는 중이라 잘 안 될 수 있습니다", "Unfinished; may not work well")) { NowToggle(t("MusiConnect 버퍼를 0.1초까지 줄이기", "MusiConnect buffer down to 0.1 s"), t("공유기와 아주 가까울 때만 쓸 만합니다. 다음에 시작할 때부터 적용됩니다.", "Only useful very close to the router. Applies from the next session."), Kv.int("mc.buffer", 500) <= 100) { Kv.set("mc.buffer", if (it) 100 else 500) }
                val ask = rememberLauncherForActivityResult(ActivityResultContracts.RequestPermission()) { Ui.tick++; if (!it) Hub.say(t("마이크를 허용하지 않아 이 폰으로는 잴 수 없습니다. 손으로 맞추기는 됩니다.", "Without the microphone this phone can't measure. Adjusting by hand still works.")) }
                Flag("lab.sync", false, t("완벽한 싱크", "Perfect sync"), t("MusiConnect 에서 짝지은 PC 가 부탁하면 이 폰의 마이크로 기기마다 늦는 만큼을 잽니다. 1 ms 씩 손으로 맞출 수도 있습니다. 녹음은 저장하지도 보내지도 않고 잰 숫자만 보냅니다.", "In MusiConnect, a paired PC can use this phone's microphone to measure how late each device sounds. You can also adjust in 1 ms steps. Recordings are never saved or sent, only the measured numbers.")) { if (it && !Hub.has(android.Manifest.permission.RECORD_AUDIO)) ask.launch(android.Manifest.permission.RECORD_AUDIO) }
                Small(t("각자 자기 앱으로 재생하는 방식은 앱이 재생 · 멈춤 · 위치만 받아 줘서 20~50 ms 까지만 맞습니다.", "When each device plays its own app, 20–50 ms is the limit, because those apps only accept play, pause and seek.")) },
            Pane(t("정보", "About")) {
                H("Midias for Android " + BuildConfig.VERSION_NAME); Small("NAMU.LABS · MIT License"); Small(t("음악 정보와 소리는 연결한 기기 사이에서만 오가고 암호화됩니다. 스트리밍을 내려받거나 계정 정보를 읽지 않습니다.", "Music info and sound travel only between your paired devices, encrypted. Midias never downloads streams or reads your accounts."))
                FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp), verticalArrangement = Arrangement.spacedBy(8.dp)) { NowBtn(t("버그 신고", "Report a bug")) { report(c) }; NowBtn(t("메일 보내기", "E-mail")) { runCatching { c.startActivity(Intent(Intent.ACTION_SENDTO, Uri.parse("mailto:kgy9948@naver.com?subject=" + Uri.encode("[Midias Android ${BuildConfig.VERSION_NAME}] ")))) } }; NowBtn("X @daenamu_Labs") { open(c, "https://x.com/daenamu_Labs") }; NowBtn(t("홈페이지 · 후원", "Website · Support")) { open(c, "https://kgy9948.github.io/") }; NowBtn(t("처음 설정 다시", "Run setup again"), kind = Kind.QUIET) { Ui.wizard = true } }
                NowBtn(t("'Android 개발자 확인' 안내 다시 보기", "Show the Android developer verification notice again"), kind = Kind.QUIET) { com.namulabs.midias.FreeDroidWarn.again(c) { com.namulabs.midias.warnLook(c) } }
                Small(t("쓰인 오픈 소스: Concentus (Opus, BSD) · ZXing · AndroidX · FreeDroidWarn (woheller69, 안내의 문장과 링크) (Apache 2.0)", "Open source used: Concentus (Opus, BSD) · ZXing · AndroidX · FreeDroidWarn (woheller69, text and links of the notice) (Apache 2.0)"))
            }))
    }
}

/** 기록에서 주소 · 기기 이름을 지우고 ZIP 으로 묶어 메일 앱에 넘김 (보내는 것은 사용자가) */
private fun report(c: Context) {
    runCatching {
        var s = Log.text().replace(Regex("\\b\\d{1,3}(\\.\\d{1,3}){3}\\b"), "[ip]").replace(Regex("[\\w.+-]+@[\\w.-]+"), "[mail]"); (Hub.devs().map { it.name } + Hub.myName).filter { it.length > 1 }.forEach { s = s.replace(it, "[device]") }
        val info = "Midias Android ${BuildConfig.VERSION_NAME}\nAndroid ${Build.VERSION.RELEASE} (API ${Build.VERSION.SDK_INT})\n${Build.MANUFACTURER} ${Build.MODEL}\naccess ${Local.allowed}, overlay ${Settings.canDrawOverlays(c)}, peers ${Hub.node.allPeers.size}, links ${Hub.node.allLinks.size}\n"
        val f = File(File(c.cacheDir, "report").apply { mkdirs() }, "Midias-report.zip"); ZipOutputStream(f.outputStream()).use { z -> for ((n, x) in listOf("log.txt" to s, "info.txt" to info)) { z.putNextEntry(ZipEntry(n)); z.write(x.toByteArray()); z.closeEntry() } }
        val u = FileProvider.getUriForFile(c, c.packageName + ".files", f); c.startActivity(Intent.createChooser(Intent(Intent.ACTION_SEND).setType("application/zip").putExtra(Intent.EXTRA_EMAIL, arrayOf("kgy9948@naver.com")).putExtra(Intent.EXTRA_SUBJECT, "[Midias Android ${BuildConfig.VERSION_NAME}] " + t("버그 신고", "Bug report")).putExtra(Intent.EXTRA_TEXT, t("무엇을 했을 때 어떤 일이 일어났는지 적어 주세요.\n\n", "Please describe what you did and what happened.\n\n")).putExtra(Intent.EXTRA_STREAM, u).addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION), null))
    }.onFailure { Log.err("신고", it); Hub.say(t("신고 묶음을 만들지 못했습니다.", "Couldn't prepare the report.")) }
}

@Composable
fun Wizard() {
    val l = LocalLook.current; var step by remember { mutableIntStateOf(0) }; val last = 3; val done = { Kv.set("setup.done", true); Ui.wizard = false }; BackHandler(step > 0) { step-- }
    Column(Modifier.fillMaxSize().systemBarsPadding().imePadding(), horizontalAlignment = Alignment.CenterHorizontally) {
        Column(Modifier.weight(1f).widthIn(max = 620.dp).fillMaxWidth().verticalScroll(rememberScrollState()).padding(24.dp), Arrangement.spacedBy(14.dp)) {
            Small("${step + 1} / ${last + 1}"); Text(when (step) { 0 -> t("모든 기기의 음악을 한곳에서", "All your devices' music in one place"); 1 -> t("이 기기에서 무엇을 허용할까요", "What to allow on this device"); 2 -> t("화면은 어떻게 할까요", "How should it look"); else -> t("이제 다른 기기를 연결해 보세요", "Now connect another device") }, color = l.text, fontSize = 26.sp, lineHeight = 34.sp, fontWeight = FontWeight.Bold)
            when (step) {
                0 -> { Text(t("PC 에서 듣던 유튜브 뮤직을 폰에서 같은 초부터 이어 듣고, 침대에서 PC 음악을 멈추고, 집 안 여러 기기에서 같은 노래를 동시에 틀 수 있습니다.", "Continue the YouTube Music song from your PC on the phone at the same second, pause the PC from bed, and play one song on several devices at the same moment."), color = l.text); Text(t("언어", "Language"), color = l.text, fontWeight = FontWeight.SemiBold); LangPick() }
                1 -> { Small(t("모두 나중에 설정에서 바꿀 수 있습니다. 건너뛰어도 다른 기기를 조작하는 데는 문제가 없습니다.", "You can change all of this later. Controlling other devices works even if you skip it.")); Permissions() }
                2 -> ThemeSettings(scan = null)
                else -> Text(t("PC 의 Midias 에서 '기기' 를 열면 QR 이 보입니다. 다음 화면에서 '상대 화면의 QR 찍기' 를 누르고 비추면 끝입니다.", "Open Devices in Midias on the PC to see a QR. On the next screen press “Scan the other screen's QR” and point the camera at it."), color = l.text)
            }
        }
        NowDock { if (step > 0) NowBtn(t("이전", "Back"), kind = Kind.QUIET) { step-- } else NowBtn(t("건너뛰기", "Skip setup"), kind = Kind.QUIET, onClick = done); if (step < last) NowBtn(t("다음", "Next"), kind = Kind.FILL) { step++ } else { NowBtn(t("나중에", "Later"), onClick = done); NowBtn(t("기기 연결", "Connect a device"), kind = Kind.FILL) { done(); Ui.tab = "devices" } } }
    }
}

private object Appearance {
    var face by mutableStateOf(Kv.str("midias.font"))
    var accent by mutableStateOf(Kv.str("midias.accent"))
}

@Composable
private fun AppearanceChoices() {
    Text(t("화면 글꼴", "App font"), fontWeight = FontWeight.SemiBold)
    NowChips(listOf("" to t("기본값", "Default"), "sans" to t("고딕", "Sans"), "serif" to t("명조", "Serif"), "mono" to t("고정폭", "Monospace")), Appearance.face) {
        Kv.set("midias.font", it)
        Appearance.face = it
    }
    Text(t("테마 강조색", "Accent colour"), fontWeight = FontWeight.SemiBold)
    NowChips(listOf(
        "" to t("기본값", "Default"),
        "blue" to t("파랑", "Blue"),
        "purple" to t("보라", "Purple"),
        "teal" to t("청록", "Teal"),
        "green" to t("초록", "Green"),
        "orange" to t("주황", "Orange"),
        "pink" to t("분홍", "Pink")
    ), Appearance.accent) {
        Kv.set("midias.accent", it)
        Appearance.accent = it
    }
}

@Composable
internal fun MidiasAppearance(content: @Composable () -> Unit) {
    val base = LocalLook.current
    val color = when (Appearance.accent) {
        "blue" -> if (base.dark) Color(0xFF88BCFF) else Color(0xFF185ABD)
        "purple" -> if (base.dark) Color(0xFFC6A3FF) else Color(0xFF7340BD)
        "teal" -> if (base.dark) Color(0xFF62D9C7) else Color(0xFF006D69)
        "green" -> if (base.dark) Color(0xFF88D896) else Color(0xFF257039)
        "orange" -> if (base.dark) Color(0xFFFFAC72) else Color(0xFFAC4800)
        "pink" -> if (base.dark) Color(0xFFFF9FC7) else Color(0xFFB51D65)
        else -> null
    }
    val look = if (color == null) base else Look(base.id, base.dark, base.window, base.surface, base.surface2,
        base.line, base.ctl, base.text, base.sub, color, if (base.dark) Color.Black else Color.White,
        color, lerp(base.surface, color, .16f), base.good, base.warn, base.danger, base.palette)
    val face = when (Appearance.face) {
        "sans" -> FontFamily.SansSerif
        "serif" -> FontFamily.Serif
        "mono" -> FontFamily.Monospace
        else -> null
    }
    val original = MaterialTheme.typography
    val fonts = remember(face, original) {
        if (face == null) original else original.copy(
            displayLarge = original.displayLarge.copy(fontFamily = face),
            displayMedium = original.displayMedium.copy(fontFamily = face),
            displaySmall = original.displaySmall.copy(fontFamily = face),
            headlineLarge = original.headlineLarge.copy(fontFamily = face),
            headlineMedium = original.headlineMedium.copy(fontFamily = face),
            headlineSmall = original.headlineSmall.copy(fontFamily = face),
            titleLarge = original.titleLarge.copy(fontFamily = face),
            titleMedium = original.titleMedium.copy(fontFamily = face),
            titleSmall = original.titleSmall.copy(fontFamily = face),
            bodyLarge = original.bodyLarge.copy(fontFamily = face),
            bodyMedium = original.bodyMedium.copy(fontFamily = face),
            bodySmall = original.bodySmall.copy(fontFamily = face),
            labelLarge = original.labelLarge.copy(fontFamily = face),
            labelMedium = original.labelMedium.copy(fontFamily = face),
            labelSmall = original.labelSmall.copy(fontFamily = face)
        )
    }
    CompositionLocalProvider(LocalLook provides look) {
        MaterialTheme(colorScheme = look.scheme(), typography = fonts, content = content)
    }
}
