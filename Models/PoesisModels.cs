using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using SQLite;

namespace Daily.Models
{
    public class PoesisStyle
    {
        [JsonPropertyName("font")]
        public string Font { get; set; } = "serif";

        [JsonPropertyName("align")]
        public string Align { get; set; } = "leading";

        [JsonPropertyName("paper")]
        public string Paper { get; set; } = "midnight_ink";

        [JsonPropertyName("fontSize")]
        public string FontSize { get; set; } = "medium";

        [JsonPropertyName("dropCap")]
        public bool DropCap { get; set; }

        [JsonPropertyName("stanzaDivider")]
        public bool StanzaDivider { get; set; } = true;

        public static PoesisStyle DefaultFor(string kind) => kind switch
        {
            "prose" => new PoesisStyle { Font = "serif", Align = "leading", Paper = "warm_parchment", DropCap = true, StanzaDivider = false },
            "journal" => new PoesisStyle { Font = "serif", Align = "leading", Paper = "obsidian_gold", DropCap = false, StanzaDivider = false },
            _ => new PoesisStyle { Font = "serif", Align = "center", Paper = "midnight_ink", DropCap = false, StanzaDivider = true }
        };
    }

    public class PoesisContextMeta
    {
        [JsonPropertyName("location")]
        public string? Location { get; set; }

        [JsonPropertyName("weather")]
        public string? Weather { get; set; }

        [JsonPropertyName("temperatureC")]
        public double? TemperatureC { get; set; }

        [JsonPropertyName("moonPhase")]
        public string? MoonPhase { get; set; }

        [JsonPropertyName("stressLabel")]
        public string? StressLabel { get; set; }

        [JsonPropertyName("stardate")]
        public string? Stardate { get; set; }

        public string SummaryLine()
        {
            var parts = new List<string>();
            if (!string.IsNullOrWhiteSpace(Location)) parts.Add(Location!);
            if (TemperatureC.HasValue) parts.Add($"{Math.Round(TemperatureC.Value):0}°C");
            else if (!string.IsNullOrWhiteSpace(Weather)) parts.Add(Weather!);
            if (!string.IsNullOrWhiteSpace(MoonPhase)) parts.Add(MoonPhase!);
            if (!string.IsNullOrWhiteSpace(StressLabel)) parts.Add(StressLabel!);
            return string.Join(" · ", parts);
        }
    }

    [Table("poesis_collections")]
    public class LocalPoesisCollection
    {
        [PrimaryKey]
        public string Id { get; set; } = Guid.NewGuid().ToString();
        public string? UserId { get; set; }
        public string Title { get; set; } = "New Folio";
        public string Description { get; set; } = "";
        public string Icon { get; set; } = "book.closed";
        public string ColorHex { get; set; } = "#A78BFA";
        public int SortOrder { get; set; }
        public bool IsDeleted { get; set; }
        public string CreatedAtIso { get; set; } = DateTime.UtcNow.ToString("O");
        public string UpdatedAtIso { get; set; } = DateTime.UtcNow.ToString("O");
        public bool IsDirty { get; set; }
    }

    [Table("poesis_entries")]
    public class LocalPoesisEntry
    {
        [PrimaryKey]
        public string Id { get; set; } = Guid.NewGuid().ToString();
        public string? UserId { get; set; }
        public string? CollectionId { get; set; }
        public string EntryKind { get; set; } = "poem";
        public string Title { get; set; } = "";
        public string Subtitle { get; set; } = "";
        public string Body { get; set; } = "";
        public string Excerpt { get; set; } = "";
        public string Language { get; set; } = "ro";
        public string? Mood { get; set; }
        public string TagsJson { get; set; } = "[]";
        public string StyleJson { get; set; } = "{}";
        public string? ContextMetaJson { get; set; }
        public string? SourceTagdosNoteId { get; set; }
        public string? SourcePrismClipId { get; set; }
        public int WordCount { get; set; }
        public int StanzaCount { get; set; }
        public bool IsPinned { get; set; }
        public bool IsFavorite { get; set; }
        public bool IsVeiled { get; set; }
        public bool IsDraft { get; set; }
        public bool IsDeleted { get; set; }
        public double? SortOrder { get; set; }
        public string WrittenAtIso { get; set; } = DateTime.UtcNow.ToString("O");
        public string CreatedAtIso { get; set; } = DateTime.UtcNow.ToString("O");
        public string UpdatedAtIso { get; set; } = DateTime.UtcNow.ToString("O");
        public bool IsDirty { get; set; }

        [Ignore]
        public string DisplayTitle
        {
            get
            {
                var trimmed = (Title ?? "").Trim();
                if (!string.IsNullOrEmpty(trimmed)) return trimmed;
                var firstLine = (Body ?? "").Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.Length > 0);
                if (firstLine == null) return $"Untitled {char.ToUpperInvariant(EntryKind[0])}{EntryKind[1..]}";
                return firstLine.Length > 44 ? firstLine[..44] + "…" : firstLine;
            }
        }

        [Ignore]
        public DateTime WrittenAtUtc => DateTime.TryParse(WrittenAtIso, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var dt) ? dt : DateTime.UtcNow;

        [Ignore]
        public string Stardate => PoesisStardate.Format(WrittenAtUtc);

        [Ignore]
        public string LcarsKindLabel => EntryKind switch
        {
            "prose" => "PROSE",
            "journal" => "LOG",
            _ => "VERSE"
        };

        public PoesisStyle ParseStyle()
        {
            try { return JsonSerializer.Deserialize<PoesisStyle>(StyleJson) ?? PoesisStyle.DefaultFor(EntryKind); }
            catch { return PoesisStyle.DefaultFor(EntryKind); }
        }

        public PoesisContextMeta? ParseContextMeta()
        {
            if (string.IsNullOrWhiteSpace(ContextMetaJson)) return null;
            try { return JsonSerializer.Deserialize<PoesisContextMeta>(ContextMetaJson); }
            catch { return null; }
        }

        public void RecomputeDerived()
        {
            Excerpt = PoesisFormattingEngine.ComputeExcerpt(Body, EntryKind);
            WordCount = PoesisFormattingEngine.ComputeWordCount(Body);
            StanzaCount = PoesisFormattingEngine.ComputeStanzaCount(Body);
        }
    }

    public static class PoesisStardate
    {
        public static double Compute(DateTime utcDate)
        {
            var utc = utcDate.Kind == DateTimeKind.Utc ? utcDate : utcDate.ToUniversalTime();
            var start = new DateTime(utc.Year, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            var next = new DateTime(utc.Year + 1, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            var span = Math.Max(1.0, (next - start).TotalSeconds);
            var frac = Math.Clamp((utc - start).TotalSeconds / span, 0.0, 1.0);
            return (utc.Year - 1978) * 1000.0 + frac * 1000.0;
        }

        public static string Format(DateTime utcDate) => Compute(utcDate).ToString("0.0", CultureInfo.InvariantCulture);

        public static string DisplayString(DateTime utcDate) => $"STARDATE {Format(utcDate)}";
    }

    public static class PoesisFormattingEngine
    {
        private static readonly Regex[] StanzaRegexes =
        {
            BuildRx("strofa noua"),
            BuildRx("paragraf nou"),
            BuildRx("new stanza"),
            BuildRx("new paragraph")
        };

        private static readonly Regex[] LineRegexes =
        {
            BuildRx("vers nou"),
            BuildRx("linie noua"),
            BuildRx("rand nou"),
            BuildRx("new line"),
            BuildRx("next line")
        };

        private static Regex BuildRx(string ascii)
        {
            var sb = new StringBuilder();
            foreach (var ch in ascii)
            {
                sb.Append(ch switch
                {
                    ' ' => @"\s+",
                    'a' => "[aăâ]",
                    'i' => "[iî]",
                    's' => "[sșş]",
                    't' => "[tțţ]",
                    _ => ch.ToString()
                });
            }
            return new Regex($@"(?i)[,;:.]?[ \t]*(?<![\p{{L}}\p{{N}}]){sb}(?![\p{{L}}\p{{N}}])[,;:.]?[ \t]*", RegexOptions.Compiled);
        }

        public static string ComputeExcerpt(string body, string kind, int maxChars = 180)
        {
            var trimmed = (body ?? "").Trim();
            if (trimmed.Length == 0) return "";
            string raw;
            if (kind == "poem")
            {
                raw = string.Join("\n", trimmed.Replace("\r\n", "\n").Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).Take(3));
            }
            else
            {
                raw = Regex.Replace(trimmed, @"\s+", " ");
            }
            return raw.Length <= maxChars ? raw : raw[..(maxChars - 1)].TrimEnd() + "…";
        }

        public static int ComputeWordCount(string body)
        {
            var trimmed = (body ?? "").Trim();
            if (trimmed.Length == 0) return 0;
            return Regex.Split(trimmed, @"\s+").Count(w => w.Length > 0);
        }

        public static int ComputeStanzaCount(string body)
        {
            var trimmed = (body ?? "").Trim();
            if (trimmed.Length == 0) return 0;
            var blocks = trimmed.Replace("\r\n", "\n").Split("\n\n").Count(b => b.Trim().Length > 0);
            return Math.Max(1, blocks);
        }

        public static int CountVerses(string body) =>
            (body ?? "").Replace("\r\n", "\n").Split('\n').Count(l => l.Trim().Length > 0);

        public static string ProcessVoiceTranscript(string text, bool commandsEnabled = true)
        {
            if (!commandsEnabled || string.IsNullOrEmpty(text)) return text;
            var output = text;
            foreach (var rx in StanzaRegexes) output = rx.Replace(output, "\n\n");
            foreach (var rx in LineRegexes) output = rx.Replace(output, "\n");
            output = Regex.Replace(output, @"[ \t]+\n", "\n");
            output = Regex.Replace(output, @"\n[ \t]+", "\n");
            output = Regex.Replace(output, @"\n{3,}", "\n\n");
            return output.Trim(' ', '\t');
        }
    }
}
