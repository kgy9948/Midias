// 완벽한 싱크 (실험실): 이 폰의 마이크로 다른 기기들의 소리가 언제 들리는지 잼 (PC src/Sync/Perfect.cs 와 같은 계산)
//  녹음은 메모리에서만 쓰고 바로 버림. 주인에게는 잰 숫자만 보냄
package com.namulabs.midias.sync

import android.annotation.SuppressLint
import android.media.*
import com.namulabs.midias.Log
import com.namulabs.midias.core.Mono
import kotlin.concurrent.thread
import kotlin.math.*

object Fft {
    fun run(re: DoubleArray, im: DoubleArray, inv: Boolean) {
        val n = re.size; var j = 0; for (i in 1 until n) { var b = n shr 1; while (j and b != 0) { j = j xor b; b = b shr 1 }; j = j xor b; if (i < j) { var t = re[i]; re[i] = re[j]; re[j] = t; t = im[i]; im[i] = im[j]; im[j] = t } }
        var len = 2
        while (len <= n) {
            val h = len / 2; val a = (if (inv) 2 else -2) * PI / len; val wr = DoubleArray(h) { cos(a * it) }; val wi = DoubleArray(h) { sin(a * it) }
            var i = 0; while (i < n) { for (k in 0 until h) { val p = i + k; val q = p + h; val xr = re[q] * wr[k] - im[q] * wi[k]; val xi = re[q] * wi[k] + im[q] * wr[k]; re[q] = re[p] - xr; im[q] = im[p] - xi; re[p] += xr; im[p] += xi }; i += len }
            len = len shl 1
        }
        if (inv) for (i in 0 until n) { re[i] /= n.toDouble(); im[i] /= n.toDouble() }
    }
}

/** 음악에 아주 작게 섞는, 기기마다 다른 되풀이 소리 */
object Mark {
    const val LEN = 32768; const val KINDS = 16; const val LEVEL = 0.05f; private const val LO = 1707; private const val HI = 6144; private val s = arrayOfNulls<FloatArray>(KINDS); private val ph = arrayOfNulls<DoubleArray>(KINDS)
    private fun phase(k: Int): DoubleArray = ph[k] ?: run { var x = (2463534242L + k * 7919L).toInt(); DoubleArray(HI - LO) { x = x xor (x shl 13); x = x xor (x ushr 17); x = x xor (x shl 5); 2 * PI * (x ushr 8) / 16777216.0 }.also { ph[k] = it } }
    @Synchronized fun of(k: Int): FloatArray = s[k] ?: run { val p = phase(k); val re = DoubleArray(LEN); val im = DoubleArray(LEN); for (i in LO until HI) { re[i] = cos(p[i - LO]); im[i] = sin(p[i - LO]) }; Fft.run(re, im, true); var e = 0.0; for (v in re) e += v * v; val g = 1 / sqrt(e / LEN); FloatArray(LEN) { (re[it] * g).toFloat() }.also { s[k] = it } }
    /** 겹쳐 더한 녹음 한 바퀴에서 k 번 소리가 몇 샘플 늦게 왔는지 · 또렷함 */
    fun find(folded: DoubleArray, k: Int): DoubleArray {
        val re = folded.copyOf(); val im = DoubleArray(LEN); Fft.run(re, im, false); val p = synchronized(this) { phase(k) }; val cum = DoubleArray(LEN / 2 + 1); for (i in 0 until LEN / 2) cum[i + 1] = cum[i] + re[i] * re[i] + im[i] * im[i]
        val ar = DoubleArray(LEN); val ai = DoubleArray(LEN); for (i in LO until HI) { val w = 1 / sqrt((cum[i + 33] - cum[i - 32]) / 65 + 1e-30); val c = cos(p[i - LO]); val s = sin(p[i - LO]); ar[i] = (re[i] * c + im[i] * s) * w; ai[i] = (im[i] * c - re[i] * s) * w }
        Fft.run(ar, ai, true); val m = DoubleArray(LEN); var sum = 0.0; var bi = 0; for (i in 0 until LEN) { m[i] = sqrt(ar[i] * ar[i] + ai[i] * ai[i]); sum += m[i] * m[i]; if (m[i] > m[bi]) bi = i }
        val rms = sqrt(sum / LEN); val q = m[bi] / maxOf(1e-30, rms); fun at(i: Int) = m[(i % LEN + LEN) % LEN]
        val lim = maxOf(m[bi] * 0.5, rms * 5); for (i in bi - 576 until bi) if (at(i) > lim && at(i) >= at(i - 1) && at(i) >= at(i + 1)) { bi = i; break }
        val a = at(bi - 1); val b = at(bi); val d = at(bi + 1); val den = a - 2 * b + d; var r = bi + if (abs(den) > 1e-12) 0.5 * (a - d) / den else 0.0; r = (r % LEN + LEN) % LEN; return doubleArrayOf(if (r >= LEN - 4800) r - LEN else r, q)
    }
}

/** 마이크 소리를 주인 시계의 되풀이 자리에 겹쳐 더함 */
class Folder {
    val data = DoubleArray(Mark.LEN); private var last = 0f; private var lastPos = Double.NaN; var from = Double.NaN; var secs = 0.0
    fun clear() { data.fill(0.0); from = Double.NaN; secs = 0.0; lastPos = Double.NaN }
    fun add(x: FloatArray, n: Int, pos: Double, step: Double) {
        if (from.isNaN()) from = pos; if (lastPos.isNaN() || abs(pos - lastPos - step) > 48) { lastPos = pos - step; last = x[0] }
        for (i in 0 until n) { val p = pos + i * step; val v = x[i]; var g = floor(lastPos).toLong() + 1; while (g <= p) { val f = (g - lastPos) / (p - lastPos); data[Math.floorMod(g, Mark.LEN.toLong()).toInt()] += last + (v - last) * f; g++ }; lastPos = p; last = v }
        secs += n * step / 48000
    }
}

object Ear {
    /** 녹음 전체에 직선 하나: 샘플 번호 → 시각 */
    fun line(x: List<Double>, y: List<Double>): DoubleArray {
        var a = 0.0; var k = 1e9 / 48000
        for (round in 0..1) { val ok = x.indices.filter { round == 0 || abs(y[it] - a - k * x[it]) < 3e6 }; if (ok.size < 10) break; val sx = ok.sumOf { x[it] } / ok.size; val sy = ok.sumOf { y[it] - y[0] } / ok.size; var xx = 0.0; var xy = 0.0; for (i in ok) { xx += (x[i] - sx) * (x[i] - sx); xy += (x[i] - sx) * (y[i] - y[0] - sy) }; k = xy / xx; a = y[0] + sy - k * sx }
        return doubleArrayOf(a, k)
    }
    fun measure(mono: FloatArray, timeOf: (Double) -> Double, at: Double, gap: Double, n: Int): List<DoubleArray> {
        val t0 = timeOf(0.0); val per = (timeOf(48000.0) - t0) / 48000; val win = minOf(43200.0, (gap - 1.2e8) * 48e-6).toInt()
        return (0 until n).map { k -> val c = (at + k * gap - t0) / per; val r = find(mono, (c - 4800).toInt(), (c + win - Chirp.LEN).toInt()); if (r == null) doubleArrayOf(0.0, 0.0, 0.0) else doubleArrayOf((timeOf(r[0]) - (at + k * gap)) / 1e6, r[1], r[2]) }
    }
    private val POWER by lazy { (0 until Chirp.LEN).sumOf { val v = Chirp.at(it.toDouble()); v * v } }
    /** 녹음에서 처프를 찾음 (PC Chirp.Find 와 같음). FFT 로 견줌. [자리, 또렷함, 들린 크기(낸 소리 그대로면 1)] */
    fun find(mono: FloatArray, from0: Int, to0: Int): DoubleArray? {
        val from = maxOf(0, from0); val to = minOf(mono.size - Chirp.LEN, to0); if (to <= from) return null; val cnt = to - from; var n = 1; while (n < cnt + 2 * Chirp.LEN) n = n shl 1
        val re = DoubleArray(n); val im = DoubleArray(n); for (i in 0 until cnt + Chirp.LEN) re[i] = mono[from + i].toDouble(); for (i in 0 until Chirp.LEN) im[i] = 0.0
        val wr = DoubleArray(n); val wi = DoubleArray(n); for (i in 0 until Chirp.LEN) wr[i] = Chirp.at(i.toDouble()); Fft.run(re, im, false); Fft.run(wr, wi, false)
        for (i in 0 until n) { val a = re[i] * wr[i] + im[i] * wi[i]; val b = im[i] * wr[i] - re[i] * wi[i]; re[i] = a; im[i] = b }; Fft.run(re, im, true); val c = DoubleArray(cnt) { abs(re[it]) }
        var bi = 0; for (k in 0 until cnt) if (c[k] > c[bi]) bi = k; val best = c[bi]
        for (k in maxOf(1, bi - 576) until bi) if (c[k] > best * 0.55 && c[k] >= c[k - 1] && c[k] >= c[k + 1]) { var m = k; for (j in k until minOf(k + 24, cnt)) if (c[j] > c[m]) m = j; bi = m; break }
        var sum = 0.0; var m = 0; for (k in 0 until cnt) if (abs(k - bi) > 1500) { sum += c[k] * c[k]; m++ }; val q = if (m > 0) best / maxOf(1e-9, sqrt(sum / m) * 4) else 0.0; var f = 0.0
        if (bi > 0 && bi < cnt - 1) { val den = c[bi - 1] - 2 * c[bi] + c[bi + 1]; if (abs(den) > 1e-12) f = 0.5 * (c[bi - 1] - c[bi + 1]) / den }; return doubleArrayOf(from + bi + f, q, best / POWER)
    }
    /** at + k*gap 에 냈다는 소리들이 몇 ms 뒤에 들렸는지. 이 스레드에서 끝날 때까지 기다림 */
    fun listen(at: Double, gap: Double, n: Int, toHost: (Double) -> Double): List<DoubleArray> {
        while (toHost(Mono.now.toDouble()) < at - 5e8) Thread.sleep(20); val secs = (gap * n / 1e9 + 2.5).coerceAtMost(90.0); val rec = FloatArray((secs * 48000).toInt()); var len = 0; val xs = ArrayList<Double>(); val ys = ArrayList<Double>()
        val mic = MicIn { b, k, t -> synchronized(xs) { if (len + k <= rec.size) { xs += len.toDouble(); ys += t; b.copyInto(rec, len, 0, k); len += k } } }
        try { while (toHost(Mono.now.toDouble()) < at + gap * n + 4e8 && mic.error == null) Thread.sleep(50) } finally { mic.close() }
        if (mic.error != null || len < 48000) error("mic"); val ln = line(xs, ys); return measure(rec.copyOf(len), { toHost(ln[0] + it * ln[1]) }, at, gap, n)
    }
}

/** 마이크: 소리를 손보지 않는 입력으로, 첫 샘플의 시각과 함께 */
class MicIn(private val got: (FloatArray, Int, Double) -> Unit) {
    @Volatile private var stop = false; @Volatile var error: String? = null
    private val th = thread(name = "mn-mic", isDaemon = true) { android.os.Process.setThreadPriority(android.os.Process.THREAD_PRIORITY_URGENT_AUDIO); try { run() } catch (e: Exception) { error = "mic"; Log.err("마이크", e) } }
    @SuppressLint("MissingPermission")
    private fun run() {
        val fmt = AudioFormat.Builder().setSampleRate(48000).setEncoding(AudioFormat.ENCODING_PCM_FLOAT).setChannelMask(AudioFormat.CHANNEL_IN_MONO).build(); val min = AudioRecord.getMinBufferSize(48000, AudioFormat.CHANNEL_IN_MONO, AudioFormat.ENCODING_PCM_FLOAT)
        val r = AudioRecord.Builder().setAudioSource(MediaRecorder.AudioSource.VOICE_RECOGNITION).setAudioFormat(fmt).setBufferSizeInBytes(maxOf(min * 2, 48 * 200 * 4)).build()
        try {
            check(r.state == AudioRecord.STATE_INITIALIZED); r.startRecording(); check(r.recordingState == AudioRecord.RECORDSTATE_RECORDING); val b = FloatArray(480); var total = 0L; val ts = AudioTimestamp()
            while (!stop) { val k = r.read(b, 0, b.size, AudioRecord.READ_BLOCKING); if (k < 0) error("read $k"); if (k == 0) continue; val now = Mono.now; val t = if (r.getTimestamp(ts, AudioTimestamp.TIMEBASE_MONOTONIC) == AudioRecord.SUCCESS) ts.nanoTime + (total - ts.framePosition) * 1e9 / 48000 else now - k * 1e9 / 48000; total += k; got(b, k, if (abs(t - now) > 1e9) now - k * 1e9 / 48000 else t) }
        } finally { runCatching { r.stop() }; r.release() }
    }
    fun close() { stop = true; if (Thread.currentThread() !== th) th.join(800) }
}

/** 듣는 동안 마이크로 계속 다시 재기: 16초마다 [[번호, ms, 또렷함], …] */
class Watch(private val ks: IntArray, private val toHost: (Double) -> Double, private val failed: () -> Unit, private val report: (Double, List<DoubleArray>) -> Unit) {
    private val fit = LineFit(1e9 / 48000, 48000 * 12.0, 0.002, 2e7, 1400); private val f = Folder(); private var n = 0L; private var skip = 5.0; @Volatile private var stop = false; @Volatile private var busy = false; private val mic = MicIn(::take)
    init { thread(isDaemon = true, name = "mn-watch") { while (!stop) { Thread.sleep(500); if (mic.error != null && !stop) { stop = true; failed() } } } }
    private fun take(b: FloatArray, k: Int, t: Double) {
        if (stop) return; fit.add(n.toDouble(), t); val a = toHost(fit.at(n.toDouble())) * 48e-6; val e = toHost(fit.at((n + k).toDouble())) * 48e-6; n += k; skip -= k / 48000.0; if (skip > 0) return; f.add(b, k, a, (e - a) / k); if (f.secs < 16 || busy) return
        val d = f.data.copyOf(); val from = f.from / 48e-6; f.clear(); busy = true; thread(isDaemon = true) { try { val r = ks.map { x -> val p = Mark.find(d, x); doubleArrayOf(x.toDouble(), p[0] / 48, p[1]) }; if (!stop) report(from, r) } catch (e: Exception) { Log.err("듣는 동안 재기", e) } finally { busy = false } }
    }
    fun close() { stop = true; mic.close() }
}
