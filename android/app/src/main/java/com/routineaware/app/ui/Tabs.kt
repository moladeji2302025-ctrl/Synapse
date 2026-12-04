package com.routineaware.app.ui

import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.material3.FilterChip
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.PrimaryTabRow
import androidx.compose.material3.Tab
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableIntStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.unit.dp
import androidx.lifecycle.compose.LifecycleResumeEffect
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import com.routineaware.app.BuildConfig
import com.routineaware.app.R
import com.routineaware.app.auto.TaskNotifications
import com.routineaware.app.graph
import com.routineaware.app.learn.LearnSettings
import com.routineaware.app.learn.Level
import com.routineaware.app.learn.PlanItem
import com.routineaware.app.learn.RoutineRow
import com.routineaware.app.learn.TaskRow
import com.routineaware.app.sync.UploadWorker
import java.time.DayOfWeek
import java.time.Instant
import java.time.LocalDate
import java.time.ZoneId
import java.time.format.DateTimeFormatter
import java.time.format.TextStyle
import java.util.Locale
import kotlinx.coroutines.launch

/**
 * The signed-in app. In the study's observation weeks only the Recording tab exists, so the
 * student's behaviour in those weeks is not shaped by what the app has learned.
 */
@Composable
fun MainScreen(modifier: Modifier, onSignedOut: () -> Unit) {
    val g = LocalContext.current.graph
    val study by g.study.state.collectAsStateWithLifecycle()
    var today by remember { mutableStateOf(LocalDate.now()) }
    LifecycleResumeEffect(Unit) {
        today = LocalDate.now()
        onPauseOrDispose {}
    }
    val showsLearning = remember(study, today) { g.study.showsLearning(today) }
    var tab by rememberSaveable { mutableIntStateOf(0) }

    if (!showsLearning) {
        RecordingTab(modifier, onSignedOut)
        return
    }
    Column(modifier.fillMaxSize()) {
        // The full build has a Companion tab (cards about the day and the routines) after Today.
        val names = if (BuildConfig.FULL) listOf(R.string.tab_today, R.string.tab_companion, R.string.tab_learned, R.string.recording)
        else listOf(R.string.tab_today, R.string.tab_learned, R.string.recording)
        PillTabs(
            names.map { stringResource(it) },
            selected = tab.coerceAtMost(names.lastIndex),
            onSelect = { tab = it },
        )
        SoftSwitch(tab.coerceAtMost(names.lastIndex), Modifier.weight(1f)) { t ->
            when (names[t]) {
                R.string.tab_today -> TodayTab(today)
                R.string.tab_companion -> CompanionTab(today)
                R.string.tab_learned -> LearnedTab()
                else -> RecordingTab(Modifier, onSignedOut)
            }
        }
    }
}

@Composable
private fun TodayTab(date: LocalDate) {
    val g = LocalContext.current.graph
    var items by remember { mutableStateOf<List<PlanItem>>(emptyList()) }
    // Full build: the replanned day, with each block's state (moved, skipped).
    var states by remember { mutableStateOf<Map<String, com.routineaware.app.learn.BlockState>>(emptyMap()) }
    var brief by remember { mutableStateOf<com.routineaware.app.wide.Brief?>(null) }
    val scope = rememberCoroutineScope()
    LifecycleResumeEffect(date) {
        scope.launch {
            val replanned = if (BuildConfig.FULL) g.replanner.current(date) else null
            items = replanned?.map { it.item } ?: g.planner.plan(date)
            states = replanned?.associate { "${it.item.start}|${it.item.label}" to it.state }.orEmpty()
            brief = if (BuildConfig.FULL) g.briefs.latest(date) else null
        }
        onPauseOrDispose {}
    }
    val time = remember { DateTimeFormatter.ofPattern("HH:mm") }
    val zone = remember { ZoneId.systemDefault() }

    LazyColumn(Modifier.fillMaxSize().padding(horizontal = 24.dp), contentPadding = PaddingValuesTop) {
        item {
            if (BuildConfig.FULL) {
                val hour = java.time.LocalTime.now().hour
                val nowMs = System.currentTimeMillis()
                val left = items.count { it.end > nowMs && states["${it.start}|${it.label}"] != com.routineaware.app.learn.BlockState.SKIPPED }
                val next = items.firstOrNull { it.end > nowMs && states["${it.start}|${it.label}"] != com.routineaware.app.learn.BlockState.SKIPPED }
                Arrive { HeroCard(
                    greeting = stringResource(if (hour < 12) R.string.greeting_morning else if (hour < 18) R.string.greeting_afternoon else R.string.greeting_evening),
                    date = date.format(DateTimeFormatter.ofPattern("EEEE d MMMM", Locale.getDefault())),
                    mood = if (hour >= 23 || hour < 5) "sleeping" else "greeting",
                ) }
                Spacer(Modifier.height(14.dp))
                Row(Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(14.dp)) {
                    Arrive(80, Modifier.weight(1f)) { StatCard(stringResource(R.string.stat_left), left.toString(), stringResource(R.string.tab_today), Modifier.fillMaxWidth(), filled = true) }
                    Arrive(160, Modifier.weight(1f)) { StatCard(
                        stringResource(R.string.stat_next),
                        next?.let { Instant.ofEpochMilli(it.start).atZone(zone).format(time) } ?: "--:--",
                        next?.label ?: stringResource(R.string.stat_none), Modifier.fillMaxWidth()) }
                }
            } else {
                Text(
                    date.format(DateTimeFormatter.ofPattern("EEEE d MMMM", Locale.getDefault())),
                    style = MaterialTheme.typography.headlineMedium,
                )
            }
            Spacer(Modifier.height(16.dp))
        }
        brief?.let { b ->
            item(key = "brief") { BriefCard(b, items) }
        }
        items(items, key = { "${it.start}|${it.label}" }) { item ->
            val state = states["${item.start}|${item.label}"]
            if (BuildConfig.FULL) {
                val nowMs = System.currentTimeMillis()
                val isNow = item.start <= nowMs && nowMs < item.end
                TimelineRow(
                    time = Instant.ofEpochMilli(item.start).atZone(zone).format(time),
                    range = "${Instant.ofEpochMilli(item.start).atZone(zone).format(time)} – ${Instant.ofEpochMilli(item.end).atZone(zone).format(time)}",
                    label = item.label,
                    tag = when {
                        isNow -> stringResource(R.string.now_tag)
                        state == com.routineaware.app.learn.BlockState.MOVED -> stringResource(R.string.moved)
                        state == com.routineaware.app.learn.BlockState.SKIPPED -> stringResource(R.string.skipped)
                        else -> null
                    },
                    now = isNow, past = item.end <= nowMs, struck = state == com.routineaware.app.learn.BlockState.SKIPPED,
                )
                return@items
            }
            Row(
                Modifier.animateItem().fillMaxWidth().padding(vertical = 4.dp)
                    .background(MaterialTheme.colorScheme.surface, MaterialTheme.shapes.medium)
                    .padding(horizontal = 18.dp, vertical = 14.dp),
            ) {
                Text(
                    "${Instant.ofEpochMilli(item.start).atZone(zone).format(time)}–" +
                        Instant.ofEpochMilli(item.end).atZone(zone).format(time),
                    color = MaterialTheme.colorScheme.onSurfaceVariant,
                    modifier = Modifier.width(112.dp),
                )
                Text(
                    item.label, Modifier.weight(1f),
                    color = if (state == com.routineaware.app.learn.BlockState.SKIPPED) MaterialTheme.colorScheme.onSurfaceVariant
                    else MaterialTheme.colorScheme.onSurface,
                )
                when (state) {
                    com.routineaware.app.learn.BlockState.MOVED -> Text(stringResource(R.string.moved), color = MaterialTheme.colorScheme.primary, style = MaterialTheme.typography.labelMedium)
                    com.routineaware.app.learn.BlockState.SKIPPED -> Text(stringResource(R.string.skipped), color = MaterialTheme.colorScheme.onSurfaceVariant, style = MaterialTheme.typography.labelMedium)
                    else -> {}
                }
            }
            HorizontalDivider()
        }
    }
}

@Composable
private fun LearnedTab() {
    val context = LocalContext.current
    val g = context.graph
    val scope = rememberCoroutineScope()
    val routines by g.db.learned().observeRoutines().collectAsStateWithLifecycle(initialValue = emptyList())
    val tasks by g.db.learned().observeTasks().collectAsStateWithLifecycle(initialValue = emptyList())
    val places by g.db.places().observePlaces().collectAsStateWithLifecycle(initialValue = emptyList())
    val placeNames = remember(places) { places.associate { it.id to it.label } }
    var label by remember { mutableStateOf<(String) -> String>({ it }) }
    LifecycleResumeEffect(places) {
        scope.launch { label = g.labels.snapshot() }
        onPauseOrDispose {}
    }
    val unnamed = stringResource(R.string.unnamed_place)
    fun placeName(id: String?) = id?.let { placeNames[it] ?: unnamed }
    fun changed() = UploadWorker.now(context)

    LazyColumn(Modifier.fillMaxSize().padding(horizontal = 24.dp), contentPadding = PaddingValuesTop) {
        if (tasks.isNotEmpty()) {
            item { SectionTitle(stringResource(R.string.tasks)) }
            items(tasks, key = { it.id }) { task ->
                TaskItem(
                    task = task,
                    description = taskDescription(task, placeName(task.placeId)),
                    onVerdict = { v -> scope.launch { g.db.learned().setTaskVerdict(task.id, v, now()); changed() } },
                    onMaxLevel = { l -> scope.launch { g.db.learned().setMaxLevel(task.id, l.key, now()); changed() } },
                )
                HorizontalDivider()
            }
        }
        if (routines.isNotEmpty()) {
            item { SectionTitle(stringResource(R.string.routines)) }
            items(routines, key = { it.id }) { r ->
                RoutineItem(
                    routine = r,
                    title = label(r.activity),
                    place = if (r.activity.startsWith("place:")) null else placeName(r.placeId),
                    onVerdict = { v -> scope.launch { g.db.learned().setRoutineVerdict(r.id, v, now()); changed() } },
                )
                HorizontalDivider()
            }
        }
    }
}

@Composable
private fun SectionTitle(text: String) {
    Text(text, style = MaterialTheme.typography.titleMedium, modifier = Modifier.padding(top = 16.dp, bottom = 4.dp))
}

@Composable
private fun RoutineItem(routine: RoutineRow, title: String, place: String?, onVerdict: (String?) -> Unit) {
    val day = DayOfWeek.of(routine.weekday).getDisplayName(TextStyle.SHORT, Locale.getDefault())
    Column(Modifier.fillMaxWidth().padding(vertical = 8.dp)) {
        Text(title)
        Text(
            listOfNotNull("$day %02d:%02d".format(routine.hour, routine.medianMinute), place).joinToString(" · "),
            color = MaterialTheme.colorScheme.onSurfaceVariant,
            style = MaterialTheme.typography.bodySmall,
        )
        VerdictChips(routine.verdict, onVerdict)
    }
}

@Composable
private fun TaskItem(task: TaskRow, description: String, onVerdict: (String?) -> Unit, onMaxLevel: (Level) -> Unit) {
    val context = LocalContext.current
    Column(Modifier.fillMaxWidth().padding(vertical = 8.dp)) {
        Row(verticalAlignment = Alignment.CenterVertically) {
            Text(TaskNotifications.actionLabel(context, task.taskAction), Modifier.weight(1f))
            Text(
                stringResource(levelLabel(task.effectiveLevel)),
                color = MaterialTheme.colorScheme.primary,
                style = MaterialTheme.typography.labelLarge,
            )
        }
        if (description.isNotEmpty()) {
            Text(description, color = MaterialTheme.colorScheme.onSurfaceVariant, style = MaterialTheme.typography.bodySmall)
        }
        VerdictChips(task.verdict, onVerdict)
        if (task.verdict != "rejected") {
            Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                Text(stringResource(R.string.up_to), style = MaterialTheme.typography.bodySmall)
                Level.entries.forEach { level ->
                    FilterChip(
                        selected = task.maxLevel == level.key,
                        onClick = { onMaxLevel(level) },
                        label = { Text(stringResource(levelLabel(level))) },
                    )
                }
            }
        }
    }
}

/** Yes / No on whether a routine or task is right; tapping the selected one clears it. */
@Composable
internal fun VerdictChips(verdict: String?, onVerdict: (String?) -> Unit) {
    Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
        FilterChip(
            selected = verdict == "confirmed",
            onClick = { onVerdict(if (verdict == "confirmed") null else "confirmed") },
            label = { Text(stringResource(R.string.yes)) },
        )
        FilterChip(
            selected = verdict == "rejected",
            onClick = { onVerdict(if (verdict == "rejected") null else "rejected") },
            label = { Text(stringResource(R.string.no)) },
        )
    }
}

@Composable
private fun taskDescription(task: TaskRow, place: String?): String {
    val parts = mutableListOf<String>()
    place?.let(parts::add)
    task.bucket?.let { b ->
        val hours = LearnSettings().bucketHours
        parts += "%02d:00–%02d:00".format(b * hours, ((b + 1) * hours) % 24)
    }
    when (task.calendarBusy) {
        true -> parts += stringResource(R.string.during_calendar)
        false -> parts += stringResource(R.string.outside_calendar)
        null -> Unit
    }
    return parts.joinToString(" · ")
}

private fun levelLabel(level: Level) = when (level) {
    Level.SUGGEST -> R.string.level_suggest
    Level.ASK_FIRST -> R.string.level_ask_first
    Level.ALWAYS -> R.string.level_always
}

private fun now() = System.currentTimeMillis()

private val PaddingValuesTop = androidx.compose.foundation.layout.PaddingValues(top = 16.dp, bottom = 24.dp)
