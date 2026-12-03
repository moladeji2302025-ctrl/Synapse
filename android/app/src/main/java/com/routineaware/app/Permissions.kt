package com.routineaware.app

import android.Manifest
import android.content.Context
import android.content.pm.PackageManager
import androidx.core.content.ContextCompat

object Permissions {
    private fun granted(context: Context, permission: String) =
        ContextCompat.checkSelfPermission(context, permission) == PackageManager.PERMISSION_GRANTED

    fun hasLocation(context: Context) =
        granted(context, Manifest.permission.ACCESS_FINE_LOCATION) ||
            granted(context, Manifest.permission.ACCESS_COARSE_LOCATION)

    /** Lets location continue after a reboot before the app is opened again. */
    fun hasBackgroundLocation(context: Context) =
        granted(context, Manifest.permission.ACCESS_BACKGROUND_LOCATION)

    fun hasCalendar(context: Context) = granted(context, Manifest.permission.READ_CALENDAR)
}
