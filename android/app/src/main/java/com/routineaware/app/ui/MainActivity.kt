package com.routineaware.app.ui

import android.os.Bundle
import androidx.activity.ComponentActivity
import androidx.activity.compose.setContent
import androidx.activity.enableEdgeToEdge
import androidx.compose.foundation.layout.safeDrawingPadding
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalContext
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import com.routineaware.app.graph

class MainActivity : ComponentActivity() {
    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        enableEdgeToEdge()
        setContent {
            SoftTheme {
                Root(Modifier.safeDrawingPadding())
            }
        }
    }
}

@Composable
private fun Root(modifier: Modifier) {
    val g = LocalContext.current.graph
    val session by g.session.session.collectAsStateWithLifecycle()
    var onboarded by remember { mutableStateOf(g.consent.onboarded) }

    when {
        session == null -> SignInScreen(modifier, onSignedIn = { onboarded = g.consent.onboarded })
        !onboarded -> ConsentScreen(modifier, onDone = {
            g.consent.onboarded = true
            onboarded = true
        })
        else -> MainScreen(modifier, onSignedOut = { onboarded = false })
    }
}
