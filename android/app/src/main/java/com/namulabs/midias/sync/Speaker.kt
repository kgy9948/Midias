// 이 기기의 스피커 하나: 시간줄(Ring)을 '모두가 같은 순간에 들리도록' 내보냄 · 이 폰의 소리 받아 오기
package com.namulabs.midias.sync

import android.annotation.SuppressLint
import android.media.*
import android.media.projection.MediaProjection
import android.os.Build
import androidx.annotation.RequiresApi
import com.namulabs.midias.Log
import com.namulabs.midias.core.Mono
import kotlin.concurrent.thread
import kotlin.math.abs
import kotlin.math.sin
import kotlin.math.PI

/** 1.5 → 7 kHz 로 60 ms 동안 올라가는 소리 (자동 보정용, PC Speaker.cs 와 같은 식) */
object Chirp {
    const val LEN = 2880; private const val F0 = 1500.0; private const val F1 = 7000.0
    fun at(p: Double): Double { if (p < 0 || p >= LEN) return 0.0; val t = p / 48000; val len = LEN / 48000.0; return sin(2 * PI * (F0 * t + (F1 - F0) * t * t / (2 * len))) * sin(PI * p / LEN) }
    /** 귀로 견주는 딸깍 소리 */
    fun click(p: Double) = if (p < 0 || p >= 288) 0.0 else 1.6 * sin(2 * PI * 2500 * p / 48000) * kotlin.math.exp(-p / 60)
}

class Speaker(private val ring: Ring, private val toHost: (Double) -> Double, private val ready: () -> Boolean, @Volatile var t0: Double) {
    @Volatile var offsetMs = 0.0; @Volatile var volume = 100; @Volatile var master = 100; @Volatile var mute = false; @Volatile var focusMute = false
    private val sl = Slave(); private val chirps = ArrayList<Pair<Double, Boolean>>(); @Volatile private var quiet = 0L; @Volatile var markK = -1; private var hx = 0f; private var he = 0f; private var smooth = 0.0; private var sn = 0; @Volatile private var stop = false; private var th: Thread? = null
    val errMs get() = sl.errMs; val jumps get() = sl.jumps; val peak get() = sl.peak
    @Volatile var latencyMs = 0.0; private set
    @Volatile var driftPpm = 0.0; private set
    @Volatile var error: String? = null; private set
    /** 지금 소리 내는 장치 "종류|이름". 블루투스는 이름까지 */
    @Volatile var out = "speaker|"; private set

    fun start() { th = thread(name = "mn-out", isDaemon = true) { android.os.Process.setThreadPriority(android.os.Process.THREAD_PRIORITY_URGENT_AUDIO); while (!stop) { try { session(); error = null } catch (e: Exception) { error = "audio"; Log.err("소리 장치", e); Thread.sleep(700) } } } }
    fun close() { stop = true; th?.join(1200) }
    private fun session() {
        val fmt = AudioFormat.Builder().setSampleRate(48000).setEncoding(AudioFormat.ENCODING_PCM_FLOAT).setChannelMask(AudioFormat.CHANNEL_OUT_STEREO).build(); val min = AudioTrack.getMinBufferSize(48000, AudioFormat.CHANNEL_OUT_STEREO, AudioFormat.ENCODING_PCM_FLOAT)
        val tr = AudioTrack.Builder().setAudioFormat(fmt).setBufferSizeInBytes(maxOf(min * 2, 48000 / 1000 * 80 * 8)).setTransferMode(AudioTrack.MODE_STREAM)
            .setAudioAttributes(AudioAttributes.Builder().setUsage(AudioAttributes.USAGE_MEDIA).setContentType(AudioAttributes.CONTENT_TYPE_MUSIC).apply { if (Build.VERSION.SDK_INT >= 29) setAllowedCapturePolicy(AudioAttributes.ALLOW_CAPTURE_BY_NONE) }.build()).build()
        try {
            tr.play(); val n = 480; val buf = FloatArray(n * 2); var written = 0L; val fit = LineFit(1e9 / 48000, 48000 * 10.0, 0.002, 5e6, 200); val ts = AudioTimestamp(); var nextTs = 0L; var lastPos = -1L; val began = Mono.now; var outAt = 0L
            while (!stop) {
                val now = Mono.now
                if (now >= nextTs) { val ok = tr.getTimestamp(ts) && ts.framePosition > 0 && ts.framePosition != lastPos; if (ok) { lastPos = ts.framePosition; fit.add(ts.framePosition.toDouble(), ts.nanoTime.toDouble()) }; if (now - outAt > 1_000_000_000L) { outAt = now; tr.routedDevice?.let { out = outName(it) } }; nextTs = now + if (fit.count < 8) 20_000_000L else 100_000_000L }
                if (fit.count >= 5) { val dac = fit.at(written.toDouble()); latencyMs = (dac - now) / 1e6; driftPpm = (fit.slope / (1e9 / 48000) - 1) * 1e6; fill(buf, n, dac) }
                // 출력 시각을 알려 주지 않는 기기: 버퍼에 쌓인 양으로 어림 (덜 정확함)
                else if (now - began > 2_500_000_000L) { val head = tr.playbackHeadPosition.toLong() and 0xffffffffL; fill(buf, n, now + (written - head) * 1e9 / 48000 + 40e6) }
                else buf.fill(0f)
                var o = 0; while (o < buf.size && !stop) { val w = tr.write(buf, o, buf.size - o, AudioTrack.WRITE_BLOCKING); if (w < 0) error("write $w"); if (w == 0) Thread.sleep(2); o += w }; written += n
            }
        } finally { runCatching { tr.pause(); tr.flush() }; tr.release() }
    }
    private fun outName(d: AudioDeviceInfo) = when (d.type) {
        AudioDeviceInfo.TYPE_BLUETOOTH_A2DP, AudioDeviceInfo.TYPE_BLUETOOTH_SCO, 26, 27, 30 -> "bt|" + d.productName; AudioDeviceInfo.TYPE_WIRED_HEADSET, AudioDeviceInfo.TYPE_WIRED_HEADPHONES -> "head|"
        AudioDeviceInfo.TYPE_USB_DEVICE, AudioDeviceInfo.TYPE_USB_HEADSET -> "usb|" + d.productName; AudioDeviceInfo.TYPE_HDMI -> "hdmi|"; else -> "speaker|"
    }
    private fun fill(b: FloatArray, n: Int, dac: Double) {
        if (!ready()) { b.fill(0f); sl.reset(); return }
        var host = toHost(dac) + offsetMs * 1e6; val g = if (mute || focusMute || Mono.now < quiet) 0.0 else volume / 100.0 * master / 100.0; sl.gain = (g * g).toFloat(); sl.read(ring, b, 0, n, (host - t0) * 48e-6, 1.0)
        // 재는 소리는 장치 시각의 떨림을 따라 흔들리지 않게 매끄럽게 이어 감
        val run = smooth + sn * (1e9 / 48000); smooth = if (abs(host - run) > 1e6) host else run + (host - run) * 0.08; sn = n; host = smooth; val mk = markK; if (mk in 0 until Mark.KINDS) mark(b, n, host * 48e-6, Mark.of(mk))
        synchronized(chirps) { val it = chirps.iterator(); while (it.hasNext()) { val c = it.next(); val p0 = (host - c.first) * 48e-6; if (p0 > Chirp.LEN) { it.remove(); continue }; if (p0 + n < 0) continue; for (i in 0 until n) { val v = ((if (c.second) Chirp.click(p0 + i) else Chirp.at(p0 + i)) * 0.3).toFloat(); b[i * 2] += v; b[i * 2 + 1] += v } } }
    }
    private fun mark(b: FloatArray, n: Int, pos0: Double, m: FloatArray) {
        val pos = pos0 - kotlin.math.floor(pos0 / Mark.LEN) * Mark.LEN
        for (i in 0 until n) { var d = b[i * 2] - hx; hx = b[i * 2]; d *= d; he += (d - he) * (if (d > he) 0.004f else 0.0008f); val p = pos + i; val k = p.toInt(); val f = (p - k).toFloat(); val v = (m[k % Mark.LEN] * (1 - f) + m[(k + 1) % Mark.LEN] * f) * Mark.LEVEL * kotlin.math.sqrt(he); b[i * 2] += v; b[i * 2 + 1] += v }
    }
    fun addChirp(at: Double, click: Boolean = false) { synchronized(chirps) { if (chirps.size > 64) return; chirps += at to click }; calib(true) }
    /** 재는 동안 음악을 조용히. 끝났다는 말이 안 와도 60초 뒤에는 돌아옴 */
    fun calib(on: Boolean) { if (on) quiet = Mono.now + 60_000_000_000L else { quiet = 0; synchronized(chirps) { chirps.clear() } } }
}

/** 이 폰에서 나는 소리 받기 (Android 10+). 앱이 막아 두었으면 무음만 옴 */
@RequiresApi(29)
class PhoneCapture(private val mp: MediaProjection, private val got: (FloatArray, Int, Double) -> Unit) {
    @Volatile private var stop = false; @Volatile var error: String? = null; @Volatile var peak = 0f; private val th = thread(name = "mn-cap", isDaemon = true) { android.os.Process.setThreadPriority(android.os.Process.THREAD_PRIORITY_URGENT_AUDIO); try { run() } catch (e: Exception) { error = "capture"; Log.err("소리 받기", e) } }
    @SuppressLint("MissingPermission")
    private fun run() {
        val fmt = AudioFormat.Builder().setSampleRate(48000).setEncoding(AudioFormat.ENCODING_PCM_FLOAT).setChannelMask(AudioFormat.CHANNEL_IN_STEREO).build()
        val cfg = AudioPlaybackCaptureConfiguration.Builder(mp).addMatchingUsage(AudioAttributes.USAGE_MEDIA).addMatchingUsage(AudioAttributes.USAGE_GAME).addMatchingUsage(AudioAttributes.USAGE_UNKNOWN).build()
        val r = AudioRecord.Builder().setAudioFormat(fmt).setBufferSizeInBytes(48000 / 1000 * 200 * 8).setAudioPlaybackCaptureConfig(cfg).build()
        try {
            r.startRecording(); val n = 480; val b = FloatArray(n * 2); var total = 0L; val ts = AudioTimestamp()
            while (!stop) {
                val k = r.read(b, 0, b.size, AudioRecord.READ_BLOCKING); if (k < 0) error("read $k"); if (k == 0) continue; val fr = k / 2; val now = Mono.now
                val t = if (r.getTimestamp(ts, AudioTimestamp.TIMEBASE_MONOTONIC) == AudioRecord.SUCCESS) ts.nanoTime + (total - ts.framePosition) * 1e9 / 48000 else now - fr * 1e9 / 48000; total += fr
                var p = 0f; for (i in 0 until k) { val a = abs(b[i]); if (a > p) p = a }; peak = p; got(b, fr, if (abs(t - now) > 1e9) now - fr * 1e9 / 48000 else t)
            }
        } finally { runCatching { r.stop() }; r.release() }
    }
    fun close() { stop = true; th.join(800) }
}
