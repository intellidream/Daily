package com.intellidream.daily.presentation.news

import android.annotation.SuppressLint
import android.content.Intent
import android.net.Uri
import android.webkit.WebResourceRequest
import android.webkit.WebView
import android.webkit.WebViewClient
import androidx.compose.animation.AnimatedVisibility
import androidx.compose.animation.core.spring
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.horizontalScroll
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.navigationBarsPadding
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.statusBarsPadding
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.layout.widthIn
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.rounded.Add
import androidx.compose.material.icons.rounded.Bookmark
import androidx.compose.material.icons.rounded.BookmarkBorder
import androidx.compose.material.icons.rounded.Check
import androidx.compose.material.icons.rounded.CheckCircle
import androidx.compose.material.icons.rounded.Close
import androidx.compose.material.icons.rounded.KeyboardArrowDown
import androidx.compose.material.icons.rounded.KeyboardArrowUp
import androidx.compose.material.icons.rounded.Language
import androidx.compose.material.icons.rounded.MoreVert
import androidx.compose.material.icons.rounded.OpenInBrowser
import androidx.compose.material.icons.rounded.PersonAdd
import androidx.compose.material.icons.rounded.Share
import androidx.compose.material.icons.rounded.AutoAwesome
import androidx.compose.material.icons.rounded.Balance
import androidx.compose.material.icons.rounded.Info
import androidx.compose.material.icons.rounded.Star
import androidx.compose.material.icons.rounded.StarBorder
import androidx.compose.material.icons.rounded.TextFields
import com.intellidream.daily.designsystem.DailyLiquidLoadingIndicator
import androidx.compose.material3.DropdownMenu
import androidx.compose.material3.DropdownMenuItem
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableDoubleStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.setValue
import kotlinx.coroutines.launch
import androidx.compose.foundation.gestures.detectVerticalDragGestures
import androidx.compose.foundation.layout.fillMaxHeight
import android.view.MotionEvent
import androidx.compose.animation.core.Animatable
import androidx.compose.animation.core.tween
import androidx.compose.animation.core.spring
import androidx.compose.foundation.interaction.MutableInteractionSource
import androidx.compose.foundation.layout.offset
import androidx.compose.ui.input.pointer.pointerInput
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.draw.shadow
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.hapticfeedback.HapticFeedbackType
import androidx.compose.ui.layout.ContentScale
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.platform.LocalHapticFeedback
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.compose.ui.unit.IntOffset
import androidx.compose.ui.viewinterop.AndroidView
import androidx.compose.ui.window.Dialog
import androidx.compose.ui.window.DialogProperties
import kotlin.math.roundToInt
import com.intellidream.daily.database.NewsRepository
import com.intellidream.daily.designsystem.DailyAsyncImage
import com.intellidream.daily.designsystem.LcarsFontFamily
import com.intellidream.daily.designsystem.LcarsSegmentedRule
import com.intellidream.daily.designsystem.LcarsSoundEngine
import com.intellidream.daily.designsystem.LocalDailySkin
import com.intellidream.daily.designsystem.LocalLcarsPalette
import com.intellidream.daily.designsystem.ThemeColors
import com.intellidream.daily.model.ArticleFramingAnalyzer
import com.intellidream.daily.model.MediaIntelligenceRegistry
import com.intellidream.daily.model.MediaOutletProfile
import com.intellidream.daily.model.NewsArticle
import com.intellidream.daily.model.SmartRecommendationEngine
import com.intellidream.daily.model.StoryClusterEngine
import java.text.SimpleDateFormat
import java.util.Date
import java.util.Locale

@SuppressLint("SetJavaScriptEnabled")
@Composable
fun NewsReaderSheet(
    article: NewsArticle,
    candidatePool: List<NewsArticle>,
    repository: NewsRepository,
    geminiApiKey: String? = null,
    isDark: Boolean = true,
    onOpenInPrism: ((String, String?) -> Unit)? = null,
    onDismiss: () -> Unit
) {
    var currentArticle by remember { mutableStateOf(article) }
    var isLoadingFull by remember { mutableStateOf(true) }
    var fontSizeMultiplier by remember { mutableDoubleStateOf(1.0) }
    var recommendations by remember { mutableStateOf<List<NewsArticle>>(emptyList()) }
    var showRecommendations by remember { mutableStateOf(true) }
    var showPerspectives by remember { mutableStateOf(false) }
    var inspectingProfile by remember { mutableStateOf<MediaOutletProfile?>(null) }
    var showMenu by remember { mutableStateOf(false) }
    var showTextSizeSubmenu by remember { mutableStateOf(false) }

    val context = LocalContext.current
    val haptic = LocalHapticFeedback.current

    val feeds by repository.feeds.collectAsState()
    val clusterByLink by repository.clusterByLink.collectAsState()
    val currentCluster = remember(currentArticle.link, clusterByLink) {
        clusterByLink[currentArticle.link] ?: StoryClusterEngine.makeSeedCluster(currentArticle)
    }
    val outletProfile = remember(currentArticle.link, currentArticle.publicationName) {
        MediaIntelligenceRegistry.shared.resolve(currentArticle)
    }
    val framingTag = remember(currentArticle.link, currentArticle.title) {
        ArticleFramingAnalyzer.classify(currentArticle.title, currentArticle.description, currentArticle.link, outletProfile)
    }
    val isReadLater = repository.isReadLater(currentArticle.link)
    val isFavorite = repository.isFavorite(currentArticle.link)
    val isSubstackSubscribed = remember(currentArticle, feeds) {
        if (currentArticle.isSubstackItem) repository.isSubscribedToSubstack(currentArticle) else false
    }
    val coroutineScope = rememberCoroutineScope()

    // Smooth drag-to-dismiss translation offset with spring physics
    val animatableOffset = remember { Animatable(800f) }

    LaunchedEffect(Unit) {
        animatableOffset.animateTo(
            targetValue = 0f,
            animationSpec = spring(dampingRatio = 0.85f, stiffness = 380f)
        )
    }

    fun dismissWithAnimation() {
        coroutineScope.launch {
            animatableOffset.animateTo(
                targetValue = 1600f,
                animationSpec = tween(durationMillis = 180)
            )
            onDismiss()
        }
    }

    LaunchedEffect(currentArticle.link) {
        isLoadingFull = true
        repository.recordArticleRead(currentArticle)
        recommendations = SmartRecommendationEngine.shared.getRecommendations(
            currentArticle = currentArticle,
            candidatePool = if (candidatePool.isNotEmpty()) candidatePool else repository.articles.value,
            limit = 8
        )
        val extracted = repository.fetchFullArticle(currentArticle)
        currentArticle = extracted
        isLoadingFull = false
    }

    Dialog(
        onDismissRequest = { dismissWithAnimation() },
        properties = DialogProperties(
            usePlatformDefaultWidth = false,
            decorFitsSystemWindows = false
        )
    ) {
        val currentOffset = animatableOffset.value
        val scrimAlpha = (0.50f * (1f - (currentOffset / 800f).coerceIn(0f, 1f))).coerceAtLeast(0f)

        Box(
            modifier = Modifier.fillMaxSize()
        ) {
            // Background Dimming Scrim
            Box(
                modifier = Modifier
                    .fillMaxSize()
                    .background(Color.Black.copy(alpha = scrimAlpha))
                    .clickable(
                        interactionSource = remember { MutableInteractionSource() },
                        indication = null,
                        onClick = { dismissWithAnimation() }
                    )
            )

            val configuration = androidx.compose.ui.platform.LocalConfiguration.current
            val isFoldable = configuration.screenWidthDp >= 600

            val isLcarsReader = LocalDailySkin.current.isLcars
            val lpReader = LocalLcarsPalette.current
            val sheetShape = RoundedCornerShape(topStart = if (isLcarsReader) 16.dp else 24.dp, topEnd = if (isLcarsReader) 16.dp else 24.dp)

            // Sheet Card (iOS page sheet style: 95% height, rounded top corners; expands to 1060dp on RADAR when Perspectives split is open)
            Box(
                modifier = Modifier
                    .widthIn(
                        max = if (isFoldable) {
                            if (showPerspectives) 1060.dp else 700.dp
                        } else androidx.compose.ui.unit.Dp.Unspecified
                    )
                    .fillMaxWidth()
                    .fillMaxHeight(0.95f)
                    .align(Alignment.BottomCenter)
                    .offset { IntOffset(0, currentOffset.roundToInt()) }
                    .clip(sheetShape)
                    .background(if (isLcarsReader) Color.Black else Color(if (isDark) 0xFF1A1423 else 0xFFEDE5D9))
                    .then(if (isLcarsReader) Modifier.border(1.dp, lpReader.primary.copy(alpha = 0.45f), sheetShape) else Modifier)
                    .navigationBarsPadding()
            ) {
                Column(
                    modifier = Modifier.fillMaxSize()
                ) {
                    // Top Drag Handle & Toolbar with downward drag gesture
                    Column(
                        modifier = Modifier
                            .fillMaxWidth()
                            .pointerInput(Unit) {
                                detectVerticalDragGestures(
                                    onDragEnd = {
                                        if (animatableOffset.value > 150f) {
                                            dismissWithAnimation()
                                        } else {
                                            coroutineScope.launch {
                                                animatableOffset.animateTo(
                                                    0f,
                                                    spring(dampingRatio = 0.82f, stiffness = 450f)
                                                )
                                            }
                                        }
                                    },
                                    onDragCancel = {
                                        coroutineScope.launch {
                                            animatableOffset.animateTo(
                                                0f,
                                                spring(dampingRatio = 0.82f, stiffness = 450f)
                                            )
                                        }
                                    },
                                    onVerticalDrag = { _, dragAmount ->
                                        coroutineScope.launch {
                                            val next = (animatableOffset.value + dragAmount).coerceAtLeast(0f)
                                            animatableOffset.snapTo(next)
                                        }
                                    }
                                )
                            }
                    ) {
                        // Centered Drag Handle Pill
                        Box(
                            modifier = Modifier
                                .fillMaxWidth()
                                .padding(top = 10.dp, bottom = 4.dp),
                            contentAlignment = Alignment.Center
                        ) {
                            Box(
                                modifier = Modifier
                                    .width(40.dp)
                                    .height(4.5.dp)
                                    .clip(CircleShape)
                                    .background(Color.White.copy(alpha = 0.40f))
                            )
                        }

                        // Top Glass Toolbar
                        ReaderTopToolbar(
                            article = currentArticle,
                            outletProfile = outletProfile,
                            framingTag = framingTag,
                            outletCount = currentCluster.uniqueOutletCount,
                            isPerspectivesActive = showPerspectives,
                            isReadLater = isReadLater,
                            isFavorite = isFavorite,
                            isSubstackSubscribed = isSubstackSubscribed,
                            fontSizeMultiplier = fontSizeMultiplier,
                            onDismiss = { dismissWithAnimation() },
                            onInspectSource = {
                                haptic.performHapticFeedback(HapticFeedbackType.LongPress)
                                inspectingProfile = outletProfile
                            },
                            onTogglePerspectives = {
                                haptic.performHapticFeedback(HapticFeedbackType.LongPress)
                                showPerspectives = !showPerspectives
                            },
                            onToggleReadLater = {
                                haptic.performHapticFeedback(HapticFeedbackType.LongPress)
                                coroutineScope.launch {
                                    repository.toggleReadLater(currentArticle)
                                }
                            },
                            onToggleFavorite = {
                                haptic.performHapticFeedback(HapticFeedbackType.LongPress)
                                coroutineScope.launch {
                                    repository.toggleFavorite(currentArticle)
                                }
                            },
                            onSelectFontSize = { fontSizeMultiplier = it },
                            onShare = {
                                val sendIntent = Intent().apply {
                                    action = Intent.ACTION_SEND
                                    putExtra(Intent.EXTRA_TEXT, "${currentArticle.title}\n\n${currentArticle.link}")
                                    type = "text/plain"
                                }
                                context.startActivity(Intent.createChooser(sendIntent, "Share Article"))
                            },
                            onOpenInPrism = if (onOpenInPrism != null && currentArticle.link.isNotBlank()) {
                                {
                                    val targetUrl = currentArticle.link
                                    val targetTitle = currentArticle.title
                                    onDismiss()
                                    onOpenInPrism(targetUrl, targetTitle)
                                }
                            } else null,
                            onOpenInBrowser = {
                                try {
                                    val browserIntent = Intent(Intent.ACTION_VIEW, Uri.parse(currentArticle.link))
                                    context.startActivity(browserIntent)
                                } catch (_: Exception) {}
                            },
                            onFollowMedium = { user ->
                                coroutineScope.launch {
                                    repository.subscribeToMediumAuthor(user, currentArticle.author)
                                }
                            },
                            onSubscribeSubstack = { target ->
                                haptic.performHapticFeedback(HapticFeedbackType.LongPress)
                                coroutineScope.launch {
                                    if (repository.isSubscribedToSubstack(target)) {
                                        repository.unsubscribeFromSubstackPublication(target)
                                    } else {
                                        repository.subscribeToSubstackPublication(
                                            slugOrFeedUrl = target,
                                            publicationName = currentArticle.publicationName,
                                            iconUrl = currentArticle.publicationIconUrl
                                        )
                                    }
                                }
                            }
                        )
                    }

                    // Article Body Content (+ Side-by-Side Perspectives Split on Unfolded Foldables like RADAR)
                    Row(
                        modifier = Modifier
                            .weight(1f)
                            .fillMaxWidth()
                    ) {
                        Box(
                            modifier = Modifier
                                .weight(if (isFoldable && showPerspectives) 0.62f else 1f)
                                .fillMaxHeight()
                        ) {
                            if (isLoadingFull) {
                            DailyLiquidLoadingIndicator(
                                color = ThemeColors.accentCyan,
                                size = 44.dp,
                                label = "Extracting Distraction-Free Article...",
                                modifier = Modifier.fillMaxSize()
                            )
                        } else {
                            val readerHtml = remember(currentArticle, isDark, fontSizeMultiplier) {
                                generateReaderHtml(currentArticle, isDark, fontSizeMultiplier)
                            }

                            AndroidView(
                                factory = { ctx ->
                                    var touchStartY = 0f
                                    var isPullingDownAtTop = false
                                    var initialScrollY = 0

                                    WebView(ctx).apply {
                                        setBackgroundColor(0x00000000)
                                        settings.javaScriptEnabled = true
                                        settings.domStorageEnabled = true
                                        webViewClient = object : WebViewClient() {
                                            override fun shouldOverrideUrlLoading(
                                                view: WebView?,
                                                request: WebResourceRequest?
                                            ): Boolean {
                                                val clickedUrl = request?.url?.toString() ?: return false
                                                if ((clickedUrl.startsWith("https://") || clickedUrl.startsWith("http://")) && request.hasGesture()) {
                                                    if (onOpenInPrism != null) {
                                                        onDismiss()
                                                        onOpenInPrism(clickedUrl, null)
                                                    } else {
                                                        try {
                                                            context.startActivity(Intent(Intent.ACTION_VIEW, Uri.parse(clickedUrl)))
                                                        } catch (_: Exception) {}
                                                    }
                                                    return true
                                                }
                                                return false
                                            }
                                        }
                                        tag = "${currentArticle.link}_${readerHtml.hashCode()}"
                                        loadDataWithBaseURL(currentArticle.link, readerHtml, "text/html", "UTF-8", null)

                                        setOnTouchListener { v, event ->
                                            when (event.actionMasked) {
                                                MotionEvent.ACTION_DOWN -> {
                                                    touchStartY = event.rawY
                                                    initialScrollY = v.scrollY
                                                    isPullingDownAtTop = false
                                                }
                                                MotionEvent.ACTION_MOVE -> {
                                                    val deltaY = event.rawY - touchStartY
                                                    if (v.scrollY == 0 && initialScrollY == 0 && deltaY > 30f) {
                                                        isPullingDownAtTop = true
                                                    }
                                                    if (isPullingDownAtTop) {
                                                        val dragDistance = (deltaY - 30f).coerceAtLeast(0f)
                                                        coroutineScope.launch {
                                                            animatableOffset.snapTo(dragDistance)
                                                        }
                                                        return@setOnTouchListener true
                                                    }
                                                }
                                                MotionEvent.ACTION_UP, MotionEvent.ACTION_CANCEL -> {
                                                    if (isPullingDownAtTop) {
                                                        isPullingDownAtTop = false
                                                        if (animatableOffset.value > 150f) {
                                                            dismissWithAnimation()
                                                        } else {
                                                            coroutineScope.launch {
                                                                animatableOffset.animateTo(
                                                                    0f,
                                                                    spring(dampingRatio = 0.82f, stiffness = 450f)
                                                                )
                                                            }
                                                        }
                                                        return@setOnTouchListener true
                                                    }
                                                }
                                            }
                                            false
                                        }
                                    }
                                },
                                update = { webView ->
                                    val key = "${currentArticle.link}_${readerHtml.hashCode()}"
                                    if (webView.tag != key) {
                                        webView.tag = key
                                        webView.loadDataWithBaseURL(currentArticle.link, readerHtml, "text/html", "UTF-8", null)
                                    }
                                },
                                modifier = Modifier.fillMaxSize()
                            )
                        }

                        // Floating Bottom Recommendations Bar
                        if (recommendations.isNotEmpty()) {
                            FloatingRecommendationsBar(
                                recommendations = recommendations,
                                isExpanded = showRecommendations,
                                onToggleExpand = { showRecommendations = !showRecommendations },
                                onSelectRecommendation = { currentArticle = it },
                                modifier = Modifier
                                    .align(Alignment.BottomCenter)
                                    .padding(horizontal = 16.dp, vertical = 12.dp)
                            )
                        }
                        }

                        if (isFoldable && showPerspectives) {
                            Box(
                                modifier = Modifier
                                    .width(1.dp)
                                    .fillMaxHeight()
                                    .background(Color.White.copy(alpha = 0.12f))
                            )
                            Box(
                                modifier = Modifier
                                    .weight(0.38f)
                                    .fillMaxHeight()
                            ) {
                                PerspectivesComparisonPane(
                                    initialCluster = currentCluster,
                                    repository = repository,
                                    geminiApiKey = geminiApiKey,
                                    onSelectArticle = { currentArticle = it },
                                    onInspectProfile = { inspectingProfile = it },
                                    onClose = { showPerspectives = false }
                                )
                            }
                        }
                    }
                }
            }
        }

        if (!LocalConfigurationIsFoldable() && showPerspectives) {
            PerspectivesComparisonSheet(
                initialCluster = currentCluster,
                repository = repository,
                geminiApiKey = geminiApiKey,
                onSelectArticle = { currentArticle = it },
                onInspectProfile = { inspectingProfile = it },
                onDismiss = { showPerspectives = false }
            )
        }

        inspectingProfile?.let { prof ->
            SourceTransparencySheet(
                profile = prof,
                onDismiss = { inspectingProfile = null }
            )
        }
    }
}

@Composable
private fun LocalConfigurationIsFoldable(): Boolean =
    androidx.compose.ui.platform.LocalConfiguration.current.screenWidthDp >= 600

@Composable
private fun ReaderActionButton(
    onClick: () -> Unit,
    icon: androidx.compose.ui.graphics.vector.ImageVector,
    contentDescription: String?,
    modifier: Modifier = Modifier,
    backgroundColor: Color = Color.White.copy(alpha = 0.08f),
    iconTint: Color = Color.White,
    iconSize: androidx.compose.ui.unit.Dp = 18.dp
) {
    Box(
        modifier = modifier
            .size(36.dp)
            .clip(CircleShape)
            .background(backgroundColor)
            .border(1.dp, Color.White.copy(alpha = 0.12f), CircleShape)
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

@Composable
private fun ReaderTopToolbar(
    article: NewsArticle,
    outletProfile: MediaOutletProfile,
    framingTag: com.intellidream.daily.model.ArticleFramingTag,
    outletCount: Int,
    isPerspectivesActive: Boolean,
    isReadLater: Boolean,
    isFavorite: Boolean,
    isSubstackSubscribed: Boolean = false,
    fontSizeMultiplier: Double,
    onDismiss: () -> Unit,
    onInspectSource: () -> Unit,
    onTogglePerspectives: () -> Unit,
    onToggleReadLater: () -> Unit,
    onToggleFavorite: () -> Unit,
    onSelectFontSize: (Double) -> Unit,
    onShare: () -> Unit,
    onOpenInPrism: (() -> Unit)? = null,
    onOpenInBrowser: () -> Unit,
    onFollowMedium: (String) -> Unit,
    onSubscribeSubstack: (String) -> Unit = {}
) {
    var showMenu by remember { mutableStateOf(false) }
    var showSizeSubmenu by remember { mutableStateOf(false) }
    val substackTarget = if (article.isSubstackItem) {
        com.intellidream.daily.model.extractSubstackFeedUrl(article) ?: article.substackPublicationSlug
    } else null

    val isLcarsBar = LocalDailySkin.current.isLcars
    val lpBar = LocalLcarsPalette.current

    Column(modifier = Modifier.fillMaxWidth()) {
    Row(
        modifier = Modifier
            .fillMaxWidth()
            .background(if (isLcarsBar) Color.Black else Color.Black.copy(alpha = 0.40f))
            .then(
                if (isLcarsBar) Modifier
                else Modifier.border(width = 0.5.dp, color = Color.White.copy(alpha = 0.12f), shape = RoundedCornerShape(0.dp))
            )
            .padding(horizontal = 16.dp, vertical = 10.dp),
        verticalAlignment = Alignment.CenterVertically,
        horizontalArrangement = Arrangement.spacedBy(10.dp)
    ) {
        // Dismiss Button
        if (isLcarsBar) {
            Row(
                modifier = Modifier
                    .height(30.dp)
                    .clip(RoundedCornerShape(topStart = 15.dp, bottomStart = 15.dp, topEnd = 3.dp, bottomEnd = 3.dp))
                    .background(lpBar.primary)
                    .clickable {
                        LcarsSoundEngine.play(LcarsSoundEngine.SoundEffect.BACK)
                        onDismiss()
                    }
                    .padding(horizontal = 10.dp),
                verticalAlignment = Alignment.CenterVertically,
                horizontalArrangement = Arrangement.spacedBy(3.dp)
            ) {
                Icon(Icons.Rounded.Close, contentDescription = "Dismiss", tint = lpBar.textOnPill, modifier = Modifier.size(14.dp))
                Text("CLOSE", color = lpBar.textOnPill, fontFamily = LcarsFontFamily, fontSize = 11.sp, fontWeight = FontWeight.Bold)
            }
        } else {
            ReaderActionButton(
                onClick = onDismiss,
                icon = Icons.Rounded.Close,
                contentDescription = "Dismiss",
                backgroundColor = Color.White.copy(alpha = 0.10f),
                iconTint = Color.White,
                iconSize = 18.dp
            )
        }

        // Publication Title + Source Transparency Micro-Badge (single non-collapsing row)
        val isWideBar = LocalConfigurationIsFoldable()
        Row(
            modifier = Modifier.weight(1f),
            verticalAlignment = Alignment.CenterVertically,
            horizontalArrangement = Arrangement.spacedBy(6.dp)
        ) {
            if (!article.publicationIconUrl.isNullOrBlank()) {
                DailyAsyncImage(
                    url = article.publicationIconUrl,
                    contentDescription = null,
                    modifier = Modifier
                        .size(18.dp)
                        .clip(CircleShape),
                    contentScale = ContentScale.Crop
                )
            }
            Text(
                text = article.publicationName ?: "Reader",
                color = Color.White,
                fontSize = 13.sp,
                fontWeight = FontWeight.Bold,
                maxLines = 1,
                overflow = TextOverflow.Ellipsis,
                modifier = Modifier
                    .weight(1f, fill = false)
                    .clickable { onInspectSource() }
            )

            OutletMicroBadge(
                profile = outletProfile,
                framing = framingTag,
                onClick = onInspectSource
            )

            if (isWideBar && substackTarget != null) {
                Box(
                    modifier = Modifier
                        .clip(CircleShape)
                        .background(
                            if (isSubstackSubscribed) Color.White.copy(alpha = 0.10f)
                            else ThemeColors.accentCyan.copy(alpha = 0.18f)
                        )
                        .border(
                            0.5.dp,
                            if (isSubstackSubscribed) Color.White.copy(alpha = 0.18f)
                            else ThemeColors.accentCyan.copy(alpha = 0.40f),
                            CircleShape
                        )
                        .clickable { onSubscribeSubstack(substackTarget) }
                        .padding(horizontal = 8.dp, vertical = 3.dp)
                ) {
                    Row(
                        verticalAlignment = Alignment.CenterVertically,
                        horizontalArrangement = Arrangement.spacedBy(3.dp)
                    ) {
                        Icon(
                            imageVector = if (isSubstackSubscribed) Icons.Rounded.CheckCircle else Icons.Rounded.Add,
                            contentDescription = null,
                            tint = if (isSubstackSubscribed) Color.White.copy(alpha = 0.75f) else ThemeColors.accentCyan,
                            modifier = Modifier.size(11.dp)
                        )
                        Text(
                            text = if (isSubstackSubscribed) "Subscribed" else "+ Subscribe",
                            color = if (isSubstackSubscribed) Color.White.copy(alpha = 0.75f) else ThemeColors.accentCyan,
                            fontSize = 11.sp,
                            fontWeight = FontWeight.Bold,
                            maxLines = 1,
                            softWrap = false
                        )
                    }
                }
            }
        }

        // Core Quick Actions + Expandable Menu (Orbit Lens & Open in Prism moved inside More menu with icons)
        Row(
            verticalAlignment = Alignment.CenterVertically,
            horizontalArrangement = Arrangement.spacedBy(8.dp)
        ) {
            // Read Later Toggle
            ReaderActionButton(
                onClick = onToggleReadLater,
                icon = if (isReadLater) Icons.Rounded.Bookmark else Icons.Rounded.BookmarkBorder,
                contentDescription = "Read Later",
                backgroundColor = if (isReadLater) ThemeColors.accentCyan.copy(alpha = 0.22f)
                else Color.White.copy(alpha = 0.10f),
                iconTint = if (isReadLater) ThemeColors.accentCyan else Color.White.copy(alpha = 0.85f),
                iconSize = 16.dp
            )

            // Favorite Toggle
            ReaderActionButton(
                onClick = onToggleFavorite,
                icon = if (isFavorite) Icons.Rounded.Star else Icons.Rounded.StarBorder,
                contentDescription = "Favorite",
                backgroundColor = if (isFavorite) Color(0xFFFFD700).copy(alpha = 0.22f)
                else Color.White.copy(alpha = 0.10f),
                iconTint = if (isFavorite) Color(0xFFFFD700) else Color.White.copy(alpha = 0.85f),
                iconSize = 16.dp
            )

            // More Options Menu (Orbit Lens, Open in Prism Studio, Source Transparency, Share, Text Size)
            Box {
                ReaderActionButton(
                    onClick = { showMenu = true },
                    icon = Icons.Rounded.MoreVert,
                    contentDescription = "Options",
                    backgroundColor = Color.White.copy(alpha = 0.10f),
                    iconTint = Color.White,
                    iconSize = 18.dp
                )

            DropdownMenu(
                expanded = showMenu,
                onDismissRequest = {
                    showMenu = false
                    showSizeSubmenu = false
                },
                modifier = Modifier
                    .background(ThemeColors.panelElevated)
                    .border(1.dp, Color.White.copy(alpha = 0.18f), RoundedCornerShape(14.dp))
            ) {
                DropdownMenuItem(
                    leadingIcon = {
                        Icon(
                            imageVector = Icons.Rounded.Balance,
                            contentDescription = null,
                            tint = ThemeColors.accentCyan,
                            modifier = Modifier.size(16.dp)
                        )
                    },
                    text = {
                        val suffix = if (outletCount >= 2) " ($outletCount sources)" else ""
                        Text(
                            text = if (isPerspectivesActive) "Hide Orbit Lens" else "Orbit Lens$suffix",
                            color = ThemeColors.accentCyan,
                            fontSize = 13.sp,
                            fontWeight = FontWeight.SemiBold
                        )
                    },
                    onClick = {
                        showMenu = false
                        onTogglePerspectives()
                    }
                )

                if (onOpenInPrism != null) {
                    DropdownMenuItem(
                        leadingIcon = {
                            Icon(
                                imageVector = Icons.Rounded.Language,
                                contentDescription = null,
                                tint = ThemeColors.accentCyan,
                                modifier = Modifier.size(16.dp)
                            )
                        },
                        text = { Text("Open in Prism Studio", color = ThemeColors.accentCyan, fontSize = 13.sp, fontWeight = FontWeight.SemiBold) },
                        onClick = {
                            showMenu = false
                            onOpenInPrism()
                        }
                    )
                }

                DropdownMenuItem(
                    leadingIcon = {
                        Icon(
                            imageVector = Icons.Rounded.Info,
                            contentDescription = null,
                            tint = Color.White,
                            modifier = Modifier.size(16.dp)
                        )
                    },
                    text = { Text("Source Transparency", color = Color.White, fontSize = 13.sp) },
                    onClick = {
                        showMenu = false
                        onInspectSource()
                    }
                )

                HorizontalDivider(color = Color.White.copy(alpha = 0.12f), modifier = Modifier.padding(vertical = 4.dp))

                DropdownMenuItem(
                    leadingIcon = {
                        Icon(
                            imageVector = Icons.Rounded.Share,
                            contentDescription = null,
                            tint = Color.White,
                            modifier = Modifier.size(16.dp)
                        )
                    },
                    text = { Text("Share Article", color = Color.White, fontSize = 13.sp) },
                    onClick = {
                        showMenu = false
                        onShare()
                    }
                )

                DropdownMenuItem(
                    leadingIcon = {
                        Icon(
                            imageVector = Icons.Rounded.OpenInBrowser,
                            contentDescription = null,
                            tint = Color.White,
                            modifier = Modifier.size(16.dp)
                        )
                    },
                    text = { Text("Open in Browser", color = Color.White, fontSize = 13.sp) },
                    onClick = {
                        showMenu = false
                        onOpenInBrowser()
                    }
                )

                HorizontalDivider(color = Color.White.copy(alpha = 0.12f), modifier = Modifier.padding(vertical = 4.dp))

                // Text Size Trigger
                DropdownMenuItem(
                    leadingIcon = {
                        Icon(
                            imageVector = Icons.Rounded.TextFields,
                            contentDescription = null,
                            tint = ThemeColors.accentCyan,
                            modifier = Modifier.size(16.dp)
                        )
                    },
                    text = { Text("Text Size", color = Color.White, fontSize = 13.sp) },
                    onClick = { showSizeSubmenu = !showSizeSubmenu }
                )

                if (showSizeSubmenu) {
                    val sizes = listOf(
                        "Small" to 0.85,
                        "Default" to 1.0,
                        "Large" to 1.15,
                        "Extra Large" to 1.3
                    )
                    sizes.forEach { (label, mult) ->
                        DropdownMenuItem(
                            text = {
                                Row(
                                    modifier = Modifier.fillMaxWidth(),
                                    horizontalArrangement = Arrangement.SpaceBetween,
                                    verticalAlignment = Alignment.CenterVertically
                                ) {
                                    Text(label, color = Color.White.copy(alpha = 0.9f), fontSize = 12.sp)
                                    if (kotlin.math.abs(fontSizeMultiplier - mult) < 0.05) {
                                        Icon(
                                            imageVector = Icons.Rounded.Check,
                                            contentDescription = null,
                                            tint = ThemeColors.accentCyan,
                                            modifier = Modifier.size(14.dp)
                                        )
                                    }
                                }
                            },
                            onClick = {
                                onSelectFontSize(mult)
                                showMenu = false
                                showSizeSubmenu = false
                            }
                        )
                    }
                }

                if (article.isMediumItem) {
                    val mediumUser = extractMediumUsername(article)
                    if (mediumUser != null) {
                        HorizontalDivider(color = Color.White.copy(alpha = 0.12f), modifier = Modifier.padding(vertical = 4.dp))
                        DropdownMenuItem(
                            leadingIcon = {
                                Icon(
                                    imageVector = Icons.Rounded.PersonAdd,
                                    contentDescription = null,
                                    tint = ThemeColors.accentCyan,
                                    modifier = Modifier.size(16.dp)
                                )
                            },
                            text = { Text("Follow @$mediumUser", color = ThemeColors.accentCyan, fontSize = 13.sp) },
                            onClick = {
                                showMenu = false
                                onFollowMedium(mediumUser)
                            }
                        )
                    }
                }

                if (substackTarget != null) {
                    val pubLabel = article.publicationName ?: article.substackPublicationSlug ?: "Publication"
                    HorizontalDivider(color = Color.White.copy(alpha = 0.12f), modifier = Modifier.padding(vertical = 4.dp))
                    DropdownMenuItem(
                        leadingIcon = {
                            Icon(
                                imageVector = if (isSubstackSubscribed) Icons.Rounded.CheckCircle else Icons.Rounded.Add,
                                contentDescription = null,
                                tint = ThemeColors.accentCyan,
                                modifier = Modifier.size(16.dp)
                            )
                        },
                        text = {
                            Text(
                                text = if (isSubstackSubscribed) "Unsubscribe from $pubLabel" else "Subscribe to $pubLabel",
                                color = ThemeColors.accentCyan,
                                fontSize = 13.sp
                            )
                        },
                        onClick = {
                            showMenu = false
                            onSubscribeSubstack(substackTarget)
                        }
                    )
                }
            }
        }
    }
    }
    if (isLcarsBar) {
        LcarsSegmentedRule(
            palette = lpBar,
            height = 14.dp,
            label = "SUBSPACE // READER",
            rightEndCap = true,
            modifier = Modifier.fillMaxWidth()
        )
    }
    }
}

@Composable
private fun FloatingRecommendationsBar(
    recommendations: List<NewsArticle>,
    isExpanded: Boolean,
    onToggleExpand: () -> Unit,
    onSelectRecommendation: (NewsArticle) -> Unit,
    modifier: Modifier = Modifier
) {
    Box(
        modifier = modifier
            .fillMaxWidth()
            .shadow(16.dp, RoundedCornerShape(22.dp))
            .clip(RoundedCornerShape(22.dp))
            .background(Color(0xFF0D121E).copy(alpha = 0.92f))
            .border(1.dp, Color.White.copy(alpha = 0.15f), RoundedCornerShape(22.dp))
            .padding(vertical = 10.dp)
    ) {
        Column(modifier = Modifier.fillMaxWidth()) {
            Row(
                modifier = Modifier
                    .fillMaxWidth()
                    .clickable { onToggleExpand() }
                    .padding(horizontal = 16.dp, vertical = 2.dp),
                verticalAlignment = Alignment.CenterVertically,
                horizontalArrangement = Arrangement.SpaceBetween
            ) {
                Row(
                    verticalAlignment = Alignment.CenterVertically,
                    horizontalArrangement = Arrangement.spacedBy(6.dp)
                ) {
                    Icon(
                        imageVector = Icons.Rounded.AutoAwesome,
                        contentDescription = null,
                        tint = ThemeColors.accentCyan,
                        modifier = Modifier.size(14.dp)
                    )
                    Text(
                        text = "Related Stories",
                        color = Color.White,
                        fontSize = 12.sp,
                        fontWeight = FontWeight.Bold
                    )
                }

                Icon(
                    imageVector = if (isExpanded) Icons.Rounded.KeyboardArrowDown else Icons.Rounded.KeyboardArrowUp,
                    contentDescription = null,
                    tint = ThemeColors.textMuted,
                    modifier = Modifier.size(16.dp)
                )
            }

            AnimatedVisibility(visible = isExpanded) {
                Row(
                    modifier = Modifier
                        .fillMaxWidth()
                        .horizontalScroll(rememberScrollState())
                        .padding(horizontal = 16.dp, vertical = 8.dp),
                    horizontalArrangement = Arrangement.spacedBy(10.dp)
                ) {
                    recommendations.forEach { item ->
                        Box(
                            modifier = Modifier
                                .clip(CircleShape)
                                .background(Color.White.copy(alpha = 0.10f))
                                .border(1.dp, Color.White.copy(alpha = 0.15f), CircleShape)
                                .clickable { onSelectRecommendation(item) }
                                .padding(horizontal = 12.dp, vertical = 6.dp)
                        ) {
                            Row(
                                verticalAlignment = Alignment.CenterVertically,
                                horizontalArrangement = Arrangement.spacedBy(6.dp)
                            ) {
                                if (!item.publicationIconUrl.isNullOrBlank()) {
                                    DailyAsyncImage(
                                        url = item.publicationIconUrl,
                                        contentDescription = null,
                                        modifier = Modifier
                                            .size(14.dp)
                                            .clip(CircleShape),
                                        contentScale = ContentScale.Crop
                                    )
                                }
                                Text(
                                    text = item.title,
                                    color = Color.White,
                                    fontSize = 12.sp,
                                    fontWeight = FontWeight.Medium,
                                    maxLines = 1,
                                    overflow = TextOverflow.Ellipsis,
                                    modifier = Modifier.width(200.dp)
                                )
                            }
                        }
                    }
                }
            }
        }
    }
}

private fun generateReaderHtml(article: NewsArticle, isDark: Boolean, fontSizeMultiplier: Double): String {
    val skin = com.intellidream.daily.model.ActiveUiSkinCache.current
    val textColor: String
    val linkColor: String
    val metaColor: String
    val bodyBackground: String
    val headingAccent: String
    if (skin.isLcars) {
        val p = com.intellidream.daily.designsystem.LcarsPalette.forSkin(skin)
        textColor = if (skin == com.intellidream.daily.model.AppUiSkin.LcarsPicard) "#E6F2FF" else "#EFE6D8"
        linkColor = "#${p.accentInfoHex}"
        metaColor = "#${p.textMutedHex}"
        bodyBackground = "#000000"
        headingAccent = "#${p.primaryHex}"
    } else {
        textColor = if (isDark) "#E0E0E0" else "#1A1A1A"
        linkColor = if (isDark) "#66B2FF" else "#0066CC"
        metaColor = if (isDark) "#A0A0A0" else "#666666"
        bodyBackground = if (isDark) "#1A1423" else "#EDE5D9"
        headingAccent = textColor
    }
    val baseFontSize = (18.0 * fontSizeMultiplier).toInt()

    val featuredImageHtml = if (!article.imageUrl.isNullOrBlank()) {
        "<img class='featured-image' src='${article.imageUrl}' alt='Featured Image' />"
    } else ""

    val formatter = SimpleDateFormat("MMM d, yyyy · h:mm a", Locale.getDefault())
    val dateStr = formatter.format(Date(article.publishDate))

    val authorHtml = if (!article.author.isNullOrBlank()) " &bull; <span>By ${article.author}</span>" else ""
    val metaHtml = "<div class='meta'><span>Published: $dateStr</span>$authorHtml</div>"

    val rawBody = article.content?.trim() ?: ""
    val contentBody = when {
        rawBody.isNotBlank() -> rawBody
        !article.description.isNullOrBlank() -> """
            <div class='paywall-card'>
                <div class='paywall-icon'>📰</div>
                <h3>Preview from ${article.publicationName ?: "Publisher"}</h3>
                <p>${article.description}</p>
                <a href='${article.link}' class='open-browser-btn'>Open on ${article.publicationName ?: "Publisher"}</a>
            </div>
        """.trimIndent()
        else -> """
            <div class='paywall-card'>
                <div class='paywall-icon'>📰</div>
                <h3>Full Story on ${article.publicationName ?: "Publisher"}</h3>
                <p>This article can be read directly on the publisher's website.</p>
                <a href='${article.link}' class='open-browser-btn'>Read on ${article.publicationName ?: "Publisher"}</a>
            </div>
        """.trimIndent()
    }

    return """
    <!DOCTYPE html>
    <html>
    <head>
        <meta charset='utf-8'/>
        <meta name='viewport' content='width=device-width, initial-scale=1.0, maximum-scale=3.0, user-scalable=yes'/>
        <style>
            * { box-sizing: border-box; }
            html, body { min-height: 100%; background: transparent; }
            body {
                font-family: -apple-system, BlinkMacSystemFont, 'Segoe UI', Roboto, Helvetica, Arial, sans-serif;
                background: $bodyBackground;
                color: $textColor;
                line-height: 1.65;
                margin: 0;
                padding: 0;
                font-size: ${baseFontSize}px;
                -webkit-text-size-adjust: 100%;
            }
            .article-wrap {
                max-width: 800px;
                margin: 0 auto;
                padding: 24px 20px 80px 20px;
            }
            h1.title {
                font-size: ${(baseFontSize * 1.6).toInt()}px;
                font-weight: 800;
                line-height: 1.25;
                margin: 0 0 12px 0;
                letter-spacing: -0.5px;
                color: $headingAccent;
            }
            h2, h3, h4 {
                margin-top: 32px;
                margin-bottom: 16px;
                font-weight: 700;
                line-height: 1.3;
            }
            .meta {
                font-size: 13px;
                color: $metaColor;
                margin-bottom: 24px;
                border-bottom: 1px solid ${if (isDark) "rgba(255,255,255,0.12)" else "rgba(0,0,0,0.12)"};
                padding-bottom: 14px;
            }
            .featured-image {
                width: 100%;
                max-height: 420px;
                object-fit: cover;
                border-radius: 14px;
                margin: 12px 0 28px 0;
                box-shadow: 0 8px 24px rgba(0,0,0,0.25);
            }
            p { margin-bottom: 20px; }
            a { color: $linkColor; text-decoration: none; font-weight: 500; }
            a:hover { text-decoration: underline; }
            img { max-width: 100%; height: auto; border-radius: 10px; margin: 24px 0; display: block; }
            figure { margin: 20px 0; }
            figcaption { font-size: 12px; color: $metaColor; text-align: center; margin-top: 6px; }
            blockquote {
                margin: 24px 0;
                padding: 12px 20px;
                border-left: 4px solid $linkColor;
                background: ${if (isDark) "rgba(255,255,255,0.04)" else "rgba(0,0,0,0.04)"};
                border-radius: 0 8px 8px 0;
                font-style: italic;
            }
            ul, ol { margin: 16px 0 24px 20px; padding-left: 10px; }
            li { margin-bottom: 8px; }
            code {
                font-family: monospace;
                font-size: 0.9em;
                background: ${if (isDark) "rgba(255,255,255,0.08)" else "rgba(0,0,0,0.06)"};
                padding: 2px 6px;
                border-radius: 4px;
            }
            pre {
                background: ${if (isDark) "#120D1A" else "#E2D8C7"};
                padding: 14px;
                border-radius: 10px;
                overflow-x: auto;
            }
            table {
                width: 100%;
                max-width: 100%;
                border-collapse: collapse;
                margin: 24px 0;
                font-size: 0.9em;
            }
            th, td {
                padding: 10px 14px;
                border: 1px solid ${if (isDark) "rgba(255,255,255,0.12)" else "rgba(0,0,0,0.12)"};
                text-align: left;
            }
            th {
                background: ${if (isDark) "rgba(255,255,255,0.06)" else "rgba(0,0,0,0.04)"};
                font-weight: 600;
            }
            iframe, video {
                max-width: 100%;
                width: 100%;
                border-radius: 12px;
                margin: 24px 0;
                display: block;
                border: none;
            }
            hr {
                border: none;
                border-top: 1px solid ${if (isDark) "rgba(255,255,255,0.12)" else "rgba(0,0,0,0.12)"};
                margin: 32px 0;
            }
            .paywall-card {
                background: ${if (isDark) "rgba(255,255,255,0.04)" else "rgba(0,0,0,0.03)"};
                border: 1px solid ${if (isDark) "rgba(255,255,255,0.12)" else "rgba(0,0,0,0.12)"};
                border-radius: 16px;
                padding: 24px;
                text-align: center;
                margin: 32px 0;
            }
            .paywall-icon {
                font-size: 32px;
                margin-bottom: 12px;
            }
            .open-browser-btn {
                display: inline-block;
                margin-top: 16px;
                padding: 10px 20px;
                background: ${if (isDark) "rgba(102, 178, 255, 0.15)" else "rgba(0, 102, 204, 0.1)"};
                color: $linkColor !important;
                border: 1px solid ${if (isDark) "rgba(102, 178, 255, 0.3)" else "rgba(0, 102, 204, 0.3)"};
                border-radius: 20px;
                font-weight: 600;
                font-size: 14px;
            }
            /* Substack Clean Editorial Typography & Pencraft Noise Suppression */
            .substack-subtitle {
                font-size: ${(baseFontSize * 1.15).toInt()}px;
                line-height: 1.45;
                color: $metaColor;
                font-weight: 400;
                margin: -6px 0 22px 0;
            }
            .image-link-expand, button.restack-image, button.view-image,
            .subscription-widget-wrap, .subscription-widget-wrap-editor,
            .subscribe-widget, .post-ufi, .post-footer, .like-button-container {
                display: none !important;
            }
            .captioned-image-container {
                margin: 24px 0;
            }
            .captioned-image-container figure {
                margin: 0;
            }
            .captioned-image-container img, a.image-link img {
                width: 100%;
                height: auto;
                border-radius: 12px;
                margin: 0 auto;
            }
            .image-caption {
                font-size: 13px;
                color: $metaColor;
                text-align: center;
                margin-top: 8px;
                line-height: 1.4;
            }
            .pullquote {
                font-size: ${(baseFontSize * 1.22).toInt()}px;
                font-weight: 600;
                line-height: 1.45;
                margin: 28px 0;
                padding: 14px 20px;
                border-left: 4px solid $linkColor;
                background: ${if (isDark) "rgba(255,255,255,0.04)" else "rgba(0,0,0,0.04)"};
                border-radius: 0 10px 10px 0;
            }
            .callout-block {
                margin: 24px 0;
                padding: 16px 18px;
                border-radius: 12px;
                background: ${if (isDark) "rgba(255,255,255,0.06)" else "rgba(0,0,0,0.05)"};
                border: 1px solid ${if (isDark) "rgba(255,255,255,0.12)" else "rgba(0,0,0,0.10)"};
            }
            .embedded-post-wrap, .digest-post-embed {
                margin: 22px 0;
                padding: 14px 16px;
                border-radius: 12px;
                border: 1px solid ${if (isDark) "rgba(255,255,255,0.14)" else "rgba(0,0,0,0.12)"};
                background: ${if (isDark) "rgba(255,255,255,0.04)" else "rgba(0,0,0,0.03)"};
            }
            .button-wrapper {
                text-align: center;
                margin: 22px 0;
            }
            .button-wrapper a.button {
                display: inline-block;
                padding: 10px 22px;
                border-radius: 999px;
                background: ${if (isDark) "rgba(102, 178, 255, 0.16)" else "rgba(0, 102, 204, 0.10)"};
                border: 1px solid ${if (isDark) "rgba(102, 178, 255, 0.35)" else "rgba(0, 102, 204, 0.30)"};
                color: $linkColor !important;
                font-weight: 600;
                font-size: 14px;
                text-decoration: none;
            }
            a.footnote-anchor {
                font-size: 0.78em;
                vertical-align: super;
                line-height: 0;
                padding: 0 2px;
            }
            .footnote {
                font-size: 0.88em;
                color: $metaColor;
                border-top: 1px solid ${if (isDark) "rgba(255,255,255,0.10)" else "rgba(0,0,0,0.10)"};
                padding-top: 12px;
                margin-top: 18px;
            }
        </style>
    </head>
    <body>
        <div class='article-wrap'>
            <h1 class='title'>${article.title}</h1>
            $metaHtml
            $featuredImageHtml
            <div class='content-body'>
                $contentBody
            </div>
        </div>
    </body>
    </html>
    """.trimIndent()
}
