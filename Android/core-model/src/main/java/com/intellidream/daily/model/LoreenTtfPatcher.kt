package com.intellidream.daily.model

import java.io.ByteArrayOutputStream
import kotlin.math.PI
import kotlin.math.atan2
import kotlin.math.cos
import kotlin.math.hypot
import kotlin.math.max
import kotlin.math.min
import kotlin.math.roundToInt
import kotlin.math.sin

/**
 * Deterministic, zero-dependency binary TrueType (sfnt) patcher matching `DailyCore`'s `LoreenTtfPatcher.swift`.
 * Patches only user-overridden A–Z glyph outlines (`glyf`) and advance metrics (`hmtx`) over bundled `loreen_regular.ttf`,
 * preserving lowercase/diacritic `cmap` and emitting a cache-busted `LoreenCustom-vN` `.ttf` binary.
 */
object LoreenTtfPatcher {
    private const val DEFAULT_ADVANCE = 860

    private data class CompiledGlyph(
        val glyphData: ByteArray,
        val advanceWidth: Int,
        val xMin: Int,
        val yMin: Int,
        val xMax: Int,
        val yMax: Int,
        val contourCount: Int,
        val pointCount: Int
    )

    private data class HMetric(val advance: Int, val lsb: Int)

    private data class NameRecord(
        val platformID: Int,
        val encodingID: Int,
        val languageID: Int,
        val nameID: Int,
        val bytes: ByteArray
    )

    private data class PaddedTable(
        val tag: String,
        val data: ByteArray,
        val unpaddedLength: Int,
        val offset: Int,
        val checksum: Long
    )

    fun buildCustomFont(
        baseFontBytes: ByteArray,
        overrides: Map<String, List<List<LoreenPoint>>>,
        halfStroke: Double,
        familyAndPostScriptName: String,
        versionNumber: Int
    ): ByteArray {
        require(baseFontBytes.size >= 12) { "Base Loreen TTF data is malformed or truncated." }
        val numTables = readUInt16(baseFontBytes, 4)
        require(numTables >= 10 && baseFontBytes.size >= 12 + numTables * 16) {
            "Base Loreen TTF table directory is invalid."
        }

        val tables = HashMap<String, ByteArray>(numTables)
        for (i in 0 until numTables) {
            val recOffset = 12 + i * 16
            val tag = String(baseFontBytes, recOffset, 4, Charsets.US_ASCII)
            val offset = readUInt32(baseFontBytes, recOffset + 8).toInt()
            val length = readUInt32(baseFontBytes, recOffset + 12).toInt()
            require(offset >= 0 && length >= 0 && offset + length <= baseFontBytes.size) {
                "Base Loreen TTF table '$tag' bounds are invalid."
            }
            tables[tag] = baseFontBytes.copyOfRange(offset, offset + length)
        }

        val required = listOf("OS/2", "cmap", "glyf", "head", "hhea", "hmtx", "loca", "maxp", "name", "post")
        for (tag in required) {
            require(tables.containsKey(tag)) { "Base Loreen TTF is missing required table '$tag'." }
        }

        val head = tables["head"]!!.copyOf()
        val hhea = tables["hhea"]!!.copyOf()
        val maxp = tables["maxp"]!!.copyOf()
        val hmtx = tables["hmtx"]!!
        val loca = tables["loca"]!!
        val glyf = tables["glyf"]!!
        val cmap = tables["cmap"]!!

        require(head.size >= 54 && hhea.size >= 36 && maxp.size >= 10) {
            "Base Loreen TTF core headers are truncated."
        }

        val numGlyphs = readUInt16(maxp, 4)
        val indexToLocFormat = readInt16(head, 50)
        val numHMetrics = readUInt16(hhea, 34)
        require(numGlyphs > 0 && numHMetrics == numGlyphs) {
            "Base Loreen TTF glyph count mismatch."
        }

        // 1. Parse loca into per-glyph slices
        val locaOffsets = IntArray(numGlyphs + 1)
        if (indexToLocFormat == 0) {
            require(loca.size >= (numGlyphs + 1) * 2)
            for (i in 0..numGlyphs) locaOffsets[i] = readUInt16(loca, i * 2) * 2
        } else {
            require(loca.size >= (numGlyphs + 1) * 4)
            for (i in 0..numGlyphs) locaOffsets[i] = readUInt32(loca, i * 4).toInt()
        }

        val glyphSlices = ArrayList<ByteArray>(numGlyphs)
        for (gid in 0 until numGlyphs) {
            val start = locaOffsets[gid]
            val end = locaOffsets[gid + 1]
            require(start in 0..end && end <= glyf.size) { "Invalid glyph slice for gid=$gid" }
            glyphSlices.add(glyf.copyOfRange(start, end))
        }

        // 2. Parse hmtx
        require(hmtx.size >= numGlyphs * 4)
        val metrics = ArrayList<HMetric>(numGlyphs)
        for (gid in 0 until numGlyphs) {
            metrics.add(
                HMetric(
                    advance = readUInt16(hmtx, gid * 4),
                    lsb = readInt16(hmtx, gid * 4 + 2)
                )
            )
        }

        // 3. Map A–Z via existing cmap format 4 subtable
        val letterGids = parseCmapAsciiUppercaseGids(cmap)

        var globalXMin = readInt16(head, 36)
        var globalYMin = readInt16(head, 38)
        var globalXMax = readInt16(head, 40)
        var globalYMax = readInt16(head, 42)
        var maxPoints = readUInt16(maxp, 6)
        var maxContours = readUInt16(maxp, 8)

        // 4. Patch overridden glyphs
        val effectiveHalfStroke = min(56.0, max(16.0, halfStroke))
        for ((rawKey, rawStrokes) in overrides) {
            val key = rawKey.uppercase()
            if (key.length != 1 || rawStrokes.isEmpty()) continue
            val gid = letterGids[key] ?: continue
            if (gid !in 0 until numGlyphs) continue

            val compiled = encodeStrokesAsSimpleGlyph(rawStrokes, effectiveHalfStroke)
            glyphSlices[gid] = compiled.glyphData
            metrics[gid] = HMetric(compiled.advanceWidth, compiled.xMin)

            if (compiled.pointCount > maxPoints) maxPoints = compiled.pointCount
            if (compiled.contourCount > maxContours) maxContours = compiled.contourCount
            if (compiled.pointCount > 0) {
                globalXMin = min(globalXMin, compiled.xMin)
                globalYMin = min(globalYMin, compiled.yMin)
                globalXMax = max(globalXMax, compiled.xMax)
                globalYMax = max(globalYMax, compiled.yMax)
            }
        }

        // 5. Rebuild glyf & long 32-bit loca
        val newGlyf = ByteArrayOutputStream()
        val newLoca = ByteArrayOutputStream((numGlyphs + 1) * 4)
        for (gid in 0 until numGlyphs) {
            writeUInt32(newLoca, newGlyf.size().toLong())
            val slice = glyphSlices[gid]
            newGlyf.write(slice)
            val pad = (4 - (slice.size % 4)) % 4
            for (p in 0 until pad) newGlyf.write(0)
        }
        writeUInt32(newLoca, newGlyf.size().toLong())

        // 6. Rebuild hmtx
        val newHmtx = ByteArrayOutputStream(numGlyphs * 4)
        var maxAdvance = 0
        for (m in metrics) {
            writeUInt16(newHmtx, m.advance)
            writeInt16(newHmtx, m.lsb)
            if (m.advance > maxAdvance) maxAdvance = m.advance
        }

        // 7. Patch head, maxp, hhea
        putInt16(head, 36, globalXMin.coerceIn(Short.MIN_VALUE.toInt(), Short.MAX_VALUE.toInt()))
        putInt16(head, 38, globalYMin.coerceIn(Short.MIN_VALUE.toInt(), Short.MAX_VALUE.toInt()))
        putInt16(head, 40, globalXMax.coerceIn(Short.MIN_VALUE.toInt(), Short.MAX_VALUE.toInt()))
        putInt16(head, 42, globalYMax.coerceIn(Short.MIN_VALUE.toInt(), Short.MAX_VALUE.toInt()))
        putInt16(head, 50, 1) // indexToLocFormat = 1 (32-bit loca)
        putUInt32(head, 8, 0L)

        putUInt16(maxp, 6, maxPoints.coerceIn(0, 65535))
        putUInt16(maxp, 8, maxContours.coerceIn(0, 65535))

        putUInt16(hhea, 10, maxAdvance.coerceIn(0, 65535))

        // 8. Rebuild name table
        val newName = buildNameTable(familyAndPostScriptName, versionNumber)

        tables["glyf"] = newGlyf.toByteArray()
        tables["loca"] = newLoca.toByteArray()
        tables["hmtx"] = newHmtx.toByteArray()
        tables["head"] = head
        tables["maxp"] = maxp
        tables["hhea"] = hhea
        tables["name"] = newName

        return assembleSfnt(tables)
    }

    private fun normalizedToFontUnits(pt: LoreenPoint): Pair<Double, Double> {
        val nx = min(1.0, max(0.0, pt.x))
        val ny = min(1.0, max(0.0, pt.y))
        val fx = 430.0 + (nx - 0.5) * 1140.0
        val fy = min(820.0, max(-160.0, (0.8166667 - ny) * 1176.0))
        return fx to fy
    }

    private fun encodeStrokesAsSimpleGlyph(
        strokes: List<List<LoreenPoint>>,
        halfStroke: Double
    ): CompiledGlyph {
        var contours = ArrayList<List<Pair<Int, Int>>>()

        for (rawStroke in strokes) {
            if (rawStroke.isEmpty()) continue
            val fontPts = rawStroke.map(::normalizedToFontUnits)
            if (fontPts.size == 1) {
                clockwiseDotContour(fontPts[0], halfStroke * 1.15)?.let { contours.add(it) }
                continue
            }

            var addedSegment = false
            for (idx in 0 until fontPts.size - 1) {
                val p0 = fontPts[idx]
                val p1 = fontPts[idx + 1]
                if (hypot(p1.first - p0.first, p1.second - p0.second) < 2.0) continue
                addedSegment = true
                clockwiseCapsuleContour(p0, p1, halfStroke)?.let { contours.add(it) }
            }

            if (!addedSegment) {
                clockwiseDotContour(fontPts[0], halfStroke * 1.15)?.let { contours.add(it) }
            }
        }

        if (contours.isEmpty()) {
            return CompiledGlyph(ByteArray(0), DEFAULT_ADVANCE, 0, 0, 0, 0, 0, 0)
        }

        var rawMinX = Int.MAX_VALUE
        var rawMaxX = Int.MIN_VALUE
        var minY = Int.MAX_VALUE
        var maxY = Int.MIN_VALUE
        for (ring in contours) {
            for ((x, y) in ring) {
                if (x < rawMinX) rawMinX = x
                if (x > rawMaxX) rawMaxX = x
                if (y < minY) minY = y
                if (y > maxY) maxY = y
            }
        }

        val targetPad = 55
        var shiftX = 0
        if (rawMinX < targetPad) {
            shiftX = targetPad - rawMinX
        } else if (rawMaxX > DEFAULT_ADVANCE - targetPad) {
            val centeredShift = ((DEFAULT_ADVANCE - (rawMaxX - rawMinX)) / 2) - rawMinX
            shiftX = max(targetPad - rawMinX, centeredShift)
        }

        if (shiftX != 0) {
            contours = ArrayList(contours.map { ring -> ring.map { (x, y) -> (x + shiftX) to y } })
        }

        val minX = rawMinX + shiftX
        val maxX = rawMaxX + shiftX
        val widthNeeded = (maxX - minX) + targetPad * 2
        val advance = min(1300, max(DEFAULT_ADVANCE, max(maxX + targetPad, widthNeeded)))

        val out = ByteArrayOutputStream()
        val endPts = IntArray(contours.size)
        val flatPoints = ArrayList<Pair<Int, Int>>()
        for ((idx, ring) in contours.withIndex()) {
            flatPoints.addAll(ring)
            endPts[idx] = flatPoints.size - 1
        }

        writeInt16(out, contours.size)
        writeInt16(out, minX)
        writeInt16(out, minY)
        writeInt16(out, maxX)
        writeInt16(out, maxY)

        for (endPt in endPts) writeUInt16(out, endPt)
        writeUInt16(out, 0) // instructionLength

        for (ignored in flatPoints) out.write(0x01)

        var prevX = 0
        for ((x, _) in flatPoints) {
            writeInt16(out, x - prevX)
            prevX = x
        }

        var prevY = 0
        for ((_, y) in flatPoints) {
            writeInt16(out, y - prevY)
            prevY = y
        }

        return CompiledGlyph(
            glyphData = out.toByteArray(),
            advanceWidth = advance,
            xMin = minX,
            yMin = minY,
            xMax = maxX,
            yMax = maxY,
            contourCount = contours.size,
            pointCount = flatPoints.size
        )
    }

    private fun clockwiseDotContour(center: Pair<Double, Double>, radius: Double): List<Pair<Int, Int>>? {
        val steps = 12
        val raw = ArrayList<Pair<Double, Double>>(steps)
        for (k in 0 until steps) {
            val angle = -2.0 * PI * k / steps
            raw.add((center.first + radius * cos(angle)) to (center.second + radius * sin(angle)))
        }
        return finalizeClockwiseContour(raw)
    }

    private fun clockwiseCapsuleContour(
        a: Pair<Double, Double>,
        b: Pair<Double, Double>,
        radius: Double
    ): List<Pair<Int, Int>>? {
        val theta = atan2(b.second - a.second, b.first - a.first)
        val capSteps = 6
        val raw = ArrayList<Pair<Double, Double>>((capSteps + 1) * 2)

        for (k in 0..capSteps) {
            val ang = theta + (PI * 0.5) - PI * (k.toDouble() / capSteps)
            raw.add((b.first + radius * cos(ang)) to (b.second + radius * sin(ang)))
        }
        for (k in 0..capSteps) {
            val ang = theta - (PI * 0.5) - PI * (k.toDouble() / capSteps)
            raw.add((a.first + radius * cos(ang)) to (a.second + radius * sin(ang)))
        }
        return finalizeClockwiseContour(raw)
    }

    private fun finalizeClockwiseContour(raw: List<Pair<Double, Double>>): List<Pair<Int, Int>>? {
        val cleaned = ArrayList<Pair<Int, Int>>(raw.size)
        for ((fx, fy) in raw) {
            val pt = fx.roundToInt() to fy.roundToInt()
            if (cleaned.lastOrNull() == pt) continue
            cleaned.add(pt)
        }
        if (cleaned.size > 1 && cleaned.first() == cleaned.last()) {
            cleaned.removeAt(cleaned.lastIndex)
        }
        if (cleaned.size < 3) return null

        val area = signedArea(cleaned)
        if (area > 0.0) cleaned.reverse() else if (area == 0.0) return null
        return cleaned
    }

    private fun signedArea(pts: List<Pair<Int, Int>>): Double {
        var area = 0.0
        val n = pts.size
        for (i in 0 until n) {
            val (x1, y1) = pts[i]
            val (x2, y2) = pts[(i + 1) % n]
            area += x1.toDouble() * y2.toDouble() - x2.toDouble() * y1.toDouble()
        }
        return 0.5 * area
    }

    private fun parseCmapAsciiUppercaseGids(cmap: ByteArray): Map<String, Int> {
        require(cmap.size >= 4)
        val numSubtables = readUInt16(cmap, 2)
        require(cmap.size >= 4 + numSubtables * 8)

        var format4Offset: Int? = null
        for (i in 0 until numSubtables) {
            val subOffset = readUInt32(cmap, 4 + i * 8 + 4).toInt()
            if (subOffset + 14 <= cmap.size && readUInt16(cmap, subOffset) == 4) {
                format4Offset = subOffset
                break
            }
        }
        val subOff = requireNotNull(format4Offset) { "Missing cmap format 4 subtable" }

        val segCountX2 = readUInt16(cmap, subOff + 6)
        val segCount = segCountX2 / 2
        val endCodeStart = subOff + 14
        val startCodeStart = endCodeStart + segCount * 2 + 2
        val idDeltaStart = startCodeStart + segCount * 2
        val idRangeOffsetStart = idDeltaStart + segCount * 2
        require(idRangeOffsetStart + segCount * 2 <= cmap.size)

        val map = HashMap<String, Int>(26)
        for (code in 0x41..0x5A) {
            val letter = code.toChar().toString()
            for (s in 0 until segCount) {
                val endCode = readUInt16(cmap, endCodeStart + s * 2)
                val startCode = readUInt16(cmap, startCodeStart + s * 2)
                if (code !in startCode..endCode) continue

                val idRangeOffset = readUInt16(cmap, idRangeOffsetStart + s * 2)
                if (idRangeOffset == 0) {
                    val idDelta = readInt16(cmap, idDeltaStart + s * 2)
                    map[letter] = (code + idDelta) and 0xFFFF
                } else {
                    val rangeEntryOffset = idRangeOffsetStart + s * 2
                    val glyphIndexOffset = rangeEntryOffset + idRangeOffset + (code - startCode) * 2
                    if (glyphIndexOffset + 2 <= cmap.size) {
                        val gid = readUInt16(cmap, glyphIndexOffset)
                        if (gid != 0) map[letter] = gid
                    }
                }
                break
            }
        }
        return map
    }

    private fun buildNameTable(familyAndPostScriptName: String, versionNumber: Int): ByteArray {
        val entries = listOf(
            0 to "Copyright (c) 2026 Daily / Custom",
            1 to familyAndPostScriptName,
            2 to "Regular",
            3 to familyAndPostScriptName,
            4 to "$familyAndPostScriptName Regular",
            5 to "Version 1.$versionNumber",
            6 to familyAndPostScriptName
        )

        val records = ArrayList<NameRecord>(entries.size * 2)
        for ((nid, str) in entries) {
            records.add(NameRecord(1, 0, 0, nid, str.toByteArray(Charsets.ISO_8859_1)))
        }
        for ((nid, str) in entries) {
            records.add(NameRecord(3, 1, 0x0409, nid, str.toByteArray(Charsets.UTF_16BE)))
        }

        val headerLen = 6 + records.size * 12
        val header = ByteArrayOutputStream(headerLen)
        writeUInt16(header, 0)
        writeUInt16(header, records.size)
        writeUInt16(header, headerLen)

        val strings = ByteArrayOutputStream()
        for (rec in records) {
            writeUInt16(header, rec.platformID)
            writeUInt16(header, rec.encodingID)
            writeUInt16(header, rec.languageID)
            writeUInt16(header, rec.nameID)
            writeUInt16(header, rec.bytes.size)
            writeUInt16(header, strings.size())
            strings.write(rec.bytes)
        }
        header.write(strings.toByteArray())
        return header.toByteArray()
    }

    private fun assembleSfnt(tables: Map<String, ByteArray>): ByteArray {
        val sortedTags = tables.keys.sorted()
        val numTables = sortedTags.size
        var entrySelector = 0
        var pow2 = 1
        while (pow2 * 2 <= numTables) {
            pow2 *= 2
            entrySelector++
        }
        val searchRange = pow2 * 16
        val rangeShift = numTables * 16 - searchRange

        val sfnt = ByteArrayOutputStream()
        writeUInt32(sfnt, 0x00010000L)
        writeUInt16(sfnt, numTables)
        writeUInt16(sfnt, searchRange)
        writeUInt16(sfnt, entrySelector)
        writeUInt16(sfnt, rangeShift)

        var currentOffset = 12 + numTables * 16
        val padded = ArrayList<PaddedTable>(numTables)
        var headOffset = 0

        for (tag in sortedTags) {
            val raw = tables[tag]!!
            val padLen = (4 - (raw.size % 4)) % 4
            val paddedData = raw.copyOf(raw.size + padLen)
            val csum = computeTableChecksum(paddedData)
            if (tag == "head") headOffset = currentOffset
            padded.add(PaddedTable(tag, paddedData, raw.size, currentOffset, csum))
            currentOffset += paddedData.size
        }

        for (entry in padded) {
            sfnt.write(entry.tag.toByteArray(Charsets.US_ASCII))
            writeUInt32(sfnt, entry.checksum)
            writeUInt32(sfnt, entry.offset.toLong())
            writeUInt32(sfnt, entry.unpaddedLength.toLong())
        }
        for (entry in padded) {
            sfnt.write(entry.data)
        }

        val bytes = sfnt.toByteArray()
        val totalChecksum = computeTableChecksum(bytes)
        val adjustment = (0xB1B0AFBAL - totalChecksum) and 0xFFFFFFFFL
        putUInt32(bytes, headOffset + 8, adjustment)
        return bytes
    }

    private fun computeTableChecksum(data: ByteArray): Long {
        var sum = 0L
        var i = 0
        while (i + 3 < data.size) {
            sum = (sum + readUInt32(data, i)) and 0xFFFFFFFFL
            i += 4
        }
        return sum
    }

    private fun readUInt16(data: ByteArray, offset: Int): Int =
        ((data[offset].toInt() and 0xFF) shl 8) or (data[offset + 1].toInt() and 0xFF)

    private fun readInt16(data: ByteArray, offset: Int): Int =
        readUInt16(data, offset).toShort().toInt()

    private fun readUInt32(data: ByteArray, offset: Int): Long =
        ((data[offset].toLong() and 0xFF) shl 24) or
            ((data[offset + 1].toLong() and 0xFF) shl 16) or
            ((data[offset + 2].toLong() and 0xFF) shl 8) or
            (data[offset + 3].toLong() and 0xFF)

    private fun putUInt16(data: ByteArray, offset: Int, value: Int) {
        data[offset] = ((value ushr 8) and 0xFF).toByte()
        data[offset + 1] = (value and 0xFF).toByte()
    }

    private fun putInt16(data: ByteArray, offset: Int, value: Int) =
        putUInt16(data, offset, value)

    private fun putUInt32(data: ByteArray, offset: Int, value: Long) {
        data[offset] = ((value ushr 24) and 0xFF).toByte()
        data[offset + 1] = ((value ushr 16) and 0xFF).toByte()
        data[offset + 2] = ((value ushr 8) and 0xFF).toByte()
        data[offset + 3] = (value and 0xFF).toByte()
    }

    private fun writeUInt16(out: ByteArrayOutputStream, value: Int) {
        out.write((value ushr 8) and 0xFF)
        out.write(value and 0xFF)
    }

    private fun writeInt16(out: ByteArrayOutputStream, value: Int) =
        writeUInt16(out, value)

    private fun writeUInt32(out: ByteArrayOutputStream, value: Long) {
        out.write(((value ushr 24) and 0xFF).toInt())
        out.write(((value ushr 16) and 0xFF).toInt())
        out.write(((value ushr 8) and 0xFF).toInt())
        out.write((value and 0xFF).toInt())
    }
}
