package com.intellidream.daily.presentation.feedback

import android.app.Activity
import android.graphics.Bitmap
import android.graphics.BitmapFactory
import android.graphics.Canvas
import android.graphics.Paint
import android.graphics.RectF
import android.os.Build
import android.os.Handler
import android.os.Looper
import android.view.PixelCopy
import java.io.ByteArrayOutputStream
import kotlin.coroutines.resume
import kotlin.coroutines.suspendCoroutine
import kotlin.math.max
import kotlin.math.roundToInt

data class FeedbackProcessedImage(
    val imageBytes: ByteArray,
    val thumbnailBytes: ByteArray,
    val width: Int,
    val height: Int,
    val mimeType: String = "image/jpeg"
)

object FeedbackMediaHelper {
    private const val MAX_ALLOWED_BYTES = 480_000

    /**
     * Captures the app's own Window via PixelCopy (requires zero system screen-recording permission).
     */
    suspend fun captureWindowJpeg(activity: Activity): ByteArray? = suspendCoroutine { cont ->
        val window = activity.window ?: run { cont.resume(null); return@suspendCoroutine }
        val decor = window.decorView
        val w = decor.width
        val h = decor.height
        if (w <= 0 || h <= 0) {
            cont.resume(null)
            return@suspendCoroutine
        }
        val bitmap = Bitmap.createBitmap(w, h, Bitmap.Config.ARGB_8888)
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.O) {
            try {
                PixelCopy.request(window, bitmap, { copyResult ->
                    if (copyResult == PixelCopy.SUCCESS) {
                        val out = ByteArrayOutputStream()
                        bitmap.compress(Bitmap.CompressFormat.JPEG, 85, out)
                        bitmap.recycle()
                        cont.resume(out.toByteArray())
                    } else {
                        bitmap.recycle()
                        cont.resume(null)
                    }
                }, Handler(Looper.getMainLooper()))
            } catch (_: Exception) {
                bitmap.recycle()
                cont.resume(null)
            }
        } else {
            val canvas = Canvas(bitmap)
            decor.draw(canvas)
            val out = ByteArrayOutputStream()
            bitmap.compress(Bitmap.CompressFormat.JPEG, 85, out)
            bitmap.recycle()
            cont.resume(out.toByteArray())
        }
    }

    /**
     * Burns normalized [0..1] top-left redaction rectangles directly into the bitmap pixels locally.
     */
    fun applyRedactionRects(rawBytes: ByteArray, normalizedRects: List<RectF>): ByteArray? {
        if (normalizedRects.isEmpty()) return rawBytes
        val decoded = BitmapFactory.decodeByteArray(rawBytes, 0, rawBytes.size) ?: return null
        val mutable = decoded.copy(Bitmap.Config.ARGB_8888, true)
        if (decoded != mutable) decoded.recycle()

        val canvas = Canvas(mutable)
        val fillPaint = Paint().apply {
            color = android.graphics.Color.rgb(18, 23, 33)
            style = Paint.Style.FILL
        }
        val strokePaint = Paint().apply {
            color = android.graphics.Color.argb(120, 64, 191, 242)
            style = Paint.Style.STROKE
            strokeWidth = max(2f, mutable.width * 0.003f)
        }

        val w = mutable.width.toFloat()
        val h = mutable.height.toFloat()
        for (nr in normalizedRects) {
            val left = nr.left.coerceIn(0f, 1f) * w
            val top = nr.top.coerceIn(0f, 1f) * h
            val right = nr.right.coerceIn(0f, 1f) * w
            val bottom = nr.bottom.coerceIn(0f, 1f) * h
            if (right - left > 4f && bottom - top > 4f) {
                val rect = RectF(left, top, right, bottom)
                canvas.drawRect(rect, fillPaint)
                canvas.drawRect(rect, strokePaint)
            }
        }

        val out = ByteArrayOutputStream()
        mutable.compress(Bitmap.CompressFormat.JPEG, 88, out)
        mutable.recycle()
        return out.toByteArray()
    }

    fun compressImage(rawBytes: ByteArray, maxDimension: Int = 1280): FeedbackProcessedImage? {
        val original = BitmapFactory.decodeByteArray(rawBytes, 0, rawBytes.size) ?: return null
        var resized = scaleBitmap(original, maxDimension)
        if (resized != original) original.recycle()

        var quality = 76
        var encoded = compressJpeg(resized, quality)
        while (encoded.size > MAX_ALLOWED_BYTES && quality > 28) {
            quality -= 12
            encoded = compressJpeg(resized, quality)
        }

        if (encoded.size > MAX_ALLOWED_BYTES) {
            val smaller = scaleBitmap(resized, 960)
            if (smaller != resized) resized.recycle()
            resized = smaller
            encoded = compressJpeg(resized, 55)
        }

        if (encoded.size > 524_288) {
            resized.recycle()
            return null
        }

        val thumb = scaleBitmap(resized, 320)
        val thumbBytes = compressJpeg(thumb, 62)
        val finalW = resized.width
        val finalH = resized.height
        if (thumb != resized) thumb.recycle()
        resized.recycle()

        return FeedbackProcessedImage(
            imageBytes = encoded,
            thumbnailBytes = thumbBytes,
            width = finalW,
            height = finalH
        )
    }

    private fun scaleBitmap(src: Bitmap, maxDim: Int): Bitmap {
        val longest = max(src.width, src.height)
        if (longest <= maxDim) return src
        val scale = maxDim.toFloat() / longest.toFloat()
        val targetW = max(1, (src.width * scale).roundToInt())
        val targetH = max(1, (src.height * scale).roundToInt())
        return Bitmap.createScaledBitmap(src, targetW, targetH, true)
    }

    private fun compressJpeg(bmp: Bitmap, quality: Int): ByteArray {
        val out = ByteArrayOutputStream()
        bmp.compress(Bitmap.CompressFormat.JPEG, quality.coerceIn(10, 100), out)
        return out.toByteArray()
    }
}
