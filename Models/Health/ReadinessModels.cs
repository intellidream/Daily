using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;
using Newtonsoft.Json;

namespace Daily.Models.Health
{
    public static class ReadinessStatusHelper
    {
        public static string FromScore(int score)
        {
            if (score >= 85) return "Optimal";
            if (score >= 70) return "Good";
            if (score >= 55) return "Fair";
            return "Pay Attention";
        }

        public static string GetColorHex(string? status)
        {
            return (status ?? string.Empty).ToLowerInvariant() switch
            {
                "optimal" => "#00D09C",
                "good" => "#3897F0",
                "fair" => "#FF9500",
                "pay attention" => "#FF5E57",
                _ => "#8E8E93"
            };
        }
    }

    public class ReadinessContributor
    {
        [JsonPropertyName("id")]
        [JsonProperty("id")]
        public string Id { get; set; } = string.Empty;

        [JsonPropertyName("title")]
        [JsonProperty("title")]
        public string Title { get; set; } = string.Empty;

        [JsonPropertyName("pillar_id")]
        [JsonProperty("pillar_id")]
        public string PillarId { get; set; } = string.Empty;

        [JsonPropertyName("score")]
        [JsonProperty("score")]
        public int? Score { get; set; }

        [JsonPropertyName("status")]
        [JsonProperty("status")]
        public string Status { get; set; } = "Unavailable";

        [JsonPropertyName("formatted_value")]
        [JsonProperty("formatted_value")]
        public string FormattedValue { get; set; } = "--";

        [JsonPropertyName("delta_text")]
        [JsonProperty("delta_text")]
        public string? DeltaText { get; set; }

        [JsonPropertyName("baseline_text")]
        [JsonProperty("baseline_text")]
        public string? BaselineText { get; set; }

        [JsonPropertyName("base_weight")]
        [JsonProperty("base_weight")]
        public double BaseWeight { get; set; }

        [JsonPropertyName("effective_weight")]
        [JsonProperty("effective_weight")]
        public double EffectiveWeight { get; set; }

        [JsonPropertyName("is_available")]
        [JsonProperty("is_available")]
        public bool IsAvailable { get; set; }

        [JsonPropertyName("source_device")]
        [JsonProperty("source_device")]
        public string? SourceDevice { get; set; }
    }

    public class ReadinessPillarScore
    {
        [JsonPropertyName("id")]
        [JsonProperty("id")]
        public string Id { get; set; } = string.Empty;

        [JsonPropertyName("title")]
        [JsonProperty("title")]
        public string Title { get; set; } = string.Empty;

        [JsonPropertyName("score")]
        [JsonProperty("score")]
        public int Score { get; set; }

        [JsonPropertyName("status")]
        [JsonProperty("status")]
        public string Status { get; set; } = "Unavailable";

        [JsonPropertyName("base_weight")]
        [JsonProperty("base_weight")]
        public double BaseWeight { get; set; }

        [JsonPropertyName("effective_weight")]
        [JsonProperty("effective_weight")]
        public double EffectiveWeight { get; set; }

        [JsonPropertyName("has_data")]
        [JsonProperty("has_data")]
        public bool HasData { get; set; }

        [JsonPropertyName("contributors")]
        [JsonProperty("contributors")]
        public List<ReadinessContributor> Contributors { get; set; } = new();
    }

    public class ReadinessPillarsContainer
    {
        [JsonPropertyName("recovery")]
        [JsonProperty("recovery")]
        public ReadinessPillarScore Recovery { get; set; } = new() { Id = "recovery", Title = "Recovery", BaseWeight = 0.40 };

        [JsonPropertyName("sleep")]
        [JsonProperty("sleep")]
        public ReadinessPillarScore Sleep { get; set; } = new() { Id = "sleep", Title = "Sleep", BaseWeight = 0.35 };

        [JsonPropertyName("body_balance")]
        [JsonProperty("body_balance")]
        public ReadinessPillarScore BodyBalance { get; set; } = new() { Id = "body_balance", Title = "Body Balance", BaseWeight = 0.25 };

        [System.Text.Json.Serialization.JsonIgnore]
        [Newtonsoft.Json.JsonIgnore]
        public IReadOnlyList<ReadinessPillarScore> AllPillars => new[] { Recovery, Sleep, BodyBalance };
    }

    public class ReadinessSummary
    {
        [JsonPropertyName("score")]
        [JsonProperty("score")]
        public int Score { get; set; }

        [JsonPropertyName("has_data")]
        [JsonProperty("has_data")]
        public bool HasData { get; set; }

        [JsonPropertyName("status")]
        [JsonProperty("status")]
        public string Status { get; set; } = "Unavailable";

        [JsonPropertyName("headline")]
        [JsonProperty("headline")]
        public string Headline { get; set; } = "Wear Your Device Tonight";

        [JsonPropertyName("narrative")]
        [JsonProperty("narrative")]
        public string Narrative { get; set; } = "Collecting baseline recovery, sleep, and body balance telemetry.";

        [JsonPropertyName("active_signals_count")]
        [JsonProperty("active_signals_count")]
        public int ActiveSignalsCount { get; set; }

        [JsonPropertyName("total_signals_count")]
        [JsonProperty("total_signals_count")]
        public int TotalSignalsCount { get; set; } = 10;

        [JsonPropertyName("confidence")]
        [JsonProperty("confidence")]
        public string Confidence { get; set; } = "Unavailable";

        [JsonPropertyName("primary_source_device")]
        [JsonProperty("primary_source_device")]
        public string? PrimarySourceDevice { get; set; }

        [JsonPropertyName("pillars")]
        [JsonProperty("pillars")]
        public ReadinessPillarsContainer Pillars { get; set; } = new();
    }
}
