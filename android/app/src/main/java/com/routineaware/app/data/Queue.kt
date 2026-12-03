package com.routineaware.app.data

import androidx.room.Dao
import androidx.room.Database
import androidx.room.Entity
import androidx.room.Insert
import androidx.room.OnConflictStrategy
import androidx.room.PrimaryKey
import androidx.room.Query
import androidx.room.RoomDatabase
import com.routineaware.app.learn.ActionLogRow
import com.routineaware.app.learn.LearnedDao
import com.routineaware.app.learn.RoutineRow
import com.routineaware.app.learn.TaskRow
import com.routineaware.app.location.LocationReading
import com.routineaware.app.location.Place
import com.routineaware.app.location.PlaceDao
import kotlinx.coroutines.flow.Flow

/**
 * An event recorded on the phone. `id` becomes the server's `client_event_id`, so a retried
 * upload never inserts the same event twice. Uploaded events stay on the phone for the learners
 * (see Graph.collectNow for how long), marked `uploaded`.
 */
@Entity(tableName = "queued_events")
data class QueuedEvent(
    @PrimaryKey val id: String,
    val category: String,
    val type: String,
    val ts: Long,
    val app: String?,
    val title: String?,
    val payload: String,
    val context: String,
    val uploaded: Boolean = false,
)

@Dao
interface EventDao {
    @Insert(onConflict = OnConflictStrategy.IGNORE)
    suspend fun insert(event: QueuedEvent)

    @Query("select * from queued_events where uploaded = 0 order by ts limit :limit")
    suspend fun oldest(limit: Int): List<QueuedEvent>

    @Query("update queued_events set uploaded = 1 where id in (:ids)")
    suspend fun markUploaded(ids: List<String>)

    @Query("delete from queued_events where id in (:ids)")
    suspend fun delete(ids: List<String>)

    @Query("delete from queued_events where uploaded = 1 and ts < :before")
    suspend fun deleteUploadedBefore(before: Long)

    @Query("select * from queued_events where ts >= :since order by ts")
    suspend fun since(since: Long): List<QueuedEvent>

    @Query("delete from queued_events where category = :category")
    suspend fun deleteCategory(category: String)

    @Query("delete from queued_events")
    suspend fun deleteAll()

    @Query("select count(*) from queued_events where uploaded = 0")
    fun count(): Flow<Int>
}

@Database(
    entities = [
        QueuedEvent::class, LocationReading::class, Place::class,
        RoutineRow::class, TaskRow::class, ActionLogRow::class,
    ],
    version = 1,
    exportSchema = false,
)
abstract class AppDatabase : RoomDatabase() {
    abstract fun events(): EventDao
    abstract fun places(): PlaceDao
    abstract fun learned(): LearnedDao
}
