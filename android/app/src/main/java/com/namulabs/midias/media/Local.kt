// 이 기기에서 재생 중인 것: Android 의 미디어 세션 (알림 접근을 허용하면 볼 수 있음. 알림 내용 자체는 받지도 읽지도 않음)
package com.namulabs.midias.media

import android.content.ComponentName
import android.content.Context
import android.graphics.Bitmap
import android.media.*
import android.media.session.MediaController
import android.media.session.MediaSessionManager
import android.media.session.PlaybackState
import android.net.Uri
import android.os.Build
import android.os.Bundle
import android.os.Handler
import android.os.Looper
import android.os.SystemClock
import android.service.notification.NotificationListenerService
import androidx.core.app.NotificationManagerCompat
import com.namulabs.midias.Log
import com.namulabs.midias.core.*
import com.namulabs.midias.t
import java.io.ByteArrayOutputStream
import java.util.concurrent.ConcurrentHashMap
import java.util.concurrent.Executors

/** 재생 정보를 볼 자격을 얻기 위한 빈 서비스 */
class Watcher : NotificationListenerService() {
    override fun onListenerConnected() { Local.attach() }
    override fun onListenerDisconnected() { Local.detach() }
}

object ArtStore {
    private val d = object : LinkedHashMap<String, ByteArray>(32, .75f, true) { override fun removeEldestEntry(e: MutableMap.MutableEntry<String, ByteArray>) = size > 60 }
    @Synchronized fun get(h: String?) = h?.let { d[it] }
    /** 작은 파일이 수만 픽셀로 펼쳐지는 그림은 열지 않음 */
    fun picture(b: ByteArray): Bitmap? = runCatching { val o = android.graphics.BitmapFactory.Options().apply { inJustDecodeBounds = true }; android.graphics.BitmapFactory.decodeByteArray(b, 0, b.size, o); if (o.outWidth !in 1..2000 || o.outHeight !in 1..2000) null else android.graphics.BitmapFactory.decodeByteArray(b, 0, b.size) }.getOrNull()
    @Synchronized fun keep(h: String, b: ByteArray) { d[h] = b }
    /** 그림을 320 px JPEG 로 줄여 담고 이름(내용 해시)을 돌려줌 */
    fun put(src: Bitmap): String? = runCatching {
        val k = minOf(1.0, 320.0 / maxOf(src.width, src.height)); var b = src; if (Build.VERSION.SDK_INT >= 26 && src.config == Bitmap.Config.HARDWARE) b = src.copy(Bitmap.Config.ARGB_8888, false)
        b = Bitmap.createScaledBitmap(b, maxOf(1, (src.width * k).toInt()), maxOf(1, (src.height * k).toInt()), true); val o = ByteArrayOutputStream(); b.compress(Bitmap.CompressFormat.JPEG, 85, o); val x = o.toByteArray(); Cr.hex(Cr.sha(x), 8).also { keep(it, x) }
    }.getOrNull()
}

object Local {
    private lateinit var ctx: Context; private lateinit var am: AudioManager; private lateinit var sm: MediaSessionManager; private val main = Handler(Looper.getMainLooper()); private val work = Executors.newSingleThreadExecutor { Thread(it, "mn-media").apply { isDaemon = true } }
    var changed: () -> Unit = {}
    private class S(val c: MediaController, val sid: String, val cb: MediaController.Callback) { var art: String? = null; var artKey = ""; var key = ""; var since = 0L; var base = 0.0; var oldBase = 0.0 }
    @Volatile private var list: List<S> = emptyList(); @Volatile private var plays: List<Play> = emptyList(); private var attached = false
    private val me get() = ComponentName(ctx, Watcher::class.java)
    fun init(c: Context) { ctx = c.applicationContext; am = ctx.getSystemService(AudioManager::class.java); sm = ctx.getSystemService(MediaSessionManager::class.java); if (allowed) main.post { attach() } }
    val allowed get() = ctx.packageName in NotificationManagerCompat.getEnabledListenerPackages(ctx)
    private val onList = MediaSessionManager.OnActiveSessionsChangedListener { l -> relist(l ?: emptyList()) }
    fun attach() { main.post { try { if (!attached) { sm.addOnActiveSessionsChangedListener(onList, me, main); attached = true }; relist(sm.getActiveSessions(me)) } catch (_: SecurityException) { attached = false } } }
    fun detach() { main.post { runCatching { sm.removeOnActiveSessionsChangedListener(onList) }; attached = false; relist(emptyList()) } }
    private fun relist(l: List<MediaController>) {
        val old = list; val list = ArrayList<S>(); val used = HashMap<String, Int>()
        for (c in l) { if (c.packageName == ctx.packageName) continue; val n = used.merge(c.packageName, 1, Int::plus)!! - 1; val sid = c.packageName + if (n > 0) "#$n" else ""
            val same = old.find { it.c.sessionToken == c.sessionToken }; if (same != null && same.sid == sid) { list += same; continue }
            val cb = object : MediaController.Callback() { override fun onPlaybackStateChanged(s: PlaybackState?) = soon(); override fun onMetadataChanged(m: MediaMetadata?) = soon(); override fun onQueueChanged(q: MutableList<android.media.session.MediaSession.QueueItem>?) = soon(); override fun onSessionDestroyed() = attach() }
            c.registerCallback(cb, main); list += S(c, sid, cb) }
        this.list = list; old.filter { o -> list.none { it === o } }.forEach { runCatching { it.c.unregisterCallback(it.cb) } }; soon()
    }
    private val refresh = Runnable { val l = list; work.execute { plays = l.mapNotNull { runCatching { read(it) }.onFailure { e -> Log.err("재생 정보", e) }.getOrNull() }; changed() } }
    private fun soon() { main.removeCallbacks(refresh); main.postDelayed(refresh, 80) }
    private val names = ConcurrentHashMap<String, String>()
    fun appName(pkg: String) = names.getOrPut(pkg) { when (pkg) { "com.google.android.apps.youtube.music" -> "YouTube Music"; else -> runCatching { ctx.packageManager.run { getApplicationLabel(getApplicationInfo(pkg, 0)).toString() } }.getOrDefault(pkg.substringAfterLast('.')) } }
    fun installed(pkg: String) = runCatching { ctx.packageManager.getApplicationInfo(pkg, 0).enabled }.getOrDefault(false)

    private fun read(s: S): Play? {
        val c = s.c; val m = c.metadata; val st = c.playbackState; val pkg = c.packageName; fun g(k: String) = m?.getString(k)?.trim().orEmpty()
        fun first(vararg k: String) = k.firstNotNullOfOrNull { g(it).ifEmpty { null } } ?: ""
        val tr = Track(first(MediaMetadata.METADATA_KEY_TITLE, MediaMetadata.METADATA_KEY_DISPLAY_TITLE), first(MediaMetadata.METADATA_KEY_ARTIST, MediaMetadata.METADATA_KEY_ALBUM_ARTIST, MediaMetadata.METADATA_KEY_AUTHOR, MediaMetadata.METADATA_KEY_DISPLAY_SUBTITLE).removeSuffix(" - Topic"), g(MediaMetadata.METADATA_KEY_ALBUM), maxOf(0L, m?.getLong(MediaMetadata.METADATA_KEY_DURATION) ?: 0L) / 1000.0)
        if (tr.title.isEmpty()) return null; val ids = listOf(MediaMetadata.METADATA_KEY_MEDIA_ID, MediaMetadata.METADATA_KEY_MEDIA_URI, MediaMetadata.METADATA_KEY_ART_URI, MediaMetadata.METADATA_KEY_ALBUM_ART_URI, MediaMetadata.METADATA_KEY_DISPLAY_ICON_URI).map(::g)
        if (pkg.contains("youtube")) { tr.yt = ids.firstNotNullOfOrNull { Links.ytId(it) }; tr.video = pkg == Opener.YT } else { tr.yt = ids.drop(1).filter { it.startsWith("http") }.firstNotNullOfOrNull { Links.ytId(it) }; tr.video = ids[1].contains("//www.youtube.com") }; if (tr.yt == null) tr.spotify = ids.firstNotNullOfOrNull { Links.spotifyUri(it) }; TrackMap.fill(tr); if (tr.yt == null && tr.spotify == null) tr.url = Links.web(ids[1])
        val bmp = m?.getBitmap(MediaMetadata.METADATA_KEY_ALBUM_ART) ?: m?.getBitmap(MediaMetadata.METADATA_KEY_ART) ?: m?.getBitmap(MediaMetadata.METADATA_KEY_DISPLAY_ICON); val ak = tr.key + "/" + bmp?.generationId + "/" + bmp?.width; if (ak != s.artKey) { s.artKey = ak; s.art = bmp?.let(ArtStore::put) }; tr.art = s.art
        val p = Play(s.sid, pkg, appName(pkg), tr); val a = st?.actions ?: 0L; p.hold = st?.state == PlaybackState.STATE_BUFFERING; p.playing = st?.state == PlaybackState.STATE_PLAYING || st?.state == PlaybackState.STATE_BUFFERING; p.rate = st?.playbackSpeed?.toDouble()?.takeIf { it > 0 && it <= 4 } ?: 1.0
        val pos = st?.position?.takeIf { it >= 0 } ?: 0L; val age = if (p.playing && st!!.state == PlaybackState.STATE_PLAYING && st.lastPositionUpdateTime > 0) SystemClock.elapsedRealtime() - st.lastPositionUpdateTime else 0L; p.pos = pos / 1000.0 + age / 1000.0 * p.rate; p.at = Mono.now
        // 곡 이름만 먼저 바뀌고 위치는 아직 앞 곡의 것일 때: 새 곡은 처음부터 셈 (4초 안에 새 위치가 안 오면 이름만 고친 것)
        // (Android 는 위치를 읽을 때마다 새로 셈해 주므로 적힌 시각으로는 모르고, 0초였던 때가 앞 곡과 같은지로 앎)
        val el = SystemClock.elapsedRealtime(); val base = p.pos - el / 1000.0 * p.rate; if (tr.key != s.key) { if (s.key != "") { s.since = el; s.oldBase = s.base }; s.key = tr.key }; s.base = base
        if (s.since > 0 && p.playing && !p.hold && p.pos > 1 && el - s.since < 4000 && kotlin.math.abs(base - s.oldBase) < 0.3) { p.pos = (el - s.since) / 1000.0 * p.rate; main.postDelayed(refresh, 4100 - (el - s.since)) }
        fun can(f: Long, n: String) { if (a and f != 0L) p.can += n }; can(PlaybackState.ACTION_PLAY or PlaybackState.ACTION_PLAY_PAUSE, "play"); can(PlaybackState.ACTION_PAUSE or PlaybackState.ACTION_PLAY_PAUSE, "pause"); can(PlaybackState.ACTION_SKIP_TO_NEXT, "next"); can(PlaybackState.ACTION_SKIP_TO_PREVIOUS, "prev"); can(PlaybackState.ACTION_SEEK_TO, "seek"); can(PlaybackState.ACTION_SKIP_TO_QUEUE_ITEM, "item")
        val r = m?.getRating(MediaMetadata.METADATA_KEY_USER_RATING); if (a and PlaybackState.ACTION_SET_RATING != 0L && (c.ratingType == Rating.RATING_HEART || c.ratingType == Rating.RATING_THUMB_UP_DOWN)) { p.can += "like"; p.like = if (r?.isRated == true && (if (c.ratingType == Rating.RATING_HEART) r.hasHeart() else r.isThumbUp)) 1 else 0 }
        st?.customActions?.take(8)?.forEach { p.extra += it.action to it.name.toString() }; p.hasQueue = !c.queue.isNullOrEmpty(); return p
    }
    fun plays() = plays.sortedByDescending { it.playing }
    private fun ctl(sid: String?) = list.find { it.sid == sid }?.c
    fun controllerOf(pkg: String) = list.find { it.c.packageName == pkg }?.c
    fun queue(sid: String?): List<QueueItem> { val c = ctl(sid) ?: return emptyList(); val now = c.playbackState?.activeQueueItemId; return (c.queue ?: emptyList()).take(200).map { QueueItem(it.queueId.toString(), it.description.title?.toString() ?: "", it.description.subtitle?.toString() ?: "", it.queueId == now) } }
    fun cmd(sid: String?, c: String, v: Any?): Boolean {
        val x = ctl(sid) ?: return false; val t = x.transportControls
        when (c) {
            "play" -> t.play(); "pause" -> t.pause(); "next" -> t.skipToNext(); "prev" -> t.skipToPrevious(); "seek" -> t.seekTo(((v as? Number)?.toDouble() ?: return false).times(1000).toLong().coerceAtLeast(0))
            "like" -> t.setRating(if (x.ratingType == Rating.RATING_HEART) Rating.newHeartRating(v == true) else if (v == true) Rating.newThumbRating(true) else Rating.newUnratedRating(x.ratingType))
            "extra" -> { val a = x.playbackState?.customActions?.find { it.action == v } ?: return false; t.sendCustomAction(a, null) }
            "item" -> t.skipToQueueItem((v as? String)?.toLongOrNull() ?: return false)
            else -> return false
        }
        soon(); return true
    }
    fun openUri(c: MediaController, u: String) = c.transportControls.playFromUri(Uri.parse(u), Bundle())
    fun openSearch(c: MediaController, q: String, b: Bundle) = c.transportControls.playFromSearch(q, b)

    // ── 소리 ──
    val volume get() = am.getStreamVolume(AudioManager.STREAM_MUSIC).let { v -> val mx = am.getStreamMaxVolume(AudioManager.STREAM_MUSIC); Math.round(v * 100f / mx) }
    val muted get() = am.isStreamMute(AudioManager.STREAM_MUSIC)
    fun setVolume(p: Int) { val mx = am.getStreamMaxVolume(AudioManager.STREAM_MUSIC); runCatching { am.setStreamVolume(AudioManager.STREAM_MUSIC, Math.round(p.coerceIn(0, 100) * mx / 100f), 0) } }
    /** 줄이는 동안: 0 이 되면 스스로 멈추거나 음소거로 보는 앱이 있어 한 칸은 남김 */
    fun setVolumeSoft(p: Int) { val mx = am.getStreamMaxVolume(AudioManager.STREAM_MUSIC); runCatching { am.setStreamVolume(AudioManager.STREAM_MUSIC, maxOf(1, Math.round(p.coerceIn(0, 100) * mx / 100f)), 0) } }
    /** 가장 작은 소리로 (0 이면 스스로 멈추는 앱이 있어서) */
    fun lowest() { runCatching { am.setStreamVolume(AudioManager.STREAM_MUSIC, 1, 0) } }
    val isLowest get() = am.getStreamVolume(AudioManager.STREAM_MUSIC) == 1
    fun setMute(m: Boolean) { runCatching { am.adjustStreamVolume(AudioManager.STREAM_MUSIC, if (m) AudioManager.ADJUST_MUTE else AudioManager.ADJUST_UNMUTE, 0) } }
    private fun kind(t: Int) = when (t) { AudioDeviceInfo.TYPE_BLUETOOTH_A2DP, AudioDeviceInfo.TYPE_BLUETOOTH_SCO, 26, 27, 30 -> "bt"; AudioDeviceInfo.TYPE_WIRED_HEADPHONES, AudioDeviceInfo.TYPE_WIRED_HEADSET, AudioDeviceInfo.TYPE_USB_HEADSET -> "head"; AudioDeviceInfo.TYPE_USB_DEVICE -> "usb"; AudioDeviceInfo.TYPE_HDMI, AudioDeviceInfo.TYPE_HDMI_ARC -> "hdmi"; else -> "speaker" }
    fun outputs(): List<OutDev> {
        val all = am.getDevices(AudioManager.GET_DEVICES_OUTPUTS).filter { it.type != AudioDeviceInfo.TYPE_BUILTIN_EARPIECE && it.type != AudioDeviceInfo.TYPE_TELEPHONY && it.type != AudioDeviceInfo.TYPE_BLUETOOTH_SCO && it.type != 24 && it.type != 25 }
        val on = if (Build.VERSION.SDK_INT >= 33) runCatching { am.getAudioDevicesForAttributes(AudioAttributes.Builder().setUsage(AudioAttributes.USAGE_MEDIA).build()).firstOrNull()?.type }.getOrNull() else null; val best = on ?: all.map { it.type }.minByOrNull { when (kind(it)) { "bt" -> 0; "head" -> 1; "usb" -> 2; "hdmi" -> 3; else -> 4 } }
        return all.distinctBy { it.type to it.productName }.map { val k = kind(it.type); OutDev(it.id.toString(), if (it.type == AudioDeviceInfo.TYPE_BUILTIN_SPEAKER) t("스피커", "Speaker") else if (k == "head") t("이어폰", "Headphones") else it.productName.toString(), k, it.type == best) }
    }
    /** 통화 중 · 이어폰 연결을 알려 줌 */
    fun watch(call: (Boolean) -> Unit, headphones: () -> Unit, output: (OutDev, OutDev) -> Unit) {
        var cur: OutDev? = null; val look = Runnable { val o = outputs().firstOrNull { it.on }; val was = cur; if (o != null) cur = o; if (was != null && o != null && was.kind + was.name != o.kind + o.name) output(was, o) }; val soonOut = { main.removeCallbacks(look); main.postDelayed(look, 800) }
        if (Build.VERSION.SDK_INT >= 31) { var was = false; am.addOnModeChangedListener({ main.post(it) }) { m -> val on = m == AudioManager.MODE_RINGTONE || m == AudioManager.MODE_IN_CALL || m == AudioManager.MODE_IN_COMMUNICATION; if (on != was) { was = on; call(on) } } }
        var first = true; am.registerAudioDeviceCallback(object : AudioDeviceCallback() { override fun onAudioDevicesAdded(a: Array<out AudioDeviceInfo>) { soonOut(); if (first) { first = false; return }; if (a.any { it.isSink && kind(it.type).let { k -> k == "bt" || k == "head" } }) headphones(); changed() }; override fun onAudioDevicesRemoved(a: Array<out AudioDeviceInfo>) { soonOut(); changed() } }, main)
    }
}
