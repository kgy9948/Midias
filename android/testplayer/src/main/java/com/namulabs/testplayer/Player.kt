// 지어낸 곡 세 개를 '재생' 하는 플레이어. 소리는 아주 작은 1 kHz (에뮬레이터는 -no-audio)
package com.namulabs.testplayer

import android.app.*
import android.content.Intent
import android.graphics.Bitmap
import android.media.*
import android.media.session.MediaSession
import android.media.session.PlaybackState
import android.os.Bundle
import android.os.SystemClock
import kotlin.concurrent.thread
import kotlin.math.PI
import kotlin.math.sin

class Main : Activity() {
    override fun onCreate(b: Bundle?) { super.onCreate(b); go(intent) }
    override fun onNewIntent(i: Intent) { super.onNewIntent(i); go(i) }
    private fun go(i: Intent) { startForegroundService(Intent(this, Player::class.java).setData(i.data).putExtra("mode", i.getStringExtra("mode"))) }
}

class Player : Service() {
    private val songs = listOf(Triple("Glass Sea", "Wave Collector", 187), Triple("Dawn Walk", "Tree Shade", 214), Triple("Slow Mailbox", "Tree Shade", 153))
    private lateinit var ms: MediaSession; private var n = 0; private var pos = 0L; private var at = 0L; @Volatile private var on = false; private var id = "aaaaaaaaaa0"
    override fun onBind(i: Intent?) = null
    override fun onCreate() {
        super.onCreate(); getSystemService(NotificationManager::class.java).createNotificationChannel(NotificationChannel("p", "p", NotificationManager.IMPORTANCE_LOW))
        ms = MediaSession(this, "test").apply { isActive = true; setCallback(object : MediaSession.Callback() { override fun onPlay() = set(true); override fun onPause() = set(false); override fun onSkipToNext() { song(n + 1) }; override fun onSkipToPrevious() { song(n + 2) }; override fun onSeekTo(p: Long) { pos = p; at = SystemClock.elapsedRealtime(); tell() } }) }
        thread { val tr = AudioTrack.Builder().setAudioFormat(AudioFormat.Builder().setSampleRate(48000).setEncoding(AudioFormat.ENCODING_PCM_16BIT).setChannelMask(AudioFormat.CHANNEL_OUT_STEREO).build()).setAudioAttributes(AudioAttributes.Builder().setUsage(AudioAttributes.USAGE_MEDIA).setContentType(AudioAttributes.CONTENT_TYPE_MUSIC).build()).build(); tr.play(); val b = ShortArray(960); var k = 0L; while (true) { for (i in 0 until 480) { val v = if (on) (3000 * sin(2 * PI * 1000 * k / 48000)).toInt().toShort() else 0; b[i * 2] = v; b[i * 2 + 1] = v; k++ }; tr.write(b, 0, b.size) } }
    }
    private fun now() = if (on) pos + SystemClock.elapsedRealtime() - at else pos
    private fun set(v: Boolean) { pos = now(); at = SystemClock.elapsedRealtime(); on = v; tell() }
    private fun song(k: Int) { n = k % 3; id = "aaaaaaaaaa$n"; pos = 0; at = SystemClock.elapsedRealtime(); tell() }
    override fun onStartCommand(i: Intent?, f: Int, s: Int): Int {
        startForeground(1, Notification.Builder(this, "p").setSmallIcon(android.R.drawable.ic_media_play).setContentTitle("test").setStyle(Notification.MediaStyle().setMediaSession(ms.sessionToken)).build())
        // 앱들의 버릇: buffer = 불러오느라 멈춤 · late = 곡 이름이 먼저 바뀌고 위치는 1.5초 뒤에
        when (i?.getStringExtra("mode")) {
            "buffer" -> { val p = now(); ms.setPlaybackState(state(PlaybackState.STATE_BUFFERING, p)); pos = p; at = SystemClock.elapsedRealtime(); on = false; return START_NOT_STICKY }
            "late" -> { n = (n + 1) % 3; id = "aaaaaaaaaa$n"; meta(); pos = 0; at = SystemClock.elapsedRealtime(); on = true; android.os.Handler(mainLooper).postDelayed({ tell() }, 1500); return START_NOT_STICKY }
        }
        i?.data?.let { u -> id = u.getQueryParameter("v") ?: id; n = id.last().digitToIntOrNull()?.rem(3) ?: 0; pos = 0 }; at = SystemClock.elapsedRealtime(); on = true; tell(); return START_NOT_STICKY
    }
    private fun tell() { meta(); ms.setPlaybackState(state(if (on) PlaybackState.STATE_PLAYING else PlaybackState.STATE_PAUSED, now())) }
    private fun meta() {
        val (t, a, d) = songs[n]; val art = Bitmap.createBitmap(200, 200, Bitmap.Config.ARGB_8888).apply { eraseColor(listOf(0xFF2BB58F, 0xFFE58A5A, 0xFF6A5AE5)[n].toInt()) }
        ms.setMetadata(MediaMetadata.Builder().putString(MediaMetadata.METADATA_KEY_TITLE, t).putString(MediaMetadata.METADATA_KEY_ARTIST, a).putString(MediaMetadata.METADATA_KEY_ALBUM, "Album").putString(MediaMetadata.METADATA_KEY_MEDIA_URI, "https://music.youtube.com/watch?v=$id").putLong(MediaMetadata.METADATA_KEY_DURATION, d * 1000L).putBitmap(MediaMetadata.METADATA_KEY_ALBUM_ART, art).build())
    }
    private fun state(s: Int, p: Long) = PlaybackState.Builder().setActions(PlaybackState.ACTION_PLAY or PlaybackState.ACTION_PAUSE or PlaybackState.ACTION_PLAY_PAUSE or PlaybackState.ACTION_SKIP_TO_NEXT or PlaybackState.ACTION_SKIP_TO_PREVIOUS or PlaybackState.ACTION_SEEK_TO).setState(s, p, if (s == PlaybackState.STATE_PLAYING) 1f else 0f).build()
}
