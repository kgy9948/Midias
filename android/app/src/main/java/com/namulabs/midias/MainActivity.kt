package com.namulabs.midias

import android.content.Intent
import android.os.Bundle
import androidx.activity.ComponentActivity
import androidx.activity.compose.setContent
import androidx.activity.enableEdgeToEdge
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.material3.Surface
import androidx.compose.runtime.*
import androidx.compose.ui.Modifier
import com.namulabs.midias.core.Links
import com.namulabs.midias.core.Track
import com.namulabs.midias.media.Local
import com.namulabs.midias.media.Opener
import com.namulabs.midias.ui.*
import com.namulabs.theme.LocalLook
import com.namulabs.theme.NowLook
import com.namulabs.theme.NowThemes

class MainActivity : ComponentActivity() {
    companion object { @Volatile var visible = false; private set }
    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState); AfterUpdate.korean = { Kv.ko }; AfterUpdate.seen(this); Kv.system(resources.configuration); enableEdgeToEdge(); if (savedInstanceState == null) route(intent)
        setContent { NowLook { Surface(Modifier.fillMaxSize(), color = LocalLook.current.window, contentColor = LocalLook.current.text) { if (Ui.wizard) Wizard() else Root() } } }
        NowBoot.play(this, savedInstanceState, NowThemes.isDark(this))
    }
    override fun onStart() { super.onStart(); visible = true; Hub.node.look(true); Hub.node.retryAll(); if (Local.allowed) Local.attach(); MusiService.start(this) }
    override fun onStop() { visible = false; Hub.node.look(false); MusiService.stopIfIdle(); super.onStop() }
    override fun onResume() { super.onResume(); Ui.tick++; Updater.resumed(this) }
    override fun onNewIntent(i: Intent) { super.onNewIntent(i); route(i) }
    private fun route(i: Intent?) {
        when (i?.action) {
            "go" -> { MusiService.takeAsked()?.let { x -> runCatching { startActivity(x) }.onFailure { x.setPackage(null); runCatching { startActivity(x) } } }; MusiService.askDone() }
            Intent.ACTION_VIEW -> i.dataString?.let { Ui.link = it }
            Intent.ACTION_SEND -> { val x = i.getStringExtra(Intent.EXTRA_TEXT) ?: return; val t = Links.parse(x); if (t == null) Hub.say(t("공유한 내용에서 곡 주소를 찾지 못했습니다.", "No song link was found in what you shared.")) else shared(t, x) }
        }
    }
    /** 음악 앱의 '공유' 로 받은 곡: 지금 듣던 곡이면 주소를 기억하고, 어디서 들을지 물어봄 */
    private fun shared(x: Track, text: String) {
        val p = Local.plays().firstOrNull { (it.app == Opener.YTM || it.app == Opener.YT) == (x.yt != null) && (it.playing || it.pos > 0) }; if (p != null && x.yt != null && p.t.yt == null && p.app == (if (x.video) Opener.YT else Opener.YTM)) com.namulabs.midias.media.TrackMap.learn(p.t, x.yt!!)
        Ui.shared = if (p != null && (p.t.yt == null || p.t.yt == x.yt) && x.url == null) p.t.copy(yt = x.yt, spotify = x.spotify, video = x.video) to p.sid else x to null
    }
}
