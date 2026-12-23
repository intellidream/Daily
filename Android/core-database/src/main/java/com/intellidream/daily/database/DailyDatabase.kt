package com.intellidream.daily.database

import android.content.Context
import androidx.room.Database
import androidx.room.Room
import androidx.room.RoomDatabase
import androidx.room.migration.Migration
import androidx.sqlite.db.SupportSQLiteDatabase
import com.intellidream.daily.database.dao.HabitLogDao
import com.intellidream.daily.database.dao.HealthDailySummaryDao
import com.intellidream.daily.database.dao.HealthTelemetryDao
import com.intellidream.daily.database.dao.NewsDao
import com.intellidream.daily.database.dao.PoesisDao
import com.intellidream.daily.database.dao.PrismDao
import com.intellidream.daily.database.dao.SmartLedgerDao
import com.intellidream.daily.database.dao.TagdosDao
import com.intellidream.daily.database.dao.VitalMetricDao
import com.intellidream.daily.database.entity.CachedFeedArticleEntity
import com.intellidream.daily.database.entity.HabitLogEntity
import com.intellidream.daily.database.entity.HealthDailySummaryEntity
import com.intellidream.daily.database.entity.HealthTelemetryEntity
import com.intellidream.daily.database.entity.PoesisCollectionEntity
import com.intellidream.daily.database.entity.PoesisEntryEntity
import com.intellidream.daily.database.entity.PrismClipEntity
import com.intellidream.daily.database.entity.PrismFolderEntity
import com.intellidream.daily.database.entity.PrismHistoryEntity
import com.intellidream.daily.database.entity.PrismPinnedSiteEntity
import com.intellidream.daily.database.entity.RssSubscriptionEntity
import com.intellidream.daily.database.entity.SavedArticleEntity
import com.intellidream.daily.database.entity.SmartLedgerEntity
import com.intellidream.daily.database.entity.TagdoQuickNoteEntity
import com.intellidream.daily.database.entity.TagdoStreamEntity
import com.intellidream.daily.database.entity.VitalMetricEntity

@Database(
    entities = [
        HabitLogEntity::class,
        HealthTelemetryEntity::class,
        VitalMetricEntity::class,
        HealthDailySummaryEntity::class,
        SmartLedgerEntity::class,
        TagdoStreamEntity::class,
        TagdoQuickNoteEntity::class,
        RssSubscriptionEntity::class,
        SavedArticleEntity::class,
        CachedFeedArticleEntity::class,
        PrismClipEntity::class,
        PrismFolderEntity::class,
        PrismPinnedSiteEntity::class,
        PrismHistoryEntity::class,
        PoesisCollectionEntity::class,
        PoesisEntryEntity::class
    ],
    version = 15,
    exportSchema = false
)
abstract class DailyDatabase : RoomDatabase() {

    abstract fun habitLogDao(): HabitLogDao
    abstract fun healthTelemetryDao(): HealthTelemetryDao
    abstract fun vitalMetricDao(): VitalMetricDao
    abstract fun healthDailySummaryDao(): HealthDailySummaryDao
    abstract fun smartLedgerDao(): SmartLedgerDao
    abstract fun tagdosDao(): TagdosDao
    abstract fun newsDao(): NewsDao
    abstract fun prismDao(): PrismDao
    abstract fun poesisDao(): PoesisDao

    companion object {
        @Volatile
        private var INSTANCE: DailyDatabase? = null

        val MIGRATION_9_10 = object : Migration(9, 10) {
            override fun migrate(db: SupportSQLiteDatabase) {
                db.execSQL(
                    """
                    CREATE TABLE IF NOT EXISTS `prism_clips` (
                        `id` TEXT NOT NULL,
                        `userId` TEXT,
                        `clipType` TEXT NOT NULL,
                        `title` TEXT NOT NULL,
                        `sourceUrl` TEXT NOT NULL,
                        `domain` TEXT NOT NULL,
                        `contentText` TEXT NOT NULL,
                        `userNote` TEXT NOT NULL,
                        `tagsCsv` TEXT NOT NULL,
                        `previewImageUrl` TEXT,
                        `storagePath` TEXT,
                        `imageWidth` INTEGER,
                        `imageHeight` INTEGER,
                        `isFavorite` INTEGER NOT NULL,
                        `isDeleted` INTEGER NOT NULL,
                        `tagdosNoteId` TEXT,
                        `createdAtMs` INTEGER NOT NULL,
                        `updatedAtMs` INTEGER NOT NULL,
                        `isDirty` INTEGER NOT NULL,
                        PRIMARY KEY(`id`)
                    )
                    """.trimIndent()
                )
                db.execSQL(
                    """
                    CREATE TABLE IF NOT EXISTS `prism_pinned_sites` (
                        `id` TEXT NOT NULL,
                        `userId` TEXT,
                        `title` TEXT NOT NULL,
                        `url` TEXT NOT NULL,
                        `domain` TEXT NOT NULL,
                        `iconUrl` TEXT,
                        `displayOrder` INTEGER NOT NULL,
                        `isDeleted` INTEGER NOT NULL,
                        `createdAtMs` INTEGER NOT NULL,
                        `updatedAtMs` INTEGER NOT NULL,
                        `isDirty` INTEGER NOT NULL,
                        PRIMARY KEY(`id`)
                    )
                    """.trimIndent()
                )
            }
        }

        val MIGRATION_10_11 = object : Migration(10, 11) {
            override fun migrate(db: SupportSQLiteDatabase) {
                db.execSQL(
                    "ALTER TABLE `tagdos_streams` ADD COLUMN `cluster_reminders_json` TEXT NOT NULL DEFAULT '{}'"
                )
            }
        }

        val MIGRATION_11_12 = object : Migration(11, 12) {
            override fun migrate(db: SupportSQLiteDatabase) {
                db.execSQL(
                    """
                    CREATE TABLE IF NOT EXISTS `prism_folders` (
                        `id` TEXT NOT NULL PRIMARY KEY,
                        `userId` TEXT,
                        `parentId` TEXT,
                        `name` TEXT NOT NULL,
                        `colorHex` TEXT NOT NULL,
                        `sortOrder` INTEGER NOT NULL DEFAULT 0,
                        `isDeleted` INTEGER NOT NULL DEFAULT 0,
                        `createdAtMs` INTEGER NOT NULL,
                        `updatedAtMs` INTEGER NOT NULL,
                        `isDirty` INTEGER NOT NULL DEFAULT 0
                    )
                    """.trimIndent()
                )
                db.execSQL("ALTER TABLE `prism_clips` ADD COLUMN `folderId` TEXT")
            }
        }

        val MIGRATION_12_13 = object : Migration(12, 13) {
            override fun migrate(db: SupportSQLiteDatabase) {
                db.execSQL(
                    """
                    CREATE TABLE IF NOT EXISTS `prism_history` (
                        `id` TEXT NOT NULL PRIMARY KEY,
                        `normalizedUrl` TEXT NOT NULL,
                        `url` TEXT NOT NULL,
                        `title` TEXT NOT NULL,
                        `domain` TEXT NOT NULL,
                        `visitCount` INTEGER NOT NULL DEFAULT 1,
                        `lastVisitedAtMs` INTEGER NOT NULL
                    )
                    """.trimIndent()
                )
            }
        }

        val MIGRATION_14_15 = object : Migration(14, 15) {
            override fun migrate(db: SupportSQLiteDatabase) {
                db.execSQL("ALTER TABLE `poesis_entries` ADD COLUMN `sortOrder` REAL")
            }
        }

        val MIGRATION_13_14 = object : Migration(13, 14) {
            override fun migrate(db: SupportSQLiteDatabase) {
                db.execSQL(
                    """
                    CREATE TABLE IF NOT EXISTS `poesis_collections` (
                        `id` TEXT NOT NULL PRIMARY KEY,
                        `userId` TEXT,
                        `title` TEXT NOT NULL,
                        `description` TEXT NOT NULL,
                        `icon` TEXT NOT NULL,
                        `colorHex` TEXT NOT NULL,
                        `sortOrder` INTEGER NOT NULL,
                        `isDeleted` INTEGER NOT NULL,
                        `createdAtIso` TEXT NOT NULL,
                        `updatedAtIso` TEXT NOT NULL,
                        `isDirty` INTEGER NOT NULL
                    )
                    """.trimIndent()
                )
                db.execSQL(
                    """
                    CREATE TABLE IF NOT EXISTS `poesis_entries` (
                        `id` TEXT NOT NULL PRIMARY KEY,
                        `userId` TEXT,
                        `collectionId` TEXT,
                        `entryKind` TEXT NOT NULL,
                        `title` TEXT NOT NULL,
                        `subtitle` TEXT NOT NULL,
                        `body` TEXT NOT NULL,
                        `excerpt` TEXT NOT NULL,
                        `language` TEXT NOT NULL,
                        `mood` TEXT,
                        `tagsJson` TEXT NOT NULL,
                        `styleJson` TEXT NOT NULL,
                        `contextMetaJson` TEXT,
                        `sourceTagdosNoteId` TEXT,
                        `sourcePrismClipId` TEXT,
                        `wordCount` INTEGER NOT NULL,
                        `stanzaCount` INTEGER NOT NULL,
                        `isPinned` INTEGER NOT NULL,
                        `isFavorite` INTEGER NOT NULL,
                        `isVeiled` INTEGER NOT NULL,
                        `isDraft` INTEGER NOT NULL,
                        `isDeleted` INTEGER NOT NULL,
                        `writtenAtIso` TEXT NOT NULL,
                        `createdAtIso` TEXT NOT NULL,
                        `updatedAtIso` TEXT NOT NULL,
                        `isDirty` INTEGER NOT NULL
                    )
                    """.trimIndent()
                )
            }
        }

        fun getDatabase(context: Context): DailyDatabase {
            return INSTANCE ?: synchronized(this) {
                val instance = Room.databaseBuilder(
                    context.applicationContext,
                    DailyDatabase::class.java,
                    "DailyAndroid.db"
                )
                    .addMigrations(MIGRATION_9_10, MIGRATION_10_11, MIGRATION_11_12, MIGRATION_12_13, MIGRATION_13_14, MIGRATION_14_15)
                    .fallbackToDestructiveMigration(dropAllTables = true)
                    .build()
                INSTANCE = instance
                instance
            }
        }
    }
}
