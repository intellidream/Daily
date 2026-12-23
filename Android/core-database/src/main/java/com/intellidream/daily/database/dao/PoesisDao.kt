package com.intellidream.daily.database.dao

import androidx.room.Dao
import androidx.room.Insert
import androidx.room.OnConflictStrategy
import androidx.room.Query
import com.intellidream.daily.database.entity.PoesisCollectionEntity
import com.intellidream.daily.database.entity.PoesisEntryEntity
import kotlinx.coroutines.flow.Flow

@Dao
interface PoesisDao {
    @Query("SELECT * FROM poesis_collections WHERE isDeleted = 0 ORDER BY sortOrder ASC, title ASC")
    fun observeActiveCollections(): Flow<List<PoesisCollectionEntity>>

    @Query("SELECT * FROM poesis_entries WHERE isDeleted = 0 ORDER BY isPinned DESC, CASE WHEN sortOrder IS NULL THEN 1 ELSE 0 END ASC, sortOrder ASC, writtenAtIso DESC")
    fun observeActiveEntries(): Flow<List<PoesisEntryEntity>>

    @Query("SELECT * FROM poesis_entries WHERE isDeleted = 1 ORDER BY updatedAtIso DESC")
    fun observeTrashedEntries(): Flow<List<PoesisEntryEntity>>

    @Query("DELETE FROM poesis_entries WHERE id = :id")
    suspend fun hardDeleteEntryById(id: String)

    @Query("DELETE FROM poesis_entries WHERE isDeleted = 1")
    suspend fun hardDeleteAllTrashed()

    @Query("SELECT * FROM poesis_entries WHERE isDeleted = 0 ORDER BY isPinned DESC, CASE WHEN sortOrder IS NULL THEN 1 ELSE 0 END ASC, sortOrder ASC, writtenAtIso DESC")
    suspend fun getActiveEntries(): List<PoesisEntryEntity>

    @Query("SELECT * FROM poesis_entries WHERE id = :id LIMIT 1")
    suspend fun getEntryById(id: String): PoesisEntryEntity?

    @Query("SELECT * FROM poesis_collections WHERE isDirty = 1")
    suspend fun getDirtyCollections(): List<PoesisCollectionEntity>

    @Query("SELECT * FROM poesis_entries WHERE isDirty = 1")
    suspend fun getDirtyEntries(): List<PoesisEntryEntity>

    @Insert(onConflict = OnConflictStrategy.REPLACE)
    suspend fun upsertCollection(entity: PoesisCollectionEntity)

    @Insert(onConflict = OnConflictStrategy.REPLACE)
    suspend fun upsertCollections(entities: List<PoesisCollectionEntity>)

    @Insert(onConflict = OnConflictStrategy.REPLACE)
    suspend fun upsertEntry(entity: PoesisEntryEntity)

    @Insert(onConflict = OnConflictStrategy.REPLACE)
    suspend fun upsertEntries(entities: List<PoesisEntryEntity>)

    @Query("UPDATE poesis_collections SET isDirty = 0 WHERE id = :id")
    suspend fun markCollectionClean(id: String)

    @Query("UPDATE poesis_entries SET isDirty = 0 WHERE id = :id")
    suspend fun markEntryClean(id: String)
}
