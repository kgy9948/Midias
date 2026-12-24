pluginManagement {
    repositories { google(); mavenCentral(); gradlePluginPortal() }
}
dependencyResolutionManagement {
    repositoriesMode.set(RepositoriesMode.FAIL_ON_PROJECT_REPOS)
    repositories { google(); mavenCentral() }
}
rootProject.name = "Midias"
include(":app")
if (providers.gradleProperty("testplayer").isPresent) include(":testplayer")   // 에뮬레이터 시험용 플레이어 (-Ptestplayer)
