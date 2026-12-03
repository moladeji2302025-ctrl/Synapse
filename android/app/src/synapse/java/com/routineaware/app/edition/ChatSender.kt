package com.routineaware.app.edition

import android.accessibilityservice.AccessibilityService
import android.app.KeyguardManager
import android.content.ComponentName
import android.content.Context
import android.content.Intent
import android.net.Uri
import android.os.Looper
import android.provider.Settings
import android.view.accessibility.AccessibilityEvent
import android.view.accessibility.AccessibilityNodeInfo
import java.util.concurrent.CountDownLatch
import java.util.concurrent.TimeUnit

/**
 * Extended automation (full build only): sends a WhatsApp or Telegram message the user wrote,
 * to the one recipient they chose, when its task fires. The chat is opened with the app's own
 * link (wa.me, tg://resolve) with the text filled in; this service then presses Send, and
 * nothing else. It is limited by its configuration to the two messaging apps, so it sees no
 * other app; it reads no message text and never touches a password field; it does nothing while
 * the phone is locked, and nothing unless a message is waiting to be sent in the next minute.
 */
class ChatSender : AccessibilityService() {

    private class Waiting(val pkg: String, val until: Long, val sent: CountDownLatch)

    override fun onAccessibilityEvent(event: AccessibilityEvent) {
        val w = waiting ?: return
        if (event.packageName?.toString() != w.pkg) return
        if (System.currentTimeMillis() > w.until) { waiting = null; return }
        if (getSystemService(KeyguardManager::class.java).isKeyguardLocked) return
        val root = rootInActiveWindow ?: return
        val button = findSend(root, w.pkg) ?: return
        if (click(button)) {
            waiting = null
            w.sent.countDown()
        }
    }

    override fun onInterrupt() {}

    private fun findSend(root: AccessibilityNodeInfo, pkg: String): AccessibilityNodeInfo? {
        if (pkg.startsWith("com.whatsapp")) {
            root.findAccessibilityNodeInfosByViewId("$pkg:id/send").firstOrNull()?.let { return it }
        }
        return find(root, 0)
    }

    /** The visible button whose description is Send; never an editable or password field. */
    private fun find(n: AccessibilityNodeInfo, depth: Int): AccessibilityNodeInfo? {
        if (depth > 30 || n.isPassword || n.isEditable) return null
        val desc = n.contentDescription?.toString()?.trim()
        if (n.isVisibleToUser && desc.equals("Send", ignoreCase = true)) return n
        for (i in 0 until n.childCount) {
            val c = n.getChild(i) ?: continue
            find(c, depth + 1)?.let { return it }
        }
        return null
    }

    private fun click(n: AccessibilityNodeInfo): Boolean {
        var node: AccessibilityNodeInfo? = n
        while (node != null && !node.isClickable) node = node.parent
        return node?.performAction(AccessibilityNodeInfo.ACTION_CLICK) == true
    }

    companion object {
        const val WHATSAPP = "com.whatsapp"
        const val WHATSAPP_BUSINESS = "com.whatsapp.w4b"
        const val TELEGRAM = "org.telegram.messenger"
        private const val WAIT_MS = 15_000L

        @Volatile private var waiting: Waiting? = null

        fun enabled(context: Context): Boolean {
            val me = ComponentName(context, ChatSender::class.java).flattenToString()
            val on = Settings.Secure.getString(context.contentResolver, Settings.Secure.ENABLED_ACCESSIBILITY_SERVICES) ?: return false
            return on.split(':').any { it.equals(me, ignoreCase = true) }
        }

        private fun installed(context: Context, pkg: String) =
            runCatching { context.packageManager.getPackageInfo(pkg, 0); true }.getOrDefault(false)

        /** The chat link with the text filled in, for the app installed, or null. */
        fun intent(context: Context, action: String, to: String, text: String): Pair<String, Intent>? = when (action) {
            "whatsapp_send" -> {
                val pkg = listOf(WHATSAPP, WHATSAPP_BUSINESS).firstOrNull { installed(context, it) }
                val digits = to.filter { it.isDigit() }
                if (pkg == null || digits.length < 7) null
                else pkg to Intent(Intent.ACTION_VIEW, Uri.parse("https://wa.me/$digits?text=${Uri.encode(text)}")).setPackage(pkg)
            }
            "telegram_send" -> {
                if (!installed(context, TELEGRAM)) null else {
                    val who = to.trim().removePrefix("@")
                    val target = if (who.all { it.isDigit() || it == '+' }) "phone=${who.filter { it.isDigit() }}" else "domain=${Uri.encode(who)}"
                    TELEGRAM to Intent(Intent.ACTION_VIEW, Uri.parse("tg://resolve?$target&text=${Uri.encode(text)}")).setPackage(TELEGRAM)
                }
            }
            else -> null
        }

        /**
         * Opens the chat and waits (off the main thread) up to 15 seconds for Send to be pressed.
         * An app with an enabled accessibility service may open a screen from the background.
         */
        fun send(context: Context, action: String, to: String, text: String): RunResult {
            if (!enabled(context)) return RunResult.NO_PERMISSION
            if (context.getSystemService(KeyguardManager::class.java).isKeyguardLocked) return RunResult.FAILED
            val (pkg, intent) = intent(context, action, to, text.take(1000)) ?: return RunResult.FAILED
            val latch = CountDownLatch(1)
            waiting = Waiting(pkg, System.currentTimeMillis() + WAIT_MS, latch)
            context.startActivity(intent.addFlags(Intent.FLAG_ACTIVITY_NEW_TASK))
            if (Looper.myLooper() == Looper.getMainLooper()) return RunResult.DONE
            val sent = latch.await(WAIT_MS, TimeUnit.MILLISECONDS)
            if (!sent) waiting = null
            return if (sent) RunResult.DONE else RunResult.FAILED
        }

        fun settings(): Intent = Intent(Settings.ACTION_ACCESSIBILITY_SETTINGS)
    }
}
