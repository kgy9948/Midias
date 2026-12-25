// 화면 언어 · 설정 저장 · 기록
package com.namulabs.midias

import android.annotation.SuppressLint
import android.content.Context
import android.content.SharedPreferences
import android.security.keystore.KeyGenParameterSpec
import android.security.keystore.KeyProperties
import android.util.Base64
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableIntStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.setValue
import java.io.File
import java.security.KeyStore
import java.text.SimpleDateFormat
import java.util.Date
import java.util.Locale
import javax.crypto.Cipher
import javax.crypto.KeyGenerator
import javax.crypto.SecretKey
import javax.crypto.spec.GCMParameterSpec

fun t(ko: String, en: String) = if (Kv.ko) ko else en

@SuppressLint("StaticFieldLeak")
object Kv {
    lateinit var ctx: Context; private lateinit var sp: SharedPreferences
    /** auto · ko · en */
    var lang by mutableStateOf("auto"); private set
    /** 설정이 바뀔 때마다 1씩 (화면이 다시 읽음) */
    var tick by mutableIntStateOf(0); private set
    val ko get() = when (lang) { "ko" -> true; "en" -> false; else -> sys == "ko" }
    /** 기기(또는 Android 의 앱별 언어 설정)의 언어. 켜져 있는 동안 바뀌어도 화면이 따라감 */
    private var sys by mutableStateOf("ko")
    fun system(c: android.content.res.Configuration) { val x = c.locales[0]?.language ?: "ko"; if (x != sys) sys = x }
    fun init(c: Context) { ctx = c.applicationContext; system(ctx.resources.configuration); sp = ctx.getSharedPreferences("app", Context.MODE_PRIVATE); lang = sp.getString("lang", "auto") ?: "auto" }
    fun language(v: String) { lang = v; set("lang", v) }
    fun str(k: String, d: String = ""): String = sp.getString(k, d) ?: d
    fun int(k: String, d: Int) = sp.getInt(k, d)
    fun bool(k: String, d: Boolean) = sp.getBoolean(k, d)
    fun keys(prefix: String) = sp.all.keys.filter { it.startsWith(prefix) }
    fun set(k: String, v: Any?) { sp.edit().apply { when (v) { null -> remove(k); is String -> putString(k, v); is Int -> putInt(k, v); is Boolean -> putBoolean(k, v); else -> error(k) } }.apply(); tick++ }
}

/** 기기 열쇠를 안드로이드 키 저장소의 열쇠로 잠가 둠 */
object Vault {
    private const val NAME = "midias.devices"
    private fun key(): SecretKey {
        val ks = KeyStore.getInstance("AndroidKeyStore").apply { load(null) }; (ks.getKey(NAME, null) as? SecretKey)?.let { return it }
        return KeyGenerator.getInstance(KeyProperties.KEY_ALGORITHM_AES, "AndroidKeyStore").run { init(KeyGenParameterSpec.Builder(NAME, KeyProperties.PURPOSE_ENCRYPT or KeyProperties.PURPOSE_DECRYPT).setBlockModes(KeyProperties.BLOCK_MODE_GCM).setEncryptionPaddings(KeyProperties.ENCRYPTION_PADDING_NONE).setKeySize(256).build()); generateKey() }
    }
    fun seal(s: String): String { val c = Cipher.getInstance("AES/GCM/NoPadding").apply { init(Cipher.ENCRYPT_MODE, key()) }; return Base64.encodeToString(c.iv + c.doFinal(s.toByteArray()), Base64.NO_WRAP) }
    fun open(s: String): String? = runCatching { val b = Base64.decode(s, Base64.NO_WRAP); String(Cipher.getInstance("AES/GCM/NoPadding").run { init(Cipher.DECRYPT_MODE, key(), GCMParameterSpec(128, b, 0, 12)); doFinal(b, 12, b.size - 12) }) }.getOrNull()
}

/** 문제를 찾기 위한 기록. 곡 제목 · 주소 · 기기 이름은 적지 않음 */
object Log {
    private val f by lazy { File(Kv.ctx.filesDir, "log.txt") }
    private val time = SimpleDateFormat("MM-dd HH:mm:ss.SSS", Locale.US)
    @Synchronized fun add(s: String) { runCatching { if (f.length() > 300_000) { val t = f.readText(); f.writeText(t.takeLast(150_000)) }; f.appendText(time.format(Date()) + "  " + s + "\n") }; if (BuildConfig.DEBUG) android.util.Log.i("Midias", s) }
    fun err(what: String, e: Throwable) = add(what + ": " + e.javaClass.simpleName + (e.stackTrace.firstOrNull { it.className.startsWith("com.namulabs") }?.let { " @" + it.fileName + ":" + it.lineNumber } ?: ""))
    fun text() = runCatching { f.readText() }.getOrDefault("")
}
