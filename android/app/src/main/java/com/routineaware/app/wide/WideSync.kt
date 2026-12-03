package com.routineaware.app.wide

import android.content.Context
import com.routineaware.app.Graph
import com.routineaware.app.data.ConsentCategory
import com.routineaware.app.learn.Level
import com.routineaware.app.net.Session
import java.time.Instant
import kotlinx.serialization.json.JsonArray
import kotlinx.serialization.json.JsonElement
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.booleanOrNull
import kotlinx.serialization.json.buildJsonObject
import kotlinx.serialization.json.contentOrNull
import kotlinx.serialization.json.intOrNull
import kotlinx.serialization.json.jsonObject
import kotlinx.serialization.json.jsonPrimitive
import kotlinx.serialization.json.put

/**
 * The full build's exchange with the server, beyond the FYP sync:
 *  - before pushing: consent switched off on the web, and task or routine edits made on the web
 *    (edited_at), are adopted on the phone, so the phone's next push agrees with them;
 *  - after: the wide tasks, their dependencies and the timetable are pulled for [WideEngine];
 *  - every minute ([quick]): triggers this phone sends, the outcomes of triggers it answered,
 *    triggers addressed to it, and the outcomes of triggers it sent.
 */
class WideSync(private val context: Context, private val g: Graph) {
    private val prefs = context.getSharedPreferences("wide_sync", Context.MODE_PRIVATE)

    /** Runs inside Sync.run before the phone pushes consent and tasks. */
    suspend fun pullFirst(session: Session) {
        adoptConsent(session)
        adoptEdits(session)
    }

    /** Runs inside Sync.run after the FYP pushes. */
    suspend fun pullAfter(session: Session) {
        pushRuleChanges(session)
        pullRules(session)
        quick(session)
        runCatching { g.briefs.pull(session) }
    }

    private fun str(o: JsonObject, k: String) = o[k]?.jsonPrimitive?.contentOrNull
    private fun time(s: String?) = s?.let { runCatching { Instant.parse(it).toEpochMilli() }.getOrNull() }
        ?: s?.let { runCatching { java.time.OffsetDateTime.parse(it).toInstant().toEpochMilli() }.getOrNull() }
    private fun rows(list: List<JsonElement>) = list.map { it.jsonObject }

    private suspend fun adoptConsent(session: Session) {
        val off = rows(g.api.select(session, "consent_settings", "select=category,updated_at&enabled=eq.false"))
        for (r in off) {
            val c = ConsentCategory.available.find { it.key == str(r, "category") } ?: continue
            val at = time(str(r, "updated_at")) ?: continue
            if (g.consent.isEnabled(c) && at > g.consent.changedAt(c)) g.consent.set(c, false)
        }
    }

    private suspend fun adoptEdits(session: Session) {
        val since = prefs.getString("edits_since", "1970-01-01T00:00:00Z")!!
        var newest = since
        for (r in rows(g.api.select(session, "task_rules", "select=id,max_level,verdict,edited_at&edited_at=gt.$since"))) {
            val id = str(r, "id") ?: continue
            val local = g.db.learned().task(id) ?: continue
            val now = System.currentTimeMillis()
            str(r, "max_level")?.takeIf { it != local.maxLevel && Level.entries.any { l -> l.key == it } }
                ?.let { g.db.learned().setMaxLevel(id, it, now) }
            if (str(r, "verdict") != local.verdict) g.db.learned().setTaskVerdict(id, str(r, "verdict"), now)
            str(r, "edited_at")?.let { if (it > newest) newest = it }
        }
        for (r in rows(g.api.select(session, "routines", "select=id,verdict,edited_at&edited_at=gt.$since"))) {
            val id = str(r, "id") ?: continue
            g.db.learned().setRoutineVerdict(id, str(r, "verdict"), System.currentTimeMillis())
            str(r, "edited_at")?.let { if (it > newest) newest = it }
        }
        prefs.edit().putString("edits_since", newest).apply()
    }

    private suspend fun pushRuleChanges(session: Session) {
        val dirty = g.wide.dirtyRules()
        if (dirty.isEmpty()) return
        for (r in g.wide.rules().filter { it.id in dirty }) {
            g.api.patch(session, "task_rules", "id=eq.${r.id}", buildJsonObject {
                put("level", r.level)
                put("accepted", r.accepted)
                put("rejected", r.rejected)
                put("observed", r.observed)
                put("locked_until", if (r.lockedUntil > 0) Instant.ofEpochMilli(r.lockedUntil).toString() else null)
                put("updated_at", Instant.now().toString())
            })
        }
        g.wide.rulesSent(dirty)
    }

    private suspend fun pullRules(session: Session) {
        val deps = rows(g.api.select(session, "rule_dependencies", "select=rule_id,needs_rule_id,expires_after_s"))
            .groupBy { str(it, "rule_id") }
        val wide = rows(g.api.select(session, "task_rules", "select=*&active=eq.true")).mapNotNull { r ->
            val condition = r["condition"] as? JsonObject ?: JsonObject(emptyMap())
            val action = str(r, "action") ?: return@mapNotNull null
            val source = str(r, "source") ?: "learned"
            val target = str(r, "target_device_id")
            if (str(r, "verdict") == "rejected") return@mapNotNull null
            if (WideRules.runByFypEngine(source, target, action, condition)) return@mapNotNull null
            WideRule(
                id = str(r, "id") ?: return@mapNotNull null,
                action = action,
                placeId = str(r, "place_id"),
                bucket = r["bucket"]?.jsonPrimitive?.intOrNull,
                calendarBusy = r["calendar_busy"]?.jsonPrimitive?.booleanOrNull,
                event = condition["event"]?.jsonPrimitive?.contentOrNull,
                params = r["params"] as? JsonObject ?: JsonObject(emptyMap()),
                targetDeviceId = target,
                level = str(r, "level") ?: "suggest",
                maxLevel = str(r, "max_level") ?: "ask_first",
                accepted = r["accepted"]?.jsonPrimitive?.intOrNull ?: 0,
                rejected = r["rejected"]?.jsonPrimitive?.intOrNull ?: 0,
                observed = r["observed"]?.jsonPrimitive?.intOrNull ?: 0,
                lockedUntil = time(str(r, "locked_until")) ?: 0,
                needs = deps[str(r, "id")].orEmpty().mapNotNull { d ->
                    str(d, "needs_rule_id")?.let { Need(it, d["expires_after_s"]?.jsonPrimitive?.intOrNull ?: 3600) }
                },
            )
        }
        val slots = rows(g.api.select(session, "timetable_entries", "select=weekday,start_time,end_time&active=eq.true")).mapNotNull { r ->
            val w = r["weekday"]?.jsonPrimitive?.intOrNull ?: return@mapNotNull null
            ClassSlot(w, WideRules.minuteOf(str(r, "start_time") ?: return@mapNotNull null),
                WideRules.minuteOf(str(r, "end_time") ?: return@mapNotNull null))
        }
        g.wide.replaceRules(wide, slots)
    }

    /** Every minute while the service runs: the trigger exchange. */
    suspend fun quick(session: Session) {
        val me = g.session.deviceId
        if (g.session.deviceRegisteredFor != session.userId) return

        val out = g.wide.outbox()
        if (out.isNotEmpty()) {
            g.api.upsert(session, "device_triggers", "id", JsonArray(out.map { t ->
                buildJsonObject {
                    put("id", t.id)
                    put("user_id", session.userId)
                    put("source_device_id", me)
                    put("target_device_id", t.target)
                    put("rule_id", t.ruleId)
                    put("action", t.action)
                    put("params", t.params)
                    put("level", t.level)
                }
            }), ignoreDuplicates = true)
            g.wide.sent(out.map { it.id })
        }

        val closing = g.wide.closing()
        for (c in closing) {
            g.api.patch(session, "device_triggers", "id=eq.${c.triggerId}", buildJsonObject {
                put("done_at", Instant.now().toString())
                put("outcome", c.outcome)
            })
        }
        if (closing.isNotEmpty()) g.wide.closed(closing.map { it.triggerId })

        for (t in rows(g.api.select(session, "device_triggers",
            "select=*&target_device_id=eq.$me&done_at=is.null&order=created_at"))) {
            val id = str(t, "id") ?: continue
            if (t["delivered_at"] == null || t["delivered_at"] is kotlinx.serialization.json.JsonNull) {
                g.api.patch(session, "device_triggers", "id=eq.$id", buildJsonObject { put("delivered_at", Instant.now().toString()) })
            }
            g.wide.incoming(id, str(t, "action") ?: "", t["params"] as? JsonObject ?: JsonObject(emptyMap()),
                str(t, "level") ?: "ask_first", time(str(t, "expires_at")) ?: 0)
        }

        val awaiting = g.wide.awaiting()
        if (awaiting.isNotEmpty()) {
            val ids = awaiting.joinToString(",") { it.triggerId }
            for (t in rows(g.api.select(session, "device_triggers", "select=id,outcome&id=in.($ids)&done_at=not.is.null"))) {
                g.wide.outcome(str(t, "id") ?: continue, str(t, "outcome") ?: "expired")
            }
        }
    }

    fun reset() = prefs.edit().clear().apply()
}

