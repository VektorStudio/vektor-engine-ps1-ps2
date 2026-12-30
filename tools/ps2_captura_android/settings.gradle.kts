// O app de captura do ecossistema (docs/ps2/ECOSSISTEMA_CAPTURA.md, fase C): PS2Scan3D.
pluginManagement {
    repositories {
        google()
        mavenCentral()
        gradlePluginPortal()
    }
}
dependencyResolutionManagement {
    repositoriesMode.set(RepositoriesMode.FAIL_ON_PROJECT_REPOS)
    repositories {
        google()
        mavenCentral()
    }
}
rootProject.name = "PS2Scan3D"
include(":app")
