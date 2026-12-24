// 에뮬레이터에서만 쓰는 가짜 음악 앱 (배포하지 않음)
plugins { id("com.android.application"); id("org.jetbrains.kotlin.android") }
android {
    namespace = "com.namulabs.testplayer"; compileSdk = 35
    defaultConfig { applicationId = "com.namulabs.testplayer"; minSdk = 26; targetSdk = 35; versionCode = 1; versionName = "1" }
    compileOptions { sourceCompatibility = JavaVersion.VERSION_17; targetCompatibility = JavaVersion.VERSION_17 }; kotlinOptions { jvmTarget = "17" }
}
