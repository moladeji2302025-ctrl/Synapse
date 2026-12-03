package com.routineaware.app.auto

import android.content.Context
import android.speech.tts.TextToSpeech

/**
 * Spoken announcements through the phone's own on-device text-to-speech engine. No recorded or
 * cloned voice is used.
 */
class Voice(private val context: Context) : TextToSpeech.OnInitListener {
    private var tts: TextToSpeech? = null
    private var ready = false
    private var waiting: String? = null

    @Synchronized
    fun speak(text: String) {
        val engine = tts ?: TextToSpeech(context.applicationContext, this).also { tts = it }
        if (ready) engine.speak(text, TextToSpeech.QUEUE_FLUSH, null, UTTERANCE) else waiting = text
    }

    @Synchronized
    override fun onInit(status: Int) {
        ready = status == TextToSpeech.SUCCESS
        if (ready) waiting?.let { tts?.speak(it, TextToSpeech.QUEUE_FLUSH, null, UTTERANCE) }
        waiting = null
    }

    private companion object {
        const val UTTERANCE = "task"
    }
}
