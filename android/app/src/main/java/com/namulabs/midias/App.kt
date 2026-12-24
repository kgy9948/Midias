package com.namulabs.midias

import android.app.Application
import android.app.NotificationChannel
import android.app.NotificationManager
import android.content.BroadcastReceiver
import android.content.Context
import android.content.Intent
import com.namulabs.theme.Look
import com.namulabs.theme.NowThemes

class App : Application() {
    override fun onConfigurationChanged(c: android.content.res.Configuration) { super.onConfigurationChanged(c); Kv.system(c) }
    override fun onCreate() {
        super.onCreate(); Kv.init(this); val old = Thread.getDefaultUncaughtExceptionHandler(); Thread.setDefaultUncaughtExceptionHandler { t, e -> Log.err("앱 멈춤", e); old?.uncaughtException(t, e) }
        NowThemes.init(this, Look.simple(false, 0xD1364A), Look.simple(true, 0xDF7482)) { Kv.ko }; Updater.init(this)
        getSystemService(NotificationManager::class.java).apply {
            createNotificationChannel(NotificationChannel("link", t("기기 연결 · 재생 조작", "Connection and playback controls"), NotificationManager.IMPORTANCE_LOW).apply { setShowBadge(false); lockscreenVisibility = android.app.Notification.VISIBILITY_PUBLIC })
            createNotificationChannel(NotificationChannel("ask", t("눌러야 이어지는 것", "Things that need a tap"), NotificationManager.IMPORTANCE_HIGH).apply { description = t("이어 듣기 · MusiConnect 초대", "Continue-here requests and MusiConnect invitations"); setSound(null, null) })
        }
        Hub.start(this)
    }
}

/** 폰을 다시 켜거나 앱을 업데이트한 뒤에도 연결을 이어 감 (설정에서 끌 수 있음) */
class BootReceiver : BroadcastReceiver() {
    override fun onReceive(c: Context, i: Intent) { if ((i.action == Intent.ACTION_BOOT_COMPLETED || i.action == Intent.ACTION_MY_PACKAGE_REPLACED) && Kv.bool("stay", true) && Hub.node.allPeers.isNotEmpty()) MusiService.start(c) }
}
