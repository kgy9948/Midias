// 이 기기에서 곡을 이어 재생: 공식 링크 · 인텐트로 음악 앱을 열고, 새로 생긴 미디어 세션을 찾아 같은 초로 맞춤
//   화면이 꺼져 있거나 다른 앱을 보는 중이면 Android 가 앱 열기를 막음 → ① 이미 떠 있는 재생에 직접 부탁 ② '다른 앱 위에 표시' 허용 시 바로 열기 ③ 알림을 눌러 열기
package com.namulabs.midias.media

import android.app.SearchManager
import android.content.Context
import android.content.Intent
import android.media.session.PlaybackState
import android.net.Uri
import android.os.Bundle
import android.provider.MediaStore
import android.provider.Settings
import com.namulabs.midias.Kv
import com.namulabs.midias.Log
import com.namulabs.midias.MainActivity
import com.namulabs.midias.MusiService
import com.namulabs.midias.core.*
import kotlinx.coroutines.delay
import kotlin.math.abs

object Opener {
    const val YTM = "com.google.android.apps.youtube.music"; const val YT = "com.google.android.youtube"; const val SPOTIFY = "com.spotify.music"
    private val ctx: Context get() = Kv.ctx
    /** 지금 바로 앱을 열 수 있는지 (아니면 알림을 눌러야 함) */
    val direct get() = MainActivity.visible || Settings.canDrawOverlays(ctx)
    private fun view(u: String, pkg: String?) = Intent(Intent.ACTION_VIEW, Uri.parse(u)).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK).also { if (pkg != null && Local.installed(pkg)) it.setPackage(pkg) }
    fun intentFor(t: Track, pos: Double): Intent? = when {
        t.yt != null -> if (t.video) view(Links.ytWatch(t.yt!!, pos), YT) else view(Links.ytMusic(t.yt!!, pos), YTM)
        t.spotify != null -> if (Local.installed(SPOTIFY)) view(t.spotify!!, SPOTIFY) else view(Links.share(t)!!, null)
        else -> t.url?.let { view(it, null) }
    }
    private fun spotifyLike(app: String) = app.contains("spotify", true)
    /** 제목으로 바로 재생 부탁 (Android 공식 '검색해서 재생') */
    private fun playSearch(t: Track, pkg: String) = Intent(MediaStore.INTENT_ACTION_MEDIA_PLAY_FROM_SEARCH).setPackage(pkg).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK).putExtras(extras(t)).putExtra(SearchManager.QUERY, Links.query(t))
    private fun extras(t: Track) = Bundle().apply { putString(MediaStore.EXTRA_MEDIA_FOCUS, "vnd.android.cursor.item/audio"); putString(MediaStore.EXTRA_MEDIA_TITLE, t.title); putString(MediaStore.EXTRA_MEDIA_ARTIST, t.artist) }
    private fun searchPage(t: Track, app: String) = if (spotifyLike(app)) (if (Local.installed(SPOTIFY)) view("spotify:search:" + Links.enc(Links.query(t)), SPOTIFY) else view("https://open.spotify.com/search/" + Links.enc(Links.query(t)), null)) else view(Links.ytMusicSearch(t), YTM)
    private fun like(a: Track, b: Track): Boolean { val x = Track.norm(a.title); val y = Track.norm(b.title); return x != "" && y != "" && (x.contains(y) || y.contains(x)) }

    /** 앱을 바로 열 수도, 누를 알림을 띄울 수도 없음 (알림을 막아 둠) → 2분 동안 기다리게 하지 않고 바로 말함 */
    private val shut get() = !direct && !androidx.core.app.NotificationManagerCompat.from(ctx).areNotificationsEnabled()
    private fun lost() = if (shut) "denied" else "timeout"
    private suspend fun launch(i: Intent, t: Track, stage: (String) -> Unit): Boolean {
        if (shut) return false
        if (direct) { if (runCatching { ctx.startActivity(i) }.onFailure { Log.err("앱 열기", it) }.isSuccess) return true; i.setPackage(null); return runCatching { ctx.startActivity(i) }.isSuccess }
        stage("tap"); MusiService.askOpen(i, t); for (k in 0 until 240) { delay(500); if (!MusiService.askWaiting) return true; if (Local.plays().any { it.playing && (it.t.same(t) || like(it.t, t)) }) { MusiService.askDone(); return true } }
        MusiService.askDone(); return false
    }

    /** null = 재생 시작됨. 아니면 이유 (need-id · timeout · failed · no-access) */
    suspend fun open(t: Track, pos: Double, adv: Boolean, app: String, stage: (String) -> Unit = {}): String? {
        TrackMap.fill(t); val t0 = Mono.now; fun want() = pos + if (adv) (Mono.now - t0) / 1e9 else 0.0
        val before = Local.plays().associate { it.sid to it.t.key + "|" + it.playing }
        fun fresh(p: Play) = before[p.sid] != p.t.key + "|" + p.playing
        var find = false; val direct = intentFor(t, pos + 1)
        fun pick(): Play? { val l = Local.plays(); return if (find) l.firstOrNull { it.playing && fresh(it) && (it.t.same(t) || like(it.t, t)) } else l.firstOrNull { it.t.same(t) } ?: l.firstOrNull { fresh(it) && like(it.t, t) } ?: if (t.title == "") l.firstOrNull { fresh(it) && it.playing } else null }
        suspend fun wait(sec: Int): Play? { var k = 0; val end = Mono.now + sec * 1_000_000_000L; while (Mono.now - end < 0) { delay(200); val p = pick() ?: continue; if (p.playing) return p; if (k++ % 8 == 3) Local.cmd(p.sid, "play", null) }; return null }
        var cur: Play? = null
        if (direct != null) {
            val pkg = direct.`package`; val c = pkg?.let { Local.controllerOf(it) }
            if (c != null && (c.playbackState?.actions ?: 0) and PlaybackState.ACTION_PLAY_FROM_URI != 0L) { Local.openUri(c, direct.dataString!!); cur = wait(4) }
            if (cur == null) { if (!launch(direct, t, stage)) return if (Opener.direct) "failed" else lost(); if (!Local.allowed) return null; cur = wait(25) }
        } else {
            if (Track.norm(t.title) == "") return "need-id"; val pkg = if (spotifyLike(app)) SPOTIFY else YTM; find = true; val c = Local.controllerOf(pkg)
            if (c != null && (c.playbackState?.actions ?: 0) and PlaybackState.ACTION_PLAY_FROM_SEARCH != 0L) { Local.openSearch(c, Links.query(t), extras(t)); cur = wait(6) }
            val i = playSearch(t, pkg); if (cur == null && i.resolveActivity(ctx.packageManager) != null) { if (!launch(i, t, stage)) return lost(); cur = wait(9) }
            if (cur == null) { if (!launch(searchPage(t, app), t, stage)) return lost(); stage("choose"); cur = wait(140) }
            if (cur != null) (cur.t.yt ?: cur.t.spotify)?.let { TrackMap.learn(t, it) }
        }
        val sid = cur?.sid ?: return "timeout"
        for (k in 0 until 3) { delay(if (k == 0) 700 else 1300); val p = Local.plays().find { it.sid == sid } ?: break; val d = want() - p.now; if (abs(d) < 1.2 || "seek" !in p.can || (p.t.dur > 0 && want() > p.t.dur - 2)) break; Local.cmd(sid, "seek", want() + 0.25) }
        return null
    }

    // ── own 방식: 내 앱의 위치를 주인과 맞춤 ──
    private var cur: Track? = null; private var openAt = 0L; private var seekAt = 0L; private var lead = 0.0; private var check = false; private var busy = false
    suspend fun follow(t: Track, app: String, pos: Double, play: Boolean) {
        if (busy) return; busy = true
        try {
            val now = Mono.now; TrackMap.fill(t); val p = Local.plays().firstOrNull { it.t.same(t) }
            if (p == null) { if (cur?.same(t) == true && now - openAt < 40_000_000_000L) return; cur = t; openAt = now; if (play) open(t, pos, true, app); return }
            cur = t; if (p.playing != play) { Local.cmd(p.sid, if (play) "play" else "pause", null); return }; val diff = p.now - pos
            if (check && now - seekAt > 2_500_000_000L) { check = false; if (abs(diff) < 3) lead = (lead - diff * 0.7).coerceIn(-1.5, 1.5) }
            if (play && abs(diff) > 0.6 && now - seekAt > 5_000_000_000L && "seek" in p.can) { seekAt = now; check = true; Local.cmd(p.sid, "seek", maxOf(0.0, pos + lead)) }
        } finally { busy = false }
    }
}
