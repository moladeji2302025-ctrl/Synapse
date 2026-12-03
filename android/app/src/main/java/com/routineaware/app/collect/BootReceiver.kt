package com.routineaware.app.collect

import android.content.BroadcastReceiver
import android.content.Context
import android.content.Intent

/** Resumes recording after a restart or an app update, if the user had it on. */
class BootReceiver : BroadcastReceiver() {
    override fun onReceive(context: Context, intent: Intent) {
        when (intent.action) {
            Intent.ACTION_BOOT_COMPLETED, Intent.ACTION_MY_PACKAGE_REPLACED ->
                CollectorService.sync(context)
        }
    }
}
