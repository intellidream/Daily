using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Daily_WinUI.Helpers;

/// <summary>
/// Deterministic, zero-dependency binary TrueType (sfnt) patcher matching DailyCore/Android.
/// Patches only customized A–Z glyph outlines (`glyf`) and metrics (`hmtx`) over bundled `Loreen-Regular.ttf`,
/// preserving lowercase/diacritics `cmap`, and emits a cache-busted `LoreenCustom-vN` `.ttf` binary.
/// </summary>
public static class LoreenTtfPatcher
{
    private const int DefaultAdvance = 860;

    private sealed record CompiledGlyph(
        byte[] GlyphData,
        int AdvanceWidth,
        int XMin,
        int YMin,
        int XMax,
        int YMax,
        int ContourCount,
        int PointCount
    );

    private sealed record NameRecord(int PlatformId, int EncodingId, int LanguageId, int NameId, byte[] Bytes);
    private sealed record PaddedTable(string Tag, byte[] Data, int UnpaddedLength, int Offset, uint Checksum);

    public static byte[] BuildCustomFont(
        byte[] baseFontBytes,
        IReadOnlyDictionary<string, List<List<LoreenPoint>>> overrides,
        double halfStroke,
        string familyAndPostScriptName,
        int versionNumber)
    {
        if (baseFontBytes.Length < 12)
            throw new InvalidDataException("Base Loreen TTF data is malformed or truncated.");

        int numTables = ReadUInt16(baseFontBytes, 4);
        if (numTables < 10 || baseFontBytes.Length < 12 + numTables * 16)
            throw new InvalidDataException("Base Loreen TTF table directory is invalid.");

        var tables = new Dictionary<string, byte[]>(numTables, StringComparer.Ordinal);
        for (int i = 0; i < numTables; i++)
        {
            int recOffset = 12 + i * 16;
            string tag = Encoding.ASCII.GetString(baseFontBytes, recOffset, 4);
            int offset = (int)ReadUInt32(baseFontBytes, recOffset + 8);
            int length = (int)ReadUInt32(baseFontBytes, recOffset + 12);
            if (offset < 0 || length < 0 || offset + length > baseFontBytes.Length)
                throw new InvalidDataException($"Base Loreen TTF table '{tag}' bounds are invalid.");
            var slice = new byte[length];
            Buffer.BlockCopy(baseFontBytes, offset, slice, 0, length);
            tables[tag] = slice;
        }

        string[] required = ["OS/2", "cmap", "glyf", "head", "hhea", "hmtx", "loca", "maxp", "name", "post"];
        foreach (var tag in required)
        {
            if (!tables.ContainsKey(tag))
                throw new InvalidDataException($"Base Loreen TTF is missing required table '{tag}'.");
        }

        var head = (byte[])tables["head"].Clone();
        var hhea = (byte[])tables["hhea"].Clone();
        var maxp = (byte[])tables["maxp"].Clone();
        var hmtx = tables["hmtx"];
        var loca = tables["loca"];
        var glyf = tables["glyf"];
        var cmap = tables["cmap"];

        if (head.Length < 54 || hhea.Length < 36 || maxp.Length < 10)
            throw new InvalidDataException("Base Loreen TTF core headers are truncated.");

        int numGlyphs = ReadUInt16(maxp, 4);
        int indexToLocFormat = ReadInt16(head, 50);
        int numHMetrics = ReadUInt16(hhea, 34);
        if (numGlyphs <= 0 || numHMetrics != numGlyphs)
            throw new InvalidDataException("Base Loreen TTF glyph count mismatch.");

        var locaOffsets = new int[numGlyphs + 1];
        if (indexToLocFormat == 0)
        {
            if (loca.Length < (numGlyphs + 1) * 2) throw new InvalidDataException("Short loca truncated.");
            for (int i = 0; i <= numGlyphs; i++) locaOffsets[i] = ReadUInt16(loca, i * 2) * 2;
        }
        else
        {
            if (loca.Length < (numGlyphs + 1) * 4) throw new InvalidDataException("Long loca truncated.");
            for (int i = 0; i <= numGlyphs; i++) locaOffsets[i] = (int)ReadUInt32(loca, i * 4);
        }

        var glyphSlices = new List<byte[]>(numGlyphs);
        for (int gid = 0; gid < numGlyphs; gid++)
        {
            int start = locaOffsets[gid];
            int end = locaOffsets[gid + 1];
            if (start < 0 || end < start || end > glyf.Length)
                throw new InvalidDataException($"Invalid glyph slice for gid={gid}.");
            int len = end - start;
            var slice = new byte[len];
            if (len > 0) Buffer.BlockCopy(glyf, start, slice, 0, len);
            glyphSlices.Add(slice);
        }

        if (hmtx.Length < numGlyphs * 4) throw new InvalidDataException("hmtx truncated.");
        var advances = new ushort[numGlyphs];
        var lsbs = new short[numGlyphs];
        for (int gid = 0; gid < numGlyphs; gid++)
        {
            advances[gid] = ReadUInt16(hmtx, gid * 4);
            lsbs[gid] = ReadInt16(hmtx, gid * 4 + 2);
        }

        var letterGids = ParseCmapAsciiUppercaseGids(cmap);

        int globalXMin = ReadInt16(head, 36);
        int globalYMin = ReadInt16(head, 38);
        int globalXMax = ReadInt16(head, 40);
        int globalYMax = ReadInt16(head, 42);
        int maxPoints = ReadUInt16(maxp, 6);
        int maxContours = ReadUInt16(maxp, 8);

        double effectiveHalfStroke = Math.Clamp(halfStroke, 16.0, 56.0);
        foreach (var kv in overrides)
        {
            string key = kv.Key.ToUpperInvariant();
            if (key.Length != 1 || kv.Value.Count == 0) continue;
            if (!letterGids.TryGetValue(key, out int gid) || gid < 0 || gid >= numGlyphs) continue;

            var compiled = EncodeStrokesAsSimpleGlyph(kv.Value, effectiveHalfStroke);
            glyphSlices[gid] = compiled.GlyphData;
            advances[gid] = (ushort)compiled.AdvanceWidth;
            lsbs[gid] = (short)compiled.XMin;

            if (compiled.PointCount > maxPoints) maxPoints = compiled.PointCount;
            if (compiled.ContourCount > maxContours) maxContours = compiled.ContourCount;
            if (compiled.PointCount > 0)
            {
                globalXMin = Math.Min(globalXMin, compiled.XMin);
                globalYMin = Math.Min(globalYMin, compiled.YMin);
                globalXMax = Math.Max(globalXMax, compiled.XMax);
                globalYMax = Math.Max(globalYMax, compiled.YMax);
            }
        }

        using var newGlyf = new MemoryStream();
        using var newLoca = new MemoryStream((numGlyphs + 1) * 4);
        for (int gid = 0; gid < numGlyphs; gid++)
        {
            WriteUInt32(newLoca, (uint)newGlyf.Length);
            var slice = glyphSlices[gid];
            newGlyf.Write(slice, 0, slice.Length);
            int pad = (4 - (slice.Length % 4)) % 4;
            for (int p = 0; p < pad; p++) newGlyf.WriteByte(0);
        }
        WriteUInt32(newLoca, (uint)newGlyf.Length);

        using var newHmtx = new MemoryStream(numGlyphs * 4);
        ushort maxAdvance = 0;
        for (int gid = 0; gid < numGlyphs; gid++)
        {
            WriteUInt16(newHmtx, advances[gid]);
            WriteInt16(newHmtx, lsbs[gid]);
            if (advances[gid] > maxAdvance) maxAdvance = advances[gid];
        }

        PutInt16(head, 36, (short)Math.Clamp(globalXMin, short.MinValue, short.MaxValue));
        PutInt16(head, 38, (short)Math.Clamp(globalYMin, short.MinValue, short.MaxValue));
        PutInt16(head, 40, (short)Math.Clamp(globalXMax, short.MinValue, short.MaxValue));
        PutInt16(head, 42, (short)Math.Clamp(globalYMax, short.MinValue, short.MaxValue));
        PutInt16(head, 50, 1); // 32-bit long loca
        PutUInt32(head, 8, 0);

        PutUInt16(maxp, 6, (ushort)Math.Clamp(maxPoints, 0, ushort.MaxValue));
        PutUInt16(maxp, 8, (ushort)Math.Clamp(maxContours, 0, ushort.MaxValue));

        PutUInt16(hhea, 10, maxAdvance);

        var newName = BuildNameTable(familyAndPostScriptName, versionNumber);

        tables["glyf"] = newGlyf.ToArray();
        tables["loca"] = newLoca.ToArray();
        tables["hmtx"] = newHmtx.ToArray();
        tables["head"] = head;
        tables["maxp"] = maxp;
        tables["hhea"] = hhea;
        tables["name"] = newName;

        return AssembleSfnt(tables);
    }

    private static (double X, double Y) NormalizedToFontUnits(LoreenPoint pt)
    {
        double nx = Math.Clamp(pt.X, 0.0, 1.0);
        double ny = Math.Clamp(pt.Y, 0.0, 1.0);
        double fx = 430.0 + (nx - 0.5) * 1140.0;
        double fy = Math.Clamp((0.8166667 - ny) * 1176.0, -160.0, 820.0);
        return (fx, fy);
    }

    private static CompiledGlyph EncodeStrokesAsSimpleGlyph(
        List<List<LoreenPoint>> strokes,
        double halfStroke)
    {
        var contours = new List<List<(int X, int Y)>>();

        foreach (var rawStroke in strokes)
        {
            if (rawStroke.Count == 0) continue;
            var fontPts = rawStroke.Select(NormalizedToFontUnits).ToList();
            if (fontPts.Count == 1)
            {
                var dot = ClockwiseDotContour(fontPts[0], halfStroke * 1.15);
                if (dot != null) contours.Add(dot);
                continue;
            }

            bool addedSegment = false;
            for (int i = 0; i < fontPts.Count - 1; i++)
            {
                var p0 = fontPts[i];
                var p1 = fontPts[i + 1];
                double dx = p1.X - p0.X;
                double dy = p1.Y - p0.Y;
                if (Math.Sqrt(dx * dx + dy * dy) < 2.0) continue;
                addedSegment = true;
                var cap = ClockwiseCapsuleContour(p0, p1, halfStroke);
                if (cap != null) contours.Add(cap);
            }

            if (!addedSegment)
            {
                var dot = ClockwiseDotContour(fontPts[0], halfStroke * 1.15);
                if (dot != null) contours.Add(dot);
            }
        }

        if (contours.Count == 0)
        {
            return new CompiledGlyph(Array.Empty<byte>(), DefaultAdvance, 0, 0, 0, 0, 0, 0);
        }

        int rawMinX = int.MaxValue, rawMaxX = int.MinValue;
        int minY = int.MaxValue, maxY = int.MinValue;
        foreach (var ring in contours)
        {
            foreach (var (x, y) in ring)
            {
                if (x < rawMinX) rawMinX = x;
                if (x > rawMaxX) rawMaxX = x;
                if (y < minY) minY = y;
                if (y > maxY) maxY = y;
            }
        }

        const int targetPad = 55;
        int shiftX = 0;
        if (rawMinX < targetPad)
        {
            shiftX = targetPad - rawMinX;
        }
        else if (rawMaxX > DefaultAdvance - targetPad)
        {
            int centeredShift = ((DefaultAdvance - (rawMaxX - rawMinX)) / 2) - rawMinX;
            shiftX = Math.Max(targetPad - rawMinX, centeredShift);
        }

        if (shiftX != 0)
        {
            contours = contours
                .Select(ring => ring.Select(p => (p.X + shiftX, p.Y)).ToList())
                .ToList();
        }

        int minX = rawMinX + shiftX;
        int maxX = rawMaxX + shiftX;
        int widthNeeded = (maxX - minX) + targetPad * 2;
        int advance = Math.Min(1300, Math.Max(DefaultAdvance, Math.Max(maxX + targetPad, widthNeeded)));

        using var ms = new MemoryStream();
        var endPts = new ushort[contours.Count];
        var flatPoints = new List<(int X, int Y)>();
        for (int idx = 0; idx < contours.Count; idx++)
        {
            flatPoints.AddRange(contours[idx]);
            endPts[idx] = (ushort)(flatPoints.Count - 1);
        }

        WriteInt16(ms, (short)contours.Count);
        WriteInt16(ms, (short)minX);
        WriteInt16(ms, (short)minY);
        WriteInt16(ms, (short)maxX);
        WriteInt16(ms, (short)maxY);

        foreach (var ep in endPts) WriteUInt16(ms, ep);
        WriteUInt16(ms, 0); // instructionLength

        for (int i = 0; i < flatPoints.Count; i++) ms.WriteByte(0x01);

        int prevX = 0;
        foreach (var (x, _) in flatPoints)
        {
            WriteInt16(ms, (short)(x - prevX));
            prevX = x;
        }

        int prevY = 0;
        foreach (var (_, y) in flatPoints)
        {
            WriteInt16(ms, (short)(y - prevY));
            prevY = y;
        }

        return new CompiledGlyph(ms.ToArray(), advance, minX, minY, maxX, maxY, contours.Count, flatPoints.Count);
    }

    private static List<(int X, int Y)>? ClockwiseDotContour((double X, double Y) center, double radius)
    {
        const int steps = 12;
        var raw = new List<(double X, double Y)>(steps);
        for (int k = 0; k < steps; k++)
        {
            double angle = -2.0 * Math.PI * k / steps;
            raw.Add((center.X + radius * Math.Cos(angle), center.Y + radius * Math.Sin(angle)));
        }
        return FinalizeClockwiseContour(raw);
    }

    private static List<(int X, int Y)>? ClockwiseCapsuleContour((double X, double Y) a, (double X, double Y) b, double radius)
    {
        double theta = Math.Atan2(b.Y - a.Y, b.X - a.X);
        const int capSteps = 6;
        var raw = new List<(double X, double Y)>((capSteps + 1) * 2);

        for (int k = 0; k <= capSteps; k++)
        {
            double ang = theta + (Math.PI * 0.5) - Math.PI * ((double)k / capSteps);
            raw.Add((b.X + radius * Math.Cos(ang), b.Y + radius * Math.Sin(ang)));
        }
        for (int k = 0; k <= capSteps; k++)
        {
            double ang = theta - (Math.PI * 0.5) - Math.PI * ((double)k / capSteps);
            raw.Add((a.X + radius * Math.Cos(ang), a.Y + radius * Math.Sin(ang)));
        }
        return FinalizeClockwiseContour(raw);
    }

    private static List<(int X, int Y)>? FinalizeClockwiseContour(List<(double X, double Y)> raw)
    {
        var cleaned = new List<(int X, int Y)>(raw.Count);
        foreach (var (fx, fy) in raw)
        {
            var pt = ((int)Math.Round(fx), (int)Math.Round(fy));
            if (cleaned.Count > 0 && cleaned[^1] == pt) continue;
            cleaned.Add(pt);
        }
        if (cleaned.Count > 1 && cleaned[0] == cleaned[^1])
        {
            cleaned.RemoveAt(cleaned.Count - 1);
        }
        if (cleaned.Count < 3) return null;

        double area = SignedArea(cleaned);
        if (area > 0.0) cleaned.Reverse();
        else if (area == 0.0) return null;
        return cleaned;
    }

    private static double SignedArea(List<(int X, int Y)> pts)
    {
        double area = 0.0;
        int n = pts.Count;
        for (int i = 0; i < n; i++)
        {
            var (x1, y1) = pts[i];
            var (x2, y2) = pts[(i + 1) % n];
            area += (double)x1 * y2 - (double)x2 * y1;
        }
        return 0.5 * area;
    }

    private static Dictionary<string, int> ParseCmapAsciiUppercaseGids(byte[] cmap)
    {
        if (cmap.Length < 4) throw new InvalidDataException("cmap truncated.");
        int numSubtables = ReadUInt16(cmap, 2);
        if (cmap.Length < 4 + numSubtables * 8) throw new InvalidDataException("cmap directory truncated.");

        int format4Offset = -1;
        for (int i = 0; i < numSubtables; i++)
        {
            int subOff = (int)ReadUInt32(cmap, 4 + i * 8 + 4);
            if (subOff + 14 <= cmap.Length && ReadUInt16(cmap, subOff) == 4)
            {
                format4Offset = subOff;
                break;
            }
        }
        if (format4Offset < 0) throw new InvalidDataException("Missing cmap format 4 subtable.");

        int segCount = ReadUInt16(cmap, format4Offset + 6) / 2;
        int endCodeStart = format4Offset + 14;
        int startCodeStart = endCodeStart + segCount * 2 + 2;
        int idDeltaStart = startCodeStart + segCount * 2;
        int idRangeOffsetStart = idDeltaStart + segCount * 2;
        if (idRangeOffsetStart + segCount * 2 > cmap.Length) throw new InvalidDataException("cmap format 4 truncated.");

        var map = new Dictionary<string, int>(26, StringComparer.Ordinal);
        for (int code = 0x41; code <= 0x5A; code++)
        {
            string letter = ((char)code).ToString();
            for (int s = 0; s < segCount; s++)
            {
                int endCode = ReadUInt16(cmap, endCodeStart + s * 2);
                int startCode = ReadUInt16(cmap, startCodeStart + s * 2);
                if (code < startCode || code > endCode) continue;

                int idRangeOffset = ReadUInt16(cmap, idRangeOffsetStart + s * 2);
                if (idRangeOffset == 0)
                {
                    int idDelta = ReadInt16(cmap, idDeltaStart + s * 2);
                    map[letter] = (code + idDelta) & 0xFFFF;
                }
                else
                {
                    int rangeEntryOffset = idRangeOffsetStart + s * 2;
                    int glyphIndexOffset = rangeEntryOffset + idRangeOffset + (code - startCode) * 2;
                    if (glyphIndexOffset + 2 <= cmap.Length)
                    {
                        int gid = ReadUInt16(cmap, glyphIndexOffset);
                        if (gid != 0) map[letter] = gid;
                    }
                }
                break;
            }
        }
        return map;
    }

    private static byte[] BuildNameTable(string familyAndPostScriptName, int versionNumber)
    {
        var entries = new (int NameId, string Value)[]
        {
            (0, "Copyright (c) 2026 Daily / Custom"),
            (1, familyAndPostScriptName),
            (2, "Regular"),
            (3, familyAndPostScriptName),
            (4, $"{familyAndPostScriptName} Regular"),
            (5, $"Version 1.{versionNumber}"),
            (6, familyAndPostScriptName)
        };

        var records = new List<NameRecord>(entries.Length * 2);
        foreach (var (nid, val) in entries)
        {
            records.Add(new NameRecord(1, 0, 0, nid, Encoding.Latin1.GetBytes(val)));
        }
        foreach (var (nid, val) in entries)
        {
            records.Add(new NameRecord(3, 1, 0x0409, nid, Encoding.BigEndianUnicode.GetBytes(val)));
        }

        ushort headerLen = (ushort)(6 + records.Count * 12);
        using var header = new MemoryStream(headerLen);
        WriteUInt16(header, 0);
        WriteUInt16(header, (ushort)records.Count);
        WriteUInt16(header, headerLen);

        using var strings = new MemoryStream();
        foreach (var rec in records)
        {
            WriteUInt16(header, (ushort)rec.PlatformId);
            WriteUInt16(header, (ushort)rec.EncodingId);
            WriteUInt16(header, (ushort)rec.LanguageId);
            WriteUInt16(header, (ushort)rec.NameId);
            WriteUInt16(header, (ushort)rec.Bytes.Length);
            WriteUInt16(header, (ushort)strings.Length);
            strings.Write(rec.Bytes, 0, rec.Bytes.Length);
        }
        strings.Position = 0;
        strings.CopyTo(header);
        return header.ToArray();
    }

    private static byte[] AssembleSfnt(Dictionary<string, byte[]> tables)
    {
        var sortedTags = tables.Keys.OrderBy(k => k, StringComparer.Ordinal).ToList();
        int numTables = sortedTags.Count;
        int entrySelector = 0;
        int pow2 = 1;
        while (pow2 * 2 <= numTables)
        {
            pow2 *= 2;
            entrySelector++;
        }
        int searchRange = pow2 * 16;
        int rangeShift = numTables * 16 - searchRange;

        using var sfnt = new MemoryStream();
        WriteUInt32(sfnt, 0x00010000);
        WriteUInt16(sfnt, (ushort)numTables);
        WriteUInt16(sfnt, (ushort)searchRange);
        WriteUInt16(sfnt, (ushort)entrySelector);
        WriteUInt16(sfnt, (ushort)rangeShift);

        int currentOffset = 12 + numTables * 16;
        var padded = new List<PaddedTable>(numTables);
        int headOffset = 0;

        foreach (var tag in sortedTags)
        {
            var raw = tables[tag];
            int padLen = (4 - (raw.Length % 4)) % 4;
            var paddedData = new byte[raw.Length + padLen];
            Buffer.BlockCopy(raw, 0, paddedData, 0, raw.Length);
            uint csum = ComputeTableChecksum(paddedData);
            if (tag == "head") headOffset = currentOffset;
            padded.Add(new PaddedTable(tag, paddedData, raw.Length, currentOffset, csum));
            currentOffset += paddedData.Length;
        }

        foreach (var entry in padded)
        {
            var tagBytes = Encoding.ASCII.GetBytes(entry.Tag);
            sfnt.Write(tagBytes, 0, 4);
            WriteUInt32(sfnt, entry.Checksum);
            WriteUInt32(sfnt, (uint)entry.Offset);
            WriteUInt32(sfnt, (uint)entry.UnpaddedLength);
        }

        foreach (var entry in padded)
        {
            sfnt.Write(entry.Data, 0, entry.Data.Length);
        }

        var result = sfnt.ToArray();
        uint totalChecksum = ComputeTableChecksum(result);
        uint adjustment = unchecked(0xB1B0AFBAu - totalChecksum);
        PutUInt32(result, headOffset + 8, adjustment);
        return result;
    }

    private static uint ComputeTableChecksum(byte[] data)
    {
        uint sum = 0;
        for (int i = 0; i + 3 < data.Length; i += 4)
        {
            sum = unchecked(sum + ReadUInt32(data, i));
        }
        return sum;
    }

    private static ushort ReadUInt16(byte[] d, int o) => (ushort)((d[o] << 8) | d[o + 1]);
    private static short ReadInt16(byte[] d, int o) => (short)((d[o] << 8) | d[o + 1]);
    private static uint ReadUInt32(byte[] d, int o) => ((uint)d[o] << 24) | ((uint)d[o + 1] << 16) | ((uint)d[o + 2] << 8) | d[o + 3];

    private static void PutUInt16(byte[] d, int o, ushort v) { d[o] = (byte)(v >> 8); d[o + 1] = (byte)(v & 0xFF); }
    private static void PutInt16(byte[] d, int o, short v) => PutUInt16(d, o, (ushort)v);
    private static void PutUInt32(byte[] d, int o, uint v) { d[o] = (byte)(v >> 24); d[o + 1] = (byte)((v >> 16) & 0xFF); d[o + 2] = (byte)((v >> 8) & 0xFF); d[o + 3] = (byte)(v & 0xFF); }

    private static void WriteUInt16(Stream s, ushort v) { s.WriteByte((byte)(v >> 8)); s.WriteByte((byte)(v & 0xFF)); }
    private static void WriteInt16(Stream s, short v) => WriteUInt16(s, (ushort)v);
    private static void WriteUInt32(Stream s, uint v) { s.WriteByte((byte)(v >> 24)); s.WriteByte((byte)((v >> 16) & 0xFF)); s.WriteByte((byte)((v >> 8) & 0xFF)); s.WriteByte((byte)(v & 0xFF)); }
}
