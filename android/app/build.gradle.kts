import java.util.Properties
import org.jetbrains.kotlin.gradle.dsl.JvmTarget

plugins {
    id("com.android.application")
    id("org.jetbrains.kotlin.android")
    id("org.jetbrains.kotlin.plugin.compose")
    id("org.jetbrains.kotlin.plugin.serialization")
    id("com.google.devtools.ksp")
}

// Supabase settings come from android/local.properties (git-ignored):
//   supabase.url=https://<project>.supabase.co
//   supabase.anonKey=<anon public key>
//   google.webClientId=<web OAuth client id>   (full build only: "Continue with Google")
val local = Properties().apply {
    rootProject.file("local.properties").takeIf { it.exists() }?.inputStream()?.use { load(it) }
}

android {
    namespace = "com.routineaware.app"
    compileSdk = 36

    defaultConfig {
        applicationId = "com.routineaware.app"
        minSdk = 29
        targetSdk = 36
        versionCode = 1
        versionName = "0.1"
        buildConfigField("String", "SUPABASE_URL", "\"${local.getProperty("supabase.url", "")}\"")
        buildConfigField("String", "SUPABASE_ANON_KEY", "\"${local.getProperty("supabase.anonKey", "")}\"")
    }

    // Two builds of one project: "fyp" is the final year project submission (the five Do Not
    // Disturb and ringer tasks, unchanged); "synapse" is the full product (every phone category,
    // more actions, tasks across devices). Full-only code is gated by BuildConfig.FULL, and
    // full-only permissions and services live in src/synapse/AndroidManifest.xml.
    flavorDimensions += "edition"
    productFlavors {
        create("fyp") {
            dimension = "edition"
            buildConfigField("boolean", "FULL", "false")
        }
        create("synapse") {
            dimension = "edition"
            applicationId = "app.synapse.android"
            buildConfigField("boolean", "FULL", "true")
            // The web OAuth client that Supabase's Google provider uses; blank hides the button.
            buildConfigField("String", "GOOGLE_WEB_CLIENT_ID", "\"${local.getProperty("google.webClientId", "")}\"")
        }
    }

    buildFeatures {
        compose = true
        buildConfig = true
    }

    compileOptions {
        sourceCompatibility = JavaVersion.VERSION_17
        targetCompatibility = JavaVersion.VERSION_17
    }

    testOptions {
        unitTests.isReturnDefaultValues = true
    }
}

kotlin {
    compilerOptions { jvmTarget.set(JvmTarget.JVM_17) }
}

// The face is the web's own face.js and moods.js, copied into the full build's assets so the phone
// runs the same code as the web and the PC (never copied into the FYP build).
val copyFace by tasks.registering(Copy::class) {
    from(rootProject.file("../web/src/face")) { include("face.js", "moods.js") }
    into(layout.buildDirectory.dir("generated/face/face"))
}
android.sourceSets.getByName("synapse").assets.srcDir(layout.buildDirectory.dir("generated/face"))
tasks.configureEach { if (name.startsWith("merge") && name.endsWith("SynapseAssets")) dependsOn(copyFace) }

dependencies {
    implementation("androidx.core:core-ktx:1.17.0")
    implementation("androidx.activity:activity-compose:1.11.0")
    implementation("androidx.compose.ui:ui:1.9.4")
    implementation("androidx.compose.foundation:foundation:1.9.4")
    implementation("androidx.compose.material3:material3:1.4.0")
    implementation("androidx.compose.ui:ui-tooling-preview:1.9.4")
    implementation("androidx.lifecycle:lifecycle-runtime-compose:2.9.4")

    implementation("androidx.room:room-runtime:2.8.5")
    implementation("androidx.room:room-ktx:2.8.5")
    ksp("androidx.room:room-compiler:2.8.5")

    implementation("androidx.work:work-runtime-ktx:2.10.5")
    implementation("com.squareup.okhttp3:okhttp:4.12.0")
    implementation("com.google.android.gms:play-services-location:21.3.0")
    implementation("org.jetbrains.kotlinx:kotlinx-serialization-json:1.8.1")
    implementation("org.jetbrains.kotlinx:kotlinx-coroutines-android:1.10.2")

    // Google sign-in, full build only (Credential Manager).
    "synapseImplementation"("androidx.credentials:credentials:1.5.0")
    "synapseImplementation"("androidx.credentials:credentials-play-services-auth:1.5.0")
    "synapseImplementation"("com.google.android.libraries.identity.googleid:googleid:1.1.1")

    testImplementation("junit:junit:4.13.2")
}
