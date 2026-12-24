// 시계 맞추기 (PC src/Sync/Clock.cs 와 같은 계산)
package com.namulabs.midias.sync

import kotlin.math.abs

class LineFit(private val nominal: Double, private val span: Double, private val maxDev: Double, private val jump: Double, private val cap: Int = 64) {
    private val xs = ArrayDeque<Double>(); private val ys = ArrayDeque<Double>(); private var x0 = 0.0; private var y0 = 0.0; private var bad = 0
    var slope = nominal; private set
    var resets = 0; private set
    val count get() = xs.size
    fun reset() { xs.clear(); ys.clear(); bad = 0; slope = nominal }
    fun at(x: Double) = y0 + (x - x0) * slope
    fun inverse(y: Double) = x0 + (y - y0) / slope
    fun add(x: Double, y: Double): Boolean {
        if (xs.size >= 3 && abs(y - at(x)) > jump) { if (++bad < 4) return false; reset(); resets++ } else bad = 0
        xs.addLast(x); ys.addLast(y); while (xs.size > cap || (xs.size > 2 && x - xs.first() > span)) { xs.removeFirst(); ys.removeFirst() }
        var mx = 0.0; var my = 0.0; for (i in xs.indices) { mx += xs[i]; my += ys[i] }; mx /= xs.size; my /= xs.size
        var sxx = 0.0; var sxy = 0.0; for (i in xs.indices) { val dx = xs[i] - mx; sxx += dx * dx; sxy += dx * (ys[i] - my) }
        var k = nominal
        if (sxx > 0 && xs.size >= 6) { var w = minOf(1.0, (x - xs.first()) / (span * 0.4)); w *= w; k = nominal + (sxy / sxx - nominal) * w; val lim = nominal * maxDev; k = k.coerceIn(nominal - lim, nominal + lim) }
        x0 = mx; y0 = my; slope = k; return true
    }
}

class ClockSync {
    private class S(val t: Double, val off: Double, val rtt: Double)
    private val s = ArrayList<S>(); private var x0 = 0.0; private var off = 0.0; private var skew = 0.0; private var best = Double.MAX_VALUE
    val rttMs get() = if (best == Double.MAX_VALUE) -1.0 else best / 1e6
    val skewPpm get() = skew * 1e6
    val ready: Boolean @Synchronized get() = s.size >= 6
    @Synchronized fun add(t1: Double, t2: Double, t3: Double, t4: Double) {
        val rtt = (t4 - t1) - (t3 - t2); if (rtt < 0 || rtt > 2e9) return; val now = (t1 + t4) / 2
        s += S(now, ((t2 - t1) + (t3 - t4)) / 2, rtt); s.removeAll { now - it.t > 120e9 }; if (s.size > 240) s.removeAt(0)
        val min = s.minOf { it.rtt }; best = min; val med = s.map { it.rtt }.sorted()[s.size / 2]; val lim = min + maxOf(0.15e6, (med - min) * 0.35)
        var good = s.filter { it.rtt <= lim }; if (good.size < 4) good = s.sortedBy { it.rtt }.take(4)
        var sw = 0.0; var mx = 0.0; var my = 0.0; fun w(x: S): Double { val e = 0.05e6 + (x.rtt - min); return 1 / (e * e) * 1e10 }
        for (x in good) { val w = w(x); sw += w; mx += w * x.t; my += w * x.off }; mx /= sw; my /= sw
        var sxx = 0.0; var sxy = 0.0; for (x in good) { val w = w(x); val dx = x.t - mx; sxx += w * dx * dx; sxy += w * dx * (x.off - my) }
        val sp = good.maxOf { it.t } - good.minOf { it.t }
        if (sxx > 0 && good.size >= 8 && sp > 8e9) { val k = (sxy / sxx).coerceIn(-400e-6, 400e-6); skew += (k - skew) * maxOf(0.05, minOf(1.0, (sp - 8e9) / 25e9)) }
        x0 = mx; off = my
    }
    @Synchronized fun toRemote(local: Double) = local + off + (local - x0) * skew
    @Synchronized fun toLocal(remote: Double) = (remote - off + x0 * skew) / (1 + skew)
}
