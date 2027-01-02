package com.namulabs.midias

import androidx.activity.ComponentActivity
import androidx.activity.compose.setContent
import android.os.Bundle
import com.namulabs.midias.core.*
import com.namulabs.midias.ui.*
import com.namulabs.theme.NowLook

// Only in debug builds. No real player or track is used.
class CaptionPreview : ComponentActivity() {
    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        val p = Play(sid="preview",t=Track("화면 시험","예시","예시 OST",140.0),pos=12.0)
        val d = Dev("preview","Test","pc",false,true,DevState(listOf(p)))
        setContent {
            NowLook {
                MidiasAppearance {
                    if (intent.getBooleanExtra("settings",false)) SettingsScreen()
                    else CaptionPanel(d,p,12.0) { finish() }
                }
            }
        }
    }
}
