package com.intellidream.daily.presentation.news

import android.content.Intent
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.IntrinsicSize
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxHeight
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.rounded.Add
import androidx.compose.material.icons.rounded.Bookmark
import androidx.compose.material.icons.rounded.BookmarkBorder
import androidx.compose.material.icons.rounded.CheckCircle
import androidx.compose.material.icons.rounded.Person
import androidx.compose.material.icons.rounded.Share
import androidx.compose.material.icons.rounded.Star
import androidx.compose.material.icons.rounded.StarBorder
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.remember
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.hapticfeedback.HapticFeedbackType
import androidx.compose.ui.layout.ContentScale
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.platform.LocalHapticFeedback
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import com.intellidream.daily.designsystem.DailyAsyncImage
import com.intellidream.daily.designsystem.GlassCard
import com.intellidream.daily.designsystem.LcarsFontFamily
import com.intellidream.daily.designsystem.LcarsSoundEngine
import com.intellidream.daily.designsystem.LocalDailySkin
import com.intellidream.daily.designsystem.LocalLcarsPalette
import com.intellidream.daily.designsystem.ThemeColors
import com.intellidream.daily.model.ArticleFramingAnalyzer
import com.intellidream.daily.model.MediaIntelligenceRegistry
import com.intellidream.daily.model.MediaOutletProfile
import com.intellidream.daily.model.NewsArticle
import com.intellidream.daily.model.StoryCluster

@Composable
fun NewsArticleCard(
    article: NewsArticle,
    isReadLater: Boolean,
    isFavorite: Boolean,
    isMediumSubscribed: Boolean = false,
    isSubstackSubscribed: Boolean = false,
    storyCluster: StoryCluster? = null,
    onTap: () -> Unit,
    onToggleReadLater: () -> Unit,
    onToggleFavorite: () -> Unit,
    onFollowMediumAuthor: ((String) -> Unit)? = null,
    onSubscribeSubstackPublication: ((String) -> Unit)? = null,
    onOpenPerspectives: ((StoryCluster) -> Unit)? = null,
    onInspectSource: ((MediaOutletProfile) -> Unit)? = null
) {
    val context = LocalContext.current
    val haptic = LocalHapticFeedback.current
    // Zero-allocation 120Hz scroll memoization
    val outletProfile = remember(article.link, article.publicationName) {
        MediaIntelligenceRegistry.shared.resolve(article)
    }
    val framingTag = remember(article.link, article.title) {
        ArticleFramingAnalyzer.classify(
            title = article.title,
            description = article.description,
            link = article.link,
            profile = outletProfile
        )
    }

    val isLcars = LocalDailySkin.current.isLcars
    val lp = LocalLcarsPalette.current

    if (isLcars) {
        val cardShape = RoundedCornerShape(topStart = 2.dp, bottomStart = 2.dp, topEnd = 12.dp, bottomEnd = 12.dp)
        val railColor = when {
            isFavorite -> lp.secondary
            isReadLater -> lp.accentInfo
            else -> lp.primary
        }
        Row(
            modifier = Modifier
                .fillMaxWidth()
                .height(IntrinsicSize.Min)
                .clip(cardShape)
                .background(lp.surfaceElevated)
                .clickable {
                    LcarsSoundEngine.play(LcarsSoundEngine.SoundEffect.TAP)
                    onTap()
                }
        ) {
            Box(
                modifier = Modifier
                    .width(4.dp)
                    .fillMaxHeight()
                    .background(railColor)
            )
            Column(
                modifier = Modifier
                    .weight(1f)
                    .padding(14.dp),
                verticalArrangement = Arrangement.spacedBy(10.dp)
            ) {
                Row(
                    modifier = Modifier.fillMaxWidth(),
                    verticalAlignment = Alignment.CenterVertically,
                    horizontalArrangement = Arrangement.spacedBy(8.dp)
                ) {
                    Text(
                        text = (article.publicationName ?: outletProfile.name).uppercase(),
                        fontFamily = LcarsFontFamily,
                        color = lp.primary,
                        fontSize = 11.5.sp,
                        fontWeight = FontWeight.Bold,
                        maxLines = 1,
                        overflow = TextOverflow.Ellipsis,
                        modifier = Modifier.weight(1f)
                    )
                    Text(
                        text = article.relativeTimeFormatted.uppercase(),
                        fontFamily = LcarsFontFamily,
                        color = lp.textMuted,
                        fontSize = 10.5.sp,
                        fontWeight = FontWeight.SemiBold,
                        maxLines = 1
                    )
                }
                Row(
                    modifier = Modifier.fillMaxWidth(),
                    horizontalArrangement = Arrangement.spacedBy(12.dp),
                    verticalAlignment = Alignment.Top
                ) {
                    Column(
                        modifier = Modifier.weight(1f),
                        verticalArrangement = Arrangement.spacedBy(4.dp)
                    ) {
                        Text(
                            text = article.title,
                            color = lp.textPrimary,
                            fontSize = 15.sp,
                            fontWeight = FontWeight.Bold,
                            maxLines = 3,
                            overflow = TextOverflow.Ellipsis
                        )
                        if (!article.description.isNullOrBlank()) {
                            Text(
                                text = article.description.orEmpty(),
                                color = lp.textMuted,
                                fontSize = 12.5.sp,
                                maxLines = 2,
                                overflow = TextOverflow.Ellipsis
                            )
                        }
                    }
                    if (!article.imageUrl.isNullOrBlank()) {
                        DailyAsyncImage(
                            url = article.imageUrl,
                            contentDescription = null,
                            targetWidth = 240,
                            targetHeight = 240,
                            modifier = Modifier
                                .size(78.dp)
                                .clip(RoundedCornerShape(6.dp))
                                .border(1.dp, lp.primary.copy(alpha = 0.35f), RoundedCornerShape(6.dp)),
                            contentScale = ContentScale.Crop
                        )
                    }
                }
                Row(
                    modifier = Modifier.fillMaxWidth(),
                    horizontalArrangement = Arrangement.End,
                    verticalAlignment = Alignment.CenterVertically
                ) {
                    IconButton(onClick = {
                        LcarsSoundEngine.play(LcarsSoundEngine.SoundEffect.CONFIRM)
                        onToggleReadLater()
                    }, modifier = Modifier.size(30.dp)) {
                        Icon(
                            imageVector = if (isReadLater) Icons.Rounded.Bookmark else Icons.Rounded.BookmarkBorder,
                            contentDescription = "Save",
                            tint = if (isReadLater) lp.accentInfo else lp.textMuted,
                            modifier = Modifier.size(16.dp)
                        )
                    }
                    IconButton(onClick = {
                        LcarsSoundEngine.play(LcarsSoundEngine.SoundEffect.CONFIRM)
                        onToggleFavorite()
                    }, modifier = Modifier.size(30.dp)) {
                        Icon(
                            imageVector = if (isFavorite) Icons.Rounded.Star else Icons.Rounded.StarBorder,
                            contentDescription = "Favorite",
                            tint = if (isFavorite) lp.secondary else lp.textMuted,
                            modifier = Modifier.size(16.dp)
                        )
                    }
                }
            }
        }
        return
    }

    GlassCard(
        modifier = Modifier
            .fillMaxWidth()
            .clickable { onTap() },
        cornerRadius = 20.dp,
        padding = 16.dp
    ) {
        Column(
            modifier = Modifier.fillMaxWidth(),
            verticalArrangement = Arrangement.spacedBy(12.dp)
        ) {
            // Header: Publication, Source Badge & Relative Time (single line, no premature truncation)
            Row(
                modifier = Modifier.fillMaxWidth(),
                verticalAlignment = Alignment.CenterVertically,
                horizontalArrangement = Arrangement.spacedBy(8.dp)
            ) {
                Row(
                    modifier = Modifier.weight(1f),
                    verticalAlignment = Alignment.CenterVertically,
                    horizontalArrangement = Arrangement.spacedBy(6.dp)
                ) {
                    // Publication Favicon
                    if (!article.publicationIconUrl.isNullOrBlank()) {
                        DailyAsyncImage(
                            url = article.publicationIconUrl,
                            contentDescription = null,
                            targetWidth = 64,
                            targetHeight = 64,
                            modifier = Modifier
                                .size(18.dp)
                                .clip(CircleShape),
                            contentScale = ContentScale.Crop
                        )
                    }

                    Text(
                        text = article.publicationName ?: "News",
                        color = ThemeColors.accentCyan,
                        fontSize = 12.sp,
                        fontWeight = FontWeight.Bold,
                        maxLines = 1,
                        overflow = TextOverflow.Ellipsis,
                        modifier = Modifier.weight(1f, fill = false)
                    )

                    // Sleek Variant A Micro-Pill (Bias · Factuality + non-standard Framing)
                    OutletMicroBadge(
                        profile = outletProfile,
                        framing = framingTag,
                        onClick = if (onInspectSource != null) {
                            {
                                haptic.performHapticFeedback(HapticFeedbackType.LongPress)
                                onInspectSource(outletProfile)
                            }
                        } else null
                    )
                }

                Text(
                    text = article.relativeTimeFormatted,
                    color = ThemeColors.textMuted,
                    fontSize = 11.sp,
                    fontWeight = FontWeight.Medium,
                    maxLines = 1,
                    softWrap = false
                )
            }

            // Body: Title, Description & Thumbnail
            Row(
                modifier = Modifier.fillMaxWidth(),
                horizontalArrangement = Arrangement.spacedBy(14.dp),
                verticalAlignment = Alignment.Top
            ) {
                Column(modifier = Modifier.weight(1f)) {
                    Text(
                        text = article.title,
                        color = Color.White,
                        fontSize = 15.sp,
                        fontWeight = FontWeight.Bold,
                        maxLines = 3,
                        overflow = TextOverflow.Ellipsis,
                        lineHeight = 20.sp
                    )

                    val desc = article.description
                    if (!desc.isNullOrBlank()) {
                        Spacer(modifier = Modifier.height(6.dp))
                        Text(
                            text = desc,
                            color = ThemeColors.textSecondary,
                            fontSize = 13.sp,
                            fontWeight = FontWeight.Normal,
                            maxLines = 2,
                            overflow = TextOverflow.Ellipsis,
                            lineHeight = 18.sp
                        )
                    }
                }

                if (!article.imageUrl.isNullOrBlank()) {
                    DailyAsyncImage(
                        url = article.imageUrl,
                        contentDescription = article.title,
                        targetWidth = 280,
                        targetHeight = 280,
                        modifier = Modifier
                            .size(88.dp)
                            .clip(RoundedCornerShape(14.dp))
                            .border(1.dp, Color.White.copy(alpha = 0.15f), RoundedCornerShape(14.dp)),
                        contentScale = ContentScale.Crop
                    )
                }
            }

            // Conditional Multi-Source Bias Spectrum Bar (Variant A: shown ONLY when >= 2 outlets cover this story)
            if (storyCluster != null && storyCluster.hasMultipleSources) {
                BiasSpectrumBar(
                    distribution = storyCluster.distribution,
                    blindspot = storyCluster.blindspot,
                    uniqueOutlets = storyCluster.uniqueOutletCount,
                    compact = true,
                    onOpenPerspectives = if (onOpenPerspectives != null) {
                        {
                            haptic.performHapticFeedback(HapticFeedbackType.LongPress)
                            onOpenPerspectives(storyCluster)
                        }
                    } else null
                )
            }

            // Actions Footer: Author, Subscribe/Follow, Read Later, Favorite, Share
            Row(
                modifier = Modifier.fillMaxWidth(),
                verticalAlignment = Alignment.CenterVertically,
                horizontalArrangement = Arrangement.spacedBy(8.dp)
            ) {
                val author = article.author
                val substackTarget = if (article.isSubstackItem) {
                    com.intellidream.daily.model.extractSubstackFeedUrl(article)
                        ?: article.substackPublicationSlug
                } else null

                if (!author.isNullOrBlank() || substackTarget != null) {
                    Row(
                        verticalAlignment = Alignment.CenterVertically,
                        horizontalArrangement = Arrangement.spacedBy(4.dp),
                        modifier = Modifier.weight(1f, fill = false)
                    ) {
                        if (!author.isNullOrBlank()) {
                            Icon(
                                imageVector = Icons.Rounded.Person,
                                contentDescription = null,
                                tint = ThemeColors.textMuted,
                                modifier = Modifier.size(12.dp)
                            )
                            Text(
                                text = author,
                                color = ThemeColors.textMuted,
                                fontSize = 11.sp,
                                fontWeight = FontWeight.Medium,
                                maxLines = 1,
                                overflow = TextOverflow.Ellipsis,
                                modifier = Modifier.weight(1f, fill = false)
                            )
                        }

                        if (article.isMediumItem) {
                            val mediumUser = extractMediumUsername(article)
                            if (mediumUser != null) {
                                Spacer(modifier = Modifier.width(4.dp))
                                Box(
                                    modifier = Modifier
                                        .clip(CircleShape)
                                        .background(
                                            if (isMediumSubscribed) Color.White.copy(alpha = 0.06f)
                                            else ThemeColors.accentCyan.copy(alpha = 0.12f)
                                        )
                                        .clickable {
                                            haptic.performHapticFeedback(HapticFeedbackType.LongPress)
                                            onFollowMediumAuthor?.invoke(mediumUser)
                                        }
                                        .padding(horizontal = 6.dp, vertical = 2.dp)
                                ) {
                                    Row(
                                        verticalAlignment = Alignment.CenterVertically,
                                        horizontalArrangement = Arrangement.spacedBy(3.dp)
                                    ) {
                                        Icon(
                                            imageVector = if (isMediumSubscribed) Icons.Rounded.CheckCircle else Icons.Rounded.Person,
                                            contentDescription = null,
                                            tint = if (isMediumSubscribed) Color.White.copy(alpha = 0.6f) else ThemeColors.accentCyan,
                                            modifier = Modifier.size(10.dp)
                                        )
                                        Text(
                                            text = if (isMediumSubscribed) "Following" else "Follow",
                                            color = if (isMediumSubscribed) Color.White.copy(alpha = 0.6f) else ThemeColors.accentCyan,
                                            fontSize = 10.sp,
                                            fontWeight = FontWeight.Bold
                                        )
                                    }
                                }
                            }
                        }

                        if (substackTarget != null) {
                            if (!author.isNullOrBlank()) {
                                Spacer(modifier = Modifier.width(4.dp))
                            }
                            Box(
                                modifier = Modifier
                                    .clip(CircleShape)
                                    .background(
                                        if (isSubstackSubscribed) Color.White.copy(alpha = 0.06f)
                                        else ThemeColors.accentCyan.copy(alpha = 0.12f)
                                    )
                                    .clickable {
                                        haptic.performHapticFeedback(HapticFeedbackType.LongPress)
                                        onSubscribeSubstackPublication?.invoke(substackTarget)
                                    }
                                    .padding(horizontal = 7.dp, vertical = 2.dp)
                            ) {
                                Row(
                                    verticalAlignment = Alignment.CenterVertically,
                                    horizontalArrangement = Arrangement.spacedBy(3.dp)
                                ) {
                                    Icon(
                                        imageVector = if (isSubstackSubscribed) Icons.Rounded.CheckCircle else Icons.Rounded.Add,
                                        contentDescription = null,
                                        tint = if (isSubstackSubscribed) Color.White.copy(alpha = 0.6f) else ThemeColors.accentCyan,
                                        modifier = Modifier.size(10.dp)
                                    )
                                    Text(
                                        text = if (isSubstackSubscribed) "Subscribed" else "+ Subscribe",
                                        color = if (isSubstackSubscribed) Color.White.copy(alpha = 0.6f) else ThemeColors.accentCyan,
                                        fontSize = 10.sp,
                                        fontWeight = FontWeight.Bold,
                                        maxLines = 1
                                    )
                                }
                            }
                        }
                    }
                }

                Spacer(modifier = Modifier.weight(1f))

                // Action Buttons Row (Grouped with explicit 8.dp spacing to prevent overlap)
                Row(
                    verticalAlignment = Alignment.CenterVertically,
                    horizontalArrangement = Arrangement.spacedBy(8.dp)
                ) {
                    // Read Later Toggle
                    CardActionButton(
                        onClick = {
                            haptic.performHapticFeedback(HapticFeedbackType.LongPress)
                            onToggleReadLater()
                        },
                        icon = if (isReadLater) Icons.Rounded.Bookmark else Icons.Rounded.BookmarkBorder,
                        contentDescription = "Read Later",
                        backgroundColor = if (isReadLater) ThemeColors.accentCyan.copy(alpha = 0.22f)
                        else Color.White.copy(alpha = 0.08f),
                        iconTint = if (isReadLater) ThemeColors.accentCyan else ThemeColors.textMuted,
                        iconSize = 15.dp
                    )

                    // Favorite Toggle
                    CardActionButton(
                        onClick = {
                            haptic.performHapticFeedback(HapticFeedbackType.LongPress)
                            onToggleFavorite()
                        },
                        icon = if (isFavorite) Icons.Rounded.Star else Icons.Rounded.StarBorder,
                        contentDescription = "Favorite",
                        backgroundColor = if (isFavorite) Color(0xFFFFD700).copy(alpha = 0.22f)
                        else Color.White.copy(alpha = 0.08f),
                        iconTint = if (isFavorite) Color(0xFFFFD700) else ThemeColors.textMuted,
                        iconSize = 15.dp
                    )

                    // Share Button
                    CardActionButton(
                        onClick = {
                            haptic.performHapticFeedback(HapticFeedbackType.LongPress)
                            val sendIntent = Intent().apply {
                                action = Intent.ACTION_SEND
                                putExtra(Intent.EXTRA_TEXT, "${article.title}\n\n${article.link}")
                                type = "text/plain"
                            }
                            context.startActivity(Intent.createChooser(sendIntent, "Share Article"))
                        },
                        icon = Icons.Rounded.Share,
                        contentDescription = "Share",
                        backgroundColor = Color.White.copy(alpha = 0.08f),
                        iconTint = ThemeColors.textMuted,
                        iconSize = 14.dp
                    )
                }
            }
        }
    }
}

@Composable
private fun CardActionButton(
    onClick: () -> Unit,
    icon: androidx.compose.ui.graphics.vector.ImageVector,
    contentDescription: String?,
    backgroundColor: Color,
    iconTint: Color,
    iconSize: androidx.compose.ui.unit.Dp = 15.dp,
    modifier: Modifier = Modifier
) {
    Box(
        modifier = modifier
            .size(32.dp)
            .clip(CircleShape)
            .background(backgroundColor)
            .border(0.5.dp, Color.White.copy(alpha = 0.12f), CircleShape)
            .clickable(onClick = onClick),
        contentAlignment = Alignment.Center
    ) {
        Icon(
            imageVector = icon,
            contentDescription = contentDescription,
            tint = iconTint,
            modifier = Modifier.size(iconSize)
        )
    }
}

internal fun extractMediumUsername(article: NewsArticle): String? {
    if (!article.link.contains("medium.com")) return null
    return try {
        val uri = java.net.URI(article.link)
        val path = uri.path
        if (path != null && path.startsWith("/@")) {
            path.removePrefix("/@").substringBefore("/")
        } else if (uri.host?.contains(".medium.com") == true) {
            val sub = uri.host.substringBefore(".medium.com")
            if (sub != "www" && sub != "api") sub else null
        } else null
    } catch (_: Exception) {
        null
    }
}
