package com.routineaware.app.edition

import android.app.Service
import android.content.Context
import android.content.Intent
import com.routineaware.app.Graph
import com.routineaware.app.data.ConsentCategory
import kotlinx.serialization.json.JsonObject

/** What running a phone action came to. */
enum class RunResult { DONE, NO_PERMISSION, UNSUPPORTED, FAILED }

/**
 * What differs between the two builds. Each flavour provides `object Edition : EditionApi`
 * (src/fyp/... and src/synapse/...). The FYP build's Edition does nothing: it records only the
 * FYP categories and runs only the five Do Not Disturb and ringer actions.
 */
interface EditionApi {
    /** Starts the build's extra collectors inside the foreground service. */
    fun start(service: Service, graph: Graph) {}

    fun stop(service: Service) {}

    /** Phone states that can be task conditions now (headphones_on, charging, ...). */
    fun states(context: Context): Set<String> = emptySet()

    /** Phone actions this build runs silently, beyond the five built-ins. */
    val silentActions: Set<String> get() = emptySet()

    /**
     * Phone actions that need the user's tap, because Android does not let an app open a screen
     * from the background: the task posts a notification whose tap does it.
     */
    val tapActions: Set<String> get() = emptySet()

    fun run(context: Context, action: String, params: JsonObject): RunResult = RunResult.UNSUPPORTED

    /** The screen to open for a tap action, or null. */
    fun intentFor(context: Context, action: String, params: JsonObject): Intent? = null

    /** The value to restore on undo (brightness), or null when the action cannot be undone. */
    fun snapshot(context: Context, action: String): String? = null

    fun restore(context: Context, action: String, previous: String): Boolean = false

    /** Runtime permissions a category needs, asked for when it is switched on. */
    fun permissionsFor(category: ConsentCategory): List<String> = emptyList()

    /** Rows for the settings screen that open a system screen (label resource, screen). */
    fun setupRows(context: Context): List<Pair<Int, Intent>> = emptyList()

    /** The system screen for special access a category still needs (notification access), or null. */
    fun accessIntent(context: Context, category: ConsentCategory): Intent? = null

    /** Whether the sign-in screen offers "Continue with Google" (full build, client id set). */
    val googleSignIn: Boolean get() = false

    /**
     * A Google ID token for Supabase, or null when the user backed out. [context] must be an
     * activity (the account picker is shown over it); [hashedNonce] is the hex SHA-256 of the
     * nonce later sent to Supabase.
     */
    suspend fun googleIdToken(context: Context, hashedNonce: String): String? = null
}
