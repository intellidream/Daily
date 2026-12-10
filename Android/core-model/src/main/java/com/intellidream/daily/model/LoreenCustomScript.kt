package com.intellidream.daily.model

import kotlin.math.abs
import kotlin.math.hypot
import kotlin.math.max
import kotlin.math.min
import kotlin.math.roundToInt
import kotlin.math.sqrt

enum class LoreenStrokeWeight(val halfStroke: Int, val displayName: String) {
    THIN(24, "Thin"),
    REGULAR(33, "Regular"),
    BOLD(44, "Bold");

    companion object {
        fun nearest(width: Int): LoreenStrokeWeight =
            entries.minByOrNull { abs(it.halfStroke - width) } ?: REGULAR
    }
}

data class LoreenCustomScriptConfig(
    val isActive: Boolean = false,
    val scriptName: String = "My Script",
    val version: Int = 1,
    val strokeWidth: Int = LoreenStrokeWeight.REGULAR.halfStroke,
    val overrides: Map<String, List<List<LoreenPoint>>> = emptyMap(),
    val updatedAtEpochMs: Long = System.currentTimeMillis()
) {
    val hasCustomGlyphs: Boolean
        get() = overrides.isNotEmpty()

    val effectiveWeight: LoreenStrokeWeight
        get() = LoreenStrokeWeight.nearest(strokeWidth)

    fun strokesForCharacterOverrides(): Map<Char, List<List<LoreenPoint>>> {
        val mapped = LinkedHashMap<Char, List<List<LoreenPoint>>>(overrides.size)
        for ((key, strokes) in overrides) {
            if (key.length != 1 || strokes.isEmpty()) continue
            val ch = key[0].uppercaseChar()
            if (ch in 'A'..'Z') {
                mapped[ch] = strokes
            }
        }
        return mapped
    }

    fun compactOverridesPayload(): Map<String, List<List<List<Int>>>> {
        val payload = LinkedHashMap<String, List<List<List<Int>>>>(overrides.size)
        for ((key, strokes) in overrides) {
            val upper = key.uppercase()
            if (upper.length != 1 || upper[0] !in 'A'..'Z') continue
            val encodedStrokes = strokes.mapNotNull { stroke ->
                if (stroke.isEmpty()) return@mapNotNull null
                stroke.map { pt ->
                    val qx = (min(1.0, max(0.0, pt.x)) * 1000.0).roundToInt()
                    val qy = (min(1.0, max(0.0, pt.y)) * 1000.0).roundToInt()
                    listOf(qx, qy)
                }
            }
            if (encodedStrokes.isNotEmpty()) {
                payload[upper] = encodedStrokes
            }
        }
        return payload
    }

    companion object {
        fun expandCompactOverrides(
            compact: Map<String, List<List<List<Int>>>>
        ): Map<String, List<List<LoreenPoint>>> {
            val result = LinkedHashMap<String, List<List<LoreenPoint>>>()
            for ((key, rawStrokes) in compact) {
                val upper = key.uppercase()
                if (upper.length != 1 || upper[0] !in 'A'..'Z') continue
                val expanded = rawStrokes.mapNotNull { stroke ->
                    val pts = stroke.mapNotNull { pair ->
                        if (pair.size < 2) return@mapNotNull null
                        val nx = min(1.0, max(0.0, pair[0] / 1000.0))
                        val ny = min(1.0, max(0.0, pair[1] / 1000.0))
                        LoreenPoint(nx, ny)
                    }
                    pts.ifEmpty { null }
                }
                if (expanded.isNotEmpty()) {
                    result[upper] = expanded
                }
            }
            return result
        }
    }
}

/**
 * Cleans, Chaikin-smooths, and Douglas-Peucker simplifies hand-drawn strokes
 * identically across Apple/Android/WinUI (~150 bytes/letter) while keeping intentional dots.
 */
object LoreenStrokeSmoother {
    fun clean(strokes: List<List<LoreenPoint>>): List<List<LoreenPoint>> =
        strokes.mapNotNull { cleanSingleStroke(it) }

    private fun cleanSingleStroke(raw: List<LoreenPoint>): List<LoreenPoint>? {
        val clamped = raw.map {
            LoreenPoint(
                x = min(0.98, max(0.02, it.x)),
                y = min(0.98, max(0.02, it.y))
            )
        }
        val first = clamped.firstOrNull() ?: return null

        val deduped = ArrayList<LoreenPoint>(clamped.size)
        deduped.add(first)
        for (i in 1 until clamped.size) {
            val pt = clamped[i]
            val prev = deduped.last()
            if (hypot(pt.x - prev.x, pt.y - prev.y) >= 0.004) {
                deduped.add(pt)
            }
        }

        if (deduped.size == 1) return deduped

        var smoothed: List<LoreenPoint> = deduped
        if (smoothed.size >= 3) {
            val next = ArrayList<LoreenPoint>(smoothed.size * 2)
            next.add(smoothed[0])
            for (idx in 0 until smoothed.size - 1) {
                val p0 = smoothed[idx]
                val p1 = smoothed[idx + 1]
                next.add(LoreenPoint(0.75 * p0.x + 0.25 * p1.x, 0.75 * p0.y + 0.25 * p1.y))
                next.add(LoreenPoint(0.25 * p0.x + 0.75 * p1.x, 0.25 * p0.y + 0.75 * p1.y))
            }
            next.add(smoothed.last())
            smoothed = next
        }

        var simplified = douglasPeucker(smoothed, 0.006)
        if (simplified.size > 40) {
            simplified = douglasPeucker(smoothed, 0.012)
        }
        if (simplified.size > 40) {
            val step = max(1, simplified.size / 39)
            val capped = ArrayList<LoreenPoint>(41)
            var idx = 0
            while (idx < simplified.size - 1) {
                capped.add(simplified[idx])
                idx += step
            }
            capped.add(simplified.last())
            simplified = capped
        }
        return simplified.ifEmpty { null }
    }

    private fun douglasPeucker(pts: List<LoreenPoint>, epsilon: Double): List<LoreenPoint> {
        if (pts.size < 3) return pts
        val start = pts.first()
        val end = pts.last()
        var maxDist = 0.0
        var maxIdx = 0

        for (i in 1 until pts.size - 1) {
            val d = perpendicularDistance(pts[i], start, end)
            if (d > maxDist) {
                maxDist = d
                maxIdx = i
            }
        }

        return if (maxDist > epsilon) {
            val left = douglasPeucker(pts.subList(0, maxIdx + 1), epsilon)
            val right = douglasPeucker(pts.subList(maxIdx, pts.size), epsilon)
            ArrayList<LoreenPoint>(left.size + right.size).apply {
                addAll(left.dropLast(1))
                addAll(right)
            }
        } else {
            listOf(start, end)
        }
    }

    private fun perpendicularDistance(p: LoreenPoint, a: LoreenPoint, b: LoreenPoint): Double {
        val dx = b.x - a.x
        val dy = b.y - a.y
        val magSq = dx * dx + dy * dy
        if (magSq < 1e-12) return hypot(p.x - a.x, p.y - a.y)
        return abs(dy * p.x - dx * p.y + b.x * a.y - b.y * a.x) / sqrt(magSq)
    }
}
