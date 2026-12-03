package com.routineaware.app.learn

import androidx.room.Dao
import androidx.room.Entity
import androidx.room.Insert
import androidx.room.OnConflictStrategy
import androidx.room.PrimaryKey
import androidx.room.Query
import androidx.room.Upsert
import java.util.UUID
import kotlinx.coroutines.flow.Flow

/** A learned routine as stored on the phone; mirrors the server's `routines`. */
@Entity(tableName = "routines")
data class RoutineRow(
    @PrimaryKey val id: String,
    val activity: String,
    /** ISO weekday, Monday = 1. */
    val weekday: Int,
    val hour: Int,
    val placeId: String?,
    val support: Double,
    val confidence: Double,
    val count: Int,
    val medianMinute: Int,
    val medianDurationMin: Int,
    val active: Boolean,
    val verdict: String?,
    val updatedAt: Long,
    val uploaded: Boolean,
) {
    companion object {
        fun idFor(activity: String, weekday: Int, hour: Int, placeId: String?): String =
            UUID.nameUUIDFromBytes("routine|$activity|$weekday|$hour|${placeId ?: "*"}".toByteArray()).toString()
    }
}

/** A learned or seeded task with its autonomy state; mirrors the server's `task_rules`. */
@Entity(tableName = "task_rules")
data class TaskRow(
    @PrimaryKey val id: String,
    val action: String,
    val placeId: String?,
    val bucket: Int?,
    val calendarBusy: Boolean?,
    val source: String,
    val support: Double?,
    val confidence: Double?,
    val count: Int?,
    val level: String,
    /** The highest level the student allows; the earned level never goes above it. */
    val maxLevel: String,
    val accepted: Int,
    val rejected: Int,
    val observed: Int,
    val lockedUntil: Long,
    val active: Boolean,
    val verdict: String?,
    val updatedAt: Long,
    val uploaded: Boolean,
) {
    val context: RuleContext get() = RuleContext(placeId, bucket, calendarBusy)
    val taskAction: TaskAction get() = TaskAction.entries.first { it.key == action }

    val autonomy: Autonomy
        get() = Autonomy(Level.entries.first { it.key == level }, accepted, rejected, observed, lockedUntil)

    /** What the task may do now: its earned level, capped by the student's choice. */
    val effectiveLevel: Level
        get() = minOf(autonomy.level, Level.entries.first { it.key == maxLevel })

    fun with(a: Autonomy, now: Long) = copy(
        level = a.level.key, accepted = a.accepted, rejected = a.rejected, observed = a.observed,
        lockedUntil = a.lockedUntil, updatedAt = now, uploaded = false,
    )

    companion object {
        fun idFor(action: TaskAction, c: RuleContext): String =
            UUID.nameUUIDFromBytes(
                "task|${action.key}|${c.placeId ?: "*"}|${c.bucket ?: "*"}|${c.calendarBusy ?: "*"}".toByteArray()
            ).toString()
    }
}

/** One step of the rule engine; mirrors the server's `action_log`. */
@Entity(tableName = "action_log")
data class ActionLogRow(
    @PrimaryKey val id: String,
    val ruleId: String?,
    val action: String,
    val level: String?,
    val outcome: String,
    val conditionMetAt: Long?,
    val at: Long,
    val placeId: String?,
    val studyDay: Int?,
    val automationOn: Boolean?,
    val uploaded: Boolean = false,
)

@Dao
interface LearnedDao {
    @Query("select * from routines")
    suspend fun routines(): List<RoutineRow>

    @Query("select * from routines where active = 1 order by weekday, hour")
    fun observeRoutines(): Flow<List<RoutineRow>>

    @Upsert
    suspend fun upsertRoutines(rows: List<RoutineRow>)

    @Query("update routines set verdict = :verdict, updatedAt = :now, uploaded = 0 where id = :id")
    suspend fun setRoutineVerdict(id: String, verdict: String?, now: Long)

    @Query("select * from task_rules")
    suspend fun tasks(): List<TaskRow>

    @Query("select * from task_rules where id = :id")
    suspend fun task(id: String): TaskRow?

    @Query("select * from task_rules where active = 1 order by action")
    fun observeTasks(): Flow<List<TaskRow>>

    @Upsert
    suspend fun upsertTasks(rows: List<TaskRow>)

    @Query("update task_rules set verdict = :verdict, updatedAt = :now, uploaded = 0 where id = :id")
    suspend fun setTaskVerdict(id: String, verdict: String?, now: Long)

    @Query("update task_rules set maxLevel = :maxLevel, updatedAt = :now, uploaded = 0 where id = :id")
    suspend fun setMaxLevel(id: String, maxLevel: String, now: Long)

    @Insert(onConflict = OnConflictStrategy.IGNORE)
    suspend fun log(row: ActionLogRow)

    @Query("select * from routines where uploaded = 0")
    suspend fun routinesToUpload(): List<RoutineRow>

    @Query("update routines set uploaded = 1 where id = :id and updatedAt = :updatedAt")
    suspend fun routineUploaded(id: String, updatedAt: Long)

    @Query("select * from task_rules where uploaded = 0")
    suspend fun tasksToUpload(): List<TaskRow>

    @Query("update task_rules set uploaded = 1 where id = :id and updatedAt = :updatedAt")
    suspend fun taskUploaded(id: String, updatedAt: Long)

    @Query("select * from action_log where uploaded = 0 order by at limit 200")
    suspend fun logToUpload(): List<ActionLogRow>

    @Query("update action_log set uploaded = 1 where id in (:ids)")
    suspend fun logUploaded(ids: List<String>)

    @Query("delete from routines")
    suspend fun deleteRoutines()

    @Query("delete from task_rules")
    suspend fun deleteTasks()

    @Query("delete from action_log")
    suspend fun deleteLog()
}
