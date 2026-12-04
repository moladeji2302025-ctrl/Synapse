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
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableLongStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import com.routineaware.app.R
import com.routineaware.app.graph
import com.routineaware.app.learn.BlockState
import com.routineaware.app.learn.Cue
import com.routineaware.app.learn.CueKind
import com.routineaware.app.learn.PlanItem
import com.routineaware.app.learn.ReplanItem
import com.routineaware.app.learn.coach
import com.routineaware.app.learn.coachMood
import com.routineaware.app.sync.UploadWorker
import java.time.LocalDate
import java.time.ZoneId
import kotlinx.coroutines.delay
import kotlinx.coroutines.launch

/**
 * The companion on the phone (full build): the face and a few short cards about the shape of the
 * day and the user's routines, from [coach]. There is nothing to type or talk to: it shows what is
 * on, what is next, free time and what fits it, a routine whose time has come, a long stretch with
 * no break, and asks only whether to keep a routine it has learned. It reads the plan and the
 * learned routines already on the phone, so it works offline and with no model.
 */
@Composable
fun CompanionTab(date: LocalDate) {
    val context = LocalContext.current
    val g = context.graph
    val scope = rememberCoroutineScope()
    var now by remember { mutableLongStateOf(System.currentTimeMillis()) }
    var today by remember { mutableStateOf<List<ReplanItem>>(emptyList()) }
    var tomorrow by remember { mutableStateOf<List<PlanItem>>(emptyList()) }
    var label by remember { mutableStateOf<(String) -> String>({ it }) }
    val routines by g.db.learned().observeRoutines().collectAsStateWithLifecycle(initialValue = emptyList())

    // Re-read the day every half minute while this tab is showing (the replanner updates it every 5 minutes).
    LaunchedEffect(date) {
        while (true) {
            now = System.currentTimeMillis()
            today = g.replanner.current(date) ?: g.planner.plan(date).map { ReplanItem(it, BlockState.PLANNED, it.start) }
            tomorrow = g.planner.plan(date.plusDays(1))
            label = g.labels.snapshot()
            delay(30_000)
        }
    }

    val cues = remember(now, today, tomorrow, routines, label) { coach(now, ZoneId.systemDefault(), today, tomorrow, routines, label) }

    LazyColumn(Modifier.fillMaxSize().padding(horizontal = 24.dp), contentPadding = androidx.compose.foundation.layout.PaddingValues(top = 16.dp, bottom = 24.dp)) {
        item {
            Box(Modifier.fillMaxWidth(), contentAlignment = Alignment.Center) { FaceView(mood = coachMood(cues), size = 190.dp) }
            Spacer(Modifier.height(8.dp))
        }
        items(cues, key = { "${it.kind}|${it.title}|${it.detail}" }) { cue ->
            Arrive { CueCard(cue, onVerdict = { v ->
                cue.routineId?.let { id -> scope.launch { g.db.learned().setRoutineVerdict(id, v, System.currentTimeMillis()); UploadWorker.now(context) } }
            }) }
            Spacer(Modifier.height(10.dp))
        }
    }
}

@Composable
private fun CueCard(cue: Cue, onVerdict: (String?) -> Unit) {
    val scheme = MaterialTheme.colorScheme
    val shape = RoundedCornerShape(22.dp)
    val strong = cue.kind == CueKind.NOW
    val bg = if (strong) Modifier.background(Brush.linearGradient(listOf(Color(0xFF5B5FC7), Color(0xFF8E7CF0))), shape)
    else Modifier.background(scheme.surface, shape)
    Column(Modifier.fillMaxWidth().clip(shape).then(bg).padding(horizontal = 18.dp, vertical = 14.dp)) {
        Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(10.dp)) {
            Text(
                stringResource(kindLabel(cue.kind)), fontSize = 12.sp, fontWeight = FontWeight.SemiBold,
                color = if (strong) Color.White else scheme.onPrimaryContainer,
                modifier = Modifier.clip(CircleShape)
                    .background(if (strong) Color.White.copy(alpha = .2f) else scheme.primaryContainer)
                    .padding(horizontal = 11.dp, vertical = 3.dp),
            )
        }
        Spacer(Modifier.height(8.dp))
        Text(cue.title, fontSize = 18.sp, fontWeight = FontWeight.SemiBold, color = if (strong) Color.White else scheme.onSurface)
        cue.detail?.let { Text(it, fontSize = 14.sp, color = if (strong) Color.White.copy(alpha = .8f) else scheme.onSurfaceVariant) }
        if (cue.kind == CueKind.ASK) {
            Spacer(Modifier.height(8.dp))
            VerdictChips(null, onVerdict)
        }
    }
}

private fun kindLabel(k: CueKind) = when (k) {
    CueKind.NOW -> R.string.now_tag
    CueKind.NEXT -> R.string.stat_next
    CueKind.GAP -> R.string.cue_free
    CueKind.DUE -> R.string.cue_due
    CueKind.LONG_STRETCH -> R.string.cue_stretch
    CueKind.ASK -> R.string.cue_routine
    CueKind.TOMORROW -> R.string.cue_tomorrow
}
