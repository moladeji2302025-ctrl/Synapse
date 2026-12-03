package com.routineaware.app.collect

/** One foreground stretch of one app. Times are epoch milliseconds. */
data class AppSession(val pkg: String, val start: Long, val end: Long)

/** The usage events the sessionizer reads, independent of Android's UsageEvents class. */
sealed interface UsageSignal {
    val ts: Long
    data class Resumed(val pkg: String, override val ts: Long) : UsageSignal
    data class Paused(val pkg: String, override val ts: Long) : UsageSignal
    data class ScreenOff(override val ts: Long) : UsageSignal
}

data class SessionizeResult(
    val sessions: List<AppSession>,
    /** Where the next read should start: the start of a session still open, or `now`. */
    val nextCheckpoint: Long,
)

/**
 * Turns resume and pause events into app sessions.
 *
 * - Moving between screens of the same app (a pause followed within [gapMs] by a resume of
 *   the same app) continues the session instead of splitting it.
 * - A resume of a different app, the screen turning off, or a pause with no resume within
 *   [gapMs] ends the session at the pause.
 * - Sessions shorter than [minMs], and apps in [skip] (this app, home-screen launchers), are
 *   dropped.
 * - A session still open at [now] is not emitted; the checkpoint moves back to its start so
 *   the next read sees it whole.
 */
fun sessionize(
    signals: List<UsageSignal>,
    now: Long,
    skip: Set<String>,
    gapMs: Long = 5_000,
    minMs: Long = 2_000,
): SessionizeResult {
    val out = mutableListOf<AppSession>()
    var openPkg: String? = null
    var openStart = 0L
    var pausedAt: Long? = null

    fun close(end: Long) {
        val pkg = openPkg ?: return
        if (pkg !in skip && end - openStart >= minMs) out += AppSession(pkg, openStart, end)
        openPkg = null
        pausedAt = null
    }

    for (s in signals.sortedBy { it.ts }) {
        // A pause that went stale before this signal ends its session at the pause.
        pausedAt?.let { if (s.ts - it > gapMs) close(it) }
        when (s) {
            is UsageSignal.Resumed -> {
                if (openPkg == s.pkg) {
                    pausedAt = null
                } else {
                    close(pausedAt ?: s.ts)
                    openPkg = s.pkg
                    openStart = s.ts
                }
            }
            is UsageSignal.Paused -> if (s.pkg == openPkg) pausedAt = s.ts
            is UsageSignal.ScreenOff -> close(pausedAt ?: s.ts)
        }
    }
    pausedAt?.let { if (now - it > gapMs) close(it) }

    return SessionizeResult(out, nextCheckpoint = if (openPkg != null) openStart else now)
}
