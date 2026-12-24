// 시간줄(Ring)과 시각에 맞춰 읽기(Slave) · 캡처 맞추기 (PC src/Sync/Dsp.cs 와 같은 계산)
package com.namulabs.midias.sync

import java.util.concurrent.atomic.AtomicLongArray
import kotlin.math.*

class Ring(bits: Int = 18) {
    private val n = 1 shl bits; private val d = FloatArray(n * 2); private val mask = (n - 1).toLong()
    private val bm: Int; private val tag: AtomicLongArray
    init { var b = 1; while (b * 2 <= n / BLOCK) b *= 2; bm = b - 1; tag = AtomicLongArray(b); clear() }
    val capacity get() = (bm + 1) * BLOCK
    fun clear() { for (i in 0 until tag.length()) tag.set(i, Long.MIN_VALUE) }
    /** 블록(120샘플) 단위로. index 와 cnt 는 블록의 배수 */
    fun write(index: Long, s: FloatArray, off: Int, cnt: Int) {
        for (i in 0 until cnt) { val p = ((index + i) and mask).toInt() * 2; d[p] = s[off + i * 2]; d[p + 1] = s[off + i * 2 + 1] }
        var b = Math.floorDiv(index, BLOCK.toLong()); while (b * BLOCK < index + cnt) { tag.set((b and bm.toLong()).toInt(), b); b++ }
    }
    fun has(i: Long): Boolean { val b = Math.floorDiv(i, BLOCK.toLong()); return tag.get((b and bm.toLong()).toInt()) == b }
    fun l(i: Long) = if (has(i)) d[(i and mask).toInt() * 2] else 0f
    fun r(i: Long) = if (has(i)) d[(i and mask).toInt() * 2 + 1] else 0f
    /** 이어진 count 샘플을 dst 로 (아직 안 온 자리는 0) */
    fun copy(from: Long, dst: FloatArray, count: Int) {
        var i = 0; while (i < count) { val idx = from + i; val b = Math.floorDiv(idx, BLOCK.toLong()); val left = minOf(count - i, ((b + 1) * BLOCK - idx).toInt()); val ok = tag.get((b and bm.toLong()).toInt()) == b
            for (k in 0 until left) { if (ok) { val p = ((idx + k) and mask).toInt() * 2; dst[(i + k) * 2] = d[p]; dst[(i + k) * 2 + 1] = d[p + 1] } else { dst[(i + k) * 2] = 0f; dst[(i + k) * 2 + 1] = 0f } }; i += left }
    }
    companion object { const val BLOCK = 120; const val RATE = 48000 }
}

class Slave {
    private var rd = 0.0; private var integ = 0.0; private var on = false; private var fade = 0; private var cross = 0; private var old = 0.0; private var g = 1f; private var tmp = FloatArray(0)
    @Volatile var errMs = 0.0; @Volatile var adjPpm = 0.0; @Volatile var jumps = 0; @Volatile var gain = 1f; @Volatile var peak = 0f
    val position get() = rd
    fun reset() { on = false; integ = 0.0 }
    private fun plan(n: Int, desired: Double, step: Double): Double {
        var err = desired - rd; var ems = err * 1000 / Ring.RATE
        val quiet = gain < 1e-4f && g < 1e-4f
        if (!on || abs(ems) > 40 || quiet && abs(ems) > 0.05) { if (on && !quiet) { jumps++; old = rd; cross = CROSS } else fade = FADE; rd = desired; err = 0.0; ems = 0.0; on = true }
        errMs = ems; val dt = n * step / Ring.RATE; val e = err / Ring.RATE; var adj = 0.4 * e + integ
        if (adj > MAX) adj = MAX else if (adj < -MAX) adj = -MAX else integ += 0.04 * e * dt; integ = integ.coerceIn(-MAX, MAX); adjPpm = adj * 1e6; return step * (1 + adj)
    }
    fun skip(n: Int, desired: Double, step: Double) { val inc = plan(n, desired, step); rd += inc * n }
    /** desired = 첫 샘플이 있어야 할 자리, step = 장치 샘플마다 나아갈 양 */
    fun read(ring: Ring, dst: FloatArray, off: Int, n: Int, desired: Double, step: Double) {
        val inc = plan(n, desired, step); val base = floor(rd).toLong() - (TAPS / 2 - 1); val need = ceil(inc * n).toInt() + TAPS + 2; if (tmp.size < need * 2) tmp = FloatArray(need * 2); val src = tmp; ring.copy(base, src, need)
        // 크게 옮길 때: 앞자리와 새 자리를 20 ms 동안 겹쳐 넘어감
        val ob = floor(old).toLong() - (TAPS / 2 - 1); val os = if (cross > 0) FloatArray(need * 2).also { ring.copy(ob, it, need) } else null; var op = old - ob - (TAPS / 2 - 1)
        var p = rd - base - (TAPS / 2 - 1); var pk = 0f; val k = K; val gt = gain
        for (i in 0 until n) {
            val b = p.toInt(); val f = (p - b) * PHASES; val ph = f.toInt(); val fr = (f - ph).toFloat(); val o = ph * TAPS; var l = 0f; var r = 0f; var q = b * 2
            for (t in 0 until TAPS) { val c = k[o + t] + (k[o + TAPS + t] - k[o + t]) * fr; l += src[q] * c; r += src[q + 1] * c; q += 2 }
            if (cross > 0 && os != null) { val ang = PI / 2 * cross-- / CROSS; val x = cos(ang).toFloat(); val y = sin(ang).toFloat(); val b2 = op.toInt(); val f2 = (op - b2) * PHASES; val h2 = f2.toInt(); val r2 = (f2 - h2).toFloat(); val o2 = h2 * TAPS; var ol = 0f; var or = 0f; var q2 = b2 * 2; for (t in 0 until TAPS) { val c = k[o2 + t] + (k[o2 + TAPS + t] - k[o2 + t]) * r2; ol += os[q2] * c; or += os[q2 + 1] * c; q2 += 2 }; l = l * x + ol * y; r = r * x + or * y; op += inc }
            g += (gt - g) * 0.002f; var m = g; if (fade > 0) { m *= 1 - fade / FADE.toFloat(); fade-- }; l *= m; r *= m; dst[off + i * 2] = l; dst[off + i * 2 + 1] = r; val a = abs(l); if (a > pk) pk = a; p += inc
        }
        if (os != null) old += inc * n; rd += inc * n; peak = pk
    }
    companion object {
        const val TAPS = 16; const val PHASES = 256; const val MAX = 0.001; const val FADE = 240; const val CROSS = 960
        private fun i0(x: Double): Double { var s = 1.0; var t = 1.0; for (i in 1 until 30) { t *= x / 2 / i * (x / 2 / i); s += t }; return s }
        val K: FloatArray by lazy {
            val k = FloatArray((PHASES + 1) * TAPS); val beta = 7.5; val cut = 0.96; val ib = i0(beta)
            for (p in 0..PHASES) { var sum = 0.0; val o = p * TAPS; for (t in 0 until TAPS) { val x = t - (TAPS / 2 - 1) - p / PHASES.toDouble(); val w = x / (TAPS / 2.0); val v = if (abs(w) >= 1) 0.0 else i0(beta * sqrt(1 - w * w)) / ib * (if (abs(x) < 1e-9) cut else sin(PI * x * cut) / (PI * x)); k[o + t] = v.toFloat(); sum += v }; for (t in 0 until TAPS) k[o + t] = (k[o + t] / sum).toFloat() }
            k
        }
    }
}

/** 캡처한 소리(장치 시계)를 시간줄(이 폰 시계)에 맞춰 얹음 */
class CaptureLock(private val rate: Double) {
    private val inp = Ring(17); private val fit = LineFit(1e9 / rate, rate * 8, 0.002, 12e6, 900); private val sl = Slave(); private var n = 0L; private val part = FloatArray(Ring.BLOCK * 2); private var pn = 0; private var any = false; private val buf = FloatArray(Ring.BLOCK * 2)
    fun push(s: FloatArray, frames: Int, tNs: Double) { fit.add(n.toDouble(), tNs); any = true; for (i in 0 until frames) { part[pn * 2] = s[i * 2]; part[pn * 2 + 1] = s[i * 2 + 1]; if (++pn == Ring.BLOCK) { inp.write(n + i + 1 - Ring.BLOCK, part, 0, Ring.BLOCK); pn = 0 } }; n += frames }
    fun gap() { fit.reset(); sl.reset(); any = false; n = (n + Ring.BLOCK) / Ring.BLOCK * Ring.BLOCK; pn = 0 }
    fun pull(from: Long, origin: Double, limit: Long, write: (Long, FloatArray, Int) -> Unit): Long {
        var o = from; val step = rate / Ring.RATE
        while (o < limit) { if (!any) break; val p = fit.inverse(origin + o * (1e9 / Ring.RATE)); if (p + Ring.BLOCK * step + 12 > n - pn) break; sl.read(inp, buf, 0, Ring.BLOCK, p, step); write(o, buf, Ring.BLOCK); o += Ring.BLOCK }
        return o
    }
}
