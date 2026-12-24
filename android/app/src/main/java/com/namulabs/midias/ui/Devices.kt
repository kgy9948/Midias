// 기기: 새 기기 연결(QR · 코드 · 주소) · 연결한 기기의 허용 범위
package com.namulabs.midias.ui

import android.Manifest
import android.content.pm.PackageManager
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.contract.ActivityResultContracts
import androidx.camera.core.CameraSelector
import androidx.camera.core.ImageAnalysis
import androidx.camera.core.Preview
import androidx.camera.lifecycle.ProcessCameraProvider
import androidx.camera.view.PreviewView
import androidx.compose.foundation.Canvas
import androidx.compose.foundation.background
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.outlined.*
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.geometry.Size
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.input.KeyboardType
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.compose.ui.viewinterop.AndroidView
import androidx.compose.ui.window.Dialog
import androidx.lifecycle.LifecycleOwner
import androidx.lifecycle.compose.LocalLifecycleOwner
import com.google.zxing.BarcodeFormat
import com.google.zxing.BinaryBitmap
import com.google.zxing.DecodeHintType
import com.google.zxing.MultiFormatReader
import com.google.zxing.PlanarYUVLuminanceSource
import com.google.zxing.common.HybridBinarizer
import com.namulabs.midias.*
import com.namulabs.theme.*
import androidx.compose.ui.platform.LocalView
import kotlinx.coroutines.delay
import kotlinx.coroutines.launch
import java.util.concurrent.ExecutorService
import java.util.concurrent.Executors

@Composable
fun DevicesScreen() {
    val l = LocalLook.current; Hub.rev; val node = Hub.node; var scan by remember { mutableStateOf(false) }; var code by remember { mutableStateOf<Pair<String, String>?>(null) }; var gone by remember { mutableStateOf<Dev?>(null) }; val ds = Hub.devs().filter { !it.me }
    // 코드를 보여 주는 동안: 화면을 켜 두고, 받는 시간을 늘리고, 막힌 시간을 셈
    val open = node.pairingOpen; var wait by remember { mutableIntStateOf(0) }; val view = LocalView.current; DisposableEffect(open) { view.keepScreenOn = open; onDispose { view.keepScreenOn = false } }
    LaunchedEffect(open) { while (open && node.pairingOpen) { if (MainActivity.visible) node.keepPairing(); wait = node.pairLock; delay(500) } ; if (open) Ui.tick++ }
    NowPage(t("기기", "Devices"), if (ds.isEmpty()) t("아직 연결한 기기가 없습니다.", "No device is paired yet.") else t("연결한 기기 ${ds.size}대 가운데 ${ds.count { it.online }}대가 켜져 있습니다.", "${ds.count { it.online }} of ${ds.size} paired devices online.")) {
        NowSection(t("새 기기 연결", "Connect a new device"), t("한 번만 연결하면 다음부터는 저절로 이어집니다. 두 기기가 같은 Wi-Fi 나 VPN 에 있어야 합니다.", "Pair once and it reconnects by itself. Both devices must be on the same Wi-Fi or VPN.")) {
            FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp), verticalArrangement = Arrangement.spacedBy(8.dp)) { NowBtn(t("상대 화면의 QR 찍기", "Scan the other screen's QR"), kind = Kind.FILL, icon = Icons.Outlined.QrCodeScanner) { scan = true }; NowBtn(t("주소와 코드로", "Address and code")) { code = "" to t("다른 기기", "Other device") }; if (!node.pairingOpen) NowBtn(t("이 기기의 QR 보여 주기", "Show this device's QR"), icon = Icons.Outlined.QrCode2) { node.openPairing() } }
            node.nearby.forEach { f -> Row(verticalAlignment = Alignment.CenterVertically) { Icon(Ui.icon(f.kind), null, tint = l.sub); Spacer(Modifier.width(12.dp)); Column(Modifier.weight(1f)) { Text(f.name, color = l.text, maxLines = 1, overflow = TextOverflow.Ellipsis); Small(t("가까이에서 찾음", "Found nearby")) }; NowBtn(t("연결", "Connect")) { code = f.addr to f.name } } }
            if (node.nearby.isEmpty() && ds.isEmpty()) Small(t("PC 나 다른 폰에서 Midias 의 '기기' 화면을 열면 여기에 보입니다.", "Open the Devices page of Midias on a PC or another phone and it shows up here."))
            node.pairUri?.let { u -> HorizontalDivider(color = l.line); FlowRow(horizontalArrangement = Arrangement.spacedBy(18.dp), verticalArrangement = Arrangement.spacedBy(12.dp)) { Qr(u, 190.dp); Column(Modifier.widthIn(max = 300.dp), Arrangement.spacedBy(6.dp)) { Small(t("다른 기기에서 이 QR 을 찍거나 아래 코드를 넣어 주세요.", "Scan this on the other device, or type the code below.")); Text(node.pairCode?.let { it.take(3) + " " + it.drop(3) } ?: "", color = if (wait > 0) l.sub else l.text, fontSize = 30.sp, fontWeight = FontWeight.Bold); if (wait > 0) Text(t("틀린 코드가 다섯 번 들어와 막아 두었습니다. ${Hub.wait(wait)} 뒤부터 이 코드를 받습니다. QR 은 지금도 됩니다.", "Paused after five wrong codes. This code works again in ${Hub.wait(wait)}. The QR code works now."), color = l.danger, fontSize = 13.sp) else Small(t("코드는 이 화면을 보는 동안 그대로이고, 기기를 연결하면 바뀝니다.", "The code stays the same while you look at it and changes once a device is paired.")); Small(t("이 기기 주소  ", "Address  ") + (node.myAddrs().firstOrNull() ?: t("네트워크 없음", "no network"))); Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) { NowBtn(t("새 코드", "New code")) { node.newCode() }; NowBtn(t("그만 보여 주기", "Hide"), kind = Kind.QUIET) { node.closePairing() } } } } }
            if (node.port == 0) Text(t("네트워크 포트를 열지 못했습니다. 앱을 껐다 켜 주세요.", "Couldn't open a network port. Restart the app."), color = l.danger)
        }
        ds.forEach { d -> key(d.id) { Paired(d) { gone = d } } }
    }
    if (scan) QrDialog({ scan = false }) { u -> scan = false; Ui.link = u }; code?.let { CodeDialog(it.first, it.second) { code = null } }
    gone?.let { d -> AlertDialog({ gone = null }, title = { Text(t("${d.name}와의 연결을 지울까요?", "Forget ${d.name}?"), fontSize = 20.sp) }, text = { Text(t("서로의 음악을 볼 수 없게 됩니다. 다시 쓰려면 새로 연결해야 합니다.", "Neither device will see the other's music. You'd have to pair again.")) }, confirmButton = { NowBtn(t("지우기", "Forget"), kind = Kind.DANGER) { node.forget(d.id); gone = null } }, dismissButton = { NowBtn(t("취소", "Cancel"), kind = Kind.QUIET) { gone = null } }) }
}
@Composable
private fun Paired(d: Dev, forget: () -> Unit) {
    val p = d.peer!!; var a by remember { mutableStateOf(p.mayControl) }; var b by remember { mutableStateOf(p.mayOpen) }
    NowSection(d.name, Ui.kind(d.kind) + " · " + if (d.online) t("연결됨", "connected") else offline(d)) {
        NowToggle(t("이 기기의 음악을 조작할 수 있게", "May control this device's music"), null, a) { a = it; p.mayControl = it; Hub.node.save() }; NowToggle(t("여기에서 곡을 열 수 있게", "May open songs here"), t("이어 듣기와 MusiConnect", "Continue here and MusiConnect"), b) { b = it; p.mayOpen = it; Hub.node.save() }
        Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) { if (!d.online) NowBtn(t("다시 연결해 보기", "Try to reconnect")) { Hub.node.retry(d.id) }; NowBtn(t("연결 지우기", "Forget"), kind = Kind.QUIET, onClick = forget) }
    }
}

@Composable
private fun CodeDialog(addr0: String, name: String, close: () -> Unit) {
    var a by remember { mutableStateOf(addr0) }; var c by remember { mutableStateOf("") }; var err by remember { mutableStateOf<String?>(null) }; var busy by remember { mutableStateOf(false) }; val sc = rememberCoroutineScope()
    AlertDialog(close, title = { Text(t("$name 연결", "Connect: $name"), fontSize = 20.sp) }, text = { Column(verticalArrangement = Arrangement.spacedBy(10.dp)) { Text(t("상대 기기의 '기기' 화면에 보이는 6자리 코드를 넣어 주세요.", "Enter the 6-digit code shown on the other device's Devices page.")); if (addr0 == "") NowField(a, { a = it }, Modifier.fillMaxWidth(), singleLine = true, label = { Text(t("주소 (예: 192.168.0.10)", "Address (e.g. 192.168.0.10)")) }); NowField(c, { c = it.filter(Char::isDigit).take(6) }, Modifier.fillMaxWidth(), singleLine = true, keyboardOptions = KeyboardOptions(keyboardType = KeyboardType.Number), label = { Text(t("코드", "Code")) }); err?.let { Text(it, color = LocalLook.current.danger) } } },
        confirmButton = { NowBtn(if (busy) t("연결하는 중…", "Connecting…") else t("연결", "Connect"), kind = Kind.FILL, enabled = !busy && c.length == 6 && a.isNotBlank()) { busy = true; err = null; sc.launch { val e = net { Hub.node.pairByCode(a, c) }; busy = false; if (e == null) close() else { err = e; c = "" } } } }, dismissButton = { NowBtn(t("취소", "Cancel"), kind = Kind.QUIET, onClick = close) })
}

@Composable
fun Qr(text: String, size: Dp = 220.dp) { val m = remember(text) { NowQr.make(text) }; Canvas(Modifier.size(size).clip(LocalLook.current.btn).background(Color.White).semantics { contentDescription = "QR" }) { m?.let { q -> val n = q.size + 8; val c = this.size.width / n; for (y in q.indices) for (x in q.indices) if (q[y][x]) drawRect(Color.Black, Offset((x + 4) * c, (y + 4) * c), Size(c + .6f, c + .6f)) } } }

/** 카메라로 midias:// QR 읽기 */
@Composable
fun QrDialog(close: () -> Unit, found: (String) -> Unit) {
    val ctx = LocalContext.current; val own = LocalLifecycleOwner.current; var ok by remember { mutableStateOf(ctx.checkSelfPermission(Manifest.permission.CAMERA) == PackageManager.PERMISSION_GRANTED) }; var asked by remember { mutableStateOf(false) }; var bad by remember { mutableStateOf(false) }
    val ask = rememberLauncherForActivityResult(ActivityResultContracts.RequestPermission()) { ok = it; asked = true }; LaunchedEffect(Unit) { if (!ok) ask.launch(Manifest.permission.CAMERA) }
    Dialog(close) {
        val l = LocalLook.current
        Column(Modifier.clip(l.card).background(l.surface).padding(18.dp), Arrangement.spacedBy(12.dp)) {
            Text(t("QR 비추기", "Point at the QR"), color = l.text, fontSize = 20.sp, fontWeight = FontWeight.Bold)
            if (ok) {
                val ex = remember { Executors.newSingleThreadExecutor() }; val prov = remember { arrayOfNulls<ProcessCameraProvider>(1) }; DisposableEffect(Unit) { onDispose { prov[0]?.unbindAll(); ex.shutdown() } }
                AndroidView({ c -> PreviewView(c).also { v -> v.implementationMode = PreviewView.ImplementationMode.COMPATIBLE; camera(v, own, ex, { prov[0] = it }, found, { bad = true }) { Hub.say(t("카메라를 열지 못했습니다. 코드로 연결해 주세요.", "Couldn't open the camera. Use the code instead.")); close() } } }, Modifier.fillMaxWidth().aspectRatio(1f).clip(l.btn))
                Small(if (bad) t("Midias 의 QR 이 아닙니다.", "That isn't a Midias QR.") else t("상대 기기의 '기기' 화면에 있는 QR 입니다.", "It's on the Devices page of the other device."))
            } else if (asked) Text(t("카메라를 쓸 수 없습니다. '주소와 코드로' 를 쓰거나 Android 설정에서 카메라를 허용해 주세요.", "The camera isn't allowed. Use “Address and code”, or allow the camera in Android settings."), color = l.text)
            NowBtn(t("닫기", "Close"), Modifier.align(Alignment.End), Kind.QUIET, onClick = close)
        }
    }
}
private fun camera(v: PreviewView, own: LifecycleOwner, ex: ExecutorService, keep: (ProcessCameraProvider) -> Unit, found: (String) -> Unit, bad: () -> Unit, fail: () -> Unit) {
    val f = ProcessCameraProvider.getInstance(v.context)
    f.addListener({ runCatching {
        val p = f.get(); keep(p); val pv = Preview.Builder().build().also { it.surfaceProvider = v.surfaceProvider }; val rd = MultiFormatReader().apply { setHints(mapOf(DecodeHintType.POSSIBLE_FORMATS to listOf(BarcodeFormat.QR_CODE), DecodeHintType.TRY_HARDER to true)) }; var done = false
        @Suppress("DEPRECATION") val an = ImageAnalysis.Builder().setTargetResolution(android.util.Size(1280, 720)).build()
        an.setAnalyzer(ex) { im -> im.use { if (!done) {
            val pl = it.planes[0]; val b = ByteArray(pl.buffer.remaining()); pl.buffer.get(b); val s = runCatching { rd.decodeWithState(BinaryBitmap(HybridBinarizer(PlanarYUVLuminanceSource(b, pl.rowStride, b.size / pl.rowStride, 0, 0, it.width, minOf(it.height, b.size / pl.rowStride), false)))).text }.getOrNull(); rd.reset()
            if (s != null) { if (s.startsWith("midias://", true)) { done = true; v.post { found(s) } } else v.post(bad) }
        } } }
        p.unbindAll(); p.bindToLifecycle(own, if (p.hasCamera(CameraSelector.DEFAULT_BACK_CAMERA)) CameraSelector.DEFAULT_BACK_CAMERA else CameraSelector.DEFAULT_FRONT_CAMERA, pv, an)
    }.onFailure { Log.err("카메라", it); fail() } }, v.context.mainExecutor)
}
