package com.routineaware.app.ui

import android.Manifest
import android.content.Intent
import android.content.pm.PackageManager
import android.os.Build
import android.provider.Settings
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.Button
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.Switch
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.text.input.KeyboardType
import androidx.compose.ui.text.input.PasswordVisualTransformation
import androidx.compose.ui.unit.dp
import androidx.core.content.ContextCompat
import androidx.lifecycle.compose.LifecycleResumeEffect
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import com.routineaware.app.Actions
import com.routineaware.app.Permissions
import com.routineaware.app.BuildConfig
import com.routineaware.app.R
import com.routineaware.app.edition.Edition
import com.routineaware.app.location.Place
import com.routineaware.app.collect.CollectorService
import com.routineaware.app.data.ConsentCategory
import com.routineaware.app.graph
import com.routineaware.app.net.ApiException
import com.routineaware.app.sync.UploadWorker
import java.io.IOException
import java.time.Instant
import java.time.LocalDate
import java.time.ZoneId
import java.time.format.DateTimeFormatter
import java.time.format.FormatStyle
import kotlinx.coroutines.launch
import kotlinx.serialization.json.Json
import kotlinx.serialization.json.jsonObject
import kotlinx.serialization.json.jsonPrimitive

@Composable
fun SignInScreen(modifier: Modifier, onSignedIn: () -> Unit) {
    val context = LocalContext.current
    val g = context.graph
    val scope = rememberCoroutineScope()
    var email by rememberSaveable { mutableStateOf("") }
    var password by remember { mutableStateOf("") }
    var busy by remember { mutableStateOf(false) }
    var message by remember { mutableStateOf<String?>(null) }
    val ready = !busy && email.isNotBlank() && password.isNotEmpty()

    fun submit(create: Boolean) = scope.launch {
        if (!g.api.configured) {
            message = context.getString(R.string.not_configured)
            return@launch
        }
        busy = true
        message = null
        try {
            val session =
                if (create) g.api.signUp(email.trim(), password)
                else g.api.signIn(email.trim(), password)
            if (session == null) {
                message = context.getString(R.string.check_email)
            } else {
                password = ""
                Actions.onSignedIn(context, session)
                onSignedIn()
            }
        } catch (e: ApiException) {
            message = authError(e)
        } catch (e: IOException) {
            message = e.message ?: e.javaClass.simpleName
        } finally {
            busy = false
        }
    }

    // "Continue with Google" (full build only; Edition.googleSignIn is false in the FYP build).
    fun google() = scope.launch {
        if (!g.api.configured) {
            message = context.getString(R.string.not_configured)
            return@launch
        }
        busy = true
        message = null
        try {
            val (raw, hashed) = googleNonce()
            val token = Edition.googleIdToken(context, hashed) ?: return@launch
            val session = g.api.signInWithIdToken(token, raw)
            Actions.onSignedIn(context, session)
            onSignedIn()
        } catch (e: ApiException) {
            message = authError(e)
        } catch (e: IOException) {
            message = e.message ?: e.javaClass.simpleName
        } finally {
            busy = false
        }
    }

    Column(
        modifier.fillMaxSize().padding(24.dp),
        verticalArrangement = Arrangement.Center,
    ) {
        Text(stringResource(R.string.app_name), style = MaterialTheme.typography.headlineMedium)
        Spacer(Modifier.height(24.dp))
        OutlinedTextField(
            value = email,
            onValueChange = { email = it },
            label = { Text(stringResource(R.string.email)) },
            singleLine = true,
            keyboardOptions = KeyboardOptions(keyboardType = KeyboardType.Email),
            modifier = Modifier.fillMaxWidth(),
        )
        Spacer(Modifier.height(8.dp))
        OutlinedTextField(
            value = password,
            onValueChange = { password = it },
            label = { Text(stringResource(R.string.password)) },
            singleLine = true,
            visualTransformation = PasswordVisualTransformation(),
            keyboardOptions = KeyboardOptions(keyboardType = KeyboardType.Password),
            modifier = Modifier.fillMaxWidth(),
        )
        message?.let {
            Spacer(Modifier.height(8.dp))
            Text(it, color = MaterialTheme.colorScheme.error)
        }
        Spacer(Modifier.height(16.dp))
        Button(onClick = { submit(create = false) }, enabled = ready, modifier = Modifier.fillMaxWidth()) {
            Text(stringResource(R.string.sign_in))
        }
        TextButton(onClick = { submit(create = true) }, enabled = ready, modifier = Modifier.fillMaxWidth()) {
            Text(stringResource(R.string.create_account))
        }
        if (Edition.googleSignIn) {
            Spacer(Modifier.height(8.dp))
            OutlinedButton(onClick = { google() }, enabled = !busy, modifier = Modifier.fillMaxWidth()) {
                Text(stringResource(R.string.continue_with_google))
            }
        }
    }
}

/** A one-time nonce for Google sign-in: the raw value for Supabase and its hex SHA-256 for Google. */
internal fun googleNonce(): Pair<String, String> {
    val raw = ByteArray(32).also { java.security.SecureRandom().nextBytes(it) }.joinToString("") { "%02x".format(it) }
    val hashed = java.security.MessageDigest.getInstance("SHA-256").digest(raw.toByteArray()).joinToString("") { "%02x".format(it) }
    return raw to hashed
}

@Composable
fun ConsentScreen(modifier: Modifier, onDone: () -> Unit) {
    Column(modifier.fillMaxSize().padding(24.dp)) {
        Text(stringResource(R.string.recording), style = MaterialTheme.typography.headlineMedium)
        Spacer(Modifier.height(16.dp))
        ConsentSwitches()
        Spacer(Modifier.weight(1f))
        Button(onClick = onDone, modifier = Modifier.fillMaxWidth()) {
            Text(stringResource(R.string.continue_))
        }
    }
}

@Composable
fun RecordingTab(modifier: Modifier, onSignedOut: () -> Unit) {
    val context = LocalContext.current
    val g = context.graph
    val scope = rememberCoroutineScope()
    val consent by g.consent.state.collectAsStateWithLifecycle()
    val queued by g.db.events().count().collectAsStateWithLifecycle(initialValue = 0)
    val lastUpload by g.session.lastUpload.collectAsStateWithLifecycle()
    var usageAccess by remember { mutableStateOf(g.usage.hasAccess()) }

    val askNotifications = rememberLauncherForActivityResult(ActivityResultContracts.RequestPermission()) {}
    LaunchedEffect(Unit) {
        if (Build.VERSION.SDK_INT >= 33 &&
            ContextCompat.checkSelfPermission(context, Manifest.permission.POST_NOTIFICATIONS) !=
            PackageManager.PERMISSION_GRANTED
        ) {
            askNotifications.launch(Manifest.permission.POST_NOTIFICATIONS)
        }
    }
    var locationAccess by remember { mutableStateOf(Permissions.hasLocation(context)) }
    var locationAlways by remember { mutableStateOf(Permissions.hasBackgroundLocation(context)) }
    var calendarAccess by remember { mutableStateOf(Permissions.hasCalendar(context)) }
    var dndAccess by remember { mutableStateOf(g.actuator.canAct()) }
    val study by g.study.state.collectAsStateWithLifecycle()
    var working by remember { mutableStateOf(false) }
    var confirmDelete by remember { mutableStateOf(false) }
    var error by remember { mutableStateOf<String?>(null) }
    fun refreshAccess() {
        dndAccess = g.actuator.canAct()
        usageAccess = g.usage.hasAccess()
        locationAccess = Permissions.hasLocation(context)
        locationAlways = Permissions.hasBackgroundLocation(context)
        calendarAccess = Permissions.hasCalendar(context)
        CollectorService.sync(context)
    }
    val askLocation = rememberLauncherForActivityResult(
        ActivityResultContracts.RequestMultiplePermissions(),
    ) { refreshAccess() }
    val askOne = rememberLauncherForActivityResult(
        ActivityResultContracts.RequestPermission(),
    ) { refreshAccess() }
    val places by g.db.places().observePlaces().collectAsStateWithLifecycle(initialValue = emptyList())
    var renaming by remember { mutableStateOf<Place?>(null) }

    LifecycleResumeEffect(Unit) {
        refreshAccess()
        onPauseOrDispose {}
    }

    Column(
        modifier.fillMaxSize().verticalScroll(rememberScrollState()).padding(24.dp),
    ) {
        Text(stringResource(R.string.recording), style = MaterialTheme.typography.headlineMedium)
        Spacer(Modifier.height(16.dp))
        ConsentSwitches()
        if (consent[ConsentCategory.APP_USE] == true && !usageAccess) {
            Row(Modifier.fillMaxWidth(), verticalAlignment = Alignment.CenterVertically) {
                Text(stringResource(R.string.usage_access), Modifier.weight(1f))
                TextButton(onClick = {
                    context.startActivity(Intent(Settings.ACTION_USAGE_ACCESS_SETTINGS))
                }) { Text(stringResource(R.string.allow)) }
            }
        }
        if (consent[ConsentCategory.LOCATION] == true) {
            if (!locationAccess) {
                AllowRow(stringResource(R.string.location_access)) {
                    askLocation.launch(arrayOf(
                        Manifest.permission.ACCESS_FINE_LOCATION,
                        Manifest.permission.ACCESS_COARSE_LOCATION,
                    ))
                }
            } else if (!locationAlways) {
                // Android only offers "all the time" after foreground access is granted.
                AllowRow(stringResource(R.string.location_always)) {
                    askOne.launch(Manifest.permission.ACCESS_BACKGROUND_LOCATION)
                }
            }
        }
        if (consent[ConsentCategory.CALENDAR] == true && !calendarAccess) {
            AllowRow(stringResource(R.string.calendar_access)) {
                askOne.launch(Manifest.permission.READ_CALENDAR)
            }
        }
        if (!dndAccess) {
            AllowRow(stringResource(R.string.dnd_access)) {
                context.startActivity(Intent(Settings.ACTION_NOTIFICATION_POLICY_ACCESS_SETTINGS))
            }
        }
        if (consent[ConsentCategory.LOCATION] == true && places.isNotEmpty()) {
            HorizontalDivider(Modifier.padding(vertical = 16.dp))
            Text(stringResource(R.string.places), style = MaterialTheme.typography.titleMedium)
            places.forEach { place ->
                Row(Modifier.fillMaxWidth(), verticalAlignment = Alignment.CenterVertically) {
                    Text(
                        place.label ?: stringResource(R.string.unnamed_place),
                        Modifier.weight(1f),
                        color = if (place.label == null) MaterialTheme.colorScheme.onSurfaceVariant
                        else MaterialTheme.colorScheme.onSurface,
                    )
                    TextButton(onClick = { renaming = place }) { Text(stringResource(R.string.rename)) }
                }
            }
        }
        HorizontalDivider(Modifier.padding(vertical = 16.dp))
        InfoRow(stringResource(R.string.waiting), queued.toString())
        InfoRow(
            stringResource(R.string.last_upload),
            lastUpload?.let(::formatTime) ?: stringResource(R.string.never),
        )
        TextButton(onClick = { UploadWorker.now(context) }) {
            Text(stringResource(R.string.upload_now))
        }
        HorizontalDivider(Modifier.padding(vertical = 16.dp))
        Row(Modifier.fillMaxWidth(), verticalAlignment = Alignment.CenterVertically) {
            Text(stringResource(R.string.study), Modifier.weight(1f))
            if (study.enabled) {
                g.study.day(LocalDate.now())?.let {
                    Text(
                        stringResource(R.string.study_day, it),
                        color = MaterialTheme.colorScheme.onSurfaceVariant,
                        modifier = Modifier.padding(end = 12.dp),
                    )
                }
            }
            Switch(checked = study.enabled, onCheckedChange = { g.study.setEnabled(it) })
        }
        if (BuildConfig.FULL) DevicesSection()
        var chimes by remember { mutableStateOf(Chime.enabled(context)) }
        Row(Modifier.fillMaxWidth(), verticalAlignment = Alignment.CenterVertically) {
            Text(stringResource(R.string.chimes), Modifier.weight(1f))
            Switch(checked = chimes, onCheckedChange = {
                Chime.setEnabled(context, it)
                chimes = it
                if (it) Chime.DONE.play(context)
            })
        }
        for ((label, intent) in com.routineaware.app.edition.Edition.setupRows(context)) {
            Row(Modifier.fillMaxWidth(), verticalAlignment = Alignment.CenterVertically) {
                Text(stringResource(label), Modifier.weight(1f))
                TextButton(onClick = { runCatching { context.startActivity(intent) } }) { Text(stringResource(R.string.open)) }
            }
        }
        error?.let {
            Spacer(Modifier.height(8.dp))
            Text(it, color = MaterialTheme.colorScheme.error)
        }
        TextButton(
            enabled = !working,
            onClick = {
                scope.launch {
                    working = true
                    error = null
                    try {
                        Actions.exportData(context)
                    } catch (e: IOException) {
                        error = e.message ?: e.javaClass.simpleName
                    } finally {
                        working = false
                    }
                }
            },
        ) { Text(stringResource(R.string.export_data)) }
        TextButton(enabled = !working, onClick = { confirmDelete = true }) {
            Text(stringResource(R.string.delete_data), color = MaterialTheme.colorScheme.error)
        }
        Spacer(Modifier.height(32.dp))
        OutlinedButton(
            onClick = { scope.launch { Actions.signOut(context); onSignedOut() } },
            modifier = Modifier.fillMaxWidth(),
        ) { Text(stringResource(R.string.sign_out)) }
    }

    if (confirmDelete) {
        AlertDialog(
            onDismissRequest = { confirmDelete = false },
            text = { Text(stringResource(R.string.delete_confirm)) },
            confirmButton = {
                TextButton(onClick = {
                    confirmDelete = false
                    scope.launch {
                        working = true
                        error = null
                        try {
                            Actions.deleteEverything(context)
                            onSignedOut()
                        } catch (e: IOException) {
                            error = e.message ?: e.javaClass.simpleName
                        } finally {
                            working = false
                        }
                    }
                }) { Text(stringResource(R.string.delete), color = MaterialTheme.colorScheme.error) }
            },
            dismissButton = {
                TextButton(onClick = { confirmDelete = false }) { Text(stringResource(R.string.cancel)) }
            },
        )
    }

    renaming?.let { place ->
        var name by remember(place.id) { mutableStateOf(place.label.orEmpty()) }
        AlertDialog(
            onDismissRequest = { renaming = null },
            title = { Text(stringResource(R.string.rename)) },
            text = {
                OutlinedTextField(
                    value = name,
                    onValueChange = { name = it },
                    label = { Text(stringResource(R.string.name)) },
                    singleLine = true,
                )
            },
            confirmButton = {
                TextButton(onClick = {
                    scope.launch { g.places.rename(place.id, name) }
                    UploadWorker.now(context)
                    renaming = null
                }) { Text(stringResource(R.string.save)) }
            },
            dismissButton = {
                TextButton(onClick = { renaming = null }) { Text(stringResource(R.string.cancel)) }
            },
        )
    }
}

@Composable
private fun AllowRow(label: String, onAllow: () -> Unit) {
    Row(Modifier.fillMaxWidth(), verticalAlignment = Alignment.CenterVertically) {
        Text(label, Modifier.weight(1f))
        TextButton(onClick = onAllow) { Text(stringResource(R.string.allow)) }
    }
}

@Composable
private fun ConsentSwitches() {
    val context = LocalContext.current
    val g = context.graph
    val scope = rememberCoroutineScope()
    val state by g.consent.state.collectAsStateWithLifecycle()
    val ask = androidx.activity.compose.rememberLauncherForActivityResult(
        androidx.activity.result.contract.ActivityResultContracts.RequestMultiplePermissions(),
    ) { }
    ConsentCategory.available.forEach { category ->
        Row(
            Modifier.fillMaxWidth().padding(vertical = 8.dp),
            verticalAlignment = Alignment.CenterVertically,
        ) {
            Text(stringResource(category.label), Modifier.weight(1f))
            Switch(
                checked = state[category] == true,
                onCheckedChange = { on ->
                    scope.launch { Actions.setConsent(context, category, on) }
                    if (on) {
                        com.routineaware.app.edition.Edition.permissionsFor(category).takeIf { it.isNotEmpty() }
                            ?.let { ask.launch(it.toTypedArray()) }
                        com.routineaware.app.edition.Edition.accessIntent(context, category)?.let { context.startActivity(it) }
                    }
                },
            )
        }
    }
}

@Composable
private fun InfoRow(label: String, value: String) {
    Row(Modifier.fillMaxWidth().padding(vertical = 4.dp)) {
        Text(label, Modifier.weight(1f))
        Text(value, color = MaterialTheme.colorScheme.onSurfaceVariant)
    }
}

private fun formatTime(epochMs: Long): String =
    DateTimeFormatter.ofLocalizedDateTime(FormatStyle.SHORT)
        .format(Instant.ofEpochMilli(epochMs).atZone(ZoneId.systemDefault()))

/** Supabase Auth puts its reason in one of these fields depending on the error. */
private fun authError(e: ApiException): String = try {
    val obj = Json.parseToJsonElement(e.body).jsonObject
    listOf("error_description", "msg", "message")
        .firstNotNullOfOrNull { obj[it]?.jsonPrimitive?.content }
        ?: "Error ${e.code}"
} catch (_: Exception) {
    "Error ${e.code}"
}
