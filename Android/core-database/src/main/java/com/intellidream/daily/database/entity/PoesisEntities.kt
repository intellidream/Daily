package com.intellidream.daily.database.entity

import androidx.room.Entity
import androidx.room.PrimaryKey

@Entity(tableName = "poesis_collections")
data class PoesisCollectionEntity(
    @PrimaryKey val id: String,
    val userId: String? = null,
    val title: String,
    val description: String = "",
    val icon: String = "book.closed",
    val colorHex: String = "#A78BFA",
    val sortOrder: Int = 0,
    val isDeleted: Boolean = false,
    val createdAtIso: String,
    val updatedAtIso: String,
    val isDirty: Boolean = false
)

@Entity(tableName = "poesis_entries")
data class PoesisEntryEntity(
    @PrimaryKey val id: String,
    val userId: String? = null,
    val collectionId: String? = null,
    val entryKind: String = "poem",
    val title: String = "",
    val subtitle: String = "",
    val body: String = "",
    val excerpt: String = "",
    val language: String = "ro",
    val mood: String? = null,
    val tagsJson: String = "[]",
    val styleJson: String = "{}",
    val contextMetaJson: String? = null,
    val sourceTagdosNoteId: String? = null,
    val sourcePrismClipId: String? = null,
    val wordCount: Int = 0,
    val stanzaCount: Int = 0,
    val isPinned: Boolean = false,
    val isFavorite: Boolean = false,
    val isVeiled: Boolean = false,
    val isDraft: Boolean = false,
    val isDeleted: Boolean = false,
    val sortOrder: Double? = null,
    val writtenAtIso: String,
    val createdAtIso: String,
    val updatedAtIso: String,
    val isDirty: Boolean = false
)
