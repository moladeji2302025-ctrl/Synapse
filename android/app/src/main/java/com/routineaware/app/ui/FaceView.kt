package com.routineaware.app.ui

import android.annotation.SuppressLint
import android.graphics.Color as AndroidColor
import android.webkit.WebResourceRequest
import android.webkit.WebResourceResponse
import android.webkit.WebView
import android.webkit.WebViewClient
import androidx.compose.foundation.layout.size
import androidx.compose.runtime.Composable
import androidx.compose.runtime.DisposableEffect
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.remember
import androidx.compose.ui.Modifier
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp
import androidx.compose.ui.viewinterop.AndroidView
import java.io.FileNotFoundException

/**
 * The Synapse face on the phone (full build): the same face.js and moods.js as the web and the PC,
 * run in a transparent WebView from the app's own assets. Nothing is loaded from the network and
 * the page can reach nothing else: only the files under assets/face are served.
 */
@SuppressLint("SetJavaScriptEnabled")
@Composable
fun FaceView(mood: String, modifier: Modifier = Modifier, size: Dp = 200.dp, play: String? = null) {
    val view = remember { arrayOfNulls<WebView>(1) }
    val ready = remember { booleanArrayOf(false) }
    AndroidView(
        modifier = modifier.size(size),
        factory = { context ->
            WebView(context).also { web ->
                view[0] = web
                web.setBackgroundColor(AndroidColor.TRANSPARENT)
                web.isVerticalScrollBarEnabled = false
                web.isHorizontalScrollBarEnabled = false
                web.settings.javaScriptEnabled = true
                web.settings.allowFileAccess = false
                web.settings.allowContentAccess = false
                web.webViewClient = object : WebViewClient() {
                    override fun shouldInterceptRequest(v: WebView, request: WebResourceRequest): WebResourceResponse? {
                        val url = request.url
                        if (url.host != HOST) return WebResourceResponse("text/plain", "utf-8", 403, "Blocked", emptyMap(), null)
                        val name = url.lastPathSegment ?: "face.html"
                        if (name !in FILES) return WebResourceResponse("text/plain", "utf-8", 404, "Not found", emptyMap(), null)
                        return try {
                            val mime = if (name.endsWith(".js")) "text/javascript" else "text/html"
                            WebResourceResponse(mime, "utf-8", v.context.assets.open("face/$name"))
                        } catch (_: FileNotFoundException) {
                            WebResourceResponse("text/plain", "utf-8", 404, "Not found", emptyMap(), null)
                        }
                    }

                    override fun shouldOverrideUrlLoading(v: WebView, request: WebResourceRequest) = request.url.host != HOST
                    override fun onPageFinished(v: WebView, url: String) { ready[0] = true }
                }
                web.loadUrl("https://$HOST/face.html?mood=$mood")
            }
        },
        update = {},
        onRelease = { it.destroy() },
    )
    LaunchedEffect(mood) { if (ready[0]) view[0]?.evaluateJavascript("setMood('$mood')", null) }
    LaunchedEffect(play) { if (play != null && play.all(Char::isLetter)) view[0]?.evaluateJavascript("play('$play')", null) }
    DisposableEffect(Unit) { onDispose { view[0] = null } }
}

private const val HOST = "face.synapse.invalid"
private val FILES = setOf("face.html", "face.js", "moods.js")
