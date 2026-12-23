package com.intellidream.daily.presentation.feedback

import android.content.Context
import android.content.Intent
import android.media.MediaPlayer
import android.media.MediaRecorder
import android.os.Build
import android.os.Bundle
import android.speech.RecognitionListener
import android.speech.RecognizerIntent
import android.speech.SpeechRecognizer
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableFloatStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.setValue
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.Job
import kotlinx.coroutines.delay
import kotlinx.coroutines.launch
import java.io.File
import java.util.Locale

enum class AndroidSpeechLocale(val tag: String, val label: String) {
    ROMANIAN("ro-RO", "RO"),
    ENGLISH("en-US", "EN")
}

/**
 * Manages live Android SpeechRecognizer dictation (0 bytes audio by default)
 * and optional compressed AAC-LC 16kHz mono recording (<= 60s, ~150 KB/min).
 */
class FeedbackVoiceController(private val context: Context) {
    var speechLocale by mutableStateOf(
        if (Locale.getDefault().language.startsWith("ro", ignoreCase = true)) {
            AndroidSpeechLocale.ROMANIAN
        } else {
            AndroidSpeechLocale.ENGLISH
        }
    )
    var isRecording by mutableStateOf(false)
        private set
    var elapsedSeconds by mutableFloatStateOf(0f)
        private set
    var recordedAudioBytes by mutableStateOf<ByteArray?>(null)
        private set
    var recordedDurationSec by mutableStateOf<Double?>(null)
        private set
    var isPlayingPreview by mutableStateOf(false)
        private set
    var statusError by mutableStateOf<String?>(null)
        private set

    private var speechRecognizer: SpeechRecognizer? = null
    private var mediaRecorder: MediaRecorder? = null
    private var mediaPlayer: MediaPlayer? = null
    private var tempAudioFile: File? = null
    private var timerJob: Job? = null
    private var currentIncludesAudio: Boolean = false
    private var baseTextBeforeDictation: String = ""
    private var appendSeparator: String = " "
    private var transformSpoken: ((String) -> String)? = null

    fun clearRecordedAudio() {
        stopPlayback()
        recordedAudioBytes = null
        recordedDurationSec = null
        elapsedSeconds = 0f
        tempAudioFile?.delete()
        tempAudioFile = null
    }

    fun startOrStop(
        scope: CoroutineScope,
        currentText: String,
        attachOriginalAudio: Boolean,
        appendSeparator: String = " ",
        transformSpoken: ((String) -> String)? = null,
        onTextChanged: (String) -> Unit
    ) {
        if (isRecording) {
            stop()
            return
        }
        statusError = null
        baseTextBeforeDictation = currentText.trim()
        this.appendSeparator = appendSeparator
        this.transformSpoken = transformSpoken
        currentIncludesAudio = attachOriginalAudio

        if (attachOriginalAudio) {
            startCompressedAudioRecording(scope)
        } else {
            startLiveSpeechRecognition(onTextChanged)
        }
    }

    fun stop() {
        timerJob?.cancel()
        timerJob = null

        if (currentIncludesAudio) {
            val dur = elapsedSeconds.toDouble().coerceIn(1.0, 60.0)
            runCatching { mediaRecorder?.stop() }
            runCatching { mediaRecorder?.release() }
            mediaRecorder = null
            isRecording = false

            val file = tempAudioFile
            if (file != null && file.exists()) {
                val bytes = file.readBytes()
                if (bytes.size <= 524_288 && bytes.isNotEmpty()) {
                    recordedAudioBytes = bytes
                    recordedDurationSec = dur
                } else if (bytes.size > 524_288) {
                    statusError = "Audio exceeded 512 KB limit; please record a shorter note."
                }
            }
        } else {
            runCatching { speechRecognizer?.stopListening() }
            runCatching { speechRecognizer?.destroy() }
            speechRecognizer = null
            isRecording = false
        }
    }

    fun togglePlayback() {
        if (isPlayingPreview) {
            stopPlayback()
            return
        }
        val file = tempAudioFile ?: return
        if (!file.exists()) return
        try {
            val player = MediaPlayer().apply {
                setDataSource(file.absolutePath)
                prepare()
                setOnCompletionListener {
                    isPlayingPreview = false
                }
                start()
            }
            mediaPlayer = player
            isPlayingPreview = true
        } catch (_: Exception) {
            statusError = "Unable to play audio preview."
        }
    }

    fun stopPlayback() {
        runCatching { mediaPlayer?.stop() }
        runCatching { mediaPlayer?.release() }
        mediaPlayer = null
        isPlayingPreview = false
    }

    fun release() {
        if (isRecording) stop()
        stopPlayback()
    }

    private fun startLiveSpeechRecognition(onTextChanged: (String) -> Unit) {
        if (!SpeechRecognizer.isRecognitionAvailable(context)) {
            statusError = "On-device speech recognition is unavailable on this device."
            return
        }
        try {
            val recognizer = SpeechRecognizer.createSpeechRecognizer(context)
            speechRecognizer = recognizer

            val intent = Intent(RecognizerIntent.ACTION_RECOGNIZE_SPEECH).apply {
                putExtra(RecognizerIntent.EXTRA_LANGUAGE_MODEL, RecognizerIntent.LANGUAGE_MODEL_FREE_FORM)
                putExtra(RecognizerIntent.EXTRA_LANGUAGE, speechLocale.tag)
                putExtra(RecognizerIntent.EXTRA_PARTIAL_RESULTS, true)
                if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.M) {
                    putExtra(RecognizerIntent.EXTRA_PREFER_OFFLINE, true)
                }
            }

            recognizer.setRecognitionListener(object : RecognitionListener {
                override fun onReadyForSpeech(params: Bundle?) {}
                override fun onBeginningOfSpeech() {}
                override fun onRmsChanged(rmsdB: Float) {}
                override fun onBufferReceived(buffer: ByteArray?) {}
                override fun onEndOfSpeech() {}
                override fun onEvent(eventType: Int, params: Bundle?) {}

                override fun onError(error: Int) {
                    isRecording = false
                    if (error != SpeechRecognizer.ERROR_CLIENT && error != SpeechRecognizer.ERROR_SPEECH_TIMEOUT) {
                        statusError = "Speech recognition stopped (code $error)."
                    }
                }

                override fun onPartialResults(partialResults: Bundle?) {
                    val spoken = partialResults
                        ?.getStringArrayList(SpeechRecognizer.RESULTS_RECOGNITION)
                        ?.firstOrNull()
                        ?.trim()
                        .orEmpty()
                    if (spoken.isNotEmpty()) {
                        val processed = transformSpoken?.invoke(spoken) ?: spoken
                        val combined = when {
                            baseTextBeforeDictation.isEmpty() -> processed
                            processed.startsWith("\n") || baseTextBeforeDictation.endsWith("\n") -> "$baseTextBeforeDictation$processed"
                            else -> "$baseTextBeforeDictation$appendSeparator$processed"
                        }
                        onTextChanged(combined)
                    }
                }

                override fun onResults(results: Bundle?) {
                    val spoken = results
                        ?.getStringArrayList(SpeechRecognizer.RESULTS_RECOGNITION)
                        ?.firstOrNull()
                        ?.trim()
                        .orEmpty()
                    if (spoken.isNotEmpty()) {
                        val processed = transformSpoken?.invoke(spoken) ?: spoken
                        val combined = when {
                            baseTextBeforeDictation.isEmpty() -> processed
                            processed.startsWith("\n") || baseTextBeforeDictation.endsWith("\n") -> "$baseTextBeforeDictation$processed"
                            else -> "$baseTextBeforeDictation$appendSeparator$processed"
                        }
                        onTextChanged(combined)
                        baseTextBeforeDictation = combined
                    }
                    isRecording = false
                }
            })

            isRecording = true
            elapsedSeconds = 0f
            recognizer.startListening(intent)
        } catch (e: Exception) {
            runCatching { speechRecognizer?.destroy() }
            speechRecognizer = null
            isRecording = false
            statusError = "Voice recognition unavailable: ${e.message ?: "check microphone & speech services"}."
        }
    }

    private fun startCompressedAudioRecording(scope: CoroutineScope) {
        clearRecordedAudio()
        val outFile = File(context.cacheDir, "daily_feedback_${System.currentTimeMillis()}.m4a")
        tempAudioFile = outFile

        try {
            @Suppress("DEPRECATION")
            val recorder = if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.S) {
                MediaRecorder(context)
            } else {
                MediaRecorder()
            }
            recorder.apply {
                setAudioSource(MediaRecorder.AudioSource.MIC)
                setOutputFormat(MediaRecorder.OutputFormat.MPEG_4)
                setAudioEncoder(MediaRecorder.AudioEncoder.AAC)
                setAudioChannels(1)
                setAudioSamplingRate(16_000)
                setAudioEncodingBitRate(20_000)
                setMaxDuration(60_000)
                setOutputFile(outFile.absolutePath)
                setOnInfoListener { _, what, _ ->
                    if (what == MediaRecorder.MEDIA_RECORDER_INFO_MAX_DURATION_REACHED && isRecording) {
                        stop()
                    }
                }
                prepare()
                start()
            }
            mediaRecorder = recorder
            isRecording = true
            elapsedSeconds = 0f

            timerJob = scope.launch(Dispatchers.Main) {
                while (isRecording && elapsedSeconds < 60f) {
                    delay(200L)
                    elapsedSeconds += 0.2f
                }
                if (isRecording) stop()
            }
        } catch (e: Exception) {
            statusError = "Audio recorder failed: ${e.message}"
            isRecording = false
        }
    }
}
