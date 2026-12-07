package com.intellidream.daily.presentation.health

import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.rounded.Bolt
import androidx.compose.material.icons.rounded.Favorite
import androidx.compose.material.icons.rounded.Nightlight
import androidx.compose.material.icons.rounded.ShowChart
import androidx.compose.material.icons.rounded.Thermostat
import androidx.compose.material3.CircularProgressIndicator
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.Icon
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.remember
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.StrokeCap
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import com.intellidream.daily.designsystem.GlassCard
import com.intellidream.daily.designsystem.ThemeColors
import com.intellidream.daily.model.ReadinessContributor
import com.intellidream.daily.model.ReadinessPillarScore
import com.intellidream.daily.model.ReadinessSummary
import kotlin.math.roundToInt

@Composable
fun ReadinessStudioView(
    readiness: ReadinessSummary?,
    modifier: Modifier = Modifier
) {
    Column(
        modifier = modifier.fillMaxWidth(),
        verticalArrangement = Arrangement.spacedBy(16.dp)
    ) {
        if (readiness != null && readiness.hasData) {
            HeroReadinessCard(summary = readiness)

            readiness.pillars.allPillars.forEach { pillar ->
                ReadinessPillarCard(pillar = pillar)
            }
        } else {
            EmptyReadinessCard()
        }
    }
}

@Composable
private fun HeroReadinessCard(summary: ReadinessSummary) {
    val accentColor = remember(summary.statusEnum.colorHex) {
        runCatching { Color(android.graphics.Color.parseColor(summary.statusEnum.colorHex)) }
            .getOrDefault(ThemeColors.accentCyan)
    }
    val progress = remember(summary.score) { (summary.score.toFloat() / 100f).coerceIn(0f, 1f) }
    val pillars = remember(summary) { summary.pillars.allPillars }

    GlassCard(
        modifier = Modifier.fillMaxWidth(),
        cornerRadius = 22.dp,
        padding = 20.dp
    ) {
        Column(verticalArrangement = Arrangement.spacedBy(16.dp)) {
            Row(
                modifier = Modifier.fillMaxWidth(),
                horizontalArrangement = Arrangement.spacedBy(18.dp),
                verticalAlignment = Alignment.CenterVertically
            ) {
                Box(
                    modifier = Modifier.size(104.dp),
                    contentAlignment = Alignment.Center
                ) {
                    CircularProgressIndicator(
                        progress = { 1f },
                        modifier = Modifier.fillMaxSize(),
                        color = Color.White.copy(alpha = 0.08f),
                        strokeWidth = 10.dp
                    )
                    CircularProgressIndicator(
                        progress = { progress },
                        modifier = Modifier.fillMaxSize(),
                        color = accentColor,
                        strokeWidth = 10.dp,
                        strokeCap = StrokeCap.Round
                    )
                    Column(horizontalAlignment = Alignment.CenterHorizontally) {
                        Text(
                            text = "${summary.score}",
                            fontSize = 31.sp,
                            fontWeight = FontWeight.Bold,
                            color = Color.White
                        )
                        Text(
                            text = "READINESS",
                            fontSize = 8.sp,
                            fontWeight = FontWeight.Bold,
                            color = accentColor
                        )
                    }
                }

                Column(
                    modifier = Modifier.weight(1f),
                    verticalArrangement = Arrangement.spacedBy(5.dp)
                ) {
                    Row(
                        verticalAlignment = Alignment.CenterVertically,
                        horizontalArrangement = Arrangement.spacedBy(6.dp)
                    ) {
                        Row(
                            verticalAlignment = Alignment.CenterVertically,
                            horizontalArrangement = Arrangement.spacedBy(4.dp),
                            modifier = Modifier
                                .clip(CircleShape)
                                .background(accentColor.copy(alpha = 0.16f))
                                .padding(horizontal = 8.dp, vertical = 3.dp)
                        ) {
                            Icon(
                                imageVector = Icons.Rounded.Bolt,
                                contentDescription = null,
                                tint = accentColor,
                                modifier = Modifier.size(11.dp)
                            )
                            Text(
                                text = summary.status.uppercase(),
                                fontSize = 10.sp,
                                fontWeight = FontWeight.Bold,
                                color = accentColor,
                                maxLines = 1
                            )
                        }

                        summary.primarySourceDevice?.takeIf { it.isNotEmpty() }?.let { dev ->
                            DeviceOriginBadge(device = dev, compact = true)
                        }
                    }

                    Text(
                        text = summary.headline,
                        fontSize = 18.sp,
                        fontWeight = FontWeight.Bold,
                        color = Color.White
                    )

                    Text(
                        text = summary.narrative,
                        fontSize = 12.sp,
                        color = Color.White.copy(alpha = 0.8f),
                        lineHeight = 17.sp
                    )

                    Row(
                        verticalAlignment = Alignment.CenterVertically,
                        horizontalArrangement = Arrangement.spacedBy(5.dp),
                        modifier = Modifier.padding(top = 2.dp)
                    ) {
                        Icon(
                            imageVector = Icons.Rounded.ShowChart,
                            contentDescription = null,
                            tint = ThemeColors.accentCyan,
                            modifier = Modifier.size(11.dp)
                        )
                        Text(
                            text = "${summary.activeSignalsCount}/${summary.totalSignalsCount} signals • ${summary.confidence} confidence",
                            fontSize = 10.5.sp,
                            fontWeight = FontWeight.Medium,
                            color = ThemeColors.fgMutedDark
                        )
                    }
                }
            }

            HorizontalDivider(color = Color.White.copy(alpha = 0.08f))

            Row(
                modifier = Modifier.fillMaxWidth(),
                horizontalArrangement = Arrangement.spacedBy(12.dp)
            ) {
                pillars.forEach { pillar ->
                    val pColor = remember(pillar.statusEnum.colorHex) {
                        runCatching { Color(android.graphics.Color.parseColor(pillar.statusEnum.colorHex)) }
                            .getOrDefault(ThemeColors.accentCyan)
                    }
                    val pFrac = if (pillar.hasData) (pillar.score.toFloat() / 100f).coerceIn(0.05f, 1f) else 0f
                    Column(
                        modifier = Modifier.weight(1f),
                        verticalArrangement = Arrangement.spacedBy(5.dp)
                    ) {
                        Row(
                            modifier = Modifier.fillMaxWidth(),
                            horizontalArrangement = Arrangement.SpaceBetween,
                            verticalAlignment = Alignment.CenterVertically
                        ) {
                            Text(
                                text = pillar.title.uppercase(),
                                fontSize = 9.sp,
                                fontWeight = FontWeight.Bold,
                                color = ThemeColors.fgMutedDark,
                                maxLines = 1,
                                overflow = TextOverflow.Ellipsis
                            )
                            Text(
                                text = if (pillar.hasData) "${pillar.score}" else "--",
                                fontSize = 13.sp,
                                fontWeight = FontWeight.Bold,
                                color = if (pillar.hasData) pColor else ThemeColors.fgMutedDark
                            )
                        }
                        Box(
                            modifier = Modifier
                                .fillMaxWidth()
                                .height(5.dp)
                                .clip(CircleShape)
                                .background(Color.White.copy(alpha = 0.08f))
                        ) {
                            if (pillar.hasData) {
                                Box(
                                    modifier = Modifier
                                        .fillMaxWidth(pFrac)
                                        .height(5.dp)
                                        .clip(CircleShape)
                                        .background(pColor)
                                )
                            }
                        }
                    }
                }
            }
        }
    }
}

@Composable
private fun ReadinessPillarCard(pillar: ReadinessPillarScore) {
    val pColor = remember(pillar.statusEnum.colorHex) {
        runCatching { Color(android.graphics.Color.parseColor(pillar.statusEnum.colorHex)) }
            .getOrDefault(ThemeColors.accentCyan)
    }
    val basePct = remember(pillar.baseWeight) { (pillar.baseWeight * 100.0).roundToInt() }
    val effPct = remember(pillar.effectiveWeight) { (pillar.effectiveWeight * 100.0).roundToInt() }

    GlassCard(
        modifier = Modifier.fillMaxWidth(),
        cornerRadius = 20.dp,
        padding = 18.dp
    ) {
        Column(verticalArrangement = Arrangement.spacedBy(12.dp)) {
            Row(
                modifier = Modifier.fillMaxWidth(),
                horizontalArrangement = Arrangement.SpaceBetween,
                verticalAlignment = Alignment.CenterVertically
            ) {
                Row(
                    verticalAlignment = Alignment.CenterVertically,
                    horizontalArrangement = Arrangement.spacedBy(8.dp),
                    modifier = Modifier.weight(1f)
                ) {
                    Icon(
                        imageVector = iconForPillar(pillar.id),
                        contentDescription = null,
                        tint = pColor,
                        modifier = Modifier.size(16.dp)
                    )
                    Column(verticalArrangement = Arrangement.spacedBy(1.dp)) {
                        Text(
                            text = pillar.title,
                            fontSize = 16.sp,
                            fontWeight = FontWeight.Bold,
                            color = Color.White
                        )
                        Text(
                            text = if (pillar.hasData && effPct != basePct) "Weight $effPct% (re-weighted from $basePct%)" else "Pillar weight $basePct%",
                            fontSize = 10.5.sp,
                            color = ThemeColors.fgMutedDark
                        )
                    }
                }

                if (pillar.hasData) {
                    Row(
                        verticalAlignment = Alignment.CenterVertically,
                        horizontalArrangement = Arrangement.spacedBy(5.dp),
                        modifier = Modifier
                            .clip(CircleShape)
                            .background(pColor.copy(alpha = 0.14f))
                            .padding(horizontal = 10.dp, vertical = 4.dp)
                    ) {
                        Text(
                            text = "${pillar.score} • ${pillar.status}",
                            fontSize = 11.sp,
                            fontWeight = FontWeight.Bold,
                            color = pColor
                        )
                    }
                } else {
                    Text(
                        text = "No Sensor Data",
                        fontSize = 11.sp,
                        fontWeight = FontWeight.SemiBold,
                        color = ThemeColors.fgMutedDark,
                        modifier = Modifier
                            .clip(CircleShape)
                            .background(Color.White.copy(alpha = 0.06f))
                            .padding(horizontal = 10.dp, vertical = 4.dp)
                    )
                }
            }

            HorizontalDivider(color = Color.White.copy(alpha = 0.08f))

            Column(verticalArrangement = Arrangement.spacedBy(11.dp)) {
                pillar.contributors.forEach { contrib ->
                    ReadinessContributorRow(contrib = contrib)
                }
            }
        }
    }
}

@Composable
private fun ReadinessContributorRow(contrib: ReadinessContributor) {
    val cColor = remember(contrib.statusEnum.colorHex) {
        runCatching { Color(android.graphics.Color.parseColor(contrib.statusEnum.colorHex)) }
            .getOrDefault(ThemeColors.accentCyan)
    }
    val frac = remember(contrib.score, contrib.isAvailable) {
        if (contrib.isAvailable && contrib.score != null) (contrib.score!!.toFloat() / 100f).coerceIn(0.06f, 1f) else 0f
    }

    Column(verticalArrangement = Arrangement.spacedBy(6.dp)) {
        Row(
            modifier = Modifier.fillMaxWidth(),
            horizontalArrangement = Arrangement.SpaceBetween,
            verticalAlignment = Alignment.CenterVertically
        ) {
            Column(
                modifier = Modifier.weight(1f),
                verticalArrangement = Arrangement.spacedBy(2.dp)
            ) {
                Row(
                    verticalAlignment = Alignment.CenterVertically,
                    horizontalArrangement = Arrangement.spacedBy(6.dp)
                ) {
                    Text(
                        text = contrib.title,
                        fontSize = 13.sp,
                        fontWeight = FontWeight.SemiBold,
                        color = if (contrib.isAvailable) Color.White else Color.White.copy(alpha = 0.5f),
                        maxLines = 1,
                        overflow = TextOverflow.Ellipsis
                    )
                    if (contrib.isAvailable && !contrib.sourceDevice.isNullOrEmpty()) {
                        DeviceOriginBadge(device = contrib.sourceDevice!!, compact = true)
                    }
                }

                val subLabel = remember(contrib.deltaText, contrib.baselineText, contrib.isAvailable) {
                    if (!contrib.isAvailable) {
                        "Not recorded by active sensor"
                    } else {
                        listOfNotNull(contrib.deltaText, contrib.baselineText).joinToString(" • ")
                    }
                }
                if (subLabel.isNotEmpty()) {
                    Text(
                        text = subLabel,
                        fontSize = 10.5.sp,
                        color = if (contrib.isAvailable && !contrib.deltaText.isNullOrEmpty()) cColor.copy(alpha = 0.9f) else ThemeColors.fgMutedDark,
                        maxLines = 1,
                        overflow = TextOverflow.Ellipsis
                    )
                }
            }

            Column(horizontalAlignment = Alignment.End) {
                Text(
                    text = contrib.formattedValue,
                    fontSize = 14.5.sp,
                    fontWeight = FontWeight.Bold,
                    color = if (contrib.isAvailable) Color.White else ThemeColors.fgMutedDark
                )
                if (contrib.isAvailable && contrib.score != null) {
                    Text(
                        text = "${contrib.status} • ${contrib.score}",
                        fontSize = 10.sp,
                        fontWeight = FontWeight.Bold,
                        color = cColor
                    )
                }
            }
        }

        Box(
            modifier = Modifier
                .fillMaxWidth()
                .height(5.dp)
                .clip(RoundedCornerShape(3.dp))
                .background(Color.White.copy(alpha = 0.07f))
        ) {
            if (frac > 0f) {
                Box(
                    modifier = Modifier
                        .fillMaxWidth(frac)
                        .height(5.dp)
                        .clip(RoundedCornerShape(3.dp))
                        .background(Brush.horizontalGradient(listOf(cColor.copy(alpha = 0.72f), cColor)))
                )
            }
        }
    }
}

@Composable
private fun EmptyReadinessCard() {
    GlassCard(
        modifier = Modifier.fillMaxWidth(),
        cornerRadius = 22.dp,
        padding = 24.dp
    ) {
        Column(
            modifier = Modifier.fillMaxWidth(),
            horizontalAlignment = Alignment.CenterHorizontally,
            verticalArrangement = Arrangement.spacedBy(10.dp)
        ) {
            Icon(
                imageVector = Icons.Rounded.Bolt,
                contentDescription = null,
                tint = ThemeColors.accentCyan,
                modifier = Modifier.size(34.dp)
            )
            Text(
                text = "Readiness Calibrating",
                fontSize = 18.sp,
                fontWeight = FontWeight.Bold,
                color = Color.White
            )
            Text(
                text = "Wear your ring or smartwatch overnight to unlock HRV balance, resting heart rate, sleep architecture, and body temperature readiness.",
                fontSize = 13.sp,
                color = ThemeColors.fgMutedDark,
                textAlign = TextAlign.Center
            )
        }
    }
}

private fun iconForPillar(id: String): ImageVector = when (id) {
    "recovery" -> Icons.Rounded.Favorite
    "sleep" -> Icons.Rounded.Nightlight
    else -> Icons.Rounded.Thermostat
}
