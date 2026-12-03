package com.routineaware.app.auto

import com.routineaware.app.wide.WideEngine

import android.content.BroadcastReceiver
import android.content.Context
import android.content.Intent
import com.routineaware.app.graph
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.launch

/** Receives the buttons on task notifications and hands them to the rule engine. */
class ActionReceiver : BroadcastReceiver() {
    override fun onReceive(context: Context, intent: Intent) {
        val ruleId = intent.getStringExtra(EXTRA_RULE) ?: return
        val response = intent.getStringExtra(EXTRA_RESPONSE)
            ?.let { name -> Response.entries.firstOrNull { it.name == name } } ?: return
        val done = goAsync()
        CoroutineScope(Dispatchers.Default).launch {
            try {
                if (ruleId.startsWith(WideEngine.PREFIX)) context.graph.wide.respond(ruleId, response)
                else context.graph.engine.respond(ruleId, response)
            } finally {
                done.finish()
            }
        }
    }

    companion object {
        const val EXTRA_RULE = "rule"
        const val EXTRA_RESPONSE = "response"
    }
}
