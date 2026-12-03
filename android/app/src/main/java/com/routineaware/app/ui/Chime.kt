package com.routineaware.app.ui

import android.content.Context
import android.media.AudioAttributes
import android.media.AudioFormat
import android.media.AudioTrack
import kotlin.math.PI
import kotlin.math.exp
import kotlin.math.ln
import kotlin.math.sin

/**
 * Soft chimes, synthesised (no audio files), the same notes as the web and the PC agent:
 *  PROMPT  something needs you: E5 then A5, rising
 *  DONE    something was done: C6 and E6 together
 *  SOFT    cancelled, declined, undone: A5 then E5, falling, quieter
 *  TAP     a light touch: one short A6, very quiet
 * Each note is a sine with a 12 ms attack and a long exponential tail, plus a faint fifth and
 * octave for shimmer. Played on the sonification stream; off when the user turns chimes off.
 */
enum class Chime(val notes: List<Note>) {
    PROMPT(listOf(Note(659.25, 0.0, 0.9, 0.16), Note(880.0, 0.12, 1.1, 0.14))),
    DONE(listOf(Note(1046.5, 0.0, 1.2, 0.12), Note(1318.5, 0.02, 1.2, 0.09))),
    SOFT(listOf(Note(880.0, 0.0, 0.7, 0.08), Note(659.25, 0.14, 0.9, 0.07))),
    TAP(listOf(Note(1760.0, 0.0, 0.18, 0.035)));

    data class Note(val freq: Double, val at: Double, val dur: Double, val gain: Double)

    /** 16-bit mono PCM of the whole chime. */
    fun pcm(rate: Int = RATE): ShortArray {
        val length = ((notes.maxOf { it.at + it.dur } + 0.05) * rate).toInt()
        val mix = DoubleArray(length)
        for (n in notes) {
            val start = (n.at * rate).toInt()
            val count = (n.dur * rate).toInt()
            val decay = ln(0.0001) / count
            val attack = (0.012 * rate).toInt()
            for (i in 0 until count) {
                if (start + i >= length) break
                val env = (if (i < attack) i.toDouble() / attack else 1.0) * exp(decay * i)
                val t = i.toDouble() / rate
                val s = sin(2 * PI * n.freq * t) + 0.12 * sin(2 * PI * n.freq * 1.5 * t) + 0.06 * sin(2 * PI * n.freq * 2 * t)
                mix[start + i] += n.gain * env * s
            }
        }
        return ShortArray(length) { (mix[it].coerceIn(-1.0, 1.0) * Short.MAX_VALUE).toInt().toShort() }
    }

    fun play(context: Context) {
        if (!enabled(context)) return
        Thread {
            runCatching {
                val data = cache.getOrPut(this) { pcm() }
                val track = AudioTrack.Builder()
                    .setAudioAttributes(AudioAttributes.Builder()
                        .setUsage(AudioAttributes.USAGE_ASSISTANCE_SONIFICATION)
                        .setContentType(AudioAttributes.CONTENT_TYPE_SONIFICATION).build())
                    .setAudioFormat(AudioFormat.Builder().setEncoding(AudioFormat.ENCODING_PCM_16BIT)
                        .setSampleRate(RATE).setChannelMask(AudioFormat.CHANNEL_OUT_MONO).build())
                    .setTransferMode(AudioTrack.MODE_STATIC)
                    .setBufferSizeInBytes(data.size * 2)
                    .build()
                track.write(data, 0, data.size)
                track.play()
                Thread.sleep((data.size * 1000L / RATE) + 50)
                track.release()
            }
        }.start()
    }

    companion object {
        private const val RATE = 44_100
        private val cache = java.util.concurrent.ConcurrentHashMap<Chime, ShortArray>()

        fun enabled(context: Context) =
            context.getSharedPreferences("ui", Context.MODE_PRIVATE).getBoolean("chimes", true)

        fun setEnabled(context: Context, on: Boolean) =
            context.getSharedPreferences("ui", Context.MODE_PRIVATE).edit().putBoolean("chimes", on).apply()
    }
}
