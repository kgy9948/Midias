// 6자리 코드로 짝짓기: SPAKE2 (RFC 9382, P-256). 까닭과 규칙은 PC src/Core/Pake.cs 와 같음 — 바꾸면 양쪽을 함께
package com.namulabs.midias.core

import java.math.BigInteger

object Pake {
    private fun h(s: String) = BigInteger(s, 16)
    private fun n(v: Long) = BigInteger.valueOf(v)
    private val P = h("ffffffff00000001000000000000000000000000ffffffffffffffffffffffff"); private val B = h("5ac635d8aa3a93e7b3ebbd55769886bc651d06b0cc53b0f63bce3c3e27d2604b"); private val ORDER = h("ffffffff00000000ffffffffffffffffbce6faada7179e84f3b9cac2fc632551")
    private val G = open("036b17d1f2e12c4247f8bce6e563a440f277037d812deb33a0f4a13945d898c296"); private val M = open("02886e2f97ace46e55ba9dd7242579f2993b64e16ef3dcab95afd497333d8fa12f"); private val N = open("03d8bbd6c639c62937b04d997f38c3770719c629d7014d49a24b4f98baa1292b49")

    /** 곡선 위의 점 (야코비 좌표). z = 0 이면 무한 원점 */
    private class Pt(val x: BigInteger, val y: BigInteger, val z: BigInteger) { val inf get() = z.signum() == 0 }
    private val INF get() = Pt(BigInteger.ONE, BigInteger.ONE, BigInteger.ZERO)
    private fun md(a: BigInteger) = a.mod(P)
    private fun curve(x: BigInteger) = md(x * x * x - x * n(3) + B)
    private fun open(hex: String): Pt { val x = h(hex.substring(2)); val y = curve(x).modPow((P + BigInteger.ONE).shiftRight(2), P); return Pt(x, if (y.testBit(0) == (hex[1] == '3')) y else P - y, BigInteger.ONE) }
    private fun dbl(a: Pt): Pt {
        if (a.inf) return a
        val d = md(a.z * a.z); val g = md(a.y * a.y); val b = md(a.x * g); val al = md((a.x - d) * (a.x + d) * n(3)); val x = md(al * al - b * n(8)); val s = a.y + a.z
        return Pt(x, md(al * (b * n(4) - x) - g * g * n(8)), md(s * s - g - d))
    }
    private fun add(a: Pt, b: Pt): Pt {
        if (a.inf) return b; if (b.inf) return a
        val za = md(a.z * a.z); val zb = md(b.z * b.z); val u1 = md(a.x * zb); val u2 = md(b.x * za); val s1 = md(a.y * b.z * zb); val s2 = md(b.y * a.z * za)
        if (u1 == u2) return if (s1 == s2) dbl(a) else INF
        val h = md(u2 - u1); val r = md(s2 - s1); val hh = md(h * h); val hc = md(h * hh); val v = md(u1 * hh); val x = md(r * r - hc - v * n(2))
        return Pt(x, md(r * (v - x) - s1 * hc), md(h * a.z * b.z))
    }
    private fun mul(k: BigInteger, a: Pt): Pt { var r = INF; for (i in k.bitLength() - 1 downTo 0) { r = dbl(r); if (k.testBit(i)) r = add(r, a) }; return r }

    private fun b32(v: BigInteger): ByteArray { val b = v.toByteArray(); return if (b.size == 32) b else if (b.size > 32) b.copyOfRange(b.size - 32, b.size) else ByteArray(32 - b.size) + b }
    private fun big(b: ByteArray) = BigInteger(1, b)
    private fun bytes(a: Pt): ByteArray { require(!a.inf) { "infinity" }; val zi = a.z.modInverse(P); val z2 = md(zi * zi); return b32(md(a.x * z2)) + b32(md(a.y * z2 * zi)) }
    private fun point(b: ByteArray?): Pt { require(b != null && b.size == 64) { "bad point" }; val x = big(b.copyOfRange(0, 32)); val y = big(b.copyOfRange(32, 64)); require(x < P && y < P && md(y * y) == curve(x)) { "bad point" }; return Pt(x, y, BigInteger.ONE) }

    /** 코드 → 곱하는 수 */
    fun w(code: Int): ByteArray { val c = Cr.u(code.toString().padStart(6, '0')); return b32(big(Cr.sha(Cr.u("midias pake 1 "), c) + Cr.sha(Cr.u("midias pake 2 "), c)).mod(ORDER)) }
    fun secret() = b32(big(Cr.rand(48)).mod(ORDER - BigInteger.ONE) + BigInteger.ONE)
    /** 상대에게 보낼 값. 이것만으로는 코드를 알 수 없음 */
    fun share(secret: ByteArray, w: ByteArray, client: Boolean) = bytes(add(mul(big(secret), G), mul(big(w), if (client) M else N)))
    /** 양쪽 코드가 같을 때만 같아지는 비밀. 상대 값이 엉터리면 IllegalArgumentException */
    fun common(secret: ByteArray, w: ByteArray, theirs: ByteArray?, client: Boolean): ByteArray { val q = mul(big(w), if (client) N else M); return bytes(mul(big(secret), add(point(theirs), Pt(q.x, md(q.y.negate()), q.z)))) }
}
