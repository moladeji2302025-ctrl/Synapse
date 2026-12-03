package com.routineaware.app.location

import androidx.room.Dao
import androidx.room.Entity
import androidx.room.Insert
import androidx.room.OnConflictStrategy
import androidx.room.PrimaryKey
import androidx.room.Query
import androidx.room.Upsert
import kotlinx.coroutines.flow.Flow

/** A raw position reading. Stays on the phone; only places built from readings upload. */
@Entity(tableName = "location_readings")
data class LocationReading(
    @PrimaryKey val ts: Long,
    val lat: Double,
    val lon: Double,
    val accuracy: Float,
)

/** A place found by clustering, named once by the user. Mirrors the server's `places` row. */
@Entity(tableName = "places")
data class Place(
    @PrimaryKey val id: String,
    val label: String?,
    val lat: Double,
    val lon: Double,
    val radiusM: Double,
    val updatedAt: Long,
    val uploaded: Boolean,
)

@Dao
interface PlaceDao {
    @Insert(onConflict = OnConflictStrategy.REPLACE)
    suspend fun insertReading(reading: LocationReading)

    @Query("select * from location_readings where ts >= :since and accuracy <= :maxAccuracy order by ts")
    suspend fun readingsSince(since: Long, maxAccuracy: Float): List<LocationReading>

    @Query("delete from location_readings where ts < :before")
    suspend fun deleteReadingsBefore(before: Long)

    @Query("delete from location_readings")
    suspend fun deleteAllReadings()

    @Query("select * from places")
    suspend fun places(): List<Place>

    @Query("select * from places order by label is null, label")
    fun observePlaces(): Flow<List<Place>>

    @Upsert
    suspend fun upsert(places: List<Place>)

    @Query("update places set label = :label, updatedAt = :now, uploaded = 0 where id = :id")
    suspend fun rename(id: String, label: String?, now: Long)

    @Query("select * from places where uploaded = 0")
    suspend fun notUploaded(): List<Place>

    /** Marks a place uploaded only if it has not changed since it was read for upload. */
    @Query("update places set uploaded = 1 where id = :id and updatedAt = :updatedAt")
    suspend fun markUploaded(id: String, updatedAt: Long)

    @Query("delete from places")
    suspend fun deleteAllPlaces()
}
