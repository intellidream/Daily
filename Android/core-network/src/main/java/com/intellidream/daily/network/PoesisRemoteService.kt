package com.intellidream.daily.network

import android.util.Log
import com.intellidream.daily.model.PoesisCollection
import com.intellidream.daily.model.PoesisEntry
import io.github.jan.supabase.postgrest.postgrest
import io.github.jan.supabase.postgrest.query.Order
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.withContext

/**
 * Lean-Egress PostgREST client for Poesis (`PERSONAL LOG // FOLIO`).
 * - ZERO Realtime subscriptions.
 * - Delta pulls using `updated_at > watermark`.
 * - Upserts omit returned body (minimal egress).
 */
class PoesisRemoteService(
    private val clientManager: SupabaseClientManager = SupabaseClientManager
) {
    suspend fun fetchCollectionsDelta(userId: String, watermarkIso: String?): List<PoesisCollection>? =
        withContext(Dispatchers.IO) {
            if (userId.isBlank() || userId == "guest") return@withContext null
            try {
                clientManager.client.postgrest["poesis_collections"].select {
                    filter {
                        eq("user_id", userId)
                        if (!watermarkIso.isNullOrBlank()) {
                            gt("updated_at", watermarkIso)
                        }
                    }
                    order("updated_at", Order.ASCENDING)
                }.decodeList<PoesisCollection>()
            } catch (e: Exception) {
                Log.w(TAG, "fetchCollectionsDelta failed: ${e.message}")
                null
            }
        }

    suspend fun upsertCollection(collection: PoesisCollection): Boolean =
        withContext(Dispatchers.IO) {
            try {
                clientManager.client.postgrest["poesis_collections"].upsert(collection) {
                    onConflict = "id"
                }
                true
            } catch (e: Exception) {
                Log.w(TAG, "upsertCollection failed: ${e.message}")
                false
            }
        }

    suspend fun fetchEntriesDelta(userId: String, watermarkIso: String?): List<PoesisEntry>? =
        withContext(Dispatchers.IO) {
            if (userId.isBlank() || userId == "guest") return@withContext null
            try {
                clientManager.client.postgrest["poesis_entries"].select {
                    filter {
                        eq("user_id", userId)
                        if (!watermarkIso.isNullOrBlank()) {
                            gt("updated_at", watermarkIso)
                        }
                    }
                    order("updated_at", Order.ASCENDING)
                }.decodeList<PoesisEntry>()
            } catch (e: Exception) {
                Log.w(TAG, "fetchEntriesDelta failed: ${e.message}")
                null
            }
        }

    suspend fun upsertEntry(entry: PoesisEntry): Boolean =
        withContext(Dispatchers.IO) {
            try {
                clientManager.client.postgrest["poesis_entries"].upsert(entry) {
                    onConflict = "id"
                }
                true
            } catch (e: Exception) {
                Log.w(TAG, "upsertEntry failed: ${e.message}")
                false
            }
        }

    suspend fun hardDeleteEntry(id: String, userId: String): Boolean =
        withContext(Dispatchers.IO) {
            if (userId.isBlank() || userId == "guest") return@withContext false
            try {
                clientManager.client.postgrest["poesis_entries"].delete {
                    filter {
                        eq("id", id)
                        eq("user_id", userId)
                    }
                }
                true
            } catch (e: Exception) {
                Log.w(TAG, "hardDeleteEntry failed: ${e.message}")
                false
            }
        }

    suspend fun emptyTrashOnServer(userId: String): Boolean =
        withContext(Dispatchers.IO) {
            if (userId.isBlank() || userId == "guest") return@withContext false
            try {
                clientManager.client.postgrest["poesis_entries"].delete {
                    filter {
                        eq("user_id", userId)
                        eq("is_deleted", true)
                    }
                }
                true
            } catch (e: Exception) {
                Log.w(TAG, "emptyTrashOnServer failed: ${e.message}")
                false
            }
        }

    companion object {
        private const val TAG = "PoesisRemoteService"
    }
}
