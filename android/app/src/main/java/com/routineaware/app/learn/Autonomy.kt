package com.routineaware.app.learn

/** How much a learned task may do on its own. */
enum class Level(val key: String) {
    SUGGEST("suggest"),
    ASK_FIRST("ask_first"),
    ALWAYS("always");

    val lower: Level get() = entries[(ordinal - 1).coerceAtLeast(0)]
}

data class AutonomyRules(
    /** Observed occurrences before a suggestion may become ask-first. */
    val askFirstAfterObserved: Int = 3,
    /** Posterior mean acceptance needed for always. */
    val alwaysAtMean: Double = 0.85,
    /** Answers needed before always, however high the mean. */
    val alwaysAfterResponses: Int = 6,
    /** After a cancel or undo, no rise for this long. */
    val lockMs: Long = 7 * 86_400_000L,
)

/**
 * Earned autonomy for one task (FYP definition, "Earned autonomy").
 *
 * The chance that the student accepts the task is modelled as Beta(1 + accepted, 1 + rejected),
 * starting from the uniform prior Beta(1, 1); its mean is (accepted + 1) / (responses + 2). A
 * task starts at suggest, moves to ask-first after 3 observed occurrences, and to always when the
 * mean reaches 0.85 with at least 6 answers. It rises at most one level per event. A cancel or
 * undo counts as a rejection, drops the task one level and blocks any rise for a week.
 */
data class Autonomy(
    val level: Level = Level.SUGGEST,
    val accepted: Int = 0,
    val rejected: Int = 0,
    val observed: Int = 0,
    val lockedUntil: Long = 0,
) {
    val responses: Int get() = accepted + rejected
    val mean: Double get() = (accepted + 1.0) / (responses + 2.0)

    /** The task's context occurred and the student did the action (or would have). */
    fun observe(now: Long, r: AutonomyRules = AutonomyRules()) = copy(observed = observed + 1).rise(now, r)

    /**
     * The student said yes to a suggestion or an ask-first prompt, or let an action run. A yes is
     * also an occurrence of the task, so a task the student always accepts from its suggestion
     * still reaches ask-first.
     */
    fun accept(now: Long, r: AutonomyRules = AutonomyRules()) =
        copy(accepted = accepted + 1, observed = observed + 1).rise(now, r)

    /** The student said no to a suggestion or prompt. Lowers the mean; the level stays. */
    fun reject() = copy(rejected = rejected + 1)

    /** The student cancelled an announced action or undid one that ran. */
    fun cancelOrUndo(now: Long, r: AutonomyRules = AutonomyRules()) =
        copy(rejected = rejected + 1, level = level.lower, lockedUntil = now + r.lockMs)

    private fun rise(now: Long, r: AutonomyRules): Autonomy {
        if (now < lockedUntil) return this
        return when (level) {
            Level.SUGGEST -> if (observed >= r.askFirstAfterObserved) copy(level = Level.ASK_FIRST) else this
            Level.ASK_FIRST ->
                if (mean >= r.alwaysAtMean && responses >= r.alwaysAfterResponses) copy(level = Level.ALWAYS) else this
            Level.ALWAYS -> this
        }
    }
}
