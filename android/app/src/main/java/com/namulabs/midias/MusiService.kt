// 연결을 지키는 서비스 + 알림: 평소에는 '연결됨', 다른 기기에서 음악이 나오면 그 기기의 조작 단추(잠금 화면 · 볼륨 단추 포함), 함께 듣는 동안에는 MusiConnect
package com.namulabs.midias

import android.app.*
import android.content.Context
import android.content.Intent
import android.content.pm.ServiceInfo
import android.graphics.BitmapFactory
import android.graphics.drawable.Icon
import android.media.MediaMetadata
import android.media.VolumeProvider
import android.media.projection.MediaProjection
import android.media.projection.MediaProjectionManager
import android.media.session.MediaSession
import android.media.session.PlaybackState
import android.net.wifi.WifiManager
import android.os.*
import com.namulabs.midias.core.Track

class MusiService : Service() {
    companion object {
        private var me: MusiService? = null; private const val ID = 1; private const val ASK = 2; private const val JOIN = 3
        fun start(c: Context) { runCatching { c.startForegroundService(Intent(c, MusiService::class.java)) }.onFailure { Log.err("서비스 시작", it) } }
        /** 소리 보내기 허락을 받은 뒤 (Android 는 서비스가 먼저 떠 있어야 소리를 넘겨줌) */
        fun capture(c: Context, data: Intent, devs: Array<String>) { c.startForegroundService(Intent(c, MusiService::class.java).setAction("capture").putExtra("data", data).putExtra("devs", devs)) }
        @Volatile var askWaiting = false; private set
        private fun nm(c: Context) = c.getSystemService(NotificationManager::class.java)
        /** 화면이 꺼져 있거나 다른 앱을 보는 중: 알림을 누르면 음악 앱이 열리게 */
        fun askOpen(i: Intent, tr: Track) {
            val c = Kv.ctx; askWaiting = true; asked = i; val pi = PendingIntent.getActivity(c, 40, Intent(c, MainActivity::class.java).setAction("go").addFlags(Intent.FLAG_ACTIVITY_NEW_TASK), PendingIntent.FLAG_UPDATE_CURRENT or PendingIntent.FLAG_IMMUTABLE)
            nm(c).notify(ASK, Notification.Builder(c, "ask").setSmallIcon(R.drawable.ic_stat).setContentTitle(t("여기서 이어 듣기", "Continue listening here")).setContentText(tr.title + (if (tr.artist != "") " · " + tr.artist else "")).setContentIntent(pi).setAutoCancel(true).setTimeoutAfter(120_000).setCategory(Notification.CATEGORY_RECOMMENDATION).setFullScreenIntent(pi, true).build())
        }
        /** 알림을 눌렀을 때 열 것 (밖에서 온 인텐트를 열지 않도록 메모리에만 둠) */
        private var asked: Intent? = null
        fun takeAsked(): Intent? = asked.also { asked = null }
        fun askDone() { askWaiting = false; nm(Kv.ctx).cancel(ASK) }
        fun askJoin(name: String) { val c = Kv.ctx; if (!MainActivity.visible) nm(c).notify(JOIN, Notification.Builder(c, "ask").setSmallIcon(R.drawable.ic_stat).setContentTitle("MusiConnect").setContentText(t("$name 에서 함께 듣자고 합니다", "$name invites you to listen together")).setContentIntent(open(c)).setAutoCancel(true).setTimeoutAfter(60_000).build()) }
        private fun open(c: Context) = PendingIntent.getActivity(c, 1, Intent(c, MainActivity::class.java), PendingIntent.FLAG_IMMUTABLE)
        fun stopIfIdle() { me?.let { if (!it.needed()) it.quit() } }
    }
    private lateinit var ms: MediaSession; private var types = -1; private var wl: PowerManager.WakeLock? = null; private var wf: WifiManager.WifiLock? = null; private var dev: String? = null; private var sid: String? = null; private var vol: VolumeProvider? = null; private var shown = ""
    override fun onBind(i: Intent?) = null
    override fun onCreate() {
        super.onCreate(); me = this
        ms = MediaSession(this, "Midias").apply { setCallback(object : MediaSession.Callback() { override fun onPlay() = go("play"); override fun onPause() = go("pause"); override fun onSkipToNext() = go("next"); override fun onSkipToPrevious() = go("prev"); override fun onSeekTo(p: Long) = go("seek", p / 1000.0); override fun onStop() = go("pause") }); setSessionActivity(open(this@MusiService)) }
        Hub.onChange = { update() }; show()
    }
    private fun go(c: String, v: Any? = null) { dev?.let { Hub.tap(it, sid, c, v) } }
    override fun onStartCommand(i: Intent?, f: Int, id: Int): Int {
        when (i?.action) {
            "capture" -> { show(true); val data = if (Build.VERSION.SDK_INT >= 33) i.getParcelableExtra("data", Intent::class.java) else @Suppress("DEPRECATION") i.getParcelableExtra("data"); val mp = data?.let { runCatching { getSystemService(MediaProjectionManager::class.java).getMediaProjection(Activity.RESULT_OK, it) }.onFailure { e -> Log.err("소리 받기 허락", e) }.getOrNull() }
                if (mp != null) { mp.registerCallback(object : MediaProjection.Callback() { override fun onStop() { if (Hub.jam?.mode == "share") Hub.stopJam() } }, Handler(Looper.getMainLooper())); Hub.startJam(mp, i.getStringArrayExtra("devs")?.toList() ?: emptyList()) } else Hub.say(Hub.why("failed")) }
            "leave" -> { Hub.leave(); Hub.stopJam() }; "again" -> Hub.hearAgain()
            "prev", "next", "play", "pause" -> go(i.action!!)
            else -> show()
        }
        return START_STICKY
    }
    private fun needed() = Hub.jam != null || Hub.guest != null || Sleeper.armed || (Kv.bool("stay", true) && Hub.node.allPeers.isNotEmpty())
    private fun quit() { stopForeground(STOP_FOREGROUND_REMOVE); stopSelf() }
    override fun onDestroy() { me = null; Hub.onChange = {}; ms.release(); locks(false); super.onDestroy() }
    override fun onTaskRemoved(i: Intent?) { if (!needed()) quit() }

    private fun update() { if (me !== this) return; if (!needed() && !MainActivity.visible) { quit(); return }; show() }
    private fun act(a: String, icon: Int, name: String) = Notification.Action.Builder(Icon.createWithResource(this, icon), name, PendingIntent.getService(this, a.hashCode(), Intent(this, MusiService::class.java).setAction(a), PendingIntent.FLAG_IMMUTABLE)).build()
    private fun show(capture: Boolean = false) {
        val g = Hub.guest; val j = Hub.jam; val r = if (Kv.bool("notify.remote", true) && g == null) Hub.remote() else null; val sharing = capture || j?.mode == "share"; val b = Notification.Builder(this, "link").setSmallIcon(R.drawable.ic_stat).setContentIntent(open(this)).setOngoing(true).setShowWhen(false).setOnlyAlertOnce(true).setVisibility(Notification.VISIBILITY_PUBLIC)
        var key: String
        if (g != null || sharing || j != null) {
            val p = if (g != null) g.info?.optJSONObject("now")?.let { com.namulabs.midias.core.Play.from(it) } else j?.nowPlay(); ms.isActive = false; dev = null
            b.setContentTitle(if (g != null) t("${g.name} 와 함께 듣는 중", "Listening together with ${g.name}") else t("MusiConnect 진행 중", "MusiConnect is on")).setContentText(p?.t?.let { it.title + if (it.artist != "") " · " + it.artist else "" } ?: "").addAction(act("leave", R.drawable.ic_stop, if (g != null) t("나가기", "Leave") else t("끝내기", "End"))); val hush = g?.speaker?.focusMute == true; if (hush) b.setContentText(if (Hub.unplugged) t("이어폰이 빠져 소리를 멈췄습니다", "Muted: headphones came off") else t("다른 소리가 나와 조용히 해 두었습니다", "Muted: something else is playing")).addAction(act("again", R.drawable.ic_play, t("다시 듣기", "Listen again"))); key = "c$hush" + g?.sid + j?.sid + p?.t?.key
        } else if (r != null) {
            val (d, p) = r; val art = Hub.artOf(d.id, p.t.art); session(d, p, art); val on = p.playing
            b.setContentTitle(p.t.title).setContentText(p.t.artist).setSubText(d.name).setLargeIcon(art?.let { Icon.createWithData(it, 0, it.size) }).addAction(act("prev", R.drawable.ic_prev, t("이전 곡", "Previous"))).addAction(act(if (on) "pause" else "play", if (on) R.drawable.ic_pause else R.drawable.ic_play, if (on) t("일시 정지", "Pause") else t("재생", "Play"))).addAction(act("next", R.drawable.ic_next, t("다음 곡", "Next"))).setStyle(Notification.MediaStyle().setMediaSession(ms.sessionToken).setShowActionsInCompactView(0, 1, 2)); key = "r" + d.id + p.sid + p.t.key + on + (art != null) + d.name
        } else { ms.isActive = false; dev = null; val n = Hub.node.allLinks.count { !it.guest }; b.setContentTitle(if (n == 0) t("연결할 기기를 기다리는 중", "Waiting for your devices") else t("기기 ${n}대와 연결됨", "Connected to $n device" + if (n == 1) "" else "s")); key = "i$n" }
        val ty = ServiceInfo.FOREGROUND_SERVICE_TYPE_CONNECTED_DEVICE or (if (g?.own == false) ServiceInfo.FOREGROUND_SERVICE_TYPE_MEDIA_PLAYBACK else 0) or if (sharing) ServiceInfo.FOREGROUND_SERVICE_TYPE_MEDIA_PROJECTION else 0; locks(g?.own == false || sharing); key += Kv.ko
        if (ty == types && key == shown) return; shown = key
        try { if (ty != types) { if (Build.VERSION.SDK_INT >= 29) startForeground(ID, b.build(), ty) else startForeground(ID, b.build()); types = ty } else getSystemService(NotificationManager::class.java).notify(ID, b.build()) } catch (e: Exception) { Log.err("알림", e) }
    }
    private fun session(d: Dev, p: com.namulabs.midias.core.Play, art: ByteArray?) {
        dev = d.id; sid = p.sid; var a = 0L; fun can(n: String, f: Long) { if (n in p.can) a = a or f }; can("play", PlaybackState.ACTION_PLAY or PlaybackState.ACTION_PLAY_PAUSE); can("pause", PlaybackState.ACTION_PAUSE or PlaybackState.ACTION_PLAY_PAUSE); can("next", PlaybackState.ACTION_SKIP_TO_NEXT); can("prev", PlaybackState.ACTION_SKIP_TO_PREVIOUS); can("seek", PlaybackState.ACTION_SEEK_TO)
        ms.setMetadata(MediaMetadata.Builder().putString(MediaMetadata.METADATA_KEY_TITLE, p.t.title).putString(MediaMetadata.METADATA_KEY_ARTIST, p.t.artist).putString(MediaMetadata.METADATA_KEY_ALBUM, p.t.album).putLong(MediaMetadata.METADATA_KEY_DURATION, (p.t.dur * 1000).toLong()).apply { art?.let { putBitmap(MediaMetadata.METADATA_KEY_ALBUM_ART, BitmapFactory.decodeByteArray(it, 0, it.size)) } }.build())
        ms.setPlaybackState(PlaybackState.Builder().setActions(a).setState(if (p.playing) PlaybackState.STATE_PLAYING else PlaybackState.STATE_PAUSED, (p.now * 1000).toLong(), if (p.playing) p.rate.toFloat() else 0f).build())
        // 폰의 볼륨 단추가 그 기기의 볼륨을 바꾸게
        if (d.s.vol >= 0) { val v = Math.round(d.s.vol / 4f); val o = vol; if (o == null) { vol = object : VolumeProvider(VOLUME_CONTROL_ABSOLUTE, 25, v) { override fun onSetVolumeTo(x: Int) { currentVolume = x; dev?.let { Hub.tap(it, null, "vol", x * 4) } }; override fun onAdjustVolume(k: Int) { if (k != 0) onSetVolumeTo((currentVolume + k).coerceIn(0, 25)) } }.also { ms.setPlaybackToRemote(it) } } else if (o.currentVolume != v) o.currentVolume = v }
        if (!ms.isActive) ms.isActive = true
    }
    @Suppress("DEPRECATION")
    private fun locks(on: Boolean) {
        if (on == (wl != null)) return
        if (on) { wl = getSystemService(PowerManager::class.java).newWakeLock(PowerManager.PARTIAL_WAKE_LOCK, "Midias:connect").apply { acquire(12 * 3600_000L) }; wf = getSystemService(WifiManager::class.java).createWifiLock(if (Build.VERSION.SDK_INT >= 29) WifiManager.WIFI_MODE_FULL_LOW_LATENCY else WifiManager.WIFI_MODE_FULL_HIGH_PERF, "Midias").apply { runCatching { acquire() } } }
        else { runCatching { wl?.release() }; runCatching { wf?.release() }; wl = null; wf = null }
    }
}
