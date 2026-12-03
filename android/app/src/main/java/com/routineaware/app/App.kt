package com.routineaware.app

import com.routineaware.app.wide.WideEngine
import com.routineaware.app.wide.WideSync

import android.app.Application
import android.content.Context
import androidx.room.Room
import com.routineaware.app.auto.Actuator
import com.routineaware.app.auto.RuleEngine
import com.routineaware.app.auto.TaskNotifications
import com.routineaware.app.auto.Voice
import com.routineaware.app.collect.UsageCollector
import com.routineaware.app.calendar.CalendarReader
import com.routineaware.app.data.AppDatabase
import com.routineaware.app.data.ConsentCategory
import com.routineaware.app.data.ConsentStore
import com.routineaware.app.data.Recorder
import com.routineaware.app.learn.DayPlanner
import com.routineaware.app.learn.Labels
import com.routineaware.app.learn.Learner
import com.routineaware.app.learn.Study
import com.routineaware.app.location.PlaceTracker
import com.routineaware.app.net.Exporter
import com.routineaware.app.net.SecureStore
import com.routineaware.app.net.SessionStore
import com.routineaware.app.net.SupabaseApi
import com.routineaware.app.sync.UploadWorker

class App : Application() {
    lateinit var graph: Graph
        private set

    override fun onCreate() {
        super.onCreate()
        graph = Graph(this)
        Notifications.createChannel(this)
        TaskNotifications.createChannels(this)
        UploadWorker.schedulePeriodic(this)
    }
}

/** The app's single set of shared objects. */
class Graph(context: Context) {
    val session = SessionStore(SecureStore(context))
    val consent = ConsentStore(context)
    val db: AppDatabase =
        Room.databaseBuilder(context, AppDatabase::class.java, "queue.db").build()
    val api = SupabaseApi(BuildConfig.SUPABASE_URL, BuildConfig.SUPABASE_ANON_KEY)
    val recorder = Recorder(consent, db.events()) { ts -> extraContext(ts) }
    val usage = UsageCollector(context, consent, recorder)
    val places = PlaceTracker(context, consent, db.places(), recorder)
    val calendar = CalendarReader(context, consent)
    val study = Study(context)
    val learner = Learner(context, consent, db.events(), db.learned(), places, calendar)
    val labels = Labels(context, db.places())
    val planner = DayPlanner(context, db.learned(), calendar, study, labels)
    val actuator = Actuator(context)
    val voice by lazy { Voice(context) }
    val engine by lazy {
        RuleEngine(context, db.learned(), consent, places, calendar, study, session, actuator, voice,
            onDone = { id, ts -> if (BuildConfig.FULL) wide.done(id, ts) })
    }
    val exporter = Exporter(context, api, db)

    /** The full build's second engine and its sync; never used by the FYP build. */
    val wide by lazy {
        WideEngine(context, db.learned(), consent, places, calendar, session, actuator, voice)
    }
    val wideSync by lazy { WideSync(context, this) }
    val presence by lazy { com.routineaware.app.wide.DevicePresence(this) }
    val briefs by lazy { com.routineaware.app.wide.Briefs(context, api) }
    val replanner by lazy { com.routineaware.app.wide.Replanner(context, planner, db.learned(), db.events(), places) }

    private fun extraContext(ts: Long): Map<String, String?> = buildMap {
        if (consent.isEnabled(ConsentCategory.LOCATION)) put("place_id", places.currentPlaceId)
        calendar.stateAt(ts)?.let { put("calendar_state", it) }
    }

    /** Reads everything that is read on a timer rather than as it happens. */
    suspend fun collectNow() {
        usage.poll()
        places.reclusterIfDue()
        calendar.snapshotIfDue(recorder)
        learner.runIfDue()
        planner.morningIfDue(session.current?.userId)
        // Uploaded events are kept as long as the learners read back (LearnSettings.windowDays).
        db.events().deleteUploadedBefore(System.currentTimeMillis() - HISTORY_DAYS * 86_400_000L)
    }

    private companion object {
        const val HISTORY_DAYS = 56L
    }
}

val Context.graph: Graph get() = (applicationContext as App).graph
