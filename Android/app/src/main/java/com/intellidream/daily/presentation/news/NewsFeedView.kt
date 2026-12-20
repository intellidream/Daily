package com.intellidream.daily.presentation.news

import androidx.compose.animation.AnimatedVisibility
import androidx.compose.animation.Crossfade
import androidx.compose.animation.fadeIn
import androidx.compose.animation.fadeOut
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.BoxWithConstraints
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.BasicTextField
import androidx.compose.foundation.text.KeyboardActions
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.ui.graphics.SolidColor
import androidx.compose.ui.text.TextStyle
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.automirrored.rounded.ArrowBack
import androidx.compose.material.icons.automirrored.rounded.KeyboardArrowLeft
import androidx.compose.material.icons.rounded.BookmarkRemove
import androidx.compose.material.icons.rounded.Check
import androidx.compose.material.icons.rounded.Clear
import androidx.compose.material.icons.rounded.Code
import androidx.compose.material.icons.rounded.FilterList
import androidx.compose.material.icons.rounded.FormatListBulleted
import androidx.compose.material.icons.rounded.KeyboardArrowDown
import androidx.compose.material.icons.rounded.Memory
import androidx.compose.material.icons.rounded.Newspaper
import androidx.compose.material.icons.rounded.Palette
import androidx.compose.material.icons.rounded.Public
import androidx.compose.material.icons.rounded.Refresh
import androidx.compose.material.icons.rounded.RocketLaunch
import androidx.compose.material.icons.rounded.RssFeed
import androidx.compose.material.icons.rounded.Search
import androidx.compose.material.icons.rounded.StarBorder
import androidx.compose.material.icons.rounded.TrendingUp
import androidx.compose.material.icons.rounded.Tune
import androidx.compose.material.icons.rounded.Balance
import androidx.compose.material.icons.rounded.VisibilityOff
import androidx.compose.material3.DropdownMenu
import androidx.compose.material3.DropdownMenuItem
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.Text
import androidx.compose.foundation.lazy.rememberLazyListState
import com.intellidream.daily.designsystem.DailyLiquidLoadingIndicator
import androidx.compose.material3.pulltorefresh.PullToRefreshBox
import androidx.compose.material3.pulltorefresh.PullToRefreshDefaults
import androidx.compose.material3.pulltorefresh.rememberPullToRefreshState
import androidx.compose.ui.focus.onFocusChanged
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.setValue
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.hapticfeedback.HapticFeedbackType
import androidx.compose.ui.platform.LocalFocusManager
import androidx.compose.ui.platform.LocalHapticFeedback
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.input.ImeAction
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import com.intellidream.daily.database.NewsRepository
import com.intellidream.daily.designsystem.DailyAsyncImage
import com.intellidream.daily.designsystem.GlassCard
import com.intellidream.daily.designsystem.LcarsFontFamily
import com.intellidream.daily.designsystem.LcarsSegmentedRule
import com.intellidream.daily.designsystem.LcarsSoundEngine
import com.intellidream.daily.designsystem.LocalDailySkin
import com.intellidream.daily.designsystem.LocalLcarsPalette
import com.intellidream.daily.designsystem.ThemeColors
import com.intellidream.daily.model.AppSettings
import com.intellidream.daily.model.FeedCategory
import com.intellidream.daily.model.FeedSource
import com.intellidream.daily.model.MediaDietSnapshot
import com.intellidream.daily.model.MediaOutletProfile
import com.intellidream.daily.model.NewsArticle
import com.intellidream.daily.model.StoryCluster
import kotlinx.coroutines.launch

enum class NewsSubTab(val displayName: String, val compactName: String) {
    Live("Live Feed", "Live"),
    Perspectives("Orbit Lens", "Lens"),
    ReadLater("Read Later", "Saved"),
    Favorites("Favorites", "Favorites")
}

private enum class PerspectivesLens(val label: String) {
    MultiSource("Multi-Source"),
    Blindspots("Blindspots")
}

fun categoryIcon(category: FeedCategory): androidx.compose.ui.graphics.vector.ImageVector = when (category) {
    FeedCategory.All -> Icons.Rounded.Newspaper
    FeedCategory.Local -> Icons.Rounded.Public
    FeedCategory.Markets -> Icons.Rounded.TrendingUp
    FeedCategory.World -> Icons.Rounded.Public
    FeedCategory.Tech -> Icons.Rounded.Memory
    FeedCategory.Coding -> Icons.Rounded.Code
    FeedCategory.Space -> Icons.Rounded.RocketLaunch
    FeedCategory.Other -> Icons.Rounded.RssFeed
}

@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun NewsFeedView(
    repository: NewsRepository,
    settings: AppSettings,
    onNavigateBack: () -> Unit,
    onOpenInPrism: ((String, String?) -> Unit)? = null,
    horizontalPadding: androidx.compose.ui.unit.Dp = 20.dp
) {
    val feeds by repository.feeds.collectAsStateWithLifecycle()
    val selectedFeed by repository.selectedFeed.collectAsStateWithLifecycle()
    val selectedCategory by repository.selectedCategory.collectAsStateWithLifecycle()
    val liveArticles by repository.articles.collectAsStateWithLifecycle()
    val readLaterArticles by repository.readLaterArticles.collectAsStateWithLifecycle()
    val favoriteArticles by repository.favoriteArticles.collectAsStateWithLifecycle()
    val storyClusters by repository.storyClusters.collectAsStateWithLifecycle()
    val blindspotClusters by repository.blindspotClusters.collectAsStateWithLifecycle()
    val clusterByLink by repository.clusterByLink.collectAsStateWithLifecycle()
    val mediaDietSnapshot by repository.mediaDietSnapshot.collectAsStateWithLifecycle()
    val isLoading by repository.isLoading.collectAsStateWithLifecycle()

    val readLaterLinks = remember(readLaterArticles) {
        readLaterArticles.mapTo(HashSet(readLaterArticles.size)) { it.link }
    }
    val favoriteLinks = remember(favoriteArticles) {
        favoriteArticles.mapTo(HashSet(favoriteArticles.size)) { it.link }
    }

    var activeSubTab by remember { mutableStateOf(NewsSubTab.Live) }
    var perspectivesLens by remember { mutableStateOf(PerspectivesLens.MultiSource) }
    var searchQuery by remember { mutableStateOf("") }
    var isSearchExpanded by remember { mutableStateOf(false) }
    var selectedArticleForReader by remember { mutableStateOf<NewsArticle?>(null) }
    var selectedClusterForSheet by remember { mutableStateOf<StoryCluster?>(null) }
    var selectedProfileForSheet by remember { mutableStateOf<MediaOutletProfile?>(null) }
    var showMediaDietSheet by remember { mutableStateOf(false) }
    var showManageFeedsSheet by remember { mutableStateOf(false) }

    val scope = rememberCoroutineScope()
    val haptic = LocalHapticFeedback.current
    val focusManager = LocalFocusManager.current
    val liveListState = rememberLazyListState()
    val perspectivesListState = rememberLazyListState()
    val readLaterListState = rememberLazyListState()
    val favoritesListState = rememberLazyListState()

    val currentListState = when (activeSubTab) {
        NewsSubTab.Live -> liveListState
        NewsSubTab.Perspectives -> perspectivesListState
        NewsSubTab.ReadLater -> readLaterListState
        NewsSubTab.Favorites -> favoritesListState
    }

    LaunchedEffect(activeSubTab) {
        if (repository.currentUserId != "guest") {
            repository.syncWithSupabase(repository.currentUserId, force = false)
        }
    }

    val currentArticles = remember(activeSubTab, liveArticles, readLaterArticles, favoriteArticles) {
        when (activeSubTab) {
            NewsSubTab.Live, NewsSubTab.Perspectives -> liveArticles
            NewsSubTab.ReadLater -> readLaterArticles
            NewsSubTab.Favorites -> favoriteArticles
        }
    }

    val displayedClusters = remember(storyClusters, blindspotClusters, perspectivesLens, searchQuery) {
        val base = if (perspectivesLens == PerspectivesLens.Blindspots) {
            blindspotClusters
        } else {
            val multi = storyClusters.filter { it.hasMultipleSources }
            if (multi.isNotEmpty()) multi else storyClusters.take(15)
        }
        val q = searchQuery.trim().lowercase()
        if (q.isBlank()) base else base.filter {
            it.leadArticle.title.lowercase().contains(q) ||
                it.anchorEntities.any { e -> e.lowercase().contains(q) }
        }
    }

    val filteredArticles = remember(activeSubTab, currentArticles, searchQuery) {
        val query = searchQuery.trim().lowercase()
        val list = if (query.isBlank()) currentArticles
        else {
            currentArticles.filter {
                it.title.lowercase().contains(query) ||
                        (it.description?.lowercase()?.contains(query) == true) ||
                        (it.author?.lowercase()?.contains(query) == true)
            }
        }
        list.distinctBy { it.link.ifBlank { it.id } }
    }

    var isRefreshing by remember { mutableStateOf(false) }
    val pullRefreshState = rememberPullToRefreshState()

    LaunchedEffect(Unit) {
        repository.refreshIfStale()
        if (repository.currentUserId != "guest") {
            repository.syncWithSupabase(repository.currentUserId, force = false)
        }
    }

    LaunchedEffect(settings.newsSubstackUsername) {
        val handle = settings.newsSubstackUsername
        val hasSubstackFeeds = feeds.any {
            it.url.contains("substack.com", ignoreCase = true) ||
            it.iconUrl.contains("substack", ignoreCase = true)
        }
        if (!hasSubstackFeeds && (!handle.isNullOrBlank() || repository.syncHandler?.hasAuthenticatedSubstackSession() == true)) {
            repository.syncSubstackSubscriptions(handle)
        }
    }

    val isLcars = LocalDailySkin.current.isLcars
    val p = LocalLcarsPalette.current

    Box(
        modifier = Modifier
            .fillMaxSize()
            .then(if (isLcars) Modifier.background(Color.Black) else Modifier)
    ) {
        Column(
            modifier = Modifier
                .fillMaxSize()
                .padding(horizontal = horizontalPadding, vertical = 8.dp)
        ) {
            // Pinned Top Glass Header Bar
            NewsHeaderBar(
                searchQuery = searchQuery,
                isSearchExpanded = isSearchExpanded,
                selectedCategory = selectedCategory,
                mediaDietSnapshot = mediaDietSnapshot,
                onSearchQueryChange = { searchQuery = it },
                onSearchExpandedChange = { isSearchExpanded = it },
                onNavigateBack = onNavigateBack,
                onSelectCategory = { cat ->
                    scope.launch {
                        haptic.performHapticFeedback(HapticFeedbackType.LongPress)
                        repository.selectCategory(cat)
                    }
                },
                onOpenMediaDiet = { showMediaDietSheet = true },
                onOpenManageFeeds = { showManageFeedsSheet = true }
            )

            Spacer(modifier = Modifier.height(14.dp))

            // Sub-Tab Switcher (Live / Perspectives / Saved / Favorites)
            SubTabSwitcher(
                activeSubTab = activeSubTab,
                perspectivesCount = storyClusters.count { it.hasMultipleSources },
                readLaterCount = readLaterArticles.size,
                favoritesCount = favoriteArticles.size,
                onSelectSubTab = { tab ->
                    haptic.performHapticFeedback(HapticFeedbackType.LongPress)
                    activeSubTab = tab
                }
            )

            Spacer(modifier = Modifier.height(14.dp))

            // Source Picker Row (Live) or Lens Filter Row (Perspectives)
            if (activeSubTab == NewsSubTab.Live) {
                FeedPickerRow(
                    selectedFeed = selectedFeed,
                    feeds = feeds,
                    storiesCount = filteredArticles.size,
                    mediumUsername = settings.newsMediumUsername,
                    mediumReadingListUrl = settings.newsMediumReadingListUrl,
                    substackUsername = settings.newsSubstackUsername,
                    repository = repository,
                    onSelectFeed = { feed ->
                        scope.launch {
                            haptic.performHapticFeedback(HapticFeedbackType.LongPress)
                            repository.selectFeed(feed)
                        }
                    }
                )
                Spacer(modifier = Modifier.height(12.dp))
            } else if (activeSubTab == NewsSubTab.Perspectives) {
                Row(
                    modifier = Modifier.fillMaxWidth(),
                    verticalAlignment = Alignment.CenterVertically,
                    horizontalArrangement = Arrangement.SpaceBetween
                ) {
                    Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                        PerspectivesLens.entries.forEach { lens ->
                            val selected = perspectivesLens == lens
                            val accent = if (lens == PerspectivesLens.Blindspots) PerspectivesPalette.blindspotAmber else ThemeColors.accentCyan
                            Row(
                                modifier = Modifier
                                    .clip(CircleShape)
                                    .background(if (selected) accent.copy(alpha = 0.20f) else Color.White.copy(alpha = 0.06f))
                                    .border(1.dp, if (selected) accent else Color.White.copy(alpha = 0.12f), CircleShape)
                                    .clickable {
                                        haptic.performHapticFeedback(HapticFeedbackType.LongPress)
                                        perspectivesLens = lens
                                    }
                                    .padding(horizontal = 12.dp, vertical = 6.dp),
                                verticalAlignment = Alignment.CenterVertically,
                                horizontalArrangement = Arrangement.spacedBy(5.dp)
                            ) {
                                Icon(
                                    imageVector = if (lens == PerspectivesLens.Blindspots) Icons.Rounded.VisibilityOff else Icons.Rounded.Balance,
                                    contentDescription = null,
                                    tint = if (selected) accent else ThemeColors.textMuted,
                                    modifier = Modifier.size(13.dp)
                                )
                                Text(
                                    text = if (lens == PerspectivesLens.Blindspots && blindspotClusters.isNotEmpty()) {
                                        "Blindspots (${blindspotClusters.size})"
                                    } else lens.label,
                                    color = if (selected) Color.White else ThemeColors.textMuted,
                                    fontSize = 12.sp,
                                    fontWeight = FontWeight.SemiBold,
                                    maxLines = 1,
                                    softWrap = false
                                )
                            }
                        }
                    }

                    Text(
                        text = "${displayedClusters.size} clusters",
                        color = ThemeColors.textMuted,
                        fontSize = 11.sp,
                        fontWeight = FontWeight.Medium,
                        maxLines = 1,
                        softWrap = false
                    )
                }
                Spacer(modifier = Modifier.height(12.dp))
            }

            // Article List with Pull to Refresh
            PullToRefreshBox(
                isRefreshing = isRefreshing,
                onRefresh = {
                    haptic.performHapticFeedback(HapticFeedbackType.LongPress)
                    isRefreshing = true
                    scope.launch {
                        try {
                            if (activeSubTab == NewsSubTab.Live || activeSubTab == NewsSubTab.Perspectives) {
                                if (selectedCategory == FeedCategory.All) {
                                    repository.loadAllNews(forceRefresh = true)
                                } else {
                                    repository.loadFeed(selectedFeed, forceRefresh = true)
                                }
                            }
                            if (repository.currentUserId != "guest") {
                                repository.syncWithSupabase(repository.currentUserId, force = true)
                            }
                        } finally {
                            isRefreshing = false
                        }
                    }
                },
                state = pullRefreshState,
                indicator = {
                    PullToRefreshDefaults.Indicator(
                        state = pullRefreshState,
                        isRefreshing = isRefreshing,
                        modifier = Modifier.align(Alignment.TopCenter),
                        containerColor = ThemeColors.panelElevated,
                        color = ThemeColors.accentCyan
                    )
                },
                modifier = Modifier
                    .weight(1f)
                    .fillMaxWidth()
            ) {
                if (isLoading && filteredArticles.isEmpty()) {
                    Box(
                        modifier = Modifier.fillMaxSize(),
                        contentAlignment = Alignment.Center
                    ) {
                        DailyLiquidLoadingIndicator(
                            color = ThemeColors.accentCyan,
                            size = 48.dp,
                            label = "Fetching latest briefings from sources..."
                        )
                    }
                } else if (activeSubTab == NewsSubTab.Perspectives) {
                    if (displayedClusters.isEmpty()) {
                        Box(
                            modifier = Modifier.fillMaxSize(),
                            contentAlignment = Alignment.Center
                        ) {
                            EmptyNewsState(
                                subTab = activeSubTab,
                                onRefresh = {
                                    scope.launch { repository.loadAllNews(forceRefresh = true) }
                                }
                            )
                        }
                    } else {
                        LazyColumn(
                            state = perspectivesListState,
                            modifier = Modifier.fillMaxSize(),
                            verticalArrangement = Arrangement.spacedBy(14.dp),
                            contentPadding = PaddingValues(bottom = 90.dp)
                        ) {
                            items(
                                items = displayedClusters,
                                key = { cluster -> cluster.id },
                                contentType = { "story_cluster" }
                            ) { cluster ->
                                StoryClusterCard(
                                    cluster = cluster,
                                    onOpenArticle = { selectedArticleForReader = cluster.leadArticle },
                                    onOpenPerspectives = { selectedClusterForSheet = cluster },
                                    onInspectProfile = { selectedProfileForSheet = it }
                                )
                            }
                        }
                    }
                } else if (filteredArticles.isEmpty()) {
                    Box(
                        modifier = Modifier.fillMaxSize(),
                        contentAlignment = Alignment.Center
                    ) {
                        EmptyNewsState(
                            subTab = activeSubTab,
                            onRefresh = {
                                scope.launch {
                                    repository.loadFeed(selectedFeed, forceRefresh = true)
                                }
                            }
                        )
                    }
                } else {
                    LazyColumn(
                        state = currentListState,
                        modifier = Modifier.fillMaxSize(),
                        verticalArrangement = Arrangement.spacedBy(14.dp),
                        contentPadding = PaddingValues(bottom = 90.dp)
                    ) {
                        items(
                            items = filteredArticles,
                            key = { article -> "${article.link}_${article.id}" },
                            contentType = { "news_article" }
                        ) { article ->
                            NewsArticleCard(
                                article = article,
                                isReadLater = article.link in readLaterLinks,
                                isFavorite = article.link in favoriteLinks,
                                isMediumSubscribed = if (article.isMediumItem) {
                                    val u = article.mediumUsername ?: article.author?.removePrefix("@") ?: ""
                                    repository.isSubscribedToMediumAuthor(u)
                                } else false,
                                isSubstackSubscribed = if (article.isSubstackItem) {
                                    repository.isSubscribedToSubstack(article)
                                } else false,
                                storyCluster = clusterByLink[article.link],
                                onTap = { selectedArticleForReader = article },
                                onToggleReadLater = {
                                    scope.launch { repository.toggleReadLater(article) }
                                },
                                onToggleFavorite = {
                                    scope.launch { repository.toggleFavorite(article) }
                                },
                                onFollowMediumAuthor = { user ->
                                    scope.launch {
                                        if (repository.isSubscribedToMediumAuthor(user)) {
                                            repository.unsubscribeFromMediumAuthor(user)
                                        } else {
                                            repository.subscribeToMediumAuthor(user, article.author)
                                        }
                                    }
                                },
                                onSubscribeSubstackPublication = { target ->
                                    scope.launch {
                                        if (repository.isSubscribedToSubstack(target)) {
                                            repository.unsubscribeFromSubstackPublication(target)
                                        } else {
                                            repository.subscribeToSubstackPublication(
                                                slugOrFeedUrl = target,
                                                publicationName = article.publicationName,
                                                iconUrl = article.publicationIconUrl
                                            )
                                        }
                                    }
                                },
                                onOpenPerspectives = { cluster -> selectedClusterForSheet = cluster },
                                onInspectSource = { profile -> selectedProfileForSheet = profile }
                            )
                        }
                    }
                }
            }
        }
    }

    // Distraction-free Article Reader Modal
    selectedArticleForReader?.let { article ->
        NewsReaderSheet(
            article = article,
            candidatePool = filteredArticles,
            repository = repository,
            geminiApiKey = settings.geminiApiKey,
            isDark = settings.theme != com.intellidream.daily.model.AppTheme.Light,
            onOpenInPrism = onOpenInPrism,
            onDismiss = { selectedArticleForReader = null }
        )
    }

    // Perspectives Comparison Sheet
    selectedClusterForSheet?.let { cluster ->
        PerspectivesComparisonSheet(
            initialCluster = cluster,
            repository = repository,
            geminiApiKey = settings.geminiApiKey,
            onSelectArticle = { art -> selectedArticleForReader = art },
            onInspectProfile = { prof -> selectedProfileForSheet = prof },
            onDismiss = { selectedClusterForSheet = null }
        )
    }

    // Source Transparency Sheet
    selectedProfileForSheet?.let { profile ->
        SourceTransparencySheet(
            profile = profile,
            onDismiss = { selectedProfileForSheet = null }
        )
    }

    // Personal Media Diet Sheet
    if (showMediaDietSheet) {
        MediaDietSheet(
            snapshot = mediaDietSnapshot,
            onDismiss = { showMediaDietSheet = false }
        )
    }

    // Feeds Management Sheet
    if (showManageFeedsSheet) {
        NewsFeedsManagementSheet(
            repository = repository,
            substackUsername = settings.newsSubstackUsername,
            onDismiss = { showManageFeedsSheet = false }
        )
    }
}

// MARK: - Header Bar with Search and Category Dropdown
@Composable
private fun NewsHeaderBar(
    searchQuery: String,
    isSearchExpanded: Boolean,
    selectedCategory: FeedCategory,
    mediaDietSnapshot: MediaDietSnapshot,
    onSearchQueryChange: (String) -> Unit,
    onSearchExpandedChange: (Boolean) -> Unit,
    onNavigateBack: () -> Unit,
    onSelectCategory: (FeedCategory) -> Unit,
    onOpenMediaDiet: () -> Unit,
    onOpenManageFeeds: () -> Unit
) {
    var showCategoryMenu by remember { mutableStateOf(false) }
    val focusManager = LocalFocusManager.current
    val isLcars = LocalDailySkin.current.isLcars
    val p = LocalLcarsPalette.current

    Column(
        modifier = Modifier.fillMaxWidth(),
        verticalArrangement = Arrangement.spacedBy(if (isLcars) 6.dp else 0.dp)
    ) {
        Row(
            modifier = Modifier.fillMaxWidth(),
            verticalAlignment = Alignment.CenterVertically,
            horizontalArrangement = Arrangement.spacedBy(if (isLcars) 6.dp else 8.dp)
        ) {
            // Back Button
            if (isLcars) {
                val backShape = remember {
                    RoundedCornerShape(topStart = 16.dp, bottomStart = 16.dp, topEnd = 3.dp, bottomEnd = 3.dp)
                }
                Row(
                    modifier = Modifier
                        .height(32.dp)
                        .clip(backShape)
                        .background(p.primary)
                        .clickable {
                            LcarsSoundEngine.play(LcarsSoundEngine.SoundEffect.BACK)
                            if (isSearchExpanded) {
                                onSearchExpandedChange(false)
                                onSearchQueryChange("")
                                focusManager.clearFocus()
                            } else {
                                onNavigateBack()
                            }
                        }
                        .padding(horizontal = 11.dp),
                    verticalAlignment = Alignment.CenterVertically,
                    horizontalArrangement = Arrangement.spacedBy(3.dp)
                ) {
                    Icon(
                        imageVector = Icons.AutoMirrored.Rounded.KeyboardArrowLeft,
                        contentDescription = "Back",
                        tint = p.textOnPill,
                        modifier = Modifier.size(16.dp)
                    )
                    Text(
                        text = "BACK",
                        color = p.textOnPill,
                        fontFamily = LcarsFontFamily,
                        fontSize = 11.5.sp,
                        fontWeight = FontWeight.Bold
                    )
                }
            } else {
                Box(
                    modifier = Modifier
                        .size(36.dp)
                        .clip(CircleShape)
                        .background(Color.White.copy(alpha = 0.08f))
                        .border(1.dp, Color.White.copy(alpha = 0.12f), CircleShape)
                        .clickable {
                            if (isSearchExpanded) {
                                onSearchExpandedChange(false)
                                onSearchQueryChange("")
                                focusManager.clearFocus()
                            } else {
                                onNavigateBack()
                            }
                        },
                    contentAlignment = Alignment.Center
                ) {
                    Icon(
                        imageVector = Icons.AutoMirrored.Rounded.KeyboardArrowLeft,
                        contentDescription = "Back",
                        tint = Color.White,
                        modifier = Modifier.size(18.dp)
                    )
                }
            }

            // Expanding Search Field
            val searchShape = if (isLcars) RoundedCornerShape(6.dp) else CircleShape
            Box(
                modifier = Modifier
                    .weight(1f)
                    .height(if (isLcars) 32.dp else 36.dp)
                    .clip(searchShape)
                    .background(if (isLcars) p.surfaceElevated else Color.White.copy(alpha = 0.06f))
                    .border(
                        width = 1.dp,
                        color = if (isLcars) {
                            if (isSearchExpanded) p.primary else p.secondary.copy(alpha = 0.4f)
                        } else {
                            if (isSearchExpanded) ThemeColors.accentCyan else Color.White.copy(alpha = 0.10f)
                        },
                        shape = searchShape
                    )
                    .padding(horizontal = 10.dp),
                contentAlignment = Alignment.CenterStart
            ) {
                Row(
                    verticalAlignment = Alignment.CenterVertically,
                    horizontalArrangement = Arrangement.spacedBy(8.dp),
                    modifier = Modifier.fillMaxWidth()
                ) {
                    Icon(
                        imageVector = Icons.Rounded.Search,
                        contentDescription = null,
                        tint = if (isLcars) p.primary else (if (isSearchExpanded) ThemeColors.accentCyan else ThemeColors.textMuted),
                        modifier = Modifier.size(15.dp)
                    )

                    BasicTextField(
                        value = searchQuery,
                        onValueChange = {
                            onSearchQueryChange(it)
                            onSearchExpandedChange(true)
                        },
                        singleLine = true,
                        textStyle = TextStyle(
                            color = if (isLcars) p.textPrimary else Color.White,
                            fontFamily = if (isLcars) LcarsFontFamily else null,
                            fontSize = 13.sp,
                            fontWeight = FontWeight.Normal
                        ),
                        keyboardOptions = KeyboardOptions(imeAction = ImeAction.Search),
                        cursorBrush = SolidColor(if (isLcars) p.primary else ThemeColors.accentCyan),
                        modifier = Modifier
                            .weight(1f)
                            .onFocusChanged { focusState ->
                                if (focusState.isFocused) {
                                    onSearchExpandedChange(true)
                                }
                            },
                        decorationBox = { innerTextField ->
                            if (searchQuery.isEmpty()) {
                                Text(
                                    text = if (isLcars) "SEARCH SUBSPACE..." else "Search articles...",
                                    fontFamily = if (isLcars) LcarsFontFamily else null,
                                    color = if (isLcars) p.textMuted else ThemeColors.textMuted,
                                    fontSize = 13.sp
                                )
                            }
                            innerTextField()
                        }
                    )

                    if (searchQuery.isNotEmpty()) {
                        Box(
                            modifier = Modifier
                                .size(20.dp)
                                .clip(CircleShape)
                                .clickable {
                                    if (isLcars) LcarsSoundEngine.play(LcarsSoundEngine.SoundEffect.TAP)
                                    onSearchQueryChange("")
                                },
                            contentAlignment = Alignment.Center
                        ) {
                            Icon(
                                imageVector = Icons.Rounded.Clear,
                                contentDescription = "Clear",
                                tint = if (isLcars) p.textMuted else ThemeColors.textMuted,
                                modifier = Modifier.size(14.dp)
                            )
                        }
                    }
                }
            }

            // Right Actions: Manage Feeds & Category Menu, or Cancel when search expanded
            if (isSearchExpanded) {
                Text(
                    text = if (isLcars) "CANCEL" else "Cancel",
                    fontFamily = if (isLcars) LcarsFontFamily else null,
                    color = if (isLcars) p.primary else ThemeColors.accentCyan,
                    fontSize = 13.sp,
                    fontWeight = if (isLcars) FontWeight.Bold else FontWeight.SemiBold,
                    modifier = Modifier
                        .clickable {
                            if (isLcars) LcarsSoundEngine.play(LcarsSoundEngine.SoundEffect.BACK)
                            onSearchExpandedChange(false)
                            onSearchQueryChange("")
                            focusManager.clearFocus()
                        }
                        .padding(horizontal = 6.dp, vertical = 6.dp)
                )
            } else {
                // Personal Media Diet Button
                MediaDietHeaderButton(
                    snapshot = mediaDietSnapshot,
                    onClick = {
                        if (isLcars) LcarsSoundEngine.play(LcarsSoundEngine.SoundEffect.TAP)
                        onOpenMediaDiet()
                    }
                )

                // Manage Feeds Button
                Box(
                    modifier = Modifier
                        .size(if (isLcars) 32.dp else 36.dp)
                        .clip(
                            if (isLcars) RoundedCornerShape(4.dp) else CircleShape
                        )
                        .background(if (isLcars) p.tertiary else Color.White.copy(alpha = 0.08f))
                        .then(if (isLcars) Modifier else Modifier.border(1.dp, Color.White.copy(alpha = 0.12f), CircleShape))
                        .clickable {
                            if (isLcars) LcarsSoundEngine.play(LcarsSoundEngine.SoundEffect.TAP)
                            onOpenManageFeeds()
                        },
                    contentAlignment = Alignment.Center
                ) {
                    Icon(
                        imageVector = Icons.Rounded.Tune,
                        contentDescription = "Manage Feeds",
                        tint = if (isLcars) p.textOnPill else Color.White.copy(alpha = 0.85f),
                        modifier = Modifier.size(16.dp)
                    )
                }

                // Category Selector Menu
                Box {
                    Box(
                        modifier = Modifier
                            .size(if (isLcars) 32.dp else 36.dp)
                            .clip(
                                if (isLcars) RoundedCornerShape(topStart = 3.dp, bottomStart = 3.dp, topEnd = 16.dp, bottomEnd = 16.dp)
                                else CircleShape
                            )
                            .background(if (isLcars) p.secondary else ThemeColors.accentCyan.copy(alpha = 0.15f))
                            .then(if (isLcars) Modifier else Modifier.border(1.dp, ThemeColors.accentCyan.copy(alpha = 0.30f), CircleShape))
                            .clickable {
                                if (isLcars) LcarsSoundEngine.play(LcarsSoundEngine.SoundEffect.TAP)
                                showCategoryMenu = true
                            },
                        contentAlignment = Alignment.Center
                    ) {
                        Icon(
                            imageVector = categoryIcon(selectedCategory),
                            contentDescription = "Category",
                            tint = if (isLcars) p.textOnPill else ThemeColors.accentCyan,
                            modifier = Modifier.size(16.dp)
                        )
                    }
                }

                DropdownMenu(
                    expanded = showCategoryMenu,
                    onDismissRequest = { showCategoryMenu = false },
                    modifier = Modifier
                        .background(ThemeColors.panelElevated)
                        .border(1.dp, Color.White.copy(alpha = 0.18f), RoundedCornerShape(14.dp))
                ) {
                    FeedCategory.entries.forEach { category ->
                        DropdownMenuItem(
                            text = {
                                Row(
                                    modifier = Modifier.fillMaxWidth(),
                                    horizontalArrangement = Arrangement.SpaceBetween,
                                    verticalAlignment = Alignment.CenterVertically
                                ) {
                                    Row(
                                        verticalAlignment = Alignment.CenterVertically,
                                        horizontalArrangement = Arrangement.spacedBy(8.dp)
                                    ) {
                                        Icon(
                                            imageVector = categoryIcon(category),
                                            contentDescription = null,
                                            tint = if (selectedCategory == category) ThemeColors.accentCyan else Color.White.copy(alpha = 0.7f),
                                            modifier = Modifier.size(15.dp)
                                        )
                                        Text(
                                            text = category.displayName,
                                            color = Color.White,
                                            fontSize = 13.sp
                                        )
                                    }
                                    if (selectedCategory == category) {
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
                                showCategoryMenu = false
                                onSelectCategory(category)
                            }
                        )
                    }
                }
            }
        }
        if (isLcars) {
            LcarsSegmentedRule(
                palette = p,
                height = 14.dp,
                label = "SUBSPACE // NEWSFEED",
                rightEndCap = true,
                modifier = Modifier.fillMaxWidth()
            )
        }
    }
}

// MARK: - Sub-Tab Switcher
@Composable
private fun SubTabSwitcher(
    activeSubTab: NewsSubTab,
    perspectivesCount: Int,
    readLaterCount: Int,
    favoritesCount: Int,
    onSelectSubTab: (NewsSubTab) -> Unit
) {
    BoxWithConstraints(
        modifier = Modifier
            .fillMaxWidth()
            .clip(CircleShape)
            .background(Color.White.copy(alpha = 0.06f))
            .border(1.dp, Color.White.copy(alpha = 0.10f), CircleShape)
            .padding(4.dp)
    ) {
        val useFullLabels = maxWidth >= 540.dp
        Row(
            modifier = Modifier.fillMaxWidth(),
            horizontalArrangement = Arrangement.spacedBy(4.dp)
        ) {
            NewsSubTab.entries.forEach { tab ->
                val isSelected = activeSubTab == tab

                Box(
                    modifier = Modifier
                        .weight(1f)
                        .clip(CircleShape)
                        .background(if (isSelected) Color.White.copy(alpha = 0.15f) else Color.Transparent)
                        .clickable { onSelectSubTab(tab) }
                        .padding(vertical = 8.dp, horizontal = 2.dp),
                    contentAlignment = Alignment.Center
                ) {
                    Row(
                        verticalAlignment = Alignment.CenterVertically,
                        horizontalArrangement = Arrangement.spacedBy(4.dp)
                    ) {
                        Text(
                            text = if (useFullLabels) tab.displayName else tab.compactName,
                            color = if (isSelected) Color.White else Color.White.copy(alpha = 0.60f),
                            fontSize = if (useFullLabels) 12.sp else 11.5.sp,
                            fontWeight = FontWeight.SemiBold,
                            maxLines = 1,
                            softWrap = false
                        )

                        // Count badges
                        if (tab == NewsSubTab.Perspectives && perspectivesCount > 0) {
                            Box(
                                modifier = Modifier
                                    .clip(CircleShape)
                                    .background(ThemeColors.accentCyan.copy(alpha = 0.25f))
                                    .padding(horizontal = 5.dp, vertical = 1.5.dp)
                            ) {
                                Text(
                                    text = "$perspectivesCount",
                                    color = ThemeColors.accentCyan,
                                    fontSize = 9.5.sp,
                                    fontWeight = FontWeight.Bold,
                                    maxLines = 1,
                                    softWrap = false
                                )
                            }
                        } else if (tab == NewsSubTab.ReadLater && readLaterCount > 0) {
                            Box(
                                modifier = Modifier
                                    .clip(CircleShape)
                                    .background(ThemeColors.accentCyan)
                                    .padding(horizontal = 5.dp, vertical = 1.5.dp)
                            ) {
                                Text(
                                    text = "$readLaterCount",
                                    color = Color.White,
                                    fontSize = 9.5.sp,
                                    fontWeight = FontWeight.Bold,
                                    maxLines = 1,
                                    softWrap = false
                                )
                            }
                        } else if (tab == NewsSubTab.Favorites && favoritesCount > 0) {
                            Box(
                                modifier = Modifier
                                    .clip(CircleShape)
                                    .background(Color(0xFFFFD700))
                                    .padding(horizontal = 5.dp, vertical = 1.5.dp)
                            ) {
                                Text(
                                    text = "$favoritesCount",
                                    color = Color.Black,
                                    fontSize = 9.5.sp,
                                    fontWeight = FontWeight.Bold,
                                    maxLines = 1,
                                    softWrap = false
                                )
                            }
                        }
                    }
                }
            }
        }
    }
}

// MARK: - Feed Publication Picker Row
@Composable
private fun FeedPickerRow(
    selectedFeed: FeedSource,
    feeds: List<FeedSource>,
    storiesCount: Int,
    mediumUsername: String?,
    mediumReadingListUrl: String?,
    substackUsername: String? = null,
    repository: NewsRepository,
    onSelectFeed: (FeedSource) -> Unit
) {
    var showPickerMenu by remember { mutableStateOf(false) }

    Row(
        modifier = Modifier.fillMaxWidth(),
        verticalAlignment = Alignment.CenterVertically,
        horizontalArrangement = Arrangement.SpaceBetween
    ) {
        Box {
            Row(
                modifier = Modifier
                    .clip(CircleShape)
                    .background(Color.White.copy(alpha = 0.08f))
                    .border(1.dp, Color.White.copy(alpha = 0.12f), CircleShape)
                    .clickable { showPickerMenu = true }
                    .padding(horizontal = 12.dp, vertical = 6.dp),
                verticalAlignment = Alignment.CenterVertically,
                horizontalArrangement = Arrangement.spacedBy(6.dp)
            ) {
                Icon(
                    imageVector = Icons.Rounded.FormatListBulleted,
                    contentDescription = null,
                    tint = ThemeColors.accentCyan,
                    modifier = Modifier.size(13.dp)
                )

                Text(
                    text = "Source: ${selectedFeed.name}",
                    color = Color.White.copy(alpha = 0.90f),
                    fontSize = 12.sp,
                    fontWeight = FontWeight.SemiBold
                )

                Icon(
                    imageVector = Icons.Rounded.KeyboardArrowDown,
                    contentDescription = null,
                    tint = ThemeColors.textMuted,
                    modifier = Modifier.size(14.dp)
                )
            }

            DropdownMenu(
                expanded = showPickerMenu,
                onDismissRequest = { showPickerMenu = false },
                modifier = Modifier
                    .background(ThemeColors.panelElevated)
                    .border(1.dp, Color.White.copy(alpha = 0.18f), RoundedCornerShape(14.dp))
            ) {
                DropdownMenuItem(
                    text = {
                        Text(
                            text = "All News (Consolidated)",
                            color = Color.White,
                            fontSize = 13.sp,
                            fontWeight = if (selectedFeed.id == "all_news") FontWeight.Bold else FontWeight.Normal
                        )
                    },
                    onClick = {
                        showPickerMenu = false
                        onSelectFeed(repository.allNewsFeedSource)
                    }
                )

                val mediumSource = repository.mediumReadingListFeedSource(mediumUsername, mediumReadingListUrl)
                if (mediumSource != null) {
                    HorizontalDivider(color = Color.White.copy(alpha = 0.12f), modifier = Modifier.padding(vertical = 4.dp))
                    DropdownMenuItem(
                        text = {
                            Text(
                                text = "Medium Reading List",
                                color = Color.White,
                                fontSize = 13.sp,
                                fontWeight = if (selectedFeed.id == mediumSource.id) FontWeight.Bold else FontWeight.Normal
                            )
                        },
                        onClick = {
                            showPickerMenu = false
                            onSelectFeed(mediumSource)
                        }
                    )
                }

                val substackSource = repository.substackInboxFeedSource(substackUsername)
                if (substackSource != null) {
                    HorizontalDivider(color = Color.White.copy(alpha = 0.12f), modifier = Modifier.padding(vertical = 4.dp))
                    DropdownMenuItem(
                        text = {
                            Text(
                                text = "Substack Inbox",
                                color = Color.White,
                                fontSize = 13.sp,
                                fontWeight = if (selectedFeed.id == substackSource.id) FontWeight.Bold else FontWeight.Normal
                            )
                        },
                        onClick = {
                            showPickerMenu = false
                            onSelectFeed(substackSource)
                        }
                    )
                }

                HorizontalDivider(color = Color.White.copy(alpha = 0.12f), modifier = Modifier.padding(vertical = 4.dp))

                feeds.forEach { feed ->
                    DropdownMenuItem(
                        text = {
                            Text(
                                text = feed.name,
                                color = Color.White,
                                fontSize = 13.sp,
                                fontWeight = if (selectedFeed.id == feed.id) FontWeight.Bold else FontWeight.Normal
                            )
                        },
                        onClick = {
                            showPickerMenu = false
                            onSelectFeed(feed)
                        }
                    )
                }
            }
        }

        Text(
            text = "$storiesCount stories",
            color = ThemeColors.textMuted,
            fontSize = 11.sp,
            fontWeight = FontWeight.Medium
        )
    }
}

// MARK: - Empty State
@Composable
private fun EmptyNewsState(
    subTab: NewsSubTab,
    onRefresh: () -> Unit
) {
    GlassCard(cornerRadius = 18.dp, padding = 32.dp) {
        Column(
            modifier = Modifier.fillMaxWidth(),
            horizontalAlignment = Alignment.CenterHorizontally,
            verticalArrangement = Arrangement.spacedBy(12.dp)
        ) {
            Icon(
                imageVector = when (subTab) {
                    NewsSubTab.Live -> Icons.Rounded.Newspaper
                    NewsSubTab.Perspectives -> Icons.Rounded.Balance
                    NewsSubTab.ReadLater -> Icons.Rounded.BookmarkRemove
                    NewsSubTab.Favorites -> Icons.Rounded.StarBorder
                },
                contentDescription = null,
                tint = ThemeColors.accentCyan.copy(alpha = 0.75f),
                modifier = Modifier.size(42.dp)
            )

            Text(
                text = when (subTab) {
                    NewsSubTab.Live -> "No Articles Available"
                    NewsSubTab.Perspectives -> "No Blindspots Detected Right Now"
                    NewsSubTab.ReadLater -> "No Read Later Articles"
                    NewsSubTab.Favorites -> "No Favorites Saved"
                },
                color = Color.White,
                fontSize = 16.sp,
                fontWeight = FontWeight.Bold
            )

            Text(
                text = when (subTab) {
                    NewsSubTab.Live -> "Try selecting another feed or pulling to refresh."
                    NewsSubTab.Perspectives -> "Your subscribed feeds currently show balanced coverage, or switch to Multi-Source to explore Orbit Lens clusters."
                    NewsSubTab.ReadLater, NewsSubTab.Favorites -> "Save articles while reading by tapping the bookmark or star button."
                },
                color = ThemeColors.textSecondary,
                fontSize = 13.sp,
                modifier = Modifier.padding(horizontal = 16.dp),
                textAlign = androidx.compose.ui.text.style.TextAlign.Center
            )

            if (subTab == NewsSubTab.Live) {
                Box(
                    modifier = Modifier
                        .clip(CircleShape)
                        .background(ThemeColors.accentCyan.copy(alpha = 0.12f))
                        .border(1.dp, ThemeColors.accentCyan.copy(alpha = 0.25f), CircleShape)
                        .clickable { onRefresh() }
                        .padding(horizontal = 16.dp, vertical = 8.dp)
                ) {
                    Row(
                        verticalAlignment = Alignment.CenterVertically,
                        horizontalArrangement = Arrangement.spacedBy(6.dp)
                    ) {
                        Icon(
                            imageVector = Icons.Rounded.Refresh,
                            contentDescription = null,
                            tint = ThemeColors.accentCyan,
                            modifier = Modifier.size(14.dp)
                        )
                        Text(
                            text = "Refresh Feed",
                            color = ThemeColors.accentCyan,
                            fontSize = 13.sp,
                            fontWeight = FontWeight.SemiBold
                        )
                    }
                }
            }
        }
    }
}
