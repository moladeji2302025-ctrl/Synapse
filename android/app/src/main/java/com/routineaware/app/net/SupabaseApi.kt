package com.routineaware.app.net

import java.io.IOException
import java.util.concurrent.TimeUnit
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.withContext
import kotlinx.serialization.json.Json
import kotlinx.serialization.json.JsonArray
import kotlinx.serialization.json.JsonElement
import kotlinx.serialization.json.jsonArray
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.buildJsonObject
import kotlinx.serialization.json.jsonObject
import kotlinx.serialization.json.jsonPrimitive
import kotlinx.serialization.json.long
import kotlinx.serialization.json.put
import okhttp3.MediaType.Companion.toMediaType
import okhttp3.OkHttpClient
import okhttp3.Request
import okhttp3.RequestBody.Companion.toRequestBody

class ApiException(val code: Int, val body: String) : IOException("HTTP $code: $body") {
    /** A request the server will refuse however often it is retried. */
    val isPermanent: Boolean get() = code in 400..499 && code != 401 && code != 408 && code != 429
}

/**
 * Supabase over plain HTTPS: Auth for sign-in, PostgREST for rows. Every row request carries
 * the user's own access token, so row-level security decides what it may touch. Only the
 * public anon key is in the app; no service key ever is.
 */
class SupabaseApi(baseUrl: String, private val anonKey: String) {
    private val base = baseUrl.trimEnd('/')
    val configured: Boolean get() = base.isNotBlank() && anonKey.isNotBlank()

    private val http = OkHttpClient.Builder().callTimeout(30, TimeUnit.SECONDS).build()
    private val jsonType = "application/json".toMediaType()

    suspend fun signIn(email: String, password: String): Session =
        sessionFrom(
            post(
                "/auth/v1/token?grant_type=password",
                buildJsonObject { put("email", email); put("password", password) }.toString(),
            )
        ) ?: throw IOException("No session in sign-in response")

    /** Returns a session when the project signs users straight in, or null when email confirmation is on. */
    suspend fun signUp(email: String, password: String): Session? =
        sessionFrom(
            post(
                "/auth/v1/signup",
                buildJsonObject { put("email", email); put("password", password) }.toString(),
            )
        )

    /** Signs in with a Google ID token (full build); [nonce] is the raw nonce whose SHA-256 the token carries. */
    suspend fun signInWithIdToken(idToken: String, nonce: String): Session =
        sessionFrom(
            post(
                "/auth/v1/token?grant_type=id_token",
                buildJsonObject { put("provider", "google"); put("id_token", idToken); put("nonce", nonce) }.toString(),
            )
        ) ?: throw IOException("No session in sign-in response")

    suspend fun refresh(refreshToken: String): Session =
        sessionFrom(
            post(
                "/auth/v1/token?grant_type=refresh_token",
                buildJsonObject { put("refresh_token", refreshToken) }.toString(),
            )
        ) ?: throw IOException("No session in refresh response")

    /**
     * Inserts rows into [table]. With [ignoreDuplicates] an existing row (by [onConflict]) is
     * left alone; otherwise it is updated to the new values.
     */
    suspend fun upsert(
        session: Session,
        table: String,
        onConflict: String,
        rows: JsonArray,
        ignoreDuplicates: Boolean,
    ) {
        val resolution = if (ignoreDuplicates) "ignore-duplicates" else "merge-duplicates"
        post(
            "/rest/v1/$table?on_conflict=$onConflict",
            rows.toString(),
            mapOf(
                "Authorization" to "Bearer ${session.accessToken}",
                "Prefer" to "resolution=$resolution,return=minimal",
            ),
        )
    }

    /** Every row of [table] the user can see (their own, by row-level security), page by page. */
    suspend fun selectAll(session: Session, table: String, pageSize: Int = 1000): List<JsonElement> {
        val all = mutableListOf<JsonElement>()
        var offset = 0
        while (true) {
            val text = get("/rest/v1/$table?select=*&limit=$pageSize&offset=$offset", session)
            val page = Json.parseToJsonElement(text).jsonArray
            all.addAll(page)
            if (page.size < pageSize) return all
            offset += pageSize
        }
    }

    /** Rows of [table] matching a PostgREST [query] (for example `select=*&done_at=is.null`). */
    suspend fun select(session: Session, table: String, query: String): List<JsonElement> =
        Json.parseToJsonElement(get("/rest/v1/$table?$query", session)).jsonArray.toList()

    /** Calls a database function (PostgREST RPC) as the user. */
    suspend fun rpc(session: Session, name: String, args: JsonObject) {
        send("POST", "/rest/v1/rpc/$name", args.toString(), mapOf("Authorization" to "Bearer ${session.accessToken}"))
    }

    /** Updates the rows of [table] matching [filter] (for example `id=eq.<uuid>`). */
    suspend fun patch(session: Session, table: String, filter: String, body: JsonObject) {
        send("PATCH", "/rest/v1/$table?$filter", body.toString(), mapOf(
            "Authorization" to "Bearer ${session.accessToken}",
            "Prefer" to "return=minimal",
        ))
    }

    /**
     * Deletes the account and, by cascade, every row the user owns. Runs in the
     * `delete-account` edge function, which holds the service key server-side and deletes only
     * the user named by the caller's own token.
     */
    suspend fun deleteAccount(session: Session) {
        post("/functions/v1/delete-account", "{}", mapOf("Authorization" to "Bearer ${session.accessToken}"))
    }

    private suspend fun get(path: String, session: Session): String = withContext(Dispatchers.IO) {
        val request = Request.Builder()
            .url(base + path)
            .header("apikey", anonKey)
            .header("Authorization", "Bearer ${session.accessToken}")
            .get()
            .build()
        http.newCall(request).execute().use { response ->
            val text = response.body?.string().orEmpty()
            if (!response.isSuccessful) throw ApiException(response.code, text)
            text
        }
    }

    private suspend fun post(
        path: String,
        body: String,
        headers: Map<String, String> = emptyMap(),
    ): String = send("POST", path, body, headers)

    private suspend fun send(
        method: String,
        path: String,
        body: String,
        headers: Map<String, String> = emptyMap(),
    ): String = withContext(Dispatchers.IO) {
        val request = Request.Builder()
            .url(base + path)
            .header("apikey", anonKey)
            .apply { headers.forEach { (k, v) -> header(k, v) } }
            .method(method, body.toRequestBody(jsonType))
            .build()
        http.newCall(request).execute().use { response ->
            val text = response.body?.string().orEmpty()
            if (!response.isSuccessful) throw ApiException(response.code, text)
            text
        }
    }

    private fun sessionFrom(text: String): Session? {
        val obj: JsonObject = Json.parseToJsonElement(text).jsonObject
        val access = obj["access_token"]?.jsonPrimitive?.content ?: return null
        val refresh = obj["refresh_token"]?.jsonPrimitive?.content ?: return null
        val expiresIn = obj["expires_in"]?.jsonPrimitive?.long ?: 3600L
        val userId = obj["user"]?.jsonObject?.get("id")?.jsonPrimitive?.content ?: return null
        return Session(userId, access, refresh, System.currentTimeMillis() + expiresIn * 1000)
    }
}
