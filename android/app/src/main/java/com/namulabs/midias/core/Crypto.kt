// 암호 바탕 (PC src/Core/Crypto.cs 와 같은 규칙): P-256 ECDH · HMAC-SHA256 · AES-256-GCM
package com.namulabs.midias.core

import java.math.BigInteger
import java.security.KeyFactory
import java.security.KeyPairGenerator
import java.security.MessageDigest
import java.security.SecureRandom
import java.security.interfaces.ECPublicKey
import java.security.spec.ECGenParameterSpec
import java.security.spec.ECPoint
import java.security.spec.ECPublicKeySpec
import java.util.Base64
import javax.crypto.Cipher
import javax.crypto.KeyAgreement
import javax.crypto.Mac
import javax.crypto.spec.GCMParameterSpec
import javax.crypto.spec.SecretKeySpec

object Cr {
    private val rnd = SecureRandom()
    fun u(s: String) = s.toByteArray(Charsets.UTF_8)
    fun rand(n: Int) = ByteArray(n).also { rnd.nextBytes(it) }
    fun hmac(key: ByteArray, vararg parts: ByteArray): ByteArray = Mac.getInstance("HmacSHA256").run { init(SecretKeySpec(key, "HmacSHA256")); parts.forEach { update(it) }; doFinal() }
    fun sha(vararg parts: ByteArray): ByteArray = MessageDigest.getInstance("SHA-256").run { parts.forEach { update(it) }; digest() }
    fun same(a: ByteArray?, b: ByteArray?) = a != null && b != null && MessageDigest.isEqual(a, b)
    fun hex(b: ByteArray, n: Int = b.size) = buildString { for (i in 0 until n) append("%02x".format(b[i])) }
    fun b64(b: ByteArray): String = Base64.getUrlEncoder().withoutPadding().encodeToString(b)
    fun unB64(s: String?): ByteArray? = try { if (s == null) null else Base64.getUrlDecoder().decode(s.trimEnd('=').replace('+', '-').replace('/', '_')) } catch (_: IllegalArgumentException) { null }
    fun code() = rnd.nextInt(1_000_000)
}

/** 한 번만 쓰는 P-256 열쇠. 공개 값 = X||Y (64바이트), 비밀 = SHA256(공유 점의 X) */
class Ecdh {
    private val pair = KeyPairGenerator.getInstance("EC").apply { initialize(ECGenParameterSpec("secp256r1")) }.generateKeyPair()
    val pub = (pair.public as ECPublicKey).w.let { fix(it.affineX) + fix(it.affineY) }
    fun derive(other: ByteArray?): ByteArray {
        require(other != null && other.size == 64) { "bad key" }
        val x = BigInteger(1, other.copyOfRange(0, 32)); val y = BigInteger(1, other.copyOfRange(32, 64))
        require(x < P && y < P && y.multiply(y).mod(P) == x.modPow(THREE, P).subtract(x.multiply(THREE)).add(B).mod(P)) { "point not on curve" }
        val pk = KeyFactory.getInstance("EC").generatePublic(ECPublicKeySpec(ECPoint(x, y), (pair.public as ECPublicKey).params))
        return Cr.sha(fix(BigInteger(1, KeyAgreement.getInstance("ECDH").run { init(pair.private); doPhase(pk, true); generateSecret() })))
    }
    private companion object {
        val THREE: BigInteger = BigInteger.valueOf(3)
        val P = BigInteger("ffffffff00000001000000000000000000000000ffffffffffffffffffffffff", 16)
        val B = BigInteger("5ac635d8aa3a93e7b3ebbd55769886bc651d06b0cc53b0f63bce3c3e27d2604b", 16)
        fun fix(v: BigInteger): ByteArray { val b = v.toByteArray(); return if (b.size == 32) b else if (b.size > 32) b.copyOfRange(b.size - 32, b.size) else ByteArray(32 - b.size) + b }
    }
}

/** AES-256-GCM. 스레드마다 Cipher 를 따로 둠 */
class Gcm(key: ByteArray) {
    private val k = SecretKeySpec(key, "AES")
    private val c = ThreadLocal.withInitial { Cipher.getInstance("AES/GCM/NoPadding") }
    /** 암호문 + tag 16 */
    fun seal(nonce: ByteArray, pt: ByteArray, off: Int, len: Int, aad: ByteArray? = null, aadLen: Int = 0, out: ByteArray, outOff: Int) { val x = c.get()!!; x.init(Cipher.ENCRYPT_MODE, k, GCMParameterSpec(128, nonce)); if (aad != null) x.updateAAD(aad, 0, aadLen); x.doFinal(pt, off, len, out, outOff) }
    fun open(nonce: ByteArray, ct: ByteArray, off: Int, len: Int, aad: ByteArray? = null, aadLen: Int = 0): ByteArray? = try { val x = c.get()!!; x.init(Cipher.DECRYPT_MODE, k, GCMParameterSpec(128, nonce)); if (aad != null) x.updateAAD(aad, 0, aadLen); x.doFinal(ct, off, len) } catch (_: Exception) { null }
}
