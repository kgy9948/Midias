// 업데이트 창
package com.namulabs.midias.ui

import androidx.compose.foundation.layout.*
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import com.namulabs.midias.*
import com.namulabs.midias.Updater.State
import com.namulabs.theme.*

private fun mb(n: Long) = "%.1f MB".format(java.util.Locale.US, n / 1048576f)

@Composable
fun UpdateDialog() {
    if (!Updater.open) return
    val s = Updater.state
    val l = LocalLook.current
    val ctx = LocalContext.current
    val busy = Hub.jam != null || Hub.guest != null
    val close = { Updater.open = false }
    val title = when {
        Updater.needPermission -> t("설치를 허용해 주세요", "Allow installing")
        s is State.Found || s is State.Getting || s is State.Ready -> t("Midias 새 버전", "New Midias version")
        else -> t("업데이트", "Updates")
    }
    @Composable fun Notes(r: Release) {
        Text("${BuildConfig.VERSION_NAME} → ${r.version}" + (if (r.size > 0) " · " + mb(r.size) else ""), color = l.accent, fontSize = 15.sp)
        val n = UpdateCore.notes(r.notes, Kv.ko)
        Text(n.ifEmpty { t("이번에는 변경 내역을 불러오지 못했습니다.", "The change notes couldn't be loaded this time.") }, fontSize = 14.sp, color = l.text)
    }
    AlertDialog(
        onDismissRequest = close,
        title = { Text(title, fontSize = 20.sp) },
        text = {
            Column(Modifier.heightIn(max = 420.dp).verticalScroll(rememberScrollState()), verticalArrangement = Arrangement.spacedBy(10.dp)) {
                when (s) {
                    State.Idle, State.Checking -> { Text(t("새 버전이 있는지 보고 있습니다…", "Looking for a new version…")); LinearProgressIndicator(Modifier.fillMaxWidth()) }
                    State.Latest -> Text(t("지금 쓰는 ${BuildConfig.VERSION_NAME} 이 가장 새 버전입니다.", "You have the latest version, ${BuildConfig.VERSION_NAME}."))
                    is State.Failed -> Text(s.text)
                    is State.Found -> Notes(s.r)
                    is State.Getting -> {
                        val part = if (s.total > 0) (s.done.toFloat() / s.total).coerceIn(0f, 1f) else null
                        Text(t("${s.r.version} 을 받고 있습니다", "Downloading ${s.r.version}"))
                        if (part != null) LinearProgressIndicator({ part }, Modifier.fillMaxWidth()) else LinearProgressIndicator(Modifier.fillMaxWidth())
                        Small(mb(s.done) + (if (s.total > 0) " / " + mb(s.total) + " · ${(part!! * 100).toInt()}%" else ""))
                        Small(t("창을 닫아도 앱을 켜 두면 계속 받습니다.", "You can close this window; it keeps downloading while the app is open."))
                    }
                    is State.Ready -> if (Updater.needPermission) {
                        Text(t("Android 는 앱이 다른 앱을 설치하려면 먼저 허용하게 합니다. 다음 화면에서 Midias 의 '이 출처 허용' 을 켜고 돌아오세요. 앱이 다시 시작되면 받아 둔 업데이트를 이어서 설치할 수 있습니다.",
                            "Android asks you to allow installs first. On the next screen turn on 'Allow from this source' for Midias and come back. If the app restarts, the downloaded update is still here."))
                        Small(t("Midias 는 이 권한을 자기 업데이트에만 씁니다.", "Midias uses this only for its own updates."))
                    } else {
                        Text(t("받은 파일을 확인했습니다. 설치하면 앱이 잠깐 닫힙니다. 연결한 기기와 설정은 그대로입니다.", "The file checked out. The app closes briefly while installing. Paired devices and settings are kept."))
                        if (busy) Text(t("MusiConnect 로 함께 듣는 중입니다. 끝낸 뒤에 설치할 수 있습니다.", "A MusiConnect session is running. Install after it ends."), color = l.warn)
                        HorizontalDivider(color = l.line)
                        Notes(s.r)
                    }
                }
            }
        },
        confirmButton = {
            when (s) {
                is State.Found -> NowBtn(t("받기", "Download"), kind = Kind.FILL) { com.namulabs.midias.AfterUpdate.ask(ctx); Updater.download(s.r) }
                is State.Getting -> NowBtn(t("멈추기", "Stop")) { Updater.cancel() }
                is State.Ready -> if (Updater.needPermission) NowBtn(t("허용 화면 열기", "Open settings"), kind = Kind.FILL) { Updater.askPermission(ctx) }
                    else NowBtn(t("설치", "Install"), kind = Kind.FILL, enabled = !busy) { Updater.install(ctx) }
                is State.Failed -> NowBtn(t("다시", "Try again"), kind = Kind.FILL) { s.again?.let { Updater.download(it) } ?: Updater.check() }
                else -> NowBtn(t("닫기", "Close"), kind = Kind.QUIET, onClick = close)
            }
        },
        dismissButton = {
            when (s) {
                is State.Found -> Row { NowBtn(t("이 버전 건너뛰기", "Skip this version"), kind = Kind.QUIET) { Updater.skip(s.r) }; NowBtn(t("나중에", "Later"), kind = Kind.QUIET, onClick = close) }
                is State.Getting, is State.Ready, is State.Failed -> NowBtn(t("닫기", "Close"), kind = Kind.QUIET, onClick = close)
                else -> {}
            }
        })
}
