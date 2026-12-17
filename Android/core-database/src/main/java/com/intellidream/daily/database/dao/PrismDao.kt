package com.intellidream.daily.database.dao

import androidx.room.Dao
import androidx.room.Insert
import androidx.room.OnConflictStrategy
import androidx.room.Query
import com.intellidream.daily.database.entity.PrismClipEntity
import com.intellidream.daily.database.entity.PrismFolderEntity
import com.intellidream.daily.database.entity.PrismHistoryEntity
import com.intellidream.daily.database.entity.PrismPinnedSiteEntity
import kotlinx.coroutines.flow.Flow

@Dao
interface PrismDao {

    @Query("SELECT * FROM prism_clips WHERE isDeleted = 0 ORDER BY isFavorite DESC, createdAtMs DESC")
    fun observeActiveClips(): Flow<List<PrismClipEntity>>

    @Query("SELECT * FROM prism_clips WHERE id = :id LIMIT 1")
    suspend fun getClipById(id: String): PrismClipEntity?

    @Query("SELECT * FROM prism_clips WHERE isDirty = 1")
    suspend fun getDirtyClips(): List<PrismClipEntity>

    @Insert(onConflict = OnConflictStrategy.REPLACE)
    suspend fun upsertClip(entity: PrismClipEntity)

    @Insert(onConflict = OnConflictStrategy.REPLACE)
    suspend fun upsertClips(entities: List<PrismClipEntity>)

    @Query("SELECT * FROM prism_folders WHERE isDeleted = 0 ORDER BY sortOrder ASC, name COLLATE NOCASE ASC")
    fun observeActiveFolders(): Flow<List<PrismFolderEntity>>

    @Query("SELECT * FROM prism_folders WHERE id = :id LIMIT 1")
    suspend fun getFolderById(id: String): PrismFolderEntity?

    @Query("SELECT * FROM prism_folders WHERE isDeleted = 0")
    suspend fun getActiveFolders(): List<PrismFolderEntity>

    @Query("SELECT * FROM prism_folders WHERE isDirty = 1")
    suspend fun getDirtyFolders(): List<PrismFolderEntity>

    @Insert(onConflict = OnConflictStrategy.REPLACE)
    suspend fun upsertFolder(entity: PrismFolderEntity)

    @Insert(onConflict = OnConflictStrategy.REPLACE)
    suspend fun upsertFolders(entities: List<PrismFolderEntity>)

    @Query("SELECT * FROM prism_pinned_sites WHERE isDeleted = 0 ORDER BY displayOrder ASC")
    fun observeActivePinnedSites(): Flow<List<PrismPinnedSiteEntity>>

    @Query("SELECT * FROM prism_pinned_sites")
    suspend fun getAllPinnedSites(): List<PrismPinnedSiteEntity>

    @Insert(onConflict = OnConflictStrategy.REPLACE)
    suspend fun upsertPinnedSite(entity: PrismPinnedSiteEntity)

    @Insert(onConflict = OnConflictStrategy.REPLACE)
    suspend fun upsertPinnedSites(entities: List<PrismPinnedSiteEntity>)

    // Trash & Hard Purge Queries
    @Query("SELECT * FROM prism_clips WHERE isDeleted = 1 ORDER BY updatedAtMs DESC")
    fun observeTrashedClips(): Flow<List<PrismClipEntity>>

    @Query("SELECT * FROM prism_folders WHERE isDeleted = 1 ORDER BY updatedAtMs DESC")
    fun observeTrashedFolders(): Flow<List<PrismFolderEntity>>

    @Query("SELECT * FROM prism_pinned_sites WHERE isDeleted = 1 ORDER BY updatedAtMs DESC")
    fun observeTrashedPinnedSites(): Flow<List<PrismPinnedSiteEntity>>

    @Query("SELECT * FROM prism_pinned_sites WHERE id = :id LIMIT 1")
    suspend fun getPinnedSiteById(id: String): PrismPinnedSiteEntity?

    @Query("DELETE FROM prism_clips WHERE isDeleted = 1 AND id IN (:ids)")
    suspend fun hardDeleteTrashedClipsByIds(ids: List<String>)

    @Query("DELETE FROM prism_folders WHERE isDeleted = 1 AND id IN (:ids)")
    suspend fun hardDeleteTrashedFoldersByIds(ids: List<String>)

    @Query("DELETE FROM prism_pinned_sites WHERE isDeleted = 1 AND id IN (:ids)")
    suspend fun hardDeleteTrashedPinsByIds(ids: List<String>)

    @Query("DELETE FROM prism_clips WHERE isDeleted = 1")
    suspend fun hardDeleteAllTrashedClips()

    @Query("DELETE FROM prism_folders WHERE isDeleted = 1")
    suspend fun hardDeleteAllTrashedFolders()

    @Query("DELETE FROM prism_pinned_sites WHERE isDeleted = 1")
    suspend fun hardDeleteAllTrashedPins()

    @Query("DELETE FROM prism_clips WHERE isDeleted = 1 AND updatedAtMs < :cutoffMs")
    suspend fun pruneExpiredTrashedClips(cutoffMs: Long)

    @Query("DELETE FROM prism_folders WHERE isDeleted = 1 AND updatedAtMs < :cutoffMs")
    suspend fun pruneExpiredTrashedFolders(cutoffMs: Long)

    @Query("DELETE FROM prism_pinned_sites WHERE isDeleted = 1 AND updatedAtMs < :cutoffMs")
    suspend fun pruneExpiredTrashedPins(cutoffMs: Long)

    // Local History Queries (Zero Cloud Egress)
    @Query("SELECT * FROM prism_history ORDER BY lastVisitedAtMs DESC LIMIT 1000")
    fun observeHistory(): Flow<List<PrismHistoryEntity>>

    @Query("SELECT * FROM prism_history WHERE normalizedUrl = :normalizedUrl LIMIT 1")
    suspend fun getHistoryByNormalizedUrl(normalizedUrl: String): PrismHistoryEntity?

    @Insert(onConflict = OnConflictStrategy.REPLACE)
    suspend fun upsertHistory(entity: PrismHistoryEntity)

    @Query("DELETE FROM prism_history WHERE id = :id")
    suspend fun deleteHistoryById(id: String)

    @Query("DELETE FROM prism_history WHERE lastVisitedAtMs >= :sinceMs")
    suspend fun deleteHistorySince(sinceMs: Long)

    @Query("DELETE FROM prism_history")
    suspend fun deleteAllHistory()

    @Query("DELETE FROM prism_history WHERE lastVisitedAtMs < :cutoffMs")
    suspend fun pruneHistoryOlderThan(cutoffMs: Long)

    @Query("DELETE FROM prism_history WHERE id NOT IN (SELECT id FROM prism_history ORDER BY lastVisitedAtMs DESC LIMIT :limit)")
    suspend fun trimHistoryToLimit(limit: Int)
}
