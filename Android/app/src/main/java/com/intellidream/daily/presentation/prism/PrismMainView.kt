package com.intellidream.daily.presentation.prism

import android.annotation.SuppressLint
import android.content.ClipData
import android.content.ClipboardManager
import android.content.ContentValues
import android.content.Context
import android.content.Intent
import android.graphics.Bitmap
import android.graphics.BitmapFactory
import android.graphics.Canvas
import android.graphics.Matrix
import android.net.Uri
import android.os.Build
import android.os.Environment
import android.os.Handler
import android.os.Looper
import android.os.Message
import android.provider.MediaStore
import android.util.Base64
import android.util.LruCache
import androidx.activity.compose.BackHandler
import android.webkit.CookieManager
import android.webkit.JavascriptInterface
import android.webkit.WebChromeClient
import android.webkit.WebResourceRequest
import android.webkit.WebResourceResponse
import android.webkit.WebSettings
import android.webkit.WebView
import android.webkit.WebViewClient
import androidx.compose.animation.AnimatedVisibility
import androidx.compose.foundation.Canvas as ComposeCanvas
import androidx.compose.foundation.Image
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.gestures.detectDragGestures
import androidx.compose.foundation.gestures.detectHorizontalDragGestures
import androidx.compose.foundation.gestures.detectTapGestures
import androidx.compose.foundation.gestures.rememberTransformableState
import androidx.compose.foundation.gestures.transformable
import androidx.compose.foundation.horizontalScroll
import androidx.compose.foundation.interaction.MutableInteractionSource
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.BoxWithConstraints
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxHeight
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.navigationBarsPadding
import androidx.compose.foundation.layout.offset
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.layout.widthIn
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.grid.GridCells
import androidx.compose.foundation.lazy.grid.LazyVerticalGrid
import androidx.compose.foundation.lazy.grid.items
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.BasicTextField
import androidx.compose.foundation.text.KeyboardActions
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.foundation.verticalScroll
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.automirrored.rounded.ArrowBack
import androidx.compose.material.icons.automirrored.rounded.ArrowForward
import androidx.compose.material.icons.automirrored.rounded.OpenInNew
import androidx.compose.material.icons.rounded.Add
import androidx.compose.material.icons.rounded.Article
import androidx.compose.material.icons.rounded.AutoAwesome
import androidx.compose.material.icons.rounded.Bookmark
import androidx.compose.material.icons.rounded.BookmarkBorder
import androidx.compose.material.icons.rounded.Check
import androidx.compose.material.icons.rounded.CheckCircle
import androidx.compose.material.icons.rounded.Checklist
import androidx.compose.material.icons.rounded.ChevronLeft
import androidx.compose.material.icons.rounded.ChevronRight
import androidx.compose.material.icons.rounded.Close
import androidx.compose.material.icons.rounded.ContentCopy
import androidx.compose.material.icons.rounded.ContentPaste
import androidx.compose.material.icons.rounded.CreateNewFolder
import androidx.compose.material.icons.rounded.Crop
import androidx.compose.material.icons.rounded.DarkMode
import androidx.compose.material.icons.rounded.DeleteOutline
import androidx.compose.material.icons.rounded.DeleteSweep
import androidx.compose.material.icons.rounded.Download
import androidx.compose.material.icons.rounded.Edit
import androidx.compose.material.icons.rounded.Folder
import androidx.compose.material.icons.rounded.FormatQuote
import androidx.compose.material.icons.rounded.History
import androidx.compose.material.icons.rounded.Home
import androidx.compose.material.icons.rounded.Image
import androidx.compose.material.icons.rounded.KeyboardArrowDown
import androidx.compose.material.icons.rounded.KeyboardArrowUp
import androidx.compose.material.icons.rounded.Language
import androidx.compose.material.icons.rounded.Layers
import androidx.compose.material.icons.rounded.Link
import androidx.compose.material.icons.rounded.MoreVert
import androidx.compose.material.icons.rounded.OpenInFull
import androidx.compose.material.icons.rounded.PushPin
import androidx.compose.material.icons.rounded.RadioButtonUnchecked
import androidx.compose.material.icons.rounded.RestoreFromTrash
import androidx.compose.material.icons.rounded.Refresh
import androidx.compose.material.icons.rounded.RotateLeft
import androidx.compose.material.icons.rounded.RotateRight
import androidx.compose.material.icons.rounded.RssFeed
import androidx.compose.material.icons.rounded.Search
import androidx.compose.material.icons.rounded.Send
import androidx.compose.material.icons.rounded.Shield
import androidx.compose.material.icons.rounded.Star
import androidx.compose.material.icons.rounded.StarBorder
import androidx.compose.material.icons.rounded.VerticalSplit
import androidx.compose.material.icons.rounded.ViewSidebar
import androidx.compose.material.icons.rounded.VisibilityOff
import androidx.compose.material.icons.rounded.ZoomIn
import androidx.compose.material.icons.rounded.ZoomOut
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.CircularProgressIndicator
import androidx.compose.material3.DropdownMenu
import androidx.compose.material3.DropdownMenuItem
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.LinearProgressIndicator
import androidx.compose.material3.ModalBottomSheet
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.material3.rememberModalBottomSheetState
import androidx.compose.runtime.Composable
import androidx.compose.runtime.DisposableEffect
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableFloatStateOf
import androidx.compose.runtime.mutableIntStateOf
import androidx.compose.runtime.mutableStateListOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.rememberUpdatedState
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.draw.clipToBounds
import androidx.compose.ui.draw.shadow
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.geometry.Size
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.PathEffect
import androidx.compose.ui.graphics.SolidColor
import androidx.compose.ui.graphics.asImageBitmap
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.compose.ui.graphics.graphicsLayer
import androidx.compose.ui.hapticfeedback.HapticFeedbackType
import androidx.compose.ui.input.pointer.pointerInput
import androidx.compose.ui.layout.onSizeChanged
import androidx.compose.ui.unit.IntSize
import kotlin.math.abs
import kotlin.math.max
import kotlin.math.min
import kotlin.math.roundToInt
import androidx.compose.ui.focus.onFocusChanged
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.platform.LocalDensity
import androidx.compose.ui.platform.LocalFocusManager
import androidx.compose.ui.platform.LocalHapticFeedback
import androidx.compose.ui.text.TextStyle
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.input.ImeAction
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.IntOffset
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.compose.ui.viewinterop.AndroidView
import androidx.compose.ui.window.Dialog
import androidx.compose.ui.window.DialogProperties
import android.view.View
import android.view.ViewGroup
import android.widget.FrameLayout
import androidx.compose.foundation.ExperimentalFoundationApi
import androidx.compose.foundation.combinedClickable
import androidx.compose.foundation.lazy.LazyRow
import androidx.compose.foundation.lazy.itemsIndexed
import androidx.compose.foundation.lazy.rememberLazyListState
import androidx.compose.runtime.mutableStateMapOf
import com.intellidream.daily.model.PrismTabState
import com.intellidream.daily.database.NewsRepository
import com.intellidream.daily.database.PrismRepository
import com.intellidream.daily.database.TagdosRepository
import com.intellidream.daily.designsystem.LcarsFontFamily
import com.intellidream.daily.designsystem.LcarsSegmentedRule
import com.intellidream.daily.designsystem.LcarsSoundEngine
import com.intellidream.daily.designsystem.LocalDailySkin
import com.intellidream.daily.designsystem.LocalLcarsPalette
import com.intellidream.daily.designsystem.ThemeColors
import com.intellidream.daily.model.AppSettings
import com.intellidream.daily.model.FeedCategory
import com.intellidream.daily.model.NewsArticle
import com.intellidream.daily.model.PrismClip
import com.intellidream.daily.model.PrismClipType
import com.intellidream.daily.model.PrismCoPilotAction
import com.intellidream.daily.model.PrismCoPilotTurn
import com.intellidream.daily.model.PrismFolder
import com.intellidream.daily.model.PrismHistoryClearRange
import com.intellidream.daily.model.PrismHistoryEntry
import com.intellidream.daily.model.PrismOmniboxSuggestion
import com.intellidream.daily.model.PrismSearchEngine
import com.intellidream.daily.model.PrismShieldRules
import com.intellidream.daily.model.PrismSuggestionSource
import com.intellidream.daily.model.PrismTrashRetention
import com.intellidream.daily.model.PrismVaultToggleResult
import com.intellidream.daily.network.PrismRemoteService
import androidx.compose.ui.graphics.asImageBitmap
import androidx.compose.ui.layout.ContentScale
import kotlinx.coroutines.CompletableDeferred
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.delay
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext
import kotlinx.coroutines.withTimeoutOrNull
import org.json.JSONObject
import java.io.ByteArrayInputStream
import java.net.HttpURLConnection
import java.net.URL
import java.util.UUID
import kotlin.math.abs
import kotlin.math.max
import kotlin.math.min
import kotlin.math.roundToInt

private const val MOBILE_CHROME_UA =
    "Mozilla/5.0 (Linux; Android 15; Pixel 9 Pro) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Mobile Safari/537.36"

private const val PRISM_OBSERVER_JS = """
(function() {
    if (window.__prismAndroidObserver) return;
    window.__prismAndroidObserver = true;

    function sniffMeta() {
        try {
            var rss = document.querySelector('link[rel="alternate"][type*="rss"], link[rel="alternate"][type*="atom"], link[rel="alternate"][type*="feed+json"]');
            var rssUrl = rss ? rss.href : '';
            var rssTitle = rss ? (rss.title || document.title || '') : '';
            var host = (location.hostname || '').toLowerCase();
            if (!rssUrl && host.endsWith('.substack.com') && host !== 'www.substack.com' && host !== 'open.substack.com') {
                rssUrl = location.protocol + '//' + host + '/feed';
                rssTitle = document.title || host;
            }
            var og = document.querySelector('meta[property="og:image"], meta[name="twitter:image"]');
            if (window.PrismBridge) {
                window.PrismBridge.onMetadata(document.title || '', og ? og.content : '', rssUrl, rssTitle);
            }
        } catch (e) {}
    }
    sniffMeta();

    var selTimer = null;
    document.addEventListener('selectionchange', function() {
        clearTimeout(selTimer);
        selTimer = setTimeout(function() {
            try {
                var sel = window.getSelection();
                var txt = sel ? sel.toString().trim() : '';
                if (txt.length >= 3 && sel.rangeCount > 0) {
                    var r = sel.getRangeAt(0).getBoundingClientRect();
                    window.PrismBridge.onSelection(txt.slice(0, 4000), r.left + r.width / 2, r.top, r.bottom, window.innerWidth, window.innerHeight);
                } else {
                    window.PrismBridge.onSelectionCleared();
                }
            } catch (e) {}
        }, 180);
    }, { passive: true });

    var imgTimer = null;
    document.addEventListener('touchstart', function(ev) {
        var img = ev.target && ev.target.closest ? ev.target.closest('img') : null;
        if (!img || !(img.currentSrc || img.src)) return;
        if ((img.width || 0) < 72 && (img.height || 0) < 72) return;
        clearTimeout(imgTimer);
        imgTimer = setTimeout(function() {
            window.PrismBridge.onImageCandidate(img.currentSrc || img.src, img.alt || document.title || 'Web Image');
        }, 560);
    }, { passive: true });
    document.addEventListener('touchmove', function() { clearTimeout(imgTimer); }, { passive: true });
    document.addEventListener('touchend', function() { clearTimeout(imgTimer); }, { passive: true });

    var scTimer = null;
    window.addEventListener('scroll', function() {
        if (scTimer) return;
        scTimer = setTimeout(function() {
            scTimer = null;
            window.PrismBridge.onScroll(Math.round(window.scrollY || 0));
        }, 420);
    }, { passive: true });

    window.__prismExtractContext = function() {
        var sel = window.getSelection ? window.getSelection().toString().trim() : '';
        var mainEl = document.querySelector('article, main, [role="main"]') || document.body;
        var text = mainEl ? (mainEl.innerText || '').replace(/\n{3,}/g, '\n\n').trim().slice(0, 16000) : '';
        return JSON.stringify({ title: document.title || '', url: location.href, selectedText: sel.slice(0, 3500), bodyText: text });
    };

    window.__prismCaptureImageDataUrl = async function(reqId, imgSrc) {
        var result = '';
        try {
            var resp = await fetch(imgSrc, { credentials: 'include' });
            if (resp.ok) {
                var blob = await resp.blob();
                result = await new Promise(function(resolve) {
                    var r = new FileReader();
                    r.onloadend = function() { resolve(typeof r.result === 'string' ? r.result : ''); };
                    r.onerror = function() { resolve(''); };
                    r.readAsDataURL(blob);
                });
            }
        } catch (e) {}
        if (!result) {
            try {
                var el = Array.from(document.querySelectorAll('img')).find(function(i) { return (i.currentSrc || i.src) === imgSrc; });
                if (el && el.naturalWidth > 0) {
                    var c = document.createElement('canvas');
                    c.width = el.naturalWidth;
                    c.height = el.naturalHeight;
                    var ctx = c.getContext('2d');
                    if (ctx) {
                        ctx.drawImage(el, 0, 0);
                        result = c.toDataURL('image/jpeg', 0.92);
                    }
                }
            } catch (e2) {}
        }
        try {
            if (window.PrismBridge && window.PrismBridge.onCapturedImage) {
                window.PrismBridge.onCapturedImage(reqId, result || '');
            }
        } catch (e3) {}
    };
})();
"""

private data class AndroidSelectionState(
    val text: String,
    val centerXRatio: Float,
    val topYRatio: Float
)

private data class AndroidContextMenuTarget(
    val linkUrl: String? = null,
    val imageUrl: String? = null
)

private val ANDROID_OAUTH_HOSTS = listOf(
    "accounts.google.",
    "appleid.apple.com",
    "github.com",
    "login.microsoftonline.com",
    "login.live.com",
    "instagram.com",
    "threads.net",
    "threads.com",
    "facebook.com",
    "meta.com",
    "auth0.com",
    "x.com",
    "twitter.com"
)

private fun isAndroidOAuthUrl(url: String?): Boolean {
    if (url.isNullOrBlank()) return false
    val lower = url.lowercase()
    if (lower.contains("oauth") || lower.contains("/login") || lower.contains("signin")) return true
    return ANDROID_OAUTH_HOSTS.any { lower.contains(it) }
}

private fun isAndroidOAuthCompletionUrl(url: String?): Boolean {
    if (url.isNullOrBlank()) return false
    val lower = url.lowercase()
    return lower.contains("accounts.google.com/o/oauth2/approval") ||
        lower.contains("facebook.com/dialog/close") ||
        lower.contains("dialog/return/arbiter") ||
        lower.contains("/oauth/callback") ||
        lower.contains("close_window")
}

@OptIn(ExperimentalMaterial3Api::class, ExperimentalFoundationApi::class)
@SuppressLint("SetJavaScriptEnabled")
@Composable
fun PrismMainView(
    prismRepository: PrismRepository,
    prismRemoteService: PrismRemoteService,
    tagdosRepository: TagdosRepository,
    newsRepository: NewsRepository,
    settings: AppSettings,
    onUpdateSettings: ((AppSettings) -> AppSettings) -> Unit,
    isFullResearchModeExternal: Boolean = false,
    onToggleFullResearchMode: (() -> Unit)? = null,
    onNavigateBack: () -> Unit,
    modifier: Modifier = Modifier
) {
    val context = LocalContext.current
    val haptic = LocalHapticFeedback.current
    val focusManager = LocalFocusManager.current
    val scope = rememberCoroutineScope()

    val tabs by prismRepository.tabs.collectAsState()
    val activeTabId by prismRepository.activeTabId.collectAsState()
    val clips by prismRepository.clips.collectAsState()
    val pinnedSites by prismRepository.pinnedSites.collectAsState()
    val pendingUrl by prismRepository.pendingUrlRequest.collectAsState()
    val clipboardCandidate by prismRepository.clipboardCandidateUrl.collectAsState()
    val historyEntries by prismRepository.historyEntries.collectAsState()
    val recentlyClosedTabs by prismRepository.recentlyClosedTabs.collectAsState()
    val focusedVaultClipId by prismRepository.focusedVaultClipId.collectAsState()

    val activeTab = remember(tabs, activeTabId) {
        tabs.firstOrNull { it.id == activeTabId } ?: tabs.firstOrNull()
    }

    var currentUrl by remember { mutableStateOf(activeTab?.url.orEmpty()) }
    var omniboxInput by remember { mutableStateOf(activeTab?.url.orEmpty()) }
    var pageTitle by remember { mutableStateOf(activeTab?.title ?: "Start Page") }
    var isLoading by remember { mutableStateOf(false) }
    var loadProgress by remember { mutableFloatStateOf(0f) }
    var canGoBack by remember { mutableStateOf(false) }
    var canGoForward by remember { mutableStateOf(false) }
    var ogImageUrl by remember { mutableStateOf<String?>(null) }
    var detectedRssUrl by remember { mutableStateOf<String?>(activeTab?.detectedRssUrl) }
    var detectedRssTitle by remember { mutableStateOf<String?>(activeTab?.detectedRssTitle) }

    var isBottomOmniboxCollapsed by remember { mutableStateOf(false) }
    var lastScrollY by remember { mutableIntStateOf(0) }

    var selectionState by remember { mutableStateOf<AndroidSelectionState?>(null) }
    var imageCandidate by remember { mutableStateOf<Pair<String, String>?>(null) }
    var webContextTarget by remember { mutableStateOf<AndroidContextMenuTarget?>(null) }
    val pendingImageCaptures = remember { mutableMapOf<String, CompletableDeferred<String>>() }
    var oauthPopupTransport by remember { mutableStateOf<Message?>(null) }

    var isReaderMode by remember { mutableStateOf(false) }
    var readerArticle by remember { mutableStateOf<NewsArticle?>(null) }
    var isExtractingReader by remember { mutableStateOf(false) }

    var isRegionCropMode by remember { mutableStateOf(false) }
    var cropStart by remember { mutableStateOf<Offset?>(null) }
    var cropEnd by remember { mutableStateOf<Offset?>(null) }

    var showStudioSheet by remember { mutableStateOf(false) }
    var isWideSideStudioVisible by remember { mutableStateOf(isFullResearchModeExternal) }
    var studioFloatOverride by remember { mutableStateOf<Boolean?>(null) }
    var activeStudioPaneTab by remember { mutableIntStateOf(0) } // 0 = Co-Pilot, 1 = Vault
    var isRetractableVerticalDrawerOpen by remember { mutableStateOf(false) }

    LaunchedEffect(isFullResearchModeExternal) {
        studioFloatOverride = null
    }

    val turns = remember { mutableStateListOf<PrismCoPilotTurn>() }
    var isGeneratingTurn by remember { mutableStateOf(false) }

    var showMoreMenu by remember { mutableStateOf(false) }
    var showAddPinDialog by remember { mutableStateOf(false) }
    var showHistorySheet by remember { mutableStateOf(false) }
    var showTrashSheet by remember { mutableStateOf(false) }
    var isOmniboxFocused by remember { mutableStateOf(false) }
    var pageZoomPercent by remember { mutableIntStateOf(100) }
    var inspectedImageRequest by remember { mutableStateOf<Pair<String, String>?>(null) }
    var isPhotoViewerTabActive by remember { mutableStateOf(false) }
    val isLocalOnlyMode by prismRepository.isLocalOnlyMode.collectAsState()
    val isPhotoViewerPinned by prismRepository.isPhotoViewerPinned.collectAsState()
    var toastMessage by remember { mutableStateOf<String?>(null) }

    LaunchedEffect(isPhotoViewerPinned) {
        if (!isPhotoViewerPinned && isPhotoViewerTabActive) {
            isPhotoViewerTabActive = false
        }
    }

    val savedTabUrlKeys = remember(clips) {
        clips.map { it.sourceUrl.trim().trimEnd('/').lowercase() }.toSet()
    }

    val isStandaloneImagePage = remember(currentUrl) {
        val clean = currentUrl.substringBefore('#').substringBefore('?').lowercase()
        clean.endsWith(".jpg") || clean.endsWith(".jpeg") || clean.endsWith(".png") ||
            clean.endsWith(".webp") || clean.endsWith(".gif") || clean.endsWith(".avif") ||
            currentUrl.lowercase().contains("pbs.twimg.com/media/") ||
            currentUrl.lowercase().contains("i.redd.it/")
    }

    fun showToast(msg: String) {
        haptic.performHapticFeedback(HapticFeedbackType.TextHandleMove)
        toastMessage = msg
        scope.launch {
            delay(2200)
            if (toastMessage == msg) toastMessage = null
        }
    }

    fun decodeDataUrlBytes(dataUrl: String): ByteArray? {
        val comma = dataUrl.indexOf(',')
        if (comma < 0) return null
        return try {
            Base64.decode(dataUrl.substring(comma + 1), Base64.DEFAULT)
        } catch (_: Exception) {
            null
        }
    }

    suspend fun captureImageBytes(imgSrc: String, sourceWebView: WebView?): ByteArray? {
        val trimmed = imgSrc.trim()
        if (trimmed.isEmpty()) return null
        var bytes: ByteArray? = if (trimmed.startsWith("data:image/", ignoreCase = true)) {
            decodeDataUrlBytes(trimmed)
        } else null

        if (bytes == null && sourceWebView != null) {
            val reqId = UUID.randomUUID().toString()
            val deferred = CompletableDeferred<String>()
            pendingImageCaptures[reqId] = deferred
            val js = "window.__prismCaptureImageDataUrl && window.__prismCaptureImageDataUrl(${JSONObject.quote(reqId)}, ${JSONObject.quote(trimmed)});"
            sourceWebView.post { sourceWebView.evaluateJavascript(js, null) }
            val capturedDataUrl = withTimeoutOrNull(6000L) { deferred.await() }.orEmpty()
            pendingImageCaptures.remove(reqId)
            if (capturedDataUrl.startsWith("data:image", ignoreCase = true)) {
                bytes = decodeDataUrlBytes(capturedDataUrl)
            }
        }

        if (bytes == null && (trimmed.startsWith("http://", ignoreCase = true) || trimmed.startsWith("https://", ignoreCase = true))) {
            bytes = withContext(Dispatchers.IO) {
                runCatching {
                    val conn = (java.net.URL(trimmed).openConnection() as java.net.HttpURLConnection).apply {
                        connectTimeout = 8000
                        readTimeout = 10000
                        instanceFollowRedirects = true
                        setRequestProperty("User-Agent", "Mozilla/5.0 DailyPrism/1.0")
                    }
                    conn.inputStream.use { it.readBytes() }
                }.getOrNull()
            }
        }
        return bytes
    }

    suspend fun captureAndSaveImageToVault(imgSrc: String, alt: String, sourceWebView: WebView?) {
        val trimmed = imgSrc.trim()
        if (trimmed.isEmpty()) return
        val bytes = captureImageBytes(trimmed, sourceWebView)
        val remoteRef = trimmed.takeIf { it.startsWith("http://", ignoreCase = true) || it.startsWith("https://", ignoreCase = true) }
        val resolvedTitle = alt.ifBlank { pageTitle.ifBlank { "Web Image" } }
        prismRepository.saveImageClip(
            rawBytes = bytes,
            remoteImageUrl = remoteRef,
            sourceUrl = currentUrl,
            title = resolvedTitle
        )
        showToast("Saved Image to Prism Vault")
    }

    // Pooled Multi-Tab WebView Cache (Zero-Reload Instant Tab Switching + Configurable Tab Sleep)
    val tabWebViews = remember { mutableStateMapOf<String, WebView>() }

    fun currentActiveWebView(): WebView? = activeTabId?.let { tabWebViews[it] }

    fun sleepTab(tabId: String) {
        if (tabId == activeTabId) return
        val wv = tabWebViews.remove(tabId)
        if (wv != null) {
            try {
                wv.stopLoading()
                (wv.parent as? ViewGroup)?.removeView(wv)
                wv.destroy()
            } catch (_: Exception) {}
        }
        prismRepository.markTabHibernated(tabId, true)
    }

    fun sleepAllInactiveTabs() {
        val currentId = activeTabId
        val inactiveIds = tabWebViews.keys.filter { it != currentId }.toList()
        if (inactiveIds.isEmpty()) {
            showToast("All inactive tabs are already sleeping")
            return
        }
        inactiveIds.forEach { sleepTab(it) }
        showToast("Put ${inactiveIds.size} inactive ${if (inactiveIds.size == 1) "tab" else "tabs"} to sleep")
    }

    fun enforceAndroidTabSleepPolicy() {
        val currentId = activeTabId
        val validIds = tabs.map { it.id }.toSet()
        tabWebViews.keys.filter { it !in validIds }.toList().forEach { goneId ->
            val wv = tabWebViews.remove(goneId)
            try {
                wv?.stopLoading()
                (wv?.parent as? ViewGroup)?.removeView(wv)
                wv?.destroy()
            } catch (_: Exception) {}
        }

        val timeoutMinutes = settings.prismTabSleepMinutes
        if (timeoutMinutes > 0) {
            val cutoffMs = timeoutMinutes * 60_000L
            val now = System.currentTimeMillis()
            tabs.filter { it.id != currentId && tabWebViews.containsKey(it.id) }
                .forEach { t ->
                    if (now - t.lastAccessedEpochMs >= cutoffMs) {
                        sleepTab(t.id)
                    }
                }
        }

        val maxLive = PrismTabState.DEFAULT_MAX_LIVE_WEBVIEWS
        if (tabWebViews.size > maxLive) {
            val sortedInactive = tabs
                .filter { it.id != currentId && tabWebViews.containsKey(it.id) }
                .sortedBy { it.lastAccessedEpochMs }
            for (t in sortedInactive) {
                if (tabWebViews.size <= maxLive) break
                sleepTab(t.id)
            }
        }
    }

    // Inspect clipboard on entry
    LaunchedEffect(Unit) {
        val cm = context.getSystemService(Context.CLIPBOARD_SERVICE) as? ClipboardManager
        val clipTxt = cm?.primaryClip?.getItemAt(0)?.coerceToText(context)?.toString()
        prismRepository.checkClipboardCandidate(clipTxt, settings.prismClipboardDetectEnabled)
    }

    // React to external URL requests (from Dashboard Speed Dial, News, Share Intent)
    LaunchedEffect(pendingUrl) {
        val req = prismRepository.consumePendingUrlRequest()
        if (!req.isNullOrBlank()) {
            currentUrl = req
            omniboxInput = req
            isReaderMode = false
            currentActiveWebView()?.loadUrl(req)
        }
    }

    // Sync active tab switches without tearing down or reloading live background tabs
    LaunchedEffect(activeTabId, tabs.size) {
        val tab = prismRepository.activeTab() ?: return@LaunchedEffect
        selectionState = null
        isReaderMode = tab.isReaderMode
        detectedRssUrl = tab.detectedRssUrl
        detectedRssTitle = tab.detectedRssTitle
        isBottomOmniboxCollapsed = false

        val existingWv = tabWebViews[tab.id]
        if (existingWv != null && !tab.isStartPage) {
            prismRepository.markTabHibernated(tab.id, false)
            currentUrl = existingWv.url?.takeIf { it != "about:blank" } ?: tab.url
            omniboxInput = currentUrl
            pageTitle = existingWv.title?.takeIf { it.isNotBlank() } ?: tab.title
            canGoBack = existingWv.canGoBack()
            canGoForward = existingWv.canGoForward()
            isLoading = false
        } else {
            currentUrl = tab.url
            omniboxInput = tab.url
            pageTitle = tab.title
            canGoBack = false
            canGoForward = false
            isLoading = false
        }
        enforceAndroidTabSleepPolicy()
    }

    LaunchedEffect(settings.prismTabSleepMinutes) {
        enforceAndroidTabSleepPolicy()
    }

    DisposableEffect(Unit) {
        onDispose {
            try {
                CookieManager.getInstance().flush()
                tabWebViews.values.forEach { wv ->
                    wv.stopLoading()
                    (wv.parent as? ViewGroup)?.removeView(wv)
                    wv.destroy()
                }
                tabWebViews.clear()
            } catch (_: Exception) {}
        }
    }

    val currentSearchEngine = PrismSearchEngine.fromId(settings.prismSearchEngine)
    val currentDomain = remember(currentUrl) { PrismSearchEngine.extractCleanDomain(currentUrl) }
    val isShieldActiveForDomain = remember(settings.prismShieldEnabled, settings.prismShieldAllowlist, currentDomain) {
        settings.prismShieldEnabled && (currentDomain.isEmpty() || settings.prismShieldAllowlist.none { it.equals(currentDomain, ignoreCase = true) })
    }

    fun toggleShieldForDomain() {
        if (currentDomain.isEmpty()) {
            onUpdateSettings { it.copy(prismShieldEnabled = !it.prismShieldEnabled) }
        } else {
            onUpdateSettings { s ->
                val list = s.prismShieldAllowlist.toMutableList()
                val existing = list.indexOfFirst { it.equals(currentDomain, ignoreCase = true) }
                if (!s.prismShieldEnabled) {
                    list.removeAll { it.equals(currentDomain, ignoreCase = true) }
                    s.copy(prismShieldEnabled = true, prismShieldAllowlist = list)
                } else if (existing >= 0) {
                    list.removeAt(existing)
                    s.copy(prismShieldAllowlist = list)
                } else {
                    list.add(currentDomain)
                    s.copy(prismShieldAllowlist = list)
                }
            }
        }
        currentActiveWebView()?.reload()
        showToast(if (!isShieldActiveForDomain) "Prism Shield Enabled" else "Shield Paused for Domain")
    }

    fun navigateOmnibox(raw: String) {
        focusManager.clearFocus()
        val resolved = PrismSearchEngine.resolveOmniboxInput(raw, currentSearchEngine)
        if (resolved == null) {
            showToast("Blocked or invalid address")
            return
        }
        isReaderMode = false
        isPhotoViewerTabActive = false
        selectionState = null
        currentUrl = resolved
        omniboxInput = resolved
        prismRepository.updateActiveTabMetadata(url = resolved, isReaderMode = false, detectedRssUrl = null, detectedRssTitle = null)
        currentActiveWebView()?.loadUrl(resolved)
    }

    fun toggleReaderMode() {
        if (currentUrl.isBlank()) return
        if (isReaderMode) {
            isReaderMode = false
            prismRepository.updateActiveTabMetadata(isReaderMode = false)
            return
        }
        isReaderMode = true
        isExtractingReader = true
        prismRepository.updateActiveTabMetadata(isReaderMode = true)
        val base = NewsArticle(
            title = pageTitle.ifBlank { currentDomain },
            link = currentUrl,
            imageUrl = ogImageUrl.orEmpty(),
            publicationName = currentDomain,
            publicationIconUrl = PrismSearchEngine.faviconUrl(currentUrl)
        )
        scope.launch {
            readerArticle = newsRepository.fetchFullArticle(base)
            isExtractingReader = false
        }
    }

    suspend fun extractDomContext(): Pair<String, String> {
        val wv = currentActiveWebView() ?: return "" to ""
        return kotlinx.coroutines.suspendCancellableCoroutine { cont ->
            wv.evaluateJavascript("window.__prismExtractContext ? window.__prismExtractContext() : ''") { raw ->
                try {
                    val unescaped = org.json.JSONTokener(raw ?: "\"\"").nextValue()?.toString().orEmpty()
                    if (unescaped.isNotBlank()) {
                        val obj = JSONObject(unescaped)
                        cont.resumeWith(Result.success(obj.optString("bodyText", "") to obj.optString("selectedText", "")))
                    } else {
                        cont.resumeWith(Result.success("" to ""))
                    }
                } catch (_: Exception) {
                    cont.resumeWith(Result.success("" to ""))
                }
            }
        }
    }

    fun executeCoPilotAction(action: PrismCoPilotAction, overrideSelection: String? = null) {
        if (currentUrl.isBlank()) return
        isGeneratingTurn = true
        scope.launch {
            val (bodyText, selText) = extractDomContext()
            val turn = prismRemoteService.runCoPilotAction(
                action = action,
                pageTitle = pageTitle,
                pageUrl = currentUrl,
                bodyText = bodyText,
                selectedText = overrideSelection ?: selText,
                apiKey = settings.geminiApiKey
            )
            turns.add(0, turn)
            isGeneratingTurn = false
        }
    }

    fun toggleSaveCurrentUrlInVaultAndroid() {
        if (currentUrl.isBlank()) return
        when (prismRepository.toggleSaveLinkClip(currentUrl, pageTitle, ogImageUrl)) {
            PrismVaultToggleResult.Added -> showToast("Saved Link to Prism Vault")
            PrismVaultToggleResult.RestoredAsNew -> showToast("Restored to Prism Vault as New")
            PrismVaultToggleResult.Removed -> showToast("Removed Link from Prism Vault")
        }
    }

    fun selectTabWithVaultSync(tabId: String) {
        isPhotoViewerTabActive = false
        val targetTab = tabs.firstOrNull { it.id == tabId }
        prismRepository.selectTab(tabId)
        if (targetTab != null && prismRepository.activeClipMatchingUrl(targetTab.url) != null) {
            prismRepository.focusVaultClipIfPresent(targetTab.url)
            if (isWideSideStudioVisible) activeStudioPaneTab = 1
        }
    }

    BackHandler(enabled = canGoBack || isReaderMode) {
        if (isReaderMode) {
            isReaderMode = false
        } else {
            currentActiveWebView()?.goBack()
        }
    }

    BoxWithConstraints(modifier = modifier.fillMaxSize()) {
        val isWideFoldable = maxWidth >= 600.dp
        val isSpaciousWide = maxWidth >= 780.dp
        val isHalfPaneMode = !isFullResearchModeExternal && (onToggleFullResearchMode != null)
        val canToggleFloatingMode = maxWidth >= 740.dp
        val defaultFloating = isHalfPaneMode || maxWidth < 760.dp
        val isFloatingStudio = if (canToggleFloatingMode) (studioFloatOverride ?: defaultFloating) else true

        val useVerticalTabs = isWideFoldable && settings.prismVerticalTabsEnabled
        val canPinVerticalTabs = maxWidth >= 780.dp
        val isFixedVerticalTabs = useVerticalTabs && canPinVerticalTabs && settings.prismVerticalTabsPinned
        val isFloatingVerticalTabs = useVerticalTabs && !isFixedVerticalTabs

        Box(modifier = Modifier.fillMaxSize()) {
            Column(modifier = Modifier.fillMaxSize()) {
                // Top Header Bar
                PrismTopBar(
                    isWideFoldable = isWideFoldable,
                    isSpaciousWide = isSpaciousWide,
                    useVerticalTabs = useVerticalTabs,
                    isFloatingVerticalTabs = isFloatingVerticalTabs,
                    isRetractableDrawerOpen = isRetractableVerticalDrawerOpen,
                    sleepTimeoutMinutes = settings.prismTabSleepMinutes,
                    openNewTabsInBackground = settings.prismOpenNewTabsInBackground,
                    pageZoomPercent = pageZoomPercent,
                    isCurrentUrlSaved = prismRepository.activeClipMatchingUrl(currentUrl) != null,
                    savedTabUrlKeys = savedTabUrlKeys,
                    liveWebViewCount = tabWebViews.size,
                    tabs = tabs,
                    activeTabId = activeTab?.id,
                    isPrivateTab = activeTab?.isPrivate == true,
                    omniboxInput = omniboxInput,
                    onOmniboxChange = { omniboxInput = it },
                    onOmniboxFocusChange = { isOmniboxFocused = it },
                    onOmniboxSubmit = {
                        isOmniboxFocused = false
                        focusManager.clearFocus()
                        navigateOmnibox(omniboxInput)
                    },
                    onOpenHistory = { showHistorySheet = true },
                    onOpenTrash = {
                        showTrashSheet = true
                        prismRepository.loadRemoteTrash()
                    },
                    isPhotoViewerTabActive = isPhotoViewerTabActive,
                    isPhotoViewerPinned = isPhotoViewerPinned,
                    isLocalOnlyMode = isLocalOnlyMode,
                    onOpenPhotoViewer = { isPhotoViewerTabActive = true },
                    onTogglePhotoViewerPinned = { pinned ->
                        prismRepository.setPhotoViewerPinned(pinned)
                        if (!pinned) isPhotoViewerTabActive = false
                    },
                    onToggleLocalOnlyMode = { enabled ->
                        prismRepository.setLocalOnlyMode(enabled)
                        showToast(if (enabled) "Prism set to 100% Local-Only" else "Cloud Sync enabled")
                    },
                    canReopenClosedTab = recentlyClosedTabs.isNotEmpty(),
                    onReopenClosedTab = {
                        prismRepository.reopenLastClosedTab()?.let { tab ->
                            omniboxInput = tab.url
                            showToast("Reopened ${tab.title}")
                        }
                    },
                    currentUrl = currentUrl,
                    canGoBack = canGoBack || isReaderMode,
                    isLoading = isLoading,
                    isShieldActive = isShieldActiveForDomain,
                    isReaderMode = isReaderMode,
                    isRegionCropMode = isRegionCropMode,
                    detectedRssUrl = detectedRssUrl,
                    isFullResearchModeExternal = isFullResearchModeExternal,
                    canToggleFullResearchMode = onToggleFullResearchMode != null,
                    isWideStudioVisible = isWideSideStudioVisible,
                    clipsCount = clips.size,
                    showMoreMenu = showMoreMenu,
                    onSetShowMoreMenu = { showMoreMenu = it },
                    currentSearchEngine = currentSearchEngine,
                    onSelectSearchEngine = { se -> onUpdateSettings { it.copy(prismSearchEngine = se.id) } },
                    onToggleVerticalTabsTrigger = {
                        if (!useVerticalTabs) {
                            onUpdateSettings { it.copy(prismVerticalTabsEnabled = true) }
                            isRetractableVerticalDrawerOpen = true
                        } else if (isFloatingVerticalTabs) {
                            isRetractableVerticalDrawerOpen = !isRetractableVerticalDrawerOpen
                        } else {
                            onUpdateSettings { it.copy(prismVerticalTabsPinned = false) }
                            isRetractableVerticalDrawerOpen = false
                        }
                    },
                    onToggleVerticalTabsSetting = {
                        val next = !settings.prismVerticalTabsEnabled
                        onUpdateSettings { it.copy(prismVerticalTabsEnabled = next) }
                        if (next) isRetractableVerticalDrawerOpen = true else isRetractableVerticalDrawerOpen = false
                    },
                    onSelectSleepMinutes = { mins ->
                        onUpdateSettings { it.copy(prismTabSleepMinutes = mins) }
                    },
                    onSleepInactiveTabsNow = ::sleepAllInactiveTabs,
                    onSleepSpecificTab = { id ->
                        sleepTab(id)
                        showToast("Tab put to sleep")
                    },
                    onDuplicateTab = { id -> prismRepository.duplicateTab(id) },
                    onMoveTabByOffset = { id, delta -> prismRepository.moveTabByOffset(id, delta) },
                    onCloseOtherTabs = { id -> prismRepository.closeOtherTabs(id) },
                    onToggleOpenNewTabsInBackground = {
                        val next = !settings.prismOpenNewTabsInBackground
                        onUpdateSettings { it.copy(prismOpenNewTabsInBackground = next) }
                        showToast(if (next) "New tabs open in background" else "New tabs switch immediately")
                    },
                    onZoomIn = { pageZoomPercent = (pageZoomPercent + 15).coerceAtMost(250); showToast("Zoom $pageZoomPercent%") },
                    onZoomOut = { pageZoomPercent = (pageZoomPercent - 15).coerceAtLeast(50); showToast("Zoom $pageZoomPercent%") },
                    onResetZoom = { pageZoomPercent = 100; showToast("Zoom 100%") },
                    onSelectPreviousTab = { prismRepository.selectPreviousTab() },
                    onSelectNextTab = { prismRepository.selectNextTab() },
                    onNavigateBack = onNavigateBack,
                    onWebBack = {
                        if (isReaderMode) isReaderMode = false else currentActiveWebView()?.goBack()
                    },
                    onReload = {
                        val wv = currentActiveWebView()
                        if (isLoading) wv?.stopLoading() else wv?.reload()
                    },
                    onToggleShield = ::toggleShieldForDomain,
                    onSelectTab = ::selectTabWithVaultSync,
                    onCloseTab = { prismRepository.closeTab(it) },
                    onNewTab = { isPhotoViewerTabActive = false; prismRepository.openNewTab(isPrivate = it) },
                    onSaveBookmark = ::toggleSaveCurrentUrlInVaultAndroid,
                    onTogglePin = {
                        prismRepository.togglePinSite(pageTitle, currentUrl)
                        showToast("Updated Speed Dial")
                    },
                    onToggleReader = ::toggleReaderMode,
                    onToggleCrop = { isRegionCropMode = !isRegionCropMode },
                    onOpenExternal = {
                        try {
                            context.startActivity(Intent(Intent.ACTION_VIEW, Uri.parse(currentUrl)))
                        } catch (_: Exception) {}
                    },
                    onSubscribeRss = { rss ->
                        scope.launch {
                            newsRepository.addFeed(
                                name = (detectedRssTitle ?: pageTitle).ifBlank { currentDomain },
                                url = rss,
                                category = FeedCategory.Tech
                            )
                        }
                        showToast("Subscribed in News Hub!")
                    },
                    onToggleFullResearchMode = {
                        onToggleFullResearchMode?.invoke()
                        if (!isFullResearchModeExternal) isWideSideStudioVisible = true
                    },
                    onToggleWideStudio = { isWideSideStudioVisible = !isWideSideStudioVisible }
                )

                if (isLoading) {
                    LinearProgressIndicator(
                        progress = { loadProgress.coerceIn(0.08f, 1f) },
                        modifier = Modifier.fillMaxWidth().height(2.dp),
                        color = ThemeColors.accentCyan,
                        trackColor = Color.Transparent
                    )
                } else {
                    HorizontalDivider(color = Color.White.copy(alpha = 0.08f))
                }

                // Main Split Canvas ([Fixed Left Vertical Tabs] + Live WebView + [Docked Right Studio] with Floating Overlays)
                Box(modifier = Modifier.weight(1f).fillMaxWidth()) {
                    Row(modifier = Modifier.fillMaxSize()) {
                        if (isFixedVerticalTabs) {
                            PrismVerticalTabsSidebar(
                                tabs = tabs,
                                activeTabId = activeTab?.id,
                                liveWebViewCount = tabWebViews.size,
                                sleepTimeoutMinutes = settings.prismTabSleepMinutes,
                                savedTabUrlKeys = savedTabUrlKeys,
                                isFloating = false,
                                canPin = canPinVerticalTabs,
                                isPhotoViewerTabActive = isPhotoViewerTabActive,
                                isPhotoViewerPinned = isPhotoViewerPinned,
                                onOpenPhotoViewer = { isPhotoViewerTabActive = true },
                                onUnpinPhotoViewer = {
                                    prismRepository.setPhotoViewerPinned(false)
                                    isPhotoViewerTabActive = false
                                },
                                onSelectTab = ::selectTabWithVaultSync,
                                onCloseTab = { prismRepository.closeTab(it) },
                                onNewTab = { priv -> isPhotoViewerTabActive = false; prismRepository.openNewTab(isPrivate = priv) },
                                onDuplicateTab = { prismRepository.duplicateTab(it) },
                                onMoveTabByOffset = { id, delta -> prismRepository.moveTabByOffset(id, delta) },
                                onCloseOtherTabs = { prismRepository.closeOtherTabs(it) },
                                onSleepTab = { id ->
                                    sleepTab(id)
                                    showToast("Tab put to sleep")
                                },
                                onSelectSleepMinutes = { mins -> onUpdateSettings { it.copy(prismTabSleepMinutes = mins) } },
                                onSleepAllInactive = ::sleepAllInactiveTabs,
                                onTogglePin = {
                                    onUpdateSettings { it.copy(prismVerticalTabsPinned = false) }
                                    isRetractableVerticalDrawerOpen = true
                                },
                                onSwitchToHorizontal = {
                                    onUpdateSettings { it.copy(prismVerticalTabsEnabled = false) }
                                    isRetractableVerticalDrawerOpen = false
                                },
                                onCloseDrawer = { isRetractableVerticalDrawerOpen = false },
                                modifier = Modifier.width(222.dp).fillMaxHeight()
                            )
                            Box(modifier = Modifier.fillMaxHeight().width(1.dp).background(Color.White.copy(alpha = 0.10f)))
                        }

                        Box(modifier = Modifier.weight(1f).fillMaxHeight()) {
                        when {
                            isPhotoViewerTabActive -> {
                                PrismPhotoViewerView(
                                    prismRepository = prismRepository,
                                    showBackToBrowserButton = !isPhotoViewerPinned,
                                    onBackToBrowser = { isPhotoViewerTabActive = false },
                                    modifier = Modifier.fillMaxSize()
                                )
                            }

                            activeTab?.isStartPage != false -> {
                                PrismStartPage(
                                    pinnedSites = pinnedSites,
                                    recentClips = clips.take(5),
                                    clipboardCandidate = clipboardCandidate,
                                    isWide = isWideFoldable,
                                    onOpenUrl = ::navigateOmnibox,
                                    onSaveClipboard = { url ->
                                        prismRepository.dismissClipboardCandidate()
                                        prismRepository.saveLinkClip(url, PrismSearchEngine.extractCleanDomain(url))
                                        showToast("Saved Clipboard Link")
                                    },
                                    onDismissClipboard = { prismRepository.dismissClipboardCandidate() },
                                    onAddPinClick = { showAddPinDialog = true },
                                    onDeletePin = { prismRepository.deletePinnedSite(it) },
                                    onOpenAllClips = {
                                        activeStudioPaneTab = 1
                                        if (isWideFoldable) isWideSideStudioVisible = true else showStudioSheet = true
                                    }
                                )
                            }

                            isReaderMode -> {
                                PrismReaderCanvas(
                                    isExtracting = isExtractingReader,
                                    article = readerArticle
                                )
                            }

                            else -> {
                                BoxWithConstraints(modifier = Modifier.fillMaxSize()) {
                                    val density = LocalDensity.current
                                    val widthPx = with(density) { maxWidth.toPx() }
                                    val heightPx = with(density) { maxHeight.toPx() }

                                    AndroidView(
                                        factory = { ctx ->
                                            FrameLayout(ctx).apply {
                                                layoutParams = ViewGroup.LayoutParams(
                                                    ViewGroup.LayoutParams.MATCH_PARENT,
                                                    ViewGroup.LayoutParams.MATCH_PARENT
                                                )
                                            }
                                        },
                                        update = { container ->
                                            val currentTab = activeTab ?: return@AndroidView
                                            val targetId = currentTab.id
                                            val wv = tabWebViews[targetId] ?: WebView(container.context).apply {
                                                layoutParams = ViewGroup.LayoutParams(
                                                    ViewGroup.LayoutParams.MATCH_PARENT,
                                                    ViewGroup.LayoutParams.MATCH_PARENT
                                                )
                                                this.settings.javaScriptEnabled = true
                                                this.settings.domStorageEnabled = true
                                                this.settings.databaseEnabled = true
                                                this.settings.cacheMode = if (currentTab.isPrivate) WebSettings.LOAD_NO_CACHE else WebSettings.LOAD_DEFAULT
                                                this.settings.userAgentString = MOBILE_CHROME_UA
                                                this.settings.setSupportMultipleWindows(true)
                                                this.settings.javaScriptCanOpenWindowsAutomatically = true
                                                this.settings.mediaPlaybackRequiresUserGesture = false
                                                this.settings.setSupportZoom(true)
                                                this.settings.builtInZoomControls = true
                                                this.settings.displayZoomControls = false
                                                this.settings.textZoom = pageZoomPercent

                                                val cm = CookieManager.getInstance()
                                                cm.setAcceptCookie(true)
                                                cm.setAcceptThirdPartyCookies(this, true)

                                                addJavascriptInterface(
                                                    object {
                                                        @JavascriptInterface
                                                        fun onMetadata(title: String, ogImg: String, rssUrl: String, rssTitle: String) {
                                                            post {
                                                                if (activeTabId == targetId) {
                                                                    if (title.isNotBlank()) pageTitle = title
                                                                    ogImageUrl = ogImg.takeIf { it.isNotBlank() }
                                                                    detectedRssUrl = rssUrl.takeIf { it.isNotBlank() }
                                                                    detectedRssTitle = rssTitle.takeIf { it.isNotBlank() }
                                                                    prismRepository.updateActiveTabMetadata(
                                                                        title = title,
                                                                        detectedRssUrl = detectedRssUrl,
                                                                        detectedRssTitle = detectedRssTitle
                                                                    )
                                                                }
                                                            }
                                                        }

                                                        @JavascriptInterface
                                                        fun onSelection(text: String, cx: Float, topY: Float, bottomY: Float, vw: Float, vh: Float) {
                                                            post {
                                                                if (activeTabId == targetId) {
                                                                    selectionState = AndroidSelectionState(
                                                                        text = text,
                                                                        centerXRatio = (cx / max(1f, vw)).coerceIn(0.15f, 0.85f),
                                                                        topYRatio = (topY / max(1f, vh)).coerceIn(0.08f, 0.82f)
                                                                    )
                                                                }
                                                            }
                                                        }

                                                        @JavascriptInterface
                                                        fun onSelectionCleared() {
                                                            post {
                                                                if (activeTabId == targetId) selectionState = null
                                                            }
                                                        }

                                                        @JavascriptInterface
                                                        fun onImageCandidate(src: String, alt: String) {
                                                            post {
                                                                if (activeTabId == targetId) {
                                                                    haptic.performHapticFeedback(HapticFeedbackType.LongPress)
                                                                    imageCandidate = src to alt
                                                                }
                                                            }
                                                        }

                                                        @JavascriptInterface
                                                        fun onScroll(sy: Int) {
                                                            post {
                                                                if (activeTabId == targetId) {
                                                                    val delta = sy - lastScrollY
                                                                    if (sy > 90 && delta > 20 && !isBottomOmniboxCollapsed) {
                                                                        isBottomOmniboxCollapsed = true
                                                                    } else if ((delta < -16 || sy <= 40) && isBottomOmniboxCollapsed) {
                                                                        isBottomOmniboxCollapsed = false
                                                                    }
                                                                    lastScrollY = sy
                                                                    prismRepository.updateActiveTabMetadata(scrollY = sy)
                                                                }
                                                            }
                                                        }

                                                        @JavascriptInterface
                                                        fun onCapturedImage(reqId: String, dataUrl: String) {
                                                            post {
                                                                pendingImageCaptures.remove(reqId)?.complete(dataUrl)
                                                            }
                                                        }
                                                    },
                                                    "PrismBridge"
                                                )

                                                setDownloadListener { dlUrl, _, _, mimeType, _ ->
                                                    val lowerUrl = dlUrl.orEmpty().lowercase()
                                                    val isImageDl = (mimeType?.startsWith("image/", ignoreCase = true) == true) ||
                                                        listOf(".jpg", ".jpeg", ".png", ".webp", ".gif", ".avif", ".heic", ".bmp")
                                                            .any { lowerUrl.substringBefore('?').endsWith(it) }
                                                    if (isImageDl && !dlUrl.isNullOrBlank()) {
                                                        scope.launch {
                                                            captureAndSaveImageToVault(dlUrl, pageTitle, this@apply)
                                                        }
                                                    }
                                                }

                                                setOnLongClickListener {
                                                    val hit = this.hitTestResult
                                                    when (hit.type) {
                                                        WebView.HitTestResult.SRC_ANCHOR_TYPE -> {
                                                            val href = hit.extra
                                                            if (!href.isNullOrBlank()) {
                                                                haptic.performHapticFeedback(HapticFeedbackType.LongPress)
                                                                webContextTarget = AndroidContextMenuTarget(linkUrl = href)
                                                                true
                                                            } else false
                                                        }
                                                        WebView.HitTestResult.IMAGE_TYPE -> {
                                                            val img = hit.extra
                                                            if (!img.isNullOrBlank()) {
                                                                haptic.performHapticFeedback(HapticFeedbackType.LongPress)
                                                                imageCandidate = null
                                                                webContextTarget = AndroidContextMenuTarget(imageUrl = img)
                                                                true
                                                            } else false
                                                        }
                                                        WebView.HitTestResult.SRC_IMAGE_ANCHOR_TYPE -> {
                                                            val img = hit.extra
                                                            val handler = Handler(Looper.getMainLooper()) { m ->
                                                                val href = m.data.getString("url")
                                                                val src = m.data.getString("src") ?: img
                                                                if (!href.isNullOrBlank() || !src.isNullOrBlank()) {
                                                                    haptic.performHapticFeedback(HapticFeedbackType.LongPress)
                                                                    imageCandidate = null
                                                                    webContextTarget = AndroidContextMenuTarget(linkUrl = href, imageUrl = src)
                                                                }
                                                                true
                                                            }
                                                            this.requestFocusNodeHref(handler.obtainMessage())
                                                            true
                                                        }
                                                        else -> false
                                                    }
                                                }

                                                webViewClient = object : WebViewClient() {
                                                    override fun shouldOverrideUrlLoading(view: WebView?, request: WebResourceRequest?): Boolean {
                                                        val scheme = request?.url?.scheme?.lowercase().orEmpty()
                                                        return scheme !in setOf("https", "http", "about", "blob")
                                                    }

                                                    override fun shouldInterceptRequest(view: WebView?, request: WebResourceRequest?): WebResourceResponse? {
                                                        val reqUrl = request?.url?.toString().orEmpty()
                                                        if (PrismShieldRules.shouldBlockRequest(
                                                                requestUrl = reqUrl,
                                                                pageUrl = currentUrl,
                                                                shieldEnabled = settings.prismShieldEnabled,
                                                                allowlist = settings.prismShieldAllowlist
                                                            )
                                                        ) {
                                                            return WebResourceResponse("text/plain", "utf-8", 204, "No Content", emptyMap(), ByteArrayInputStream(ByteArray(0)))
                                                        }
                                                        return super.shouldInterceptRequest(view, request)
                                                    }

                                                    override fun onPageStarted(view: WebView?, url: String?, favicon: Bitmap?) {
                                                        if (activeTabId == targetId) {
                                                            isLoading = true
                                                            selectionState = null
                                                            if (!url.isNullOrBlank() && url != "about:blank") {
                                                                currentUrl = url
                                                                omniboxInput = url
                                                                prismRepository.updateActiveTabMetadata(url = url)
                                                            }
                                                        }
                                                    }

                                                    override fun onPageFinished(view: WebView?, url: String?) {
                                                        if (activeTabId == targetId) {
                                                            isLoading = false
                                                            canGoBack = view?.canGoBack() == true
                                                            canGoForward = view?.canGoForward() == true
                                                            prismRepository.recordHistoryVisit(url, view?.title, currentTab.isPrivate)
                                                        }
                                                        view?.evaluateJavascript(PRISM_OBSERVER_JS, null)
                                                        if (currentTab.scrollY > 0) {
                                                            view?.evaluateJavascript("window.scrollTo(0, ${currentTab.scrollY});", null)
                                                        }
                                                        CookieManager.getInstance().flush()
                                                    }
                                                }

                                                webChromeClient = object : WebChromeClient() {
                                                    override fun onProgressChanged(view: WebView?, newProgress: Int) {
                                                        if (activeTabId == targetId) {
                                                            loadProgress = newProgress / 100f
                                                        }
                                                    }

                                                    override fun onReceivedTitle(view: WebView?, title: String?) {
                                                        if (!title.isNullOrBlank() && activeTabId == targetId) {
                                                            pageTitle = title
                                                            prismRepository.updateActiveTabMetadata(title = title)
                                                        }
                                                    }

                                                    override fun onCreateWindow(
                                                        view: WebView?,
                                                        isDialog: Boolean,
                                                        isUserGesture: Boolean,
                                                        resultMsg: Message?
                                                    ): Boolean {
                                                        if (!isUserGesture || resultMsg == null) return false
                                                        val hit = view?.hitTestResult
                                                        val extra = hit?.extra
                                                        if ((hit?.type == WebView.HitTestResult.SRC_ANCHOR_TYPE || hit?.type == WebView.HitTestResult.SRC_IMAGE_ANCHOR_TYPE) &&
                                                            !extra.isNullOrBlank() &&
                                                            (extra.startsWith("http://") || extra.startsWith("https://")) &&
                                                            !isAndroidOAuthUrl(extra)
                                                        ) {
                                                            val selectNow = !settings.prismOpenNewTabsInBackground
                                                            prismRepository.openNewTab(url = extra, isPrivate = currentTab.isPrivate, selectImmediately = selectNow)
                                                            if (!selectNow) showToast("Opened in Background Tab")
                                                            return false
                                                        }
                                                        oauthPopupTransport = resultMsg
                                                        return true
                                                    }
                                                }

                                                tabWebViews[targetId] = this
                                                prismRepository.markTabHibernated(targetId, false)
                                                if (currentTab.url.isNotBlank()) loadUrl(currentTab.url)
                                            }

                                            if (wv.parent !== container) {
                                                (wv.parent as? ViewGroup)?.removeView(wv)
                                                container.addView(wv)
                                            }
                                            for (i in 0 until container.childCount) {
                                                val child = container.getChildAt(i)
                                                if (child === wv) {
                                                    if (child.visibility != View.VISIBLE) {
                                                        child.visibility = View.VISIBLE
                                                        (child as? WebView)?.onResume()
                                                    }
                                                } else if (child.visibility != View.GONE) {
                                                    child.visibility = View.GONE
                                                    (child as? WebView)?.onPause()
                                                }
                                            }
                                            canGoBack = wv.canGoBack()
                                            canGoForward = wv.canGoForward()
                                            if (wv.settings.textZoom != pageZoomPercent) {
                                                wv.settings.textZoom = pageZoomPercent
                                            }
                                        },
                                        modifier = Modifier.fillMaxSize()
                                    )

                                    if (isStandaloneImagePage && currentUrl.isNotBlank()) {
                                        Row(
                                            modifier = Modifier
                                                .align(Alignment.TopEnd)
                                                .padding(12.dp)
                                                .clip(CircleShape)
                                                .background(ThemeColors.panelElevated.copy(alpha = 0.90f))
                                                .border(1.dp, ThemeColors.accentCyan.copy(alpha = 0.55f), CircleShape)
                                                .clickable {
                                                    inspectedImageRequest = (pageTitle.ifBlank { "Image Preview" }) to currentUrl
                                                }
                                                .padding(horizontal = 12.dp, vertical = 7.dp),
                                            horizontalArrangement = Arrangement.spacedBy(6.dp),
                                            verticalAlignment = Alignment.CenterVertically
                                        ) {
                                            Icon(Icons.Rounded.Crop, null, tint = ThemeColors.accentCyan, modifier = Modifier.size(14.dp))
                                            Text("Inspect / Rotate / Crop", color = Color.White, fontSize = 11.5.sp, fontWeight = FontWeight.SemiBold)
                                        }
                                    }

                                    // Floating Selection Pill
                                    selectionState?.let { sel ->
                                        val pillX = ((widthPx * sel.centerXRatio) - with(density) { 125.dp.toPx() }).roundToInt().coerceAtLeast(16)
                                        val pillY = (heightPx * sel.topYRatio - with(density) { 46.dp.toPx() }).roundToInt().coerceAtLeast(16)
                                        Row(
                                            modifier = Modifier
                                                .offset { IntOffset(pillX, pillY) }
                                                .clip(CircleShape)
                                                .background(ThemeColors.panelSurface.copy(alpha = 0.96f))
                                                .border(1.dp, Color.White.copy(alpha = 0.22f), CircleShape)
                                                .padding(5.dp),
                                            horizontalArrangement = Arrangement.spacedBy(6.dp)
                                        ) {
                                            PrismPillChip("Quote", ThemeColors.accentCyan, Color.Black) {
                                                prismRepository.saveQuoteClip(sel.text, currentUrl, pageTitle)
                                                selectionState = null
                                                showToast("Saved Quote to Vault")
                                            }
                                            PrismPillChip("→ TagDoS", Color(0xFFFFB300).copy(alpha = 0.2f), Color(0xFFFFB300)) {
                                                prismRepository.saveQuoteClip(sel.text, currentUrl, pageTitle)
                                                tagdosRepository.createQuickNote(
                                                    title = "💎 $pageTitle",
                                                    content = "> ${sel.text}\n\n🔗 $currentUrl\n#prism"
                                                )
                                                selectionState = null
                                                showToast("Sent Quote to TagDoS (#prism)")
                                            }
                                            PrismPillChip("→ Poesis", Color(0xFFC4B5FD).copy(alpha = 0.2f), Color(0xFFC4B5FD)) {
                                                scope.launch {
                                                    val clipRepo = com.intellidream.daily.database.PoesisRepository(context)
                                                    clipRepo.upsertEntry(
                                                        com.intellidream.daily.model.PoesisEntry(
                                                            entryKind = com.intellidream.daily.model.PoesisEntryKind.JOURNAL,
                                                            title = pageTitle.ifBlank { "Reflection" },
                                                            subtitle = "“${sel.text.take(260)}”",
                                                            tags = listOf("prism")
                                                        )
                                                    )
                                                }
                                                selectionState = null
                                                showToast("Sent Quote to Poesis")
                                            }
                                            PrismPillChip("Explain", Color(0xFFA855F7).copy(alpha = 0.2f), Color(0xFFA855F7)) {
                                                val txt = sel.text
                                                selectionState = null
                                                activeStudioPaneTab = 0
                                                if (isWideFoldable) isWideSideStudioVisible = true else showStudioSheet = true
                                                executeCoPilotAction(PrismCoPilotAction.ExplainSelection, txt)
                                            }
                                        }
                                    }

                                    // Long-Press Image Save Banner
                                    imageCandidate?.let { (imgSrc, imgAlt) ->
                                        Row(
                                            modifier = Modifier
                                                .align(Alignment.TopCenter)
                                                .padding(14.dp)
                                                .clip(CircleShape)
                                                .background(ThemeColors.panelSurface.copy(alpha = 0.95f))
                                                .border(1.dp, Color(0xFF10B981).copy(alpha = 0.45f), CircleShape)
                                                .padding(horizontal = 14.dp, vertical = 8.dp),
                                            horizontalArrangement = Arrangement.spacedBy(10.dp),
                                            verticalAlignment = Alignment.CenterVertically
                                        ) {
                                            Icon(Icons.Rounded.Image, null, tint = Color(0xFF10B981), modifier = Modifier.size(16.dp))
                                            Text("Save Image to Prism Vault?", color = Color.White, fontSize = 12.sp, fontWeight = FontWeight.SemiBold)
                                            PrismPillChip("Save", Color(0xFF10B981), Color.Black) {
                                                imageCandidate = null
                                                scope.launch {
                                                    captureAndSaveImageToVault(imgSrc, imgAlt.ifBlank { pageTitle }, currentActiveWebView())
                                                }
                                            }
                                            Icon(
                                                Icons.Rounded.Close,
                                                contentDescription = "Dismiss",
                                                tint = Color.White.copy(alpha = 0.65f),
                                                modifier = Modifier.size(16.dp).clickable { imageCandidate = null }
                                            )
                                        }
                                    }

                                    // Interactive Viewport Region Crop Overlay
                                    if (isRegionCropMode) {
                                        Box(
                                            modifier = Modifier
                                                .fillMaxSize()
                                                .background(Color.Black.copy(alpha = 0.26f))
                                                .pointerInput(Unit) {
                                                    detectDragGestures(
                                                        onDragStart = { start ->
                                                            cropStart = start
                                                            cropEnd = start
                                                        },
                                                        onDrag = { change, _ ->
                                                            cropEnd = change.position
                                                        },
                                                        onDragEnd = {
                                                            val s = cropStart
                                                            val e = cropEnd
                                                            isRegionCropMode = false
                                                            cropStart = null
                                                            cropEnd = null
                                                            val wv = currentActiveWebView()
                                                            if (s != null && e != null && wv != null && wv.width > 10 && wv.height > 10) {
                                                                val left = min(s.x, e.x).roundToInt().coerceIn(0, wv.width - 1)
                                                                val top = min(s.y, e.y).roundToInt().coerceIn(0, wv.height - 1)
                                                                val rw = abs(e.x - s.x).roundToInt().coerceAtMost(wv.width - left)
                                                                val rh = abs(e.y - s.y).roundToInt().coerceAtMost(wv.height - top)
                                                                if (rw > 20 && rh > 20) {
                                                                    val fullBmp = Bitmap.createBitmap(wv.width, wv.height, Bitmap.Config.ARGB_8888)
                                                                    wv.draw(Canvas(fullBmp))
                                                                    val cropped = Bitmap.createBitmap(fullBmp, left, top, rw, rh)
                                                                    scope.launch {
                                                                        prismRepository.saveImageClip(
                                                                            bitmap = cropped,
                                                                            sourceUrl = currentUrl,
                                                                            title = "${pageTitle.ifBlank { "Visual Crop" }} (Snapshot)",
                                                                            tags = listOf("snapshot")
                                                                        )
                                                                        showToast("Visual Region Saved to Vault")
                                                                    }
                                                                }
                                                            }
                                                        }
                                                    )
                                                }
                                        ) {
                                            val s = cropStart
                                            val e = cropEnd
                                            if (s != null && e != null) {
                                                ComposeCanvas(modifier = Modifier.fillMaxSize()) {
                                                    val tl = Offset(min(s.x, e.x), min(s.y, e.y))
                                                    val sz = Size(abs(e.x - s.x), abs(e.y - s.y))
                                                    drawRect(Color(0xFF00E5FF).copy(alpha = 0.15f), topLeft = tl, size = sz)
                                                    drawRect(
                                                        Color(0xFF00E5FF),
                                                        topLeft = tl,
                                                        size = sz,
                                                        style = Stroke(width = 4f, pathEffect = PathEffect.dashPathEffect(floatArrayOf(14f, 10f)))
                                                    )
                                                }
                                            }
                                            Row(
                                                modifier = Modifier
                                                    .align(Alignment.TopCenter)
                                                    .padding(top = 12.dp)
                                                    .clip(CircleShape)
                                                    .background(Color.Black.copy(alpha = 0.85f))
                                                    .padding(horizontal = 14.dp, vertical = 8.dp),
                                                horizontalArrangement = Arrangement.spacedBy(8.dp),
                                                verticalAlignment = Alignment.CenterVertically
                                            ) {
                                                Icon(Icons.Rounded.Crop, null, tint = ThemeColors.accentCyan, modifier = Modifier.size(15.dp))
                                                Text("Drag region to capture", color = Color.White, fontSize = 12.sp, fontWeight = FontWeight.SemiBold)
                                                Text(
                                                    "Cancel",
                                                    color = ThemeColors.accentCyan,
                                                    fontSize = 12.sp,
                                                    fontWeight = FontWeight.Bold,
                                                    modifier = Modifier.clickable { isRegionCropMode = false }
                                                )
                                            }
                                        }
                                    }
                                }
                            }
                        }
                    }

                    // Docked 35% Right Studio Pane on Unfolded Foldable / Tablet when not floating
                    if (isWideFoldable && isWideSideStudioVisible && !isFloatingStudio) {
                        Box(modifier = Modifier.fillMaxHeight().width(1.dp).background(Color.White.copy(alpha = 0.10f)))
                        PrismStudioContent(
                            activeTab = activeStudioPaneTab,
                            onSelectTab = { activeStudioPaneTab = it },
                            clips = clips,
                            turns = turns,
                            isGeneratingTurn = isGeneratingTurn,
                            currentUrl = currentUrl,
                            pageTitle = pageTitle,
                            prismRepository = prismRepository,
                            onRunCoPilotAction = { executeCoPilotAction(it) },
                            onSubmitCustomQuestion = { q ->
                                isGeneratingTurn = true
                                scope.launch {
                                    val (bodyText, selText) = extractDomContext()
                                    val turn = prismRemoteService.askCoPilotQuestion(q, pageTitle, currentUrl, bodyText, selText, settings.geminiApiKey)
                                    turns.add(0, turn)
                                    isGeneratingTurn = false
                                }
                            },
                            onSendClipToTagdos = { clip ->
                                val tagFooter = (listOf("prism") + clip.tags).distinct().joinToString(" ") { "#$it" }
                                tagdosRepository.createQuickNote(
                                    title = "💎 ${clip.title}",
                                    content = "${if (clip.contentText.isNotBlank()) "> ${clip.contentText}\n\n" else ""}🔗 ${clip.sourceUrl}\n$tagFooter"
                                )
                                showToast("Mirrored to TagDoS (#prism)")
                            },
                            onSendTasksToTagdos = { tasksList ->
                                tagdosRepository.createQuickNote(
                                    title = "🎯 Tasks: $pageTitle",
                                    content = tasksList.joinToString("\n") { "- [ ] $it" } + "\n\n🔗 $currentUrl\n#prism #tasks"
                                )
                                showToast("Sent Tasks to TagDoS")
                            },
                            onSendToReadLater = { clip ->
                                scope.launch {
                                    newsRepository.toggleReadLater(
                                        NewsArticle(
                                            title = clip.title,
                                            link = clip.sourceUrl,
                                            description = clip.contentText,
                                            publicationName = clip.domain
                                        )
                                    )
                                    showToast("Added to News Read Later")
                                }
                            },
                            onOpenUrl = ::navigateOmnibox,
                            onOpenPhotoViewer = { isPhotoViewerTabActive = true },
                            onOpenHistory = { showHistorySheet = true },
                            onOpenTrash = {
                                showTrashSheet = true
                                prismRepository.loadRemoteTrash()
                            },
                            onClose = { isWideSideStudioVisible = false },
                            canToggleFloatingMode = canToggleFloatingMode,
                            isFloatingMode = false,
                            onToggleFloatingMode = { studioFloatOverride = true },
                            modifier = Modifier.weight(0.36f).fillMaxHeight()
                        )
                    }
                    }

                    // Floating Retractable Left Vertical Tabs Overlay
                    if (isFloatingVerticalTabs && isRetractableVerticalDrawerOpen) {
                        Box(
                            modifier = Modifier
                                .fillMaxSize()
                                .background(Color.Black.copy(alpha = 0.32f))
                                .clickable(
                                    interactionSource = remember { MutableInteractionSource() },
                                    indication = null
                                ) { isRetractableVerticalDrawerOpen = false }
                        )
                        Box(
                            modifier = Modifier
                                .align(Alignment.CenterStart)
                                .widthIn(min = 210.dp, max = 268.dp)
                                .fillMaxHeight()
                                .padding(10.dp)
                                .shadow(16.dp, RoundedCornerShape(18.dp))
                                .clip(RoundedCornerShape(18.dp))
                                .border(1.dp, Color.White.copy(alpha = 0.16f), RoundedCornerShape(18.dp))
                                .clickable(
                                    interactionSource = remember { MutableInteractionSource() },
                                    indication = null
                                ) {}
                        ) {
                            PrismVerticalTabsSidebar(
                                tabs = tabs,
                                activeTabId = activeTab?.id,
                                liveWebViewCount = tabWebViews.size,
                                sleepTimeoutMinutes = settings.prismTabSleepMinutes,
                                savedTabUrlKeys = savedTabUrlKeys,
                                isFloating = true,
                                canPin = canPinVerticalTabs,
                                isPhotoViewerTabActive = isPhotoViewerTabActive,
                                isPhotoViewerPinned = isPhotoViewerPinned,
                                onOpenPhotoViewer = {
                                    isPhotoViewerTabActive = true
                                    isRetractableVerticalDrawerOpen = false
                                },
                                onUnpinPhotoViewer = {
                                    prismRepository.setPhotoViewerPinned(false)
                                    isPhotoViewerTabActive = false
                                },
                                onSelectTab = {
                                    selectTabWithVaultSync(it)
                                    isRetractableVerticalDrawerOpen = false
                                },
                                onCloseTab = { prismRepository.closeTab(it) },
                                onNewTab = { priv ->
                                    isPhotoViewerTabActive = false
                                    prismRepository.openNewTab(isPrivate = priv)
                                    isRetractableVerticalDrawerOpen = false
                                },
                                onDuplicateTab = { prismRepository.duplicateTab(it) },
                                onMoveTabByOffset = { id, delta -> prismRepository.moveTabByOffset(id, delta) },
                                onCloseOtherTabs = { prismRepository.closeOtherTabs(it) },
                                onSleepTab = { id ->
                                    sleepTab(id)
                                    showToast("Tab put to sleep")
                                },
                                onSelectSleepMinutes = { mins -> onUpdateSettings { it.copy(prismTabSleepMinutes = mins) } },
                                onSleepAllInactive = ::sleepAllInactiveTabs,
                                onTogglePin = {
                                    onUpdateSettings { it.copy(prismVerticalTabsPinned = true) }
                                    isRetractableVerticalDrawerOpen = false
                                },
                                onSwitchToHorizontal = {
                                    onUpdateSettings { it.copy(prismVerticalTabsEnabled = false) }
                                    isRetractableVerticalDrawerOpen = false
                                },
                                onCloseDrawer = { isRetractableVerticalDrawerOpen = false },
                                modifier = Modifier.fillMaxSize()
                            )
                        }
                    }

                    // Floating Liquid Glass Studio Pane (Half-Pane Foldable / Narrow Wide Mode)
                    if (isWideFoldable && isWideSideStudioVisible && isFloatingStudio) {
                        Box(
                            modifier = Modifier
                                .fillMaxSize()
                                .background(Color.Black.copy(alpha = 0.32f))
                                .clickable(
                                    interactionSource = remember { MutableInteractionSource() },
                                    indication = null
                                ) { isWideSideStudioVisible = false }
                        )
                        Box(
                            modifier = Modifier
                                .align(Alignment.CenterEnd)
                                .widthIn(min = 300.dp, max = 380.dp)
                                .fillMaxHeight()
                                .padding(10.dp)
                                .shadow(16.dp, RoundedCornerShape(18.dp))
                                .clip(RoundedCornerShape(18.dp))
                                .border(1.dp, Color.White.copy(alpha = 0.16f), RoundedCornerShape(18.dp))
                                .clickable(
                                    interactionSource = remember { MutableInteractionSource() },
                                    indication = null
                                ) {}
                        ) {
                            PrismStudioContent(
                                activeTab = activeStudioPaneTab,
                                onSelectTab = { activeStudioPaneTab = it },
                                clips = clips,
                                turns = turns,
                                isGeneratingTurn = isGeneratingTurn,
                                currentUrl = currentUrl,
                                pageTitle = pageTitle,
                                prismRepository = prismRepository,
                                onRunCoPilotAction = { executeCoPilotAction(it) },
                                onSubmitCustomQuestion = { q ->
                                    isGeneratingTurn = true
                                    scope.launch {
                                        val (bodyText, selText) = extractDomContext()
                                        val turn = prismRemoteService.askCoPilotQuestion(q, pageTitle, currentUrl, bodyText, selText, settings.geminiApiKey)
                                        turns.add(0, turn)
                                        isGeneratingTurn = false
                                    }
                                },
                                onSendClipToTagdos = { clip ->
                                    val tagFooter = (listOf("prism") + clip.tags).distinct().joinToString(" ") { "#$it" }
                                    tagdosRepository.createQuickNote(
                                        title = "💎 ${clip.title}",
                                        content = "${if (clip.contentText.isNotBlank()) "> ${clip.contentText}\n\n" else ""}🔗 ${clip.sourceUrl}\n$tagFooter"
                                    )
                                    showToast("Mirrored to TagDoS (#prism)")
                                },
                                onSendTasksToTagdos = { tasksList ->
                                    tagdosRepository.createQuickNote(
                                        title = "🎯 Tasks: $pageTitle",
                                        content = tasksList.joinToString("\n") { "- [ ] $it" } + "\n\n🔗 $currentUrl\n#prism #tasks"
                                    )
                                    showToast("Sent Tasks to TagDoS")
                                },
                                onSendToReadLater = { clip ->
                                    scope.launch {
                                        newsRepository.toggleReadLater(
                                            NewsArticle(
                                                title = clip.title,
                                                link = clip.sourceUrl,
                                                description = clip.contentText,
                                                publicationName = clip.domain
                                            )
                                        )
                                        showToast("Added to News Read Later")
                                    }
                                },
                                onOpenUrl = ::navigateOmnibox,
                                onOpenPhotoViewer = {
                                    isPhotoViewerTabActive = true
                                    isWideSideStudioVisible = false
                                },
                                onOpenHistory = { showHistorySheet = true },
                                onOpenTrash = {
                                    showTrashSheet = true
                                    prismRepository.loadRemoteTrash()
                                },
                                onClose = { isWideSideStudioVisible = false },
                                canToggleFloatingMode = canToggleFloatingMode,
                                isFloatingMode = true,
                                onToggleFloatingMode = { studioFloatOverride = false },
                                modifier = Modifier.fillMaxSize()
                            )
                        }
                    }
                }
            }

            // Bottom Liquid Glass Thumb Omnibox + Autocomplete on Compact Smartphones (`Trapper`)
            val omniboxSuggestions = remember(omniboxInput, isOmniboxFocused, clips, pinnedSites, historyEntries) {
                if (isOmniboxFocused) prismRepository.omniboxSuggestions(omniboxInput, limit = 5) else emptyList()
            }

            if (isWideFoldable && omniboxSuggestions.isNotEmpty()) {
                AndroidOmniboxSuggestionCard(
                    suggestions = omniboxSuggestions,
                    onSelect = { item ->
                        isOmniboxFocused = false
                        focusManager.clearFocus()
                        navigateOmnibox(item.url)
                    },
                    onForget = { item ->
                        prismRepository.forgetAutocompleteSuggestion(item)
                        showToast(if (item.source == PrismSuggestionSource.History) "Removed from History" else "Hidden from Autocomplete")
                    },
                    modifier = Modifier
                        .align(Alignment.TopCenter)
                        .padding(top = 60.dp, start = 16.dp, end = 16.dp)
                        .widthIn(max = 520.dp)
                )
            }

            if (!isWideFoldable) {
                Column(
                    modifier = Modifier
                        .align(Alignment.BottomCenter)
                        .navigationBarsPadding()
                        .padding(horizontal = 14.dp, vertical = 10.dp),
                    verticalArrangement = Arrangement.spacedBy(8.dp)
                ) {
                    if (omniboxSuggestions.isNotEmpty()) {
                        AndroidOmniboxSuggestionCard(
                            suggestions = omniboxSuggestions,
                            onSelect = { item ->
                                isOmniboxFocused = false
                                focusManager.clearFocus()
                                navigateOmnibox(item.url)
                            },
                            onForget = { item ->
                                prismRepository.forgetAutocompleteSuggestion(item)
                                showToast(if (item.source == PrismSuggestionSource.History) "Removed from History" else "Hidden from Autocomplete")
                            },
                            modifier = Modifier.fillMaxWidth()
                        )
                    }

                    PrismCompactBottomOmnibox(
                        isCollapsed = isBottomOmniboxCollapsed && currentUrl.isNotBlank(),
                        isPrivateTab = activeTab?.isPrivate == true,
                        currentDomain = currentDomain,
                        omniboxInput = omniboxInput,
                        onOmniboxChange = { omniboxInput = it },
                        onOmniboxFocusChange = { isOmniboxFocused = it },
                        onSubmit = {
                            isOmniboxFocused = false
                            focusManager.clearFocus()
                            navigateOmnibox(omniboxInput)
                        },
                        canGoBack = canGoBack || isReaderMode,
                        isLoading = isLoading,
                        isShieldActive = isShieldActiveForDomain,
                        isBookmarked = prismRepository.activeClipMatchingUrl(currentUrl) != null,
                        clipsCount = clips.size,
                        hasLoadedUrl = currentUrl.isNotBlank(),
                        onExpand = { isBottomOmniboxCollapsed = false },
                        onBack = { if (isReaderMode) isReaderMode = false else currentActiveWebView()?.goBack() },
                        onToggleShield = ::toggleShieldForDomain,
                        onBookmark = ::toggleSaveCurrentUrlInVaultAndroid,
                        onSwipeTab = { delta ->
                            if (delta < 0) prismRepository.selectNextTab() else prismRepository.selectPreviousTab()
                        },
                        onReload = {
                            val wv = currentActiveWebView()
                            if (isLoading) wv?.stopLoading() else wv?.reload()
                        },
                        onOpenStudio = { showStudioSheet = true },
                        modifier = Modifier.fillMaxWidth()
                    )
                }
            }

            // Toast Pill
            AnimatedVisibility(
                visible = toastMessage != null,
                modifier = Modifier
                    .align(Alignment.BottomCenter)
                    .padding(bottom = if (isWideFoldable) 24.dp else 78.dp)
            ) {
                Box(
                    modifier = Modifier
                        .clip(CircleShape)
                        .background(Color.Black.copy(alpha = 0.88f))
                        .border(1.dp, ThemeColors.accentCyan.copy(alpha = 0.45f), CircleShape)
                        .padding(horizontal = 14.dp, vertical = 8.dp)
                ) {
                    Text(toastMessage.orEmpty(), color = Color.White, fontSize = 12.sp, fontWeight = FontWeight.SemiBold)
                }
            }
        }
    }

    // Compact Phone Bottom Sheet for Studio (`Co-Pilot` + `Vault`)
    if (showStudioSheet) {
        ModalBottomSheet(
            onDismissRequest = { showStudioSheet = false },
            sheetState = rememberModalBottomSheetState(skipPartiallyExpanded = false),
            containerColor = if (LocalDailySkin.current.isLcars) Color.Black else ThemeColors.panelSurface
        ) {
            PrismStudioContent(
                activeTab = activeStudioPaneTab,
                onSelectTab = { activeStudioPaneTab = it },
                clips = clips,
                turns = turns,
                isGeneratingTurn = isGeneratingTurn,
                currentUrl = currentUrl,
                pageTitle = pageTitle,
                prismRepository = prismRepository,
                onRunCoPilotAction = { executeCoPilotAction(it) },
                onSubmitCustomQuestion = { q ->
                    isGeneratingTurn = true
                    scope.launch {
                        val (bodyText, selText) = extractDomContext()
                        val turn = prismRemoteService.askCoPilotQuestion(q, pageTitle, currentUrl, bodyText, selText, settings.geminiApiKey)
                        turns.add(0, turn)
                        isGeneratingTurn = false
                    }
                },
                onSendClipToTagdos = { clip ->
                    val tagFooter = (listOf("prism") + clip.tags).distinct().joinToString(" ") { "#$it" }
                    tagdosRepository.createQuickNote(
                        title = "💎 ${clip.title}",
                        content = "${if (clip.contentText.isNotBlank()) "> ${clip.contentText}\n\n" else ""}🔗 ${clip.sourceUrl}\n$tagFooter"
                    )
                    showToast("Mirrored to TagDoS (#prism)")
                },
                onSendTasksToTagdos = { tasksList ->
                    tagdosRepository.createQuickNote(
                        title = "🎯 Tasks: $pageTitle",
                        content = tasksList.joinToString("\n") { "- [ ] $it" } + "\n\n🔗 $currentUrl\n#prism #tasks"
                    )
                    showToast("Sent Tasks to TagDoS")
                },
                onSendToReadLater = { clip ->
                    scope.launch {
                        newsRepository.toggleReadLater(
                            NewsArticle(
                                title = clip.title,
                                link = clip.sourceUrl,
                                description = clip.contentText,
                                publicationName = clip.domain
                            )
                        )
                        showToast("Added to News Read Later")
                    }
                },
                onOpenUrl = {
                    showStudioSheet = false
                    navigateOmnibox(it)
                },
                onOpenPhotoViewer = {
                    showStudioSheet = false
                    isPhotoViewerTabActive = true
                },
                onOpenHistory = {
                    showStudioSheet = false
                    showHistorySheet = true
                },
                onOpenTrash = {
                    showStudioSheet = false
                    showTrashSheet = true
                    prismRepository.loadRemoteTrash()
                },
                onClose = { showStudioSheet = false },
                modifier = Modifier.fillMaxWidth().heightIn(min = 420.dp, max = 680.dp)
            )
        }
    }

    // OAuth Popup Dialog (`window.open` SSO flows)
    oauthPopupTransport?.let { msg ->
        fun closeOAuthAndRefreshMain() {
            oauthPopupTransport = null
            try {
                CookieManager.getInstance().flush()
                currentActiveWebView()?.reload()
            } catch (_: Exception) {}
        }

        Dialog(
            onDismissRequest = { closeOAuthAndRefreshMain() },
            properties = DialogProperties(usePlatformDefaultWidth = false)
        ) {
            Box(
                modifier = Modifier
                    .widthIn(max = 640.dp)
                    .fillMaxWidth(0.94f)
                    .fillMaxHeight(0.86f)
                    .clip(RoundedCornerShape(22.dp))
                    .background(ThemeColors.panelElevated)
            ) {
                Column(modifier = Modifier.fillMaxSize()) {
                    Row(
                        modifier = Modifier.fillMaxWidth().padding(12.dp),
                        horizontalArrangement = Arrangement.SpaceBetween,
                        verticalAlignment = Alignment.CenterVertically
                    ) {
                        Text("Sign In", color = Color.White, fontSize = 14.sp, fontWeight = FontWeight.Bold)
                        Text(
                            "Done",
                            color = ThemeColors.accentCyan,
                            fontSize = 13.sp,
                            fontWeight = FontWeight.SemiBold,
                            modifier = Modifier.clickable { closeOAuthAndRefreshMain() }
                        )
                    }
                    AndroidView(
                        factory = { ctx ->
                            WebView(ctx).apply {
                                this.settings.javaScriptEnabled = true
                                this.settings.domStorageEnabled = true
                                this.settings.userAgentString = MOBILE_CHROME_UA
                                CookieManager.getInstance().setAcceptThirdPartyCookies(this, true)
                                webViewClient = object : WebViewClient() {
                                    override fun onPageFinished(view: WebView?, url: String?) {
                                        CookieManager.getInstance().flush()
                                        if (isAndroidOAuthCompletionUrl(url)) {
                                            closeOAuthAndRefreshMain()
                                        }
                                    }
                                }
                                webChromeClient = object : WebChromeClient() {
                                    override fun onCloseWindow(window: WebView?) {
                                        closeOAuthAndRefreshMain()
                                    }
                                }
                                val transport = msg.obj as? WebView.WebViewTransport
                                transport?.webView = this
                                msg.sendToTarget()
                            }
                        },
                        modifier = Modifier.weight(1f).fillMaxWidth()
                    )
                }
            }
        }
    }

    webContextTarget?.let { target ->
        ModalBottomSheet(
            onDismissRequest = { webContextTarget = null },
            containerColor = ThemeColors.panelElevated
        ) {
            Column(
                modifier = Modifier
                    .fillMaxWidth()
                    .navigationBarsPadding()
                    .padding(horizontal = 18.dp, vertical = 8.dp),
                verticalArrangement = Arrangement.spacedBy(8.dp)
            ) {
                val headerLabel = target.linkUrl ?: target.imageUrl ?: "Prism Actions"
                Text(
                    headerLabel,
                    color = ThemeColors.textSecondary,
                    fontSize = 11.5.sp,
                    maxLines = 1,
                    overflow = TextOverflow.Ellipsis
                )
                HorizontalDivider(color = Color.White.copy(alpha = 0.08f))

                target.linkUrl?.let { link ->
                    val linkPrivate = activeTab?.isPrivate == true
                    PrismContextSheetRow(Icons.AutoMirrored.Rounded.OpenInNew, "Open Link in New Tab", ThemeColors.accentCyan) {
                        webContextTarget = null
                        val selectNow = !settings.prismOpenNewTabsInBackground
                        prismRepository.openNewTab(url = link, isPrivate = linkPrivate, selectImmediately = selectNow)
                        if (!selectNow) showToast("Opened in Background Tab")
                    }
                    PrismContextSheetRow(Icons.Rounded.Layers, "Open Link in Background Tab", Color.White) {
                        webContextTarget = null
                        prismRepository.openNewTab(url = link, isPrivate = linkPrivate, selectImmediately = false)
                        showToast("Opened in Background Tab")
                    }
                    PrismContextSheetRow(Icons.Rounded.VisibilityOff, "Open Link in Private Tab", Color(0xFFA855F7)) {
                        webContextTarget = null
                        prismRepository.openNewTab(url = link, isPrivate = true, selectImmediately = true)
                    }
                    PrismContextSheetRow(Icons.Rounded.Bookmark, "Save Link to Prism Vault", ThemeColors.accentCyan) {
                        webContextTarget = null
                        prismRepository.saveLinkClip(url = link, title = PrismSearchEngine.extractCleanDomain(link), previewImageUrl = ogImageUrl)
                        showToast("Saved Link to Prism Vault")
                    }
                    PrismContextSheetRow(Icons.Rounded.ContentCopy, "Copy Link", Color.White.copy(alpha = 0.85f)) {
                        webContextTarget = null
                        val cm = context.getSystemService(Context.CLIPBOARD_SERVICE) as? ClipboardManager
                        cm?.setPrimaryClip(ClipData.newPlainText("URL", link))
                        showToast("Copied Link")
                    }
                }

                target.imageUrl?.let { imgSrc ->
                    val imgPrivate = activeTab?.isPrivate == true
                    PrismContextSheetRow(Icons.Rounded.Image, "Save Image to Prism Vault", Color(0xFF10B981)) {
                        webContextTarget = null
                        scope.launch {
                            captureAndSaveImageToVault(imgSrc, pageTitle, currentActiveWebView())
                        }
                    }
                    PrismContextSheetRow(Icons.Rounded.Download, "Save Copy", ThemeColors.accentCyan) {
                        webContextTarget = null
                        scope.launch {
                            val raw = captureImageBytes(imgSrc, currentActiveWebView())
                            val bmp = raw?.let { BitmapFactory.decodeByteArray(it, 0, it.size) }
                            val saved = if (bmp != null) {
                                withContext(Dispatchers.IO) { saveBitmapToGalleryAndroid(context, bmp, pageTitle.ifBlank { "prism_image" }) }
                            } else false
                            showToast(if (saved) "Saved Copy to Pictures/DailyPrism" else "Could not save image copy")
                        }
                    }
                    PrismContextSheetRow(Icons.Rounded.OpenInFull, "Open Image in New Tab", ThemeColors.accentCyan) {
                        webContextTarget = null
                        val selectNow = !settings.prismOpenNewTabsInBackground
                        prismRepository.openNewTab(url = imgSrc, title = "Image", isPrivate = imgPrivate, selectImmediately = selectNow)
                        if (!selectNow) showToast("Opened Image in Background Tab")
                    }
                    PrismContextSheetRow(Icons.Rounded.Crop, "Inspect / Rotate / Crop Image", Color.White) {
                        webContextTarget = null
                        inspectedImageRequest = pageTitle.ifBlank { "Web Image" } to imgSrc
                    }
                }

                Spacer(modifier = Modifier.height(10.dp))
            }
        }
    }

    if (showHistorySheet) {
        var historySearch by remember { mutableStateOf("") }
        var showClearMenu by remember { mutableStateOf(false) }
        val filteredHistory = remember(historyEntries, historySearch) {
            val q = historySearch.trim()
            if (q.isEmpty()) historyEntries
            else historyEntries.filter {
                it.title.contains(q, ignoreCase = true) ||
                    it.domain.contains(q, ignoreCase = true) ||
                    it.url.contains(q, ignoreCase = true)
            }
        }
        val isLcarsHist = LocalDailySkin.current.isLcars
        val lpHist = LocalLcarsPalette.current
        ModalBottomSheet(
            onDismissRequest = { showHistorySheet = false },
            containerColor = if (isLcarsHist) Color.Black else ThemeColors.panelSurface
        ) {
            Column(
                modifier = Modifier
                    .fillMaxWidth()
                    .heightIn(min = 380.dp, max = 660.dp)
                    .navigationBarsPadding()
                    .padding(horizontal = 16.dp, vertical = 8.dp),
                verticalArrangement = Arrangement.spacedBy(10.dp)
            ) {
                Row(
                    modifier = Modifier.fillMaxWidth(),
                    horizontalArrangement = Arrangement.SpaceBetween,
                    verticalAlignment = Alignment.CenterVertically
                ) {
                    Row(horizontalArrangement = Arrangement.spacedBy(8.dp), verticalAlignment = Alignment.CenterVertically) {
                        Icon(Icons.Rounded.History, null, tint = if (isLcarsHist) lpHist.primary else ThemeColors.accentCyan, modifier = Modifier.size(18.dp))
                        Text(
                            if (isLcarsHist) "PRISM // HISTORY" else "Prism History",
                            color = if (isLcarsHist) lpHist.primary else Color.White,
                            fontFamily = if (isLcarsHist) LcarsFontFamily else null,
                            fontSize = 15.sp,
                            fontWeight = FontWeight.Bold
                        )
                    }
                    Box {
                        val canClear = historyEntries.isNotEmpty() || recentlyClosedTabs.isNotEmpty()
                        Text(
                            if (isLcarsHist) "CLEAR" else "Clear",
                            color = if (!canClear) Color.White.opacityCompat(0.35f) else (if (isLcarsHist) lpHist.alert else Color(0xFFEF4444)),
                            fontFamily = if (isLcarsHist) LcarsFontFamily else null,
                            fontSize = 13.sp,
                            fontWeight = FontWeight.Bold,
                            modifier = Modifier.clickable(enabled = canClear) {
                                if (isLcarsHist) LcarsSoundEngine.play(LcarsSoundEngine.SoundEffect.TAP)
                                showClearMenu = true
                            }
                        )
                        DropdownMenu(expanded = showClearMenu, onDismissRequest = { showClearMenu = false }) {
                            PrismHistoryClearRange.entries.forEach { range ->
                                DropdownMenuItem(
                                    text = { Text("Clear ${range.label}") },
                                    onClick = {
                                        showClearMenu = false
                                        prismRepository.clearHistory(range)
                                        showToast("Cleared History (${range.label})")
                                    }
                                )
                            }
                            if (recentlyClosedTabs.isNotEmpty()) {
                                DropdownMenuItem(
                                    text = { Text("Clear Recently Closed Tabs") },
                                    onClick = {
                                        showClearMenu = false
                                        prismRepository.clearRecentlyClosedTabs()
                                        showToast("Cleared Recently Closed Tabs")
                                    }
                                )
                            }
                        }
                    }
                }

                Row(
                    modifier = Modifier
                        .fillMaxWidth()
                        .clip(RoundedCornerShape(10.dp))
                        .background(Color.White.copy(alpha = 0.07f))
                        .padding(horizontal = 10.dp, vertical = 8.dp),
                    horizontalArrangement = Arrangement.spacedBy(8.dp),
                    verticalAlignment = Alignment.CenterVertically
                ) {
                    Icon(Icons.Rounded.Search, null, tint = ThemeColors.textSecondary, modifier = Modifier.size(15.dp))
                    BasicTextField(
                        value = historySearch,
                        onValueChange = { historySearch = it },
                        singleLine = true,
                        textStyle = TextStyle(color = Color.White, fontSize = 13.sp),
                        cursorBrush = SolidColor(ThemeColors.accentCyan),
                        modifier = Modifier.weight(1f),
                        decorationBox = { inner ->
                            if (historySearch.isEmpty()) Text("Search local browsing history...", color = ThemeColors.textSecondary, fontSize = 12.5.sp)
                            inner()
                        }
                    )
                }

                if (recentlyClosedTabs.isNotEmpty() && historySearch.isBlank()) {
                    Row(
                        modifier = Modifier.fillMaxWidth(),
                        horizontalArrangement = Arrangement.SpaceBetween,
                        verticalAlignment = Alignment.CenterVertically
                    ) {
                        Text("Recently Closed Tabs", color = ThemeColors.accentCyan, fontSize = 11.5.sp, fontWeight = FontWeight.Bold)
                        Text(
                            "Clear",
                            color = Color(0xFFEF4444),
                            fontSize = 11.5.sp,
                            fontWeight = FontWeight.SemiBold,
                            modifier = Modifier.clickable {
                                prismRepository.clearRecentlyClosedTabs()
                                showToast("Cleared Recently Closed Tabs")
                            }
                        )
                    }
                    Row(
                        modifier = Modifier.fillMaxWidth().horizontalScroll(rememberScrollState()),
                        horizontalArrangement = Arrangement.spacedBy(6.dp)
                    ) {
                        recentlyClosedTabs.forEach { rec ->
                            PrismPillChip(rec.title, Color.White.copy(alpha = 0.08f), Color.White) {
                                prismRepository.reopenClosedTab(rec.id)?.let { omniboxInput = it.url }
                                showHistorySheet = false
                            }
                        }
                    }
                }

                LazyColumn(
                    modifier = Modifier.weight(1f).fillMaxWidth(),
                    verticalArrangement = Arrangement.spacedBy(8.dp)
                ) {
                    if (filteredHistory.isEmpty()) {
                        item {
                            Text(
                                "No local history entries yet (non-private visits stay on-device).",
                                color = ThemeColors.textSecondary,
                                fontSize = 12.sp,
                                modifier = Modifier.padding(vertical = 24.dp)
                            )
                        }
                    } else {
                        items(filteredHistory, key = { it.id }) { entry ->
                            Row(
                                modifier = Modifier
                                    .fillMaxWidth()
                                    .clip(RoundedCornerShape(11.dp))
                                    .background(Color.White.copy(alpha = 0.05f))
                                    .clickable {
                                        prismRepository.openNewTab(url = entry.url, title = entry.title)
                                        omniboxInput = entry.url
                                        showHistorySheet = false
                                    }
                                    .padding(horizontal = 12.dp, vertical = 9.dp),
                                horizontalArrangement = Arrangement.spacedBy(10.dp),
                                verticalAlignment = Alignment.CenterVertically
                            ) {
                                Column(modifier = Modifier.weight(1f), verticalArrangement = Arrangement.spacedBy(2.dp)) {
                                    Text(entry.title, color = Color.White, fontSize = 13.sp, fontWeight = FontWeight.SemiBold, maxLines = 1, overflow = TextOverflow.Ellipsis)
                                    Text(
                                        if (entry.visitCount > 1) "${entry.domain} · ${entry.visitCount}×" else entry.domain,
                                        color = ThemeColors.textSecondary,
                                        fontSize = 11.sp,
                                        maxLines = 1,
                                        overflow = TextOverflow.Ellipsis
                                    )
                                }
                                Icon(
                                    Icons.Rounded.Bookmark,
                                    contentDescription = "Save Link",
                                    tint = ThemeColors.accentCyan,
                                    modifier = Modifier.size(17.dp).clickable {
                                        prismRepository.saveLinkClip(entry.url, entry.title)
                                        showToast("Saved Link to Prism Vault")
                                    }
                                )
                                Icon(
                                    Icons.Rounded.DeleteOutline,
                                    contentDescription = "Delete",
                                    tint = Color.White.copy(alpha = 0.45f),
                                    modifier = Modifier.size(17.dp).clickable {
                                        prismRepository.deleteHistoryEntry(entry.id)
                                    }
                                )
                            }
                        }
                    }
                }
            }
        }
    }

    if (showTrashSheet) {
        AndroidVaultTrashSheet(
            prismRepository = prismRepository,
            onDismiss = { showTrashSheet = false }
        )
    }

    if (showAddPinDialog) {
        var pinTitle by remember { mutableStateOf("") }
        var pinUrl by remember { mutableStateOf("") }
        AlertDialog(
            onDismissRequest = { showAddPinDialog = false },
            title = { Text("Pin to Speed Dial") },
            text = {
                Column(verticalArrangement = Arrangement.spacedBy(10.dp)) {
                    OutlinedTextField(value = pinTitle, onValueChange = { pinTitle = it }, label = { Text("Title") })
                    OutlinedTextField(value = pinUrl, onValueChange = { pinUrl = it }, label = { Text("URL (e.g. github.com)") })
                }
            },
            confirmButton = {
                TextButton(onClick = {
                    val resolved = PrismSearchEngine.resolveOmniboxInput(pinUrl)
                    if (resolved != null) prismRepository.togglePinSite(pinTitle, resolved)
                    showAddPinDialog = false
                }) { Text("Pin") }
            },
            dismissButton = {
                TextButton(onClick = { showAddPinDialog = false }) { Text("Cancel") }
            }
        )
    }

    inspectedImageRequest?.let { (imgTitle, imgUrl) ->
        AndroidEphemeralImageInspectorDialog(
            title = imgTitle,
            imageUrl = imgUrl,
            onDismiss = { inspectedImageRequest = null }
        )
    }
}

@OptIn(ExperimentalFoundationApi::class)
@Composable
private fun PrismTopBar(
    isWideFoldable: Boolean,
    isSpaciousWide: Boolean,
    useVerticalTabs: Boolean,
    isFloatingVerticalTabs: Boolean,
    isRetractableDrawerOpen: Boolean,
    sleepTimeoutMinutes: Int,
    openNewTabsInBackground: Boolean,
    pageZoomPercent: Int,
    liveWebViewCount: Int,
    tabs: List<PrismTabState>,
    activeTabId: String?,
    isPrivateTab: Boolean,
    omniboxInput: String,
    onOmniboxChange: (String) -> Unit,
    onOmniboxFocusChange: (Boolean) -> Unit,
    onOmniboxSubmit: () -> Unit,
    onOpenHistory: () -> Unit,
    onOpenTrash: () -> Unit,
    isPhotoViewerTabActive: Boolean,
    isPhotoViewerPinned: Boolean,
    isLocalOnlyMode: Boolean,
    onOpenPhotoViewer: () -> Unit,
    onTogglePhotoViewerPinned: (Boolean) -> Unit,
    onToggleLocalOnlyMode: (Boolean) -> Unit,
    canReopenClosedTab: Boolean,
    onReopenClosedTab: () -> Unit,
    currentUrl: String,
    isCurrentUrlSaved: Boolean,
    savedTabUrlKeys: Set<String>,
    canGoBack: Boolean,
    isLoading: Boolean,
    isShieldActive: Boolean,
    isReaderMode: Boolean,
    isRegionCropMode: Boolean,
    detectedRssUrl: String?,
    isFullResearchModeExternal: Boolean,
    canToggleFullResearchMode: Boolean,
    isWideStudioVisible: Boolean,
    clipsCount: Int,
    showMoreMenu: Boolean,
    onSetShowMoreMenu: (Boolean) -> Unit,
    currentSearchEngine: PrismSearchEngine,
    onSelectSearchEngine: (PrismSearchEngine) -> Unit,
    onToggleVerticalTabsTrigger: () -> Unit,
    onToggleVerticalTabsSetting: () -> Unit,
    onSelectSleepMinutes: (Int) -> Unit,
    onSleepInactiveTabsNow: () -> Unit,
    onSleepSpecificTab: (String) -> Unit,
    onDuplicateTab: (String) -> Unit,
    onMoveTabByOffset: (String, Int) -> Unit,
    onCloseOtherTabs: (String) -> Unit,
    onSelectPreviousTab: () -> Unit,
    onSelectNextTab: () -> Unit,
    onToggleOpenNewTabsInBackground: () -> Unit,
    onZoomIn: () -> Unit,
    onZoomOut: () -> Unit,
    onResetZoom: () -> Unit,
    onNavigateBack: () -> Unit,
    onWebBack: () -> Unit,
    onReload: () -> Unit,
    onToggleShield: () -> Unit,
    onSelectTab: (String) -> Unit,
    onCloseTab: (String) -> Unit,
    onNewTab: (Boolean) -> Unit,
    onSaveBookmark: () -> Unit,
    onTogglePin: () -> Unit,
    onToggleReader: () -> Unit,
    onToggleCrop: () -> Unit,
    onOpenExternal: () -> Unit,
    onSubscribeRss: (String) -> Unit,
    onToggleFullResearchMode: () -> Unit,
    onToggleWideStudio: () -> Unit
) {
    val activeIdx = remember(tabs, activeTabId) { tabs.indexOfFirst { it.id == activeTabId }.coerceAtLeast(0) }
    val wideTabListState = rememberLazyListState()
    val phoneTabListState = rememberLazyListState()

    LaunchedEffect(activeTabId, tabs.size, isWideFoldable, useVerticalTabs) {
        if (tabs.isEmpty()) return@LaunchedEffect
        val targetIdx = tabs.indexOfFirst { it.id == activeTabId }.coerceAtLeast(0)
        if (isWideFoldable && !useVerticalTabs) {
            wideTabListState.animateScrollToItem(targetIdx)
        } else if (!isWideFoldable) {
            phoneTabListState.animateScrollToItem(targetIdx)
        }
    }

    val isLcarsPrism = com.intellidream.daily.designsystem.LocalDailySkin.current.isLcars
    val lpPrism = com.intellidream.daily.designsystem.LocalLcarsPalette.current
    Column(
        modifier = Modifier
            .fillMaxWidth()
            .then(if (isLcarsPrism) Modifier.background(Color.Black) else Modifier)
            .padding(horizontal = 12.dp, vertical = 8.dp),
        verticalArrangement = Arrangement.spacedBy(6.dp)
    ) {
        Row(
            modifier = Modifier.fillMaxWidth(),
            horizontalArrangement = Arrangement.spacedBy(6.dp),
            verticalAlignment = Alignment.CenterVertically
        ) {
            if (isLcarsPrism) {
                val backShape = remember {
                    RoundedCornerShape(topStart = 15.dp, bottomStart = 15.dp, topEnd = 3.dp, bottomEnd = 3.dp)
                }
                Row(
                    modifier = Modifier
                        .height(30.dp)
                        .clip(backShape)
                        .background(lpPrism.primary)
                        .clickable {
                            com.intellidream.daily.designsystem.LcarsSoundEngine.play(
                                com.intellidream.daily.designsystem.LcarsSoundEngine.SoundEffect.BACK
                            )
                            onNavigateBack()
                        }
                        .padding(horizontal = 10.dp),
                    verticalAlignment = Alignment.CenterVertically,
                    horizontalArrangement = Arrangement.spacedBy(2.dp)
                ) {
                    Icon(Icons.Rounded.ChevronLeft, contentDescription = "Back", tint = lpPrism.textOnPill, modifier = Modifier.size(16.dp))
                    Text("BACK", color = lpPrism.textOnPill, fontFamily = com.intellidream.daily.designsystem.LcarsFontFamily, fontSize = 11.sp, fontWeight = FontWeight.Bold)
                }
            } else {
                Box(
                    modifier = Modifier
                        .size(32.dp)
                        .clip(CircleShape)
                        .background(Color.White.copy(alpha = 0.08f))
                        .border(1.dp, Color.White.copy(alpha = 0.12f), CircleShape)
                        .clickable(onClick = onNavigateBack),
                    contentAlignment = Alignment.Center
                ) {
                    Icon(Icons.Rounded.ChevronLeft, contentDescription = "Back", tint = Color.White, modifier = Modifier.size(19.dp))
                }
            }

            if (isWideFoldable) {
                // Vertical Tabs Sidebar Toggle / Drawer Trigger
                Row(
                    modifier = Modifier
                        .height(30.dp)
                        .clip(CircleShape)
                        .background(if (useVerticalTabs) ThemeColors.accentCyan.copy(alpha = 0.16f) else Color.White.copy(alpha = 0.08f))
                        .clickable(onClick = onToggleVerticalTabsTrigger)
                        .padding(horizontal = if (isFloatingVerticalTabs && !isRetractableDrawerOpen) 8.dp else 7.dp),
                    horizontalArrangement = Arrangement.spacedBy(4.dp),
                    verticalAlignment = Alignment.CenterVertically
                ) {
                    Icon(
                        Icons.Rounded.ViewSidebar,
                        contentDescription = "Vertical Tabs",
                        tint = if (useVerticalTabs) ThemeColors.accentCyan else Color.White.copy(alpha = 0.85f),
                        modifier = Modifier.size(15.dp)
                    )
                    if (isFloatingVerticalTabs && !isRetractableDrawerOpen) {
                        Text(
                            "${tabs.size}",
                            color = ThemeColors.accentCyan,
                            fontSize = 10.sp,
                            fontWeight = FontWeight.Bold,
                            maxLines = 1,
                            softWrap = false
                        )
                    }
                }

                IconButton(onClick = onWebBack, enabled = canGoBack, modifier = Modifier.size(30.dp)) {
                    Icon(Icons.AutoMirrored.Rounded.ArrowBack, null, tint = if (canGoBack) Color.White else Color.White.copy(alpha = 0.3f), modifier = Modifier.size(17.dp))
                }
                IconButton(onClick = onReload, modifier = Modifier.size(30.dp)) {
                    Icon(if (isLoading) Icons.Rounded.Close else Icons.Rounded.Refresh, null, tint = Color.White, modifier = Modifier.size(17.dp))
                }

                // Wide Omnibox (fixed single-line 38dp capsule)
                Row(
                    modifier = Modifier
                        .weight(1f)
                        .height(38.dp)
                        .clip(CircleShape)
                        .background(Color.White.copy(alpha = 0.08f))
                        .border(
                            1.dp,
                            if (isPrivateTab) Color(0xFFA855F7).copy(alpha = 0.55f) else Color.White.copy(alpha = 0.14f),
                            CircleShape
                        )
                        .padding(horizontal = 10.dp),
                    horizontalArrangement = Arrangement.spacedBy(6.dp),
                    verticalAlignment = Alignment.CenterVertically
                ) {
                    Icon(
                        Icons.Rounded.Shield,
                        contentDescription = "Prism Shield",
                        tint = if (isShieldActive) Color(0xFF10B981) else ThemeColors.textSecondary,
                        modifier = Modifier.size(16.dp).clickable(onClick = onToggleShield)
                    )
                    if (isPrivateTab) {
                        Box(
                            modifier = Modifier
                                .size(20.dp)
                                .clip(CircleShape)
                                .background(Color(0xFFA855F7).copy(alpha = 0.18f)),
                            contentAlignment = Alignment.Center
                        ) {
                            Icon(Icons.Rounded.VisibilityOff, null, tint = Color(0xFFA855F7), modifier = Modifier.size(12.dp))
                        }
                    }
                    BasicTextField(
                        value = omniboxInput,
                        onValueChange = onOmniboxChange,
                        singleLine = true,
                        textStyle = TextStyle(color = Color.White, fontSize = 13.sp),
                        cursorBrush = SolidColor(ThemeColors.accentCyan),
                        keyboardOptions = KeyboardOptions(imeAction = ImeAction.Go),
                        keyboardActions = KeyboardActions(onGo = { onOmniboxSubmit() }),
                        modifier = Modifier.weight(1f).onFocusChanged { onOmniboxFocusChange(it.isFocused) },
                        decorationBox = { inner ->
                            if (omniboxInput.isEmpty()) {
                                Text("Search or enter URL...", color = ThemeColors.textSecondary, fontSize = 12.5.sp, maxLines = 1, overflow = TextOverflow.Ellipsis)
                            }
                            inner()
                        }
                    )
                    if (!detectedRssUrl.isNullOrBlank()) {
                        Box(
                            modifier = Modifier
                                .size(24.dp)
                                .clip(CircleShape)
                                .background(Color(0xFF10B981).copy(alpha = 0.20f))
                                .clickable { onSubscribeRss(detectedRssUrl) },
                            contentAlignment = Alignment.Center
                        ) {
                            Icon(Icons.Rounded.RssFeed, contentDescription = "Subscribe RSS", tint = Color(0xFF10B981), modifier = Modifier.size(13.dp))
                        }
                    }
                    if (currentUrl.isNotBlank()) {
                        Icon(
                            Icons.Rounded.PushPin,
                            contentDescription = "Pin to Speed Dial",
                            tint = Color.White.copy(alpha = 0.58f),
                            modifier = Modifier.size(15.dp).clickable(onClick = onTogglePin)
                        )
                    }
                }

                if (isSpaciousWide && currentUrl.isNotBlank()) {
                    if (pageZoomPercent != 100) {
                        Text(
                            "$pageZoomPercent%",
                            color = ThemeColors.accentCyan,
                            fontSize = 10.sp,
                            fontWeight = FontWeight.Bold,
                            modifier = Modifier
                                .clip(CircleShape)
                                .background(ThemeColors.accentCyan.opacityCompat(0.16f))
                                .clickable(onClick = onResetZoom)
                                .padding(horizontal = 6.dp, vertical = 3.dp)
                        )
                    }
                    IconButton(onClick = onSaveBookmark, modifier = Modifier.size(30.dp)) {
                        Icon(
                            if (isCurrentUrlSaved) Icons.Rounded.Bookmark else Icons.Rounded.BookmarkBorder,
                            null,
                            tint = if (isCurrentUrlSaved) ThemeColors.accentCyan else Color.White.copy(alpha = 0.78f),
                            modifier = Modifier.size(17.dp)
                        )
                    }
                    IconButton(onClick = onToggleReader, modifier = Modifier.size(30.dp)) {
                        Icon(Icons.Rounded.Article, null, tint = if (isReaderMode) ThemeColors.accentCyan else Color.White, modifier = Modifier.size(17.dp))
                    }
                    IconButton(onClick = onToggleCrop, modifier = Modifier.size(30.dp)) {
                        Icon(Icons.Rounded.Crop, null, tint = if (isRegionCropMode) Color(0xFF10B981) else Color.White, modifier = Modifier.size(17.dp))
                    }
                }

                if (canToggleFullResearchMode) {
                    IconButton(onClick = onToggleFullResearchMode, modifier = Modifier.size(30.dp)) {
                        Icon(Icons.Rounded.OpenInFull, "Research Split", tint = if (isFullResearchModeExternal) ThemeColors.accentCyan else Color.White, modifier = Modifier.size(16.dp))
                    }
                }

                Row(
                    modifier = Modifier
                        .height(32.dp)
                        .clip(CircleShape)
                        .background(if (isWideStudioVisible) ThemeColors.accentCyan else Color.White.copy(alpha = 0.10f))
                        .clickable(onClick = onToggleWideStudio)
                        .padding(horizontal = 10.dp),
                    horizontalArrangement = Arrangement.spacedBy(5.dp),
                    verticalAlignment = Alignment.CenterVertically
                ) {
                    Icon(Icons.Rounded.AutoAwesome, null, tint = if (isWideStudioVisible) Color.Black else Color.White, modifier = Modifier.size(13.5.dp))
                    if (isSpaciousWide) {
                        Text(
                            "Studio",
                            color = if (isWideStudioVisible) Color.Black else Color.White,
                            fontSize = 11.5.sp,
                            fontWeight = FontWeight.Bold,
                            maxLines = 1,
                            softWrap = false
                        )
                    }
                    if (clipsCount > 0) {
                        Text(
                            "$clipsCount",
                            color = if (isWideStudioVisible) Color.Black.copy(alpha = 0.85f) else Color.White,
                            fontSize = 10.sp,
                            fontWeight = FontWeight.Bold,
                            maxLines = 1,
                            softWrap = false,
                            modifier = Modifier
                                .clip(CircleShape)
                                .background(if (isWideStudioVisible) Color.Black.copy(alpha = 0.12f) else Color.White.copy(alpha = 0.18f))
                                .padding(horizontal = 5.dp, vertical = 1.dp)
                        )
                    }
                }
            } else {
                // Compact Phone Auto-Scrolling Tab Strip
                LazyRow(
                    state = phoneTabListState,
                    modifier = Modifier.weight(1f),
                    horizontalArrangement = Arrangement.spacedBy(6.dp),
                    verticalAlignment = Alignment.CenterVertically
                ) {
                    if (isPhotoViewerPinned) {
                        item(key = "__pinned_photos_phone") {
                            Row(
                                modifier = Modifier
                                    .clip(CircleShape)
                                    .background(if (isPhotoViewerTabActive) ThemeColors.accentCyan else Color.White.copy(alpha = 0.08f))
                                    .combinedClickable(
                                        onClick = onOpenPhotoViewer,
                                        onLongClick = { onTogglePhotoViewerPinned(false) }
                                    )
                                    .padding(horizontal = 10.dp, vertical = 6.dp),
                                horizontalArrangement = Arrangement.spacedBy(4.dp),
                                verticalAlignment = Alignment.CenterVertically
                            ) {
                                Icon(Icons.Rounded.Image, null, tint = if (isPhotoViewerTabActive) Color.Black else ThemeColors.accentCyan, modifier = Modifier.size(12.dp))
                                Text(
                                    "Photos",
                                    color = if (isPhotoViewerTabActive) Color.Black else Color.White.copy(alpha = 0.9f),
                                    fontSize = 11.5.sp,
                                    fontWeight = FontWeight.SemiBold,
                                    maxLines = 1,
                                    softWrap = false
                                )
                            }
                        }
                    }
                    itemsIndexed(tabs, key = { _, t -> t.id }) { tabIdx, tab ->
                        val active = (!isPhotoViewerTabActive && tab.id == activeTabId)
                        val isSavedInVault = remember(tab.url, savedTabUrlKeys) {
                            tab.url.trim().trimEnd('/').lowercase() in savedTabUrlKeys
                        }
                        var showTabMenu by remember(tab.id) { mutableStateOf(false) }
                        Box {
                            Row(
                                modifier = Modifier
                                    .clip(CircleShape)
                                    .background(if (active) ThemeColors.accentBlue.copy(alpha = 0.26f) else Color.White.copy(alpha = 0.06f))
                                    .combinedClickable(
                                        onClick = { onSelectTab(tab.id) },
                                        onLongClick = { showTabMenu = true }
                                    )
                                    .padding(horizontal = 10.dp, vertical = 6.dp),
                                horizontalArrangement = Arrangement.spacedBy(5.dp),
                                verticalAlignment = Alignment.CenterVertically
                            ) {
                                if (tab.isPrivate) {
                                    Icon(Icons.Rounded.VisibilityOff, null, tint = Color(0xFFA855F7), modifier = Modifier.size(12.dp))
                                }
                                Text(
                                    text = tab.title.ifBlank { "Tab" },
                                    color = if (active) Color.White else if (tab.isHibernated) Color.White.copy(alpha = 0.52f) else Color.White.copy(alpha = 0.74f),
                                    fontSize = 11.5.sp,
                                    fontWeight = if (active) FontWeight.SemiBold else FontWeight.Medium,
                                    maxLines = 1,
                                    softWrap = false,
                                    modifier = Modifier.widthIn(max = 96.dp),
                                    overflow = TextOverflow.Ellipsis
                                )
                                if (isSavedInVault) {
                                    Icon(Icons.Rounded.Bookmark, null, tint = ThemeColors.accentCyan, modifier = Modifier.size(10.dp))
                                }
                                if (tab.isHibernated && !tab.isStartPage) {
                                    Icon(Icons.Rounded.DarkMode, null, tint = Color.White.copy(alpha = 0.45f), modifier = Modifier.size(10.dp))
                                }
                                if (tabs.size > 1 && active) {
                                    Icon(
                                        Icons.Rounded.Close,
                                        contentDescription = "Close Tab",
                                        tint = Color.White.copy(alpha = 0.6f),
                                        modifier = Modifier.size(12.dp).clickable { onCloseTab(tab.id) }
                                    )
                                }
                            }
                            DropdownMenu(expanded = showTabMenu, onDismissRequest = { showTabMenu = false }) {
                                DropdownMenuItem(
                                    text = { Text("Duplicate Tab") },
                                    leadingIcon = { Icon(Icons.Rounded.ContentCopy, null) },
                                    onClick = { showTabMenu = false; onDuplicateTab(tab.id) }
                                )
                                if (tabIdx > 0) {
                                    DropdownMenuItem(
                                        text = { Text("Move Tab Left") },
                                        leadingIcon = { Icon(Icons.Rounded.ChevronLeft, null) },
                                        onClick = { showTabMenu = false; onMoveTabByOffset(tab.id, -1) }
                                    )
                                }
                                if (tabIdx + 1 < tabs.size) {
                                    DropdownMenuItem(
                                        text = { Text("Move Tab Right") },
                                        leadingIcon = { Icon(Icons.Rounded.ChevronRight, null) },
                                        onClick = { showTabMenu = false; onMoveTabByOffset(tab.id, 1) }
                                    )
                                }
                                if (!active && !tab.isHibernated && !tab.isStartPage) {
                                    DropdownMenuItem(
                                        text = { Text("Put Tab to Sleep") },
                                        leadingIcon = { Icon(Icons.Rounded.DarkMode, null) },
                                        onClick = { showTabMenu = false; onSleepSpecificTab(tab.id) }
                                    )
                                }
                                if (tabs.size > 1) {
                                    DropdownMenuItem(
                                        text = { Text("Close Tab") },
                                        leadingIcon = { Icon(Icons.Rounded.Close, null) },
                                        onClick = { showTabMenu = false; onCloseTab(tab.id) }
                                    )
                                    DropdownMenuItem(
                                        text = { Text("Close Other Tabs") },
                                        leadingIcon = { Icon(Icons.Rounded.DeleteOutline, null) },
                                        onClick = { showTabMenu = false; onCloseOtherTabs(tab.id) }
                                    )
                                }
                            }
                        }
                    }
                }

                if (!detectedRssUrl.isNullOrBlank()) {
                    Box(
                        modifier = Modifier
                            .size(28.dp)
                            .clip(CircleShape)
                            .background(Color(0xFF10B981).copy(alpha = 0.20f))
                            .clickable { onSubscribeRss(detectedRssUrl) },
                        contentAlignment = Alignment.Center
                    ) {
                        Icon(Icons.Rounded.RssFeed, contentDescription = "Subscribe RSS", tint = Color(0xFF10B981), modifier = Modifier.size(14.dp))
                    }
                }

                if (canToggleFullResearchMode) {
                    IconButton(onClick = onToggleFullResearchMode, modifier = Modifier.size(32.dp)) {
                        Icon(
                            Icons.Rounded.OpenInFull,
                            contentDescription = "Full Research Split",
                            tint = ThemeColors.accentCyan,
                            modifier = Modifier.size(17.dp)
                        )
                    }
                }
            }

            Box {
                IconButton(onClick = { onSetShowMoreMenu(true) }, modifier = Modifier.size(32.dp)) {
                    Icon(Icons.Rounded.MoreVert, "More", tint = Color.White)
                }
                DropdownMenu(expanded = showMoreMenu, onDismissRequest = { onSetShowMoreMenu(false) }) {
                    DropdownMenuItem(
                        text = { Text("New Tab") },
                        leadingIcon = { Icon(Icons.Rounded.Add, null) },
                        onClick = { onSetShowMoreMenu(false); onNewTab(false) }
                    )
                    DropdownMenuItem(
                        text = { Text("New Private Tab") },
                        leadingIcon = { Icon(Icons.Rounded.VisibilityOff, null) },
                        onClick = { onSetShowMoreMenu(false); onNewTab(true) }
                    )
                    HorizontalDivider(color = Color.White.copy(alpha = 0.12f))
                    DropdownMenuItem(
                        text = { Text("History") },
                        leadingIcon = { Icon(Icons.Rounded.History, null) },
                        onClick = { onSetShowMoreMenu(false); onOpenHistory() }
                    )
                    DropdownMenuItem(
                        text = { Text("Vault Trash") },
                        leadingIcon = { Icon(Icons.Rounded.DeleteOutline, null) },
                        onClick = { onSetShowMoreMenu(false); onOpenTrash() }
                    )
                    if (canReopenClosedTab) {
                        DropdownMenuItem(
                            text = { Text("Reopen Closed Tab") },
                            leadingIcon = { Icon(Icons.AutoMirrored.Rounded.OpenInNew, null) },
                            onClick = { onSetShowMoreMenu(false); onReopenClosedTab() }
                        )
                    }
                    HorizontalDivider(color = Color.White.copy(alpha = 0.12f))
                    DropdownMenuItem(
                        text = { Text("Photo Viewer") },
                        leadingIcon = { Icon(Icons.Rounded.Image, null) },
                        onClick = { onSetShowMoreMenu(false); onOpenPhotoViewer() }
                    )
                    DropdownMenuItem(
                        text = { Text("Pin Photos Tab${if (isPhotoViewerPinned) " ✓" else ""}") },
                        leadingIcon = { Icon(Icons.Rounded.PushPin, null) },
                        onClick = { onSetShowMoreMenu(false); onTogglePhotoViewerPinned(!isPhotoViewerPinned) }
                    )
                    HorizontalDivider(color = Color.White.copy(alpha = 0.12f))
                    DropdownMenuItem(
                        text = { Text("Local-Only Mode (No Cloud)${if (isLocalOnlyMode) " ✓" else ""}") },
                        leadingIcon = { Icon(Icons.Rounded.Shield, null, tint = if (isLocalOnlyMode) Color(0xFF10B981) else Color.White) },
                        onClick = { onSetShowMoreMenu(false); onToggleLocalOnlyMode(!isLocalOnlyMode) }
                    )
                    HorizontalDivider(color = Color.White.copy(alpha = 0.12f))
                    if (isWideFoldable) {
                        DropdownMenuItem(
                            text = { Text(if (useVerticalTabs) "Use Horizontal Tab Bar" else "Use Vertical Tabs Sidebar") },
                            leadingIcon = { Icon(Icons.Rounded.ViewSidebar, null) },
                            onClick = { onSetShowMoreMenu(false); onToggleVerticalTabsSetting() }
                        )
                    }
                    if (liveWebViewCount > 1) {
                        DropdownMenuItem(
                            text = { Text("Sleep Inactive Tabs (${liveWebViewCount - 1} live)") },
                            leadingIcon = { Icon(Icons.Rounded.DarkMode, null) },
                            onClick = { onSetShowMoreMenu(false); onSleepInactiveTabsNow() }
                        )
                    }
                    PrismTabState.SUPPORTED_SLEEP_MINUTES.forEach { mins ->
                        val activeSleep = (mins == sleepTimeoutMinutes)
                        DropdownMenuItem(
                            text = { Text("Auto-Sleep: ${PrismTabState.sleepTimeoutLabel(mins)}${if (activeSleep) " ✓" else ""}") },
                            leadingIcon = { Icon(Icons.Rounded.DarkMode, null) },
                            onClick = { onSetShowMoreMenu(false); onSelectSleepMinutes(mins) }
                        )
                    }
                    DropdownMenuItem(
                        text = { Text("Open New Tabs in Background${if (openNewTabsInBackground) " ✓" else ""}") },
                        leadingIcon = { Icon(Icons.Rounded.Add, null) },
                        onClick = { onSetShowMoreMenu(false); onToggleOpenNewTabsInBackground() }
                    )
                    if (currentUrl.isNotBlank()) {
                        DropdownMenuItem(
                            text = { Text("Zoom In ($pageZoomPercent%)") },
                            leadingIcon = { Icon(Icons.Rounded.ZoomIn, null) },
                            onClick = { onSetShowMoreMenu(false); onZoomIn() }
                        )
                        DropdownMenuItem(
                            text = { Text("Zoom Out ($pageZoomPercent%)") },
                            leadingIcon = { Icon(Icons.Rounded.ZoomOut, null) },
                            onClick = { onSetShowMoreMenu(false); onZoomOut() }
                        )
                        if (pageZoomPercent != 100) {
                            DropdownMenuItem(
                                text = { Text("Reset Zoom (100%)") },
                                leadingIcon = { Icon(Icons.Rounded.Refresh, null) },
                                onClick = { onSetShowMoreMenu(false); onResetZoom() }
                            )
                        }
                        DropdownMenuItem(
                            text = { Text(if (isCurrentUrlSaved) "Remove Link from Vault" else "Save Link to Vault") },
                            leadingIcon = { Icon(if (isCurrentUrlSaved) Icons.Rounded.Bookmark else Icons.Rounded.BookmarkBorder, null) },
                            onClick = { onSetShowMoreMenu(false); onSaveBookmark() }
                        )
                        DropdownMenuItem(
                            text = { Text(if (isReaderMode) "Exit Reader Mode" else "Reader Mode") },
                            leadingIcon = { Icon(Icons.Rounded.Article, null) },
                            onClick = { onSetShowMoreMenu(false); onToggleReader() }
                        )
                        DropdownMenuItem(
                            text = { Text("Capture Visual Region") },
                            leadingIcon = { Icon(Icons.Rounded.Crop, null) },
                            onClick = { onSetShowMoreMenu(false); onToggleCrop() }
                        )
                        DropdownMenuItem(
                            text = { Text("Pin / Unpin Speed Dial") },
                            leadingIcon = { Icon(Icons.Rounded.PushPin, null) },
                            onClick = { onSetShowMoreMenu(false); onTogglePin() }
                        )
                        DropdownMenuItem(
                            text = { Text("Open in System Browser") },
                            leadingIcon = { Icon(Icons.AutoMirrored.Rounded.OpenInNew, null) },
                            onClick = { onSetShowMoreMenu(false); onOpenExternal() }
                        )
                    }
                    PrismSearchEngine.entries.forEach { se ->
                        DropdownMenuItem(
                            text = { Text("Search: ${se.displayName}${if (se == currentSearchEngine) " ✓" else ""}") },
                            leadingIcon = { Icon(Icons.Rounded.Search, null) },
                            onClick = { onSetShowMoreMenu(false); onSelectSearchEngine(se) }
                        )
                    }
                }
            }
        }

        if (isWideFoldable && !useVerticalTabs) {
            Row(
                modifier = Modifier.fillMaxWidth(),
                horizontalArrangement = Arrangement.spacedBy(6.dp),
                verticalAlignment = Alignment.CenterVertically
            ) {
                if (tabs.size > 1) {
                    val canPrev = activeIdx > 0
                    Box(
                        modifier = Modifier
                            .size(24.dp)
                            .clip(CircleShape)
                            .background(Color.White.copy(alpha = if (canPrev) 0.08f else 0.03f))
                            .clickable(enabled = canPrev, onClick = onSelectPreviousTab),
                        contentAlignment = Alignment.Center
                    ) {
                        Icon(Icons.Rounded.ChevronLeft, "Previous Tab", tint = Color.White.copy(alpha = if (canPrev) 0.85f else 0.25f), modifier = Modifier.size(16.dp))
                    }
                }

                LazyRow(
                    state = wideTabListState,
                    modifier = Modifier.weight(1f),
                    horizontalArrangement = Arrangement.spacedBy(6.dp),
                    verticalAlignment = Alignment.CenterVertically
                ) {
                    if (isPhotoViewerPinned) {
                        item(key = "__pinned_photos_wide") {
                            Row(
                                modifier = Modifier
                                    .clip(CircleShape)
                                    .background(if (isPhotoViewerTabActive) ThemeColors.accentCyan else Color.White.copy(alpha = 0.08f))
                                    .combinedClickable(
                                        onClick = onOpenPhotoViewer,
                                        onLongClick = { onTogglePhotoViewerPinned(false) }
                                    )
                                    .padding(horizontal = 10.dp, vertical = 5.dp),
                                horizontalArrangement = Arrangement.spacedBy(5.dp),
                                verticalAlignment = Alignment.CenterVertically
                            ) {
                                Icon(Icons.Rounded.Image, null, tint = if (isPhotoViewerTabActive) Color.Black else ThemeColors.accentCyan, modifier = Modifier.size(12.dp))
                                Text(
                                    "Photos",
                                    color = if (isPhotoViewerTabActive) Color.Black else Color.White.copy(alpha = 0.9f),
                                    fontSize = 11.5.sp,
                                    fontWeight = FontWeight.SemiBold,
                                    maxLines = 1,
                                    softWrap = false
                                )
                            }
                        }
                    }
                    itemsIndexed(tabs, key = { _, t -> t.id }) { tabIdx, tab ->
                        val active = (!isPhotoViewerTabActive && tab.id == activeTabId)
                        val isSavedInVault = remember(tab.url, savedTabUrlKeys) {
                            tab.url.trim().trimEnd('/').lowercase() in savedTabUrlKeys
                        }
                        var showTabMenu by remember(tab.id) { mutableStateOf(false) }
                        Box {
                            Row(
                                modifier = Modifier
                                    .clip(CircleShape)
                                    .background(if (active) ThemeColors.accentBlue.copy(alpha = 0.24f) else Color.White.copy(alpha = 0.05f))
                                    .combinedClickable(
                                        onClick = { onSelectTab(tab.id) },
                                        onLongClick = { showTabMenu = true }
                                    )
                                    .padding(horizontal = 10.dp, vertical = 5.dp),
                                horizontalArrangement = Arrangement.spacedBy(5.dp),
                                verticalAlignment = Alignment.CenterVertically
                            ) {
                                if (tab.isPrivate) {
                                    Icon(Icons.Rounded.VisibilityOff, null, tint = Color(0xFFA855F7), modifier = Modifier.size(11.dp))
                                }
                                Text(
                                    tab.title.ifBlank { "Tab" },
                                    color = if (active) Color.White else if (tab.isHibernated) Color.White.copy(alpha = 0.50f) else Color.White.copy(alpha = 0.72f),
                                    fontSize = 11.5.sp,
                                    maxLines = 1,
                                    softWrap = false,
                                    modifier = Modifier.widthIn(max = 140.dp),
                                    overflow = TextOverflow.Ellipsis
                                )
                                if (isSavedInVault) {
                                    Icon(Icons.Rounded.Bookmark, null, tint = ThemeColors.accentCyan, modifier = Modifier.size(10.dp))
                                }
                                if (tab.isHibernated && !tab.isStartPage) {
                                    Icon(Icons.Rounded.DarkMode, null, tint = Color.White.copy(alpha = 0.45f), modifier = Modifier.size(10.dp))
                                }
                                if (tabs.size > 1) {
                                    Icon(
                                        Icons.Rounded.Close,
                                        null,
                                        tint = Color.White.copy(alpha = 0.5f),
                                        modifier = Modifier.size(12.dp).clickable { onCloseTab(tab.id) }
                                    )
                                }
                            }
                            DropdownMenu(expanded = showTabMenu, onDismissRequest = { showTabMenu = false }) {
                                DropdownMenuItem(
                                    text = { Text("Duplicate Tab") },
                                    leadingIcon = { Icon(Icons.Rounded.ContentCopy, null) },
                                    onClick = { showTabMenu = false; onDuplicateTab(tab.id) }
                                )
                                if (tabIdx > 0) {
                                    DropdownMenuItem(
                                        text = { Text("Move Tab Left") },
                                        leadingIcon = { Icon(Icons.Rounded.ChevronLeft, null) },
                                        onClick = { showTabMenu = false; onMoveTabByOffset(tab.id, -1) }
                                    )
                                }
                                if (tabIdx + 1 < tabs.size) {
                                    DropdownMenuItem(
                                        text = { Text("Move Tab Right") },
                                        leadingIcon = { Icon(Icons.Rounded.ChevronRight, null) },
                                        onClick = { showTabMenu = false; onMoveTabByOffset(tab.id, 1) }
                                    )
                                }
                                if (!active && !tab.isHibernated && !tab.isStartPage) {
                                    DropdownMenuItem(
                                        text = { Text("Put Tab to Sleep") },
                                        leadingIcon = { Icon(Icons.Rounded.DarkMode, null) },
                                        onClick = { showTabMenu = false; onSleepSpecificTab(tab.id) }
                                    )
                                }
                                if (tabs.size > 1) {
                                    DropdownMenuItem(
                                        text = { Text("Close Tab") },
                                        leadingIcon = { Icon(Icons.Rounded.Close, null) },
                                        onClick = { showTabMenu = false; onCloseTab(tab.id) }
                                    )
                                    DropdownMenuItem(
                                        text = { Text("Close Other Tabs") },
                                        leadingIcon = { Icon(Icons.Rounded.DeleteOutline, null) },
                                        onClick = { showTabMenu = false; onCloseOtherTabs(tab.id) }
                                    )
                                }
                            }
                        }
                    }
                }

                if (tabs.size > 1) {
                    val canNext = activeIdx + 1 < tabs.size
                    Box(
                        modifier = Modifier
                            .size(24.dp)
                            .clip(CircleShape)
                            .background(Color.White.copy(alpha = if (canNext) 0.08f else 0.03f))
                            .clickable(enabled = canNext, onClick = onSelectNextTab),
                        contentAlignment = Alignment.Center
                    ) {
                        Icon(Icons.Rounded.ChevronRight, "Next Tab", tint = Color.White.copy(alpha = if (canNext) 0.85f else 0.25f), modifier = Modifier.size(16.dp))
                    }
                }

                Box(
                    modifier = Modifier
                        .size(24.dp)
                        .clip(CircleShape)
                        .background(Color.White.copy(alpha = 0.08f))
                        .clickable { onNewTab(false) },
                    contentAlignment = Alignment.Center
                ) {
                    Icon(Icons.Rounded.Add, null, tint = Color.White, modifier = Modifier.size(14.dp))
                }
                Box(
                    modifier = Modifier
                        .size(24.dp)
                        .clip(CircleShape)
                        .background(Color(0xFFA855F7).copy(alpha = 0.16f))
                        .clickable { onNewTab(true) },
                    contentAlignment = Alignment.Center
                ) {
                    Icon(Icons.Rounded.VisibilityOff, null, tint = Color(0xFFA855F7), modifier = Modifier.size(12.dp))
                }
            }
        }
    }
}

@OptIn(ExperimentalFoundationApi::class)
@Composable
private fun PrismVerticalTabsSidebar(
    tabs: List<PrismTabState>,
    activeTabId: String?,
    savedTabUrlKeys: Set<String>,
    liveWebViewCount: Int,
    sleepTimeoutMinutes: Int,
    isFloating: Boolean,
    canPin: Boolean,
    isPhotoViewerTabActive: Boolean,
    isPhotoViewerPinned: Boolean,
    onOpenPhotoViewer: () -> Unit,
    onUnpinPhotoViewer: () -> Unit,
    onSelectTab: (String) -> Unit,
    onCloseTab: (String) -> Unit,
    onNewTab: (Boolean) -> Unit,
    onDuplicateTab: (String) -> Unit,
    onMoveTabByOffset: (String, Int) -> Unit,
    onCloseOtherTabs: (String) -> Unit,
    onSleepTab: (String) -> Unit,
    onSelectSleepMinutes: (Int) -> Unit,
    onSleepAllInactive: () -> Unit,
    onTogglePin: () -> Unit,
    onSwitchToHorizontal: () -> Unit,
    onCloseDrawer: () -> Unit,
    modifier: Modifier = Modifier
) {
    var showSleepMenu by remember { mutableStateOf(false) }

    Column(modifier = modifier.background(ThemeColors.panelCanvas)) {
        Row(
            modifier = Modifier.fillMaxWidth().padding(horizontal = 10.dp, vertical = 9.dp),
            horizontalArrangement = Arrangement.spacedBy(6.dp),
            verticalAlignment = Alignment.CenterVertically
        ) {
            Text(
                "Tabs (${tabs.size})",
                color = Color.White,
                fontSize = 12.sp,
                fontWeight = FontWeight.Bold,
                maxLines = 1,
                softWrap = false
            )
            Text(
                "$liveWebViewCount live",
                color = ThemeColors.accentCyan,
                fontSize = 9.5.sp,
                fontWeight = FontWeight.Bold,
                maxLines = 1,
                softWrap = false,
                modifier = Modifier
                    .clip(CircleShape)
                    .background(ThemeColors.accentCyan.opacityCompat(0.14f))
                    .padding(horizontal = 6.dp, vertical = 2.dp)
            )
            Spacer(modifier = Modifier.weight(1f))
            if (canPin) {
                Box(
                    modifier = Modifier
                        .size(26.dp)
                        .clip(CircleShape)
                        .background(Color.White.copy(alpha = 0.08f))
                        .clickable(onClick = onTogglePin),
                    contentAlignment = Alignment.Center
                ) {
                    Icon(
                        if (isFloating) Icons.Rounded.PushPin else Icons.Rounded.ViewSidebar,
                        contentDescription = if (isFloating) "Pin Fixed Sidebar" else "Float Sidebar",
                        tint = if (isFloating) Color.White.copy(alpha = 0.8f) else ThemeColors.accentCyan,
                        modifier = Modifier.size(13.dp)
                    )
                }
            }
            Box(
                modifier = Modifier
                    .size(26.dp)
                    .clip(CircleShape)
                    .background(Color.White.copy(alpha = 0.08f))
                    .clickable(onClick = onSwitchToHorizontal),
                contentAlignment = Alignment.Center
            ) {
                Icon(Icons.Rounded.Layers, "Horizontal Tabs", tint = Color.White.copy(alpha = 0.8f), modifier = Modifier.size(13.dp))
            }
            if (isFloating) {
                Box(
                    modifier = Modifier
                        .size(26.dp)
                        .clip(CircleShape)
                        .background(Color.White.copy(alpha = 0.08f))
                        .clickable(onClick = onCloseDrawer),
                    contentAlignment = Alignment.Center
                ) {
                    Icon(Icons.Rounded.Close, "Retract", tint = Color.White.copy(alpha = 0.8f), modifier = Modifier.size(13.dp))
                }
            }
        }

        HorizontalDivider(color = Color.White.copy(alpha = 0.08f))

        LazyColumn(
            modifier = Modifier.weight(1f).fillMaxWidth(),
            contentPadding = PaddingValues(8.dp),
            verticalArrangement = Arrangement.spacedBy(5.dp)
        ) {
            if (isPhotoViewerPinned) {
                item(key = "__pinned_photos_vertical") {
                    Row(
                        modifier = Modifier
                            .fillMaxWidth()
                            .clip(RoundedCornerShape(10.dp))
                            .background(if (isPhotoViewerTabActive) ThemeColors.accentCyan else Color.White.copy(alpha = 0.06f))
                            .border(
                                1.dp,
                                if (isPhotoViewerTabActive) ThemeColors.accentCyan else ThemeColors.accentCyan.copy(alpha = 0.28f),
                                RoundedCornerShape(10.dp)
                            )
                            .combinedClickable(
                                onClick = onOpenPhotoViewer,
                                onLongClick = onUnpinPhotoViewer
                            )
                            .padding(horizontal = 9.dp, vertical = 8.dp),
                        horizontalArrangement = Arrangement.spacedBy(8.dp),
                        verticalAlignment = Alignment.CenterVertically
                    ) {
                        Icon(
                            Icons.Rounded.Image,
                            null,
                            tint = if (isPhotoViewerTabActive) Color.Black else ThemeColors.accentCyan,
                            modifier = Modifier.size(15.dp)
                        )
                        Column(modifier = Modifier.weight(1f)) {
                            Text(
                                "Photos",
                                color = if (isPhotoViewerTabActive) Color.Black else Color.White.copy(alpha = 0.92f),
                                fontSize = 11.5.sp,
                                fontWeight = FontWeight.SemiBold,
                                maxLines = 1
                            )
                            Text(
                                "Vault & Local",
                                color = if (isPhotoViewerTabActive) Color.Black.copy(alpha = 0.65f) else Color.White.copy(alpha = 0.45f),
                                fontSize = 9.5.sp,
                                maxLines = 1
                            )
                        }
                        Icon(
                            Icons.Rounded.PushPin,
                            null,
                            tint = if (isPhotoViewerTabActive) Color.Black.copy(alpha = 0.65f) else ThemeColors.accentCyan.copy(alpha = 0.75f),
                            modifier = Modifier.size(12.dp)
                        )
                    }
                }
            }
            itemsIndexed(tabs, key = { _, t -> t.id }) { tabIdx, tab ->
                val active = (!isPhotoViewerTabActive && tab.id == activeTabId)
                val isSavedInVault = remember(tab.url, savedTabUrlKeys) {
                    tab.url.trim().trimEnd('/').lowercase() in savedTabUrlKeys
                }
                var showItemMenu by remember(tab.id) { mutableStateOf(false) }
                Box {
                    Row(
                        modifier = Modifier
                            .fillMaxWidth()
                            .clip(RoundedCornerShape(10.dp))
                            .background(if (active) ThemeColors.accentBlue.copy(alpha = 0.26f) else Color.White.copy(alpha = 0.04f))
                            .border(
                                1.dp,
                                if (active) ThemeColors.accentCyan.copy(alpha = 0.45f) else Color.White.copy(alpha = 0.06f),
                                RoundedCornerShape(10.dp)
                            )
                            .combinedClickable(
                                onClick = { onSelectTab(tab.id) },
                                onLongClick = { showItemMenu = true }
                            )
                            .padding(horizontal = 9.dp, vertical = 8.dp),
                        horizontalArrangement = Arrangement.spacedBy(6.dp),
                        verticalAlignment = Alignment.CenterVertically
                    ) {
                        Icon(
                            if (tab.isPrivate) Icons.Rounded.VisibilityOff else if (tab.isStartPage) Icons.Rounded.AutoAwesome else Icons.Rounded.Language,
                            null,
                            tint = if (tab.isPrivate) Color(0xFFA855F7) else if (active) ThemeColors.accentCyan else ThemeColors.textSecondary,
                            modifier = Modifier.size(14.dp)
                        )
                        Column(modifier = Modifier.weight(1f)) {
                            Text(
                                tab.title.ifBlank { "Tab" },
                                color = if (active) Color.White else if (tab.isHibernated) Color.White.copy(alpha = 0.54f) else Color.White.copy(alpha = 0.85f),
                                fontSize = 11.5.sp,
                                fontWeight = if (active) FontWeight.SemiBold else FontWeight.Medium,
                                maxLines = 1,
                                overflow = TextOverflow.Ellipsis
                            )
                            if (tab.domain.isNotBlank()) {
                                Text(
                                    tab.domain,
                                    color = Color.White.copy(alpha = 0.42f),
                                    fontSize = 9.5.sp,
                                    maxLines = 1,
                                    overflow = TextOverflow.Ellipsis
                                )
                            }
                        }
                        if (isSavedInVault) {
                            Icon(Icons.Rounded.Bookmark, null, tint = ThemeColors.accentCyan, modifier = Modifier.size(11.dp))
                        }
                        if (tab.isHibernated && !tab.isStartPage) {
                            Icon(Icons.Rounded.DarkMode, null, tint = Color.White.copy(alpha = 0.42f), modifier = Modifier.size(11.dp))
                        }
                        if (tabs.size > 1) {
                            if (tabIdx > 0) {
                                Icon(
                                    Icons.Rounded.KeyboardArrowUp,
                                    contentDescription = "Move Tab Up",
                                    tint = Color.White.copy(alpha = 0.55f),
                                    modifier = Modifier.size(14.dp).clickable { onMoveTabByOffset(tab.id, -1) }
                                )
                            }
                            if (tabIdx + 1 < tabs.size) {
                                Icon(
                                    Icons.Rounded.KeyboardArrowDown,
                                    contentDescription = "Move Tab Down",
                                    tint = Color.White.copy(alpha = 0.55f),
                                    modifier = Modifier.size(14.dp).clickable { onMoveTabByOffset(tab.id, 1) }
                                )
                            }
                            Icon(
                                Icons.Rounded.Close,
                                null,
                                tint = Color.White.copy(alpha = 0.45f),
                                modifier = Modifier.size(14.dp).clickable { onCloseTab(tab.id) }
                            )
                        }
                    }

                    DropdownMenu(expanded = showItemMenu, onDismissRequest = { showItemMenu = false }) {
                        DropdownMenuItem(
                            text = { Text("Duplicate Tab") },
                            leadingIcon = { Icon(Icons.Rounded.ContentCopy, null) },
                            onClick = { showItemMenu = false; onDuplicateTab(tab.id) }
                        )
                        if (tabIdx > 0) {
                            DropdownMenuItem(
                                text = { Text("Move Tab Up") },
                                leadingIcon = { Icon(Icons.Rounded.KeyboardArrowUp, null) },
                                onClick = { showItemMenu = false; onMoveTabByOffset(tab.id, -1) }
                            )
                        }
                        if (tabIdx + 1 < tabs.size) {
                            DropdownMenuItem(
                                text = { Text("Move Tab Down") },
                                leadingIcon = { Icon(Icons.Rounded.KeyboardArrowDown, null) },
                                onClick = { showItemMenu = false; onMoveTabByOffset(tab.id, 1) }
                            )
                        }
                        if (!active && !tab.isHibernated && !tab.isStartPage) {
                            DropdownMenuItem(
                                text = { Text("Put Tab to Sleep") },
                                leadingIcon = { Icon(Icons.Rounded.DarkMode, null) },
                                onClick = { showItemMenu = false; onSleepTab(tab.id) }
                            )
                        }
                        if (tabs.size > 1) {
                            DropdownMenuItem(
                                text = { Text("Close Tab") },
                                leadingIcon = { Icon(Icons.Rounded.Close, null) },
                                onClick = { showItemMenu = false; onCloseTab(tab.id) }
                            )
                            DropdownMenuItem(
                                text = { Text("Close Other Tabs") },
                                leadingIcon = { Icon(Icons.Rounded.DeleteOutline, null) },
                                onClick = { showItemMenu = false; onCloseOtherTabs(tab.id) }
                            )
                        }
                    }
                }
            }
        }

        HorizontalDivider(color = Color.White.copy(alpha = 0.08f))

        Row(
            modifier = Modifier.fillMaxWidth().padding(8.dp),
            horizontalArrangement = Arrangement.spacedBy(6.dp),
            verticalAlignment = Alignment.CenterVertically
        ) {
            Row(
                modifier = Modifier
                    .height(28.dp)
                    .clip(CircleShape)
                    .background(ThemeColors.accentCyan)
                    .clickable { onNewTab(false) }
                    .padding(horizontal = 10.dp),
                horizontalArrangement = Arrangement.spacedBy(4.dp),
                verticalAlignment = Alignment.CenterVertically
            ) {
                Icon(Icons.Rounded.Add, null, tint = Color.Black, modifier = Modifier.size(13.dp))
                Text("New Tab", color = Color.Black, fontSize = 11.sp, fontWeight = FontWeight.Bold, maxLines = 1, softWrap = false)
            }
            Box(
                modifier = Modifier
                    .size(28.dp)
                    .clip(CircleShape)
                    .background(Color(0xFFA855F7).copy(alpha = 0.16f))
                    .clickable { onNewTab(true) },
                contentAlignment = Alignment.Center
            ) {
                Icon(Icons.Rounded.VisibilityOff, null, tint = Color(0xFFA855F7), modifier = Modifier.size(13.dp))
            }
            Spacer(modifier = Modifier.weight(1f))
            Box {
                Row(
                    modifier = Modifier
                        .height(28.dp)
                        .clip(CircleShape)
                        .background(Color.White.copy(alpha = 0.08f))
                        .clickable { showSleepMenu = true }
                        .padding(horizontal = 8.dp),
                    horizontalArrangement = Arrangement.spacedBy(4.dp),
                    verticalAlignment = Alignment.CenterVertically
                ) {
                    Icon(Icons.Rounded.DarkMode, null, tint = Color.White.copy(alpha = 0.8f), modifier = Modifier.size(12.dp))
                    Text(
                        PrismTabState.shortSleepLabel(sleepTimeoutMinutes),
                        color = Color.White.copy(alpha = 0.85f),
                        fontSize = 10.5.sp,
                        fontWeight = FontWeight.Bold,
                        maxLines = 1,
                        softWrap = false
                    )
                }
                DropdownMenu(expanded = showSleepMenu, onDismissRequest = { showSleepMenu = false }) {
                    PrismTabState.SUPPORTED_SLEEP_MINUTES.forEach { mins ->
                        DropdownMenuItem(
                            text = { Text("Sleep: ${PrismTabState.sleepTimeoutLabel(mins)}${if (mins == sleepTimeoutMinutes) " ✓" else ""}") },
                            onClick = { showSleepMenu = false; onSelectSleepMinutes(mins) }
                        )
                    }
                    if (liveWebViewCount > 1) {
                        DropdownMenuItem(
                            text = { Text("Sleep Inactive Now") },
                            leadingIcon = { Icon(Icons.Rounded.DarkMode, null) },
                            onClick = { showSleepMenu = false; onSleepAllInactive() }
                        )
                    }
                }
            }
        }
    }
}

private fun Color.opacityCompat(alpha: Float): Color = copy(alpha = alpha)

@Composable
private fun PrismCompactBottomOmnibox(
    isCollapsed: Boolean,
    isPrivateTab: Boolean,
    currentDomain: String,
    omniboxInput: String,
    onOmniboxChange: (String) -> Unit,
    onOmniboxFocusChange: (Boolean) -> Unit,
    onSubmit: () -> Unit,
    canGoBack: Boolean,
    isLoading: Boolean,
    isShieldActive: Boolean,
    isBookmarked: Boolean,
    clipsCount: Int,
    hasLoadedUrl: Boolean,
    onExpand: () -> Unit,
    onBack: () -> Unit,
    onToggleShield: () -> Unit,
    onBookmark: () -> Unit,
    onReload: () -> Unit,
    onOpenStudio: () -> Unit,
    onSwipeTab: (Int) -> Unit = {},
    modifier: Modifier = Modifier
) {
    if (isCollapsed) {
        Row(
            modifier = modifier
                .clip(CircleShape)
                .background(ThemeColors.panelSurface.copy(alpha = 0.90f))
                .border(1.dp, Color.White.copy(alpha = 0.16f), CircleShape)
                .clickable(onClick = onExpand)
                .padding(horizontal = 16.dp, vertical = 8.dp),
            horizontalArrangement = Arrangement.spacedBy(6.dp),
            verticalAlignment = Alignment.CenterVertically
        ) {
            Icon(Icons.Rounded.Shield, null, tint = ThemeColors.accentCyan, modifier = Modifier.size(13.dp))
            Text(currentDomain, color = Color.White, fontSize = 12.sp, fontWeight = FontWeight.SemiBold, maxLines = 1, softWrap = false)
        }
    } else {
        Row(
            modifier = modifier
                .fillMaxWidth()
                .height(46.dp)
                .clip(CircleShape)
                .background(ThemeColors.panelCanvas.copy(alpha = 0.95f))
                .border(
                    1.dp,
                    if (isPrivateTab) Color(0xFFA855F7).copy(alpha = 0.55f) else Color.White.copy(alpha = 0.16f),
                    CircleShape
                )
                .pointerInput(Unit) {
                    var accumDrag = 0f
                    detectHorizontalDragGestures(
                        onDragStart = { accumDrag = 0f },
                        onHorizontalDrag = { _, dragAmount -> accumDrag += dragAmount },
                        onDragEnd = {
                            if (abs(accumDrag) > 56f) {
                                onSwipeTab(if (accumDrag < 0f) -1 else 1)
                            }
                            accumDrag = 0f
                        },
                        onDragCancel = { accumDrag = 0f }
                    )
                }
                .padding(horizontal = 10.dp),
            horizontalArrangement = Arrangement.spacedBy(8.dp),
            verticalAlignment = Alignment.CenterVertically
        ) {
            Icon(
                Icons.Rounded.ChevronLeft,
                contentDescription = "Back",
                tint = if (canGoBack) Color.White else Color.White.copy(alpha = 0.28f),
                modifier = Modifier.size(22.dp).clickable(enabled = canGoBack, onClick = onBack)
            )
            Icon(
                Icons.Rounded.Shield,
                contentDescription = "Shield",
                tint = if (isShieldActive) Color(0xFF10B981) else ThemeColors.textSecondary,
                modifier = Modifier.size(17.dp).clickable(onClick = onToggleShield)
            )
            if (isPrivateTab) {
                Box(
                    modifier = Modifier
                        .size(20.dp)
                        .clip(CircleShape)
                        .background(Color(0xFFA855F7).copy(alpha = 0.18f)),
                    contentAlignment = Alignment.Center
                ) {
                    Icon(Icons.Rounded.VisibilityOff, null, tint = Color(0xFFA855F7), modifier = Modifier.size(12.dp))
                }
            }
            BasicTextField(
                value = omniboxInput,
                onValueChange = onOmniboxChange,
                singleLine = true,
                textStyle = TextStyle(color = Color.White, fontSize = 13.5.sp),
                cursorBrush = SolidColor(ThemeColors.accentCyan),
                keyboardOptions = KeyboardOptions(imeAction = ImeAction.Go),
                keyboardActions = KeyboardActions(onGo = { onSubmit() }),
                modifier = Modifier.weight(1f).onFocusChanged { onOmniboxFocusChange(it.isFocused) },
                decorationBox = { inner ->
                    if (omniboxInput.isEmpty()) {
                        Text("Search or enter URL...", color = ThemeColors.textSecondary, fontSize = 13.sp, maxLines = 1, overflow = TextOverflow.Ellipsis)
                    }
                    inner()
                }
            )
            if (hasLoadedUrl) {
                Icon(
                    if (isBookmarked) Icons.Rounded.Bookmark else Icons.Rounded.BookmarkBorder,
                    contentDescription = "Save Link",
                    tint = ThemeColors.accentCyan,
                    modifier = Modifier.size(19.dp).clickable(onClick = onBookmark)
                )
                Icon(
                    if (isLoading) Icons.Rounded.Close else Icons.Rounded.Refresh,
                    contentDescription = "Reload",
                    tint = Color.White.copy(alpha = 0.85f),
                    modifier = Modifier.size(18.dp).clickable(onClick = onReload)
                )
            }
            Row(
                modifier = Modifier
                    .height(32.dp)
                    .clip(CircleShape)
                    .background(ThemeColors.accentCyan)
                    .clickable(onClick = onOpenStudio)
                    .padding(horizontal = 10.dp),
                horizontalArrangement = Arrangement.spacedBy(4.dp),
                verticalAlignment = Alignment.CenterVertically
            ) {
                Icon(Icons.Rounded.AutoAwesome, null, tint = Color.Black, modifier = Modifier.size(14.dp))
                if (clipsCount > 0) {
                    Text("$clipsCount", color = Color.Black, fontSize = 11.sp, fontWeight = FontWeight.Bold, maxLines = 1, softWrap = false)
                }
            }
        }
    }
}

@Composable
private fun PrismStartPage(
    pinnedSites: List<com.intellidream.daily.model.PrismPinnedSite>,
    recentClips: List<PrismClip>,
    clipboardCandidate: String?,
    isWide: Boolean,
    onOpenUrl: (String) -> Unit,
    onSaveClipboard: (String) -> Unit,
    onDismissClipboard: () -> Unit,
    onAddPinClick: () -> Unit,
    onDeletePin: (String) -> Unit,
    onOpenAllClips: () -> Unit
) {
    val isLcarsStart = LocalDailySkin.current.isLcars
    val lpStart = LocalLcarsPalette.current
    Column(
        modifier = Modifier
            .fillMaxSize()
            .then(if (isLcarsStart) Modifier.background(Color.Black) else Modifier)
            .verticalScroll(rememberScrollState())
            .padding(horizontal = 18.dp, vertical = 16.dp)
            .padding(bottom = if (isWide) 24.dp else 86.dp),
        verticalArrangement = Arrangement.spacedBy(20.dp)
    ) {
        if (isLcarsStart) {
            LcarsSegmentedRule(
                palette = lpStart,
                height = 14.dp,
                label = "PRISM // NEW TAB",
                rightEndCap = true,
                modifier = Modifier.fillMaxWidth()
            )
        }
        if (!clipboardCandidate.isNullOrBlank()) {
            Row(
                modifier = Modifier
                    .fillMaxWidth()
                    .clip(
                        if (isLcarsStart) RoundedCornerShape(topStart = 2.dp, bottomStart = 2.dp, topEnd = 12.dp, bottomEnd = 12.dp)
                        else RoundedCornerShape(16.dp)
                    )
                    .background(if (isLcarsStart) lpStart.surfaceElevated else ThemeColors.accentCyan.copy(alpha = 0.10f))
                    .then(
                        if (isLcarsStart) Modifier
                        else Modifier.border(1.dp, ThemeColors.accentCyan.copy(alpha = 0.30f), RoundedCornerShape(16.dp))
                    )
                    .padding(14.dp),
                horizontalArrangement = Arrangement.spacedBy(10.dp),
                verticalAlignment = Alignment.CenterVertically
            ) {
                Icon(Icons.Rounded.ContentPaste, null, tint = if (isLcarsStart) lpStart.primary else ThemeColors.accentCyan, modifier = Modifier.size(18.dp))
                Column(modifier = Modifier.weight(1f)) {
                    Text(
                        if (isLcarsStart) "COPIED LINK DETECTED" else "Copied Link Detected",
                        color = if (isLcarsStart) lpStart.textPrimary else Color.White,
                        fontFamily = if (isLcarsStart) LcarsFontFamily else null,
                        fontSize = 12.5.sp,
                        fontWeight = FontWeight.Bold
                    )
                    Text(clipboardCandidate, color = if (isLcarsStart) lpStart.textMuted else ThemeColors.textSecondary, fontSize = 11.sp, maxLines = 1, overflow = TextOverflow.Ellipsis)
                }
                PrismPillChip(if (isLcarsStart) "OPEN" else "Open", if (isLcarsStart) lpStart.primary else ThemeColors.accentCyan, if (isLcarsStart) lpStart.textOnPill else Color.Black) { onOpenUrl(clipboardCandidate) }
                PrismPillChip(if (isLcarsStart) "CLIP" else "Clip", if (isLcarsStart) lpStart.secondary else Color.White.copy(alpha = 0.12f), if (isLcarsStart) lpStart.textOnPill else Color.White) { onSaveClipboard(clipboardCandidate) }
                Icon(Icons.Rounded.Close, null, tint = if (isLcarsStart) lpStart.textMuted else ThemeColors.textSecondary, modifier = Modifier.size(16.dp).clickable(onClick = onDismissClipboard))
            }
        }

        Row(
            modifier = Modifier.fillMaxWidth(),
            horizontalArrangement = Arrangement.SpaceBetween,
            verticalAlignment = Alignment.CenterVertically
        ) {
            Text(
                if (isLcarsStart) "PINNED SPEED DIAL" else "Pinned Speed Dial",
                color = if (isLcarsStart) lpStart.secondary else Color.White,
                fontFamily = if (isLcarsStart) LcarsFontFamily else null,
                fontSize = 15.sp,
                fontWeight = FontWeight.Bold
            )
            Text(
                if (isLcarsStart) "+ ADD" else "+ Add",
                color = if (isLcarsStart) lpStart.primary else ThemeColors.accentCyan,
                fontFamily = if (isLcarsStart) LcarsFontFamily else null,
                fontSize = 12.5.sp,
                fontWeight = FontWeight.Bold,
                modifier = Modifier.clickable(onClick = onAddPinClick)
            )
        }

        Column(verticalArrangement = Arrangement.spacedBy(10.dp)) {
            pinnedSites.chunked(2).forEach { pair ->
                Row(modifier = Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(10.dp)) {
                    pair.forEach { site ->
                        Row(
                            modifier = Modifier
                                .weight(1f)
                                .clip(RoundedCornerShape(14.dp))
                                .background(Color.White.copy(alpha = 0.06f))
                                .border(1.dp, Color.White.copy(alpha = 0.10f), RoundedCornerShape(14.dp))
                                .clickable { onOpenUrl(site.url) }
                                .padding(12.dp),
                            horizontalArrangement = Arrangement.spacedBy(10.dp),
                            verticalAlignment = Alignment.CenterVertically
                        ) {
                            Icon(Icons.Rounded.Language, null, tint = ThemeColors.accentCyan, modifier = Modifier.size(18.dp))
                            Column(modifier = Modifier.weight(1f)) {
                                Text(site.title, color = Color.White, fontSize = 13.sp, fontWeight = FontWeight.SemiBold, maxLines = 1, overflow = TextOverflow.Ellipsis)
                                Text(site.domain, color = ThemeColors.textSecondary, fontSize = 10.sp, maxLines = 1, overflow = TextOverflow.Ellipsis)
                            }
                            Icon(
                                Icons.Rounded.Close,
                                null,
                                tint = Color.White.copy(alpha = 0.35f),
                                modifier = Modifier.size(13.dp).clickable { onDeletePin(site.id) }
                            )
                        }
                    }
                    if (pair.size == 1) Spacer(modifier = Modifier.weight(1f))
                }
            }
        }

        if (recentClips.isNotEmpty()) {
            Row(
                modifier = Modifier.fillMaxWidth(),
                horizontalArrangement = Arrangement.SpaceBetween,
                verticalAlignment = Alignment.CenterVertically
            ) {
                Text("Recent Vault Clippings", color = Color.White, fontSize = 15.sp, fontWeight = FontWeight.Bold)
                Text("All Clips →", color = ThemeColors.accentCyan, fontSize = 12.sp, fontWeight = FontWeight.SemiBold, modifier = Modifier.clickable(onClick = onOpenAllClips))
            }

            recentClips.forEach { clip ->
                Row(
                    modifier = Modifier
                        .fillMaxWidth()
                        .clip(RoundedCornerShape(14.dp))
                        .background(Color.White.copy(alpha = 0.05f))
                        .clickable { onOpenUrl(clip.sourceUrl) }
                        .padding(12.dp),
                    horizontalArrangement = Arrangement.spacedBy(10.dp),
                    verticalAlignment = Alignment.CenterVertically
                ) {
                    Icon(Icons.Rounded.Bookmark, null, tint = Color(clip.parsedType.accentHex), modifier = Modifier.size(18.dp))
                    Column(modifier = Modifier.weight(1f)) {
                        Text(clip.title, color = Color.White, fontSize = 13.sp, fontWeight = FontWeight.SemiBold, maxLines = 1, overflow = TextOverflow.Ellipsis)
                        Text(clip.contentText.ifBlank { clip.domain }, color = ThemeColors.textSecondary, fontSize = 11.sp, maxLines = 1, overflow = TextOverflow.Ellipsis)
                    }
                }
            }
        }
    }
}

@Composable
private fun PrismReaderCanvas(isExtracting: Boolean, article: NewsArticle?) {
    if (isExtracting) {
        Box(modifier = Modifier.fillMaxSize(), contentAlignment = Alignment.Center) {
            Column(horizontalAlignment = Alignment.CenterHorizontally, verticalArrangement = Arrangement.spacedBy(12.dp)) {
                CircularProgressIndicator(color = ThemeColors.accentCyan)
                Text("Extracting Distraction-Free View...", color = ThemeColors.textSecondary, fontSize = 13.sp)
            }
        }
    } else if (article != null) {
        val html = """
            <!DOCTYPE html><html><head><meta name='viewport' content='width=device-width,initial-scale=1'/>
            <style>body{background:#120E1C;color:#ECECEC;font-family:sans-serif;line-height:1.68;padding:18px;max-width:740px;margin:auto}
            img{max-width:100%;height:auto;border-radius:12px}a{color:#00E5FF}</style></head>
            <body><h1>${article.title}</h1>${article.content ?: article.description.orEmpty()}</body></html>
        """.trimIndent()
        AndroidView(
            factory = { ctx ->
                WebView(ctx).apply {
                    setBackgroundColor(0x00000000)
                    loadDataWithBaseURL(article.link, html, "text/html", "UTF-8", null)
                }
            },
            modifier = Modifier.fillMaxSize()
        )
    }
}

@OptIn(ExperimentalMaterial3Api::class)
@Composable
private fun PrismStudioContent(
    activeTab: Int,
    onSelectTab: (Int) -> Unit,
    clips: List<PrismClip>,
    turns: List<PrismCoPilotTurn>,
    isGeneratingTurn: Boolean,
    currentUrl: String,
    pageTitle: String,
    prismRepository: PrismRepository,
    onRunCoPilotAction: (PrismCoPilotAction) -> Unit,
    onSubmitCustomQuestion: (String) -> Unit,
    onSendClipToTagdos: (PrismClip) -> Unit,
    onSendTasksToTagdos: (List<String>) -> Unit,
    onSendToReadLater: (PrismClip) -> Unit,
    onOpenUrl: (String) -> Unit,
    onOpenPhotoViewer: () -> Unit,
    onOpenHistory: () -> Unit,
    onOpenTrash: () -> Unit,
    onClose: () -> Unit,
    canToggleFloatingMode: Boolean = false,
    isFloatingMode: Boolean = false,
    onToggleFloatingMode: (() -> Unit)? = null,
    modifier: Modifier = Modifier
) {
    var searchQuery by remember { mutableStateOf("") }
    var selectedType by remember { mutableStateOf<PrismClipType?>(null) }
    var customQuestion by remember { mutableStateOf("") }
    var lastOpenedClipId by remember { mutableStateOf<String?>(null) }
    val headerTrashedClips by prismRepository.trashedClips.collectAsState()
    val headerTrashedFolders by prismRepository.trashedFolders.collectAsState()
    val headerTrashedPins by prismRepository.trashedPinnedSites.collectAsState()
    val headerTotalTrashedCount = headerTrashedClips.size + headerTrashedFolders.size + headerTrashedPins.size

    val isLcarsStudio = LocalDailySkin.current.isLcars
    val lpStudio = LocalLcarsPalette.current
    Column(modifier = modifier.background(if (isLcarsStudio) Color.Black else ThemeColors.panelSurface)) {
        Row(
            modifier = Modifier.fillMaxWidth().padding(horizontal = 12.dp, vertical = 10.dp),
            horizontalArrangement = Arrangement.SpaceBetween,
            verticalAlignment = Alignment.CenterVertically
        ) {
            Row(
                modifier = Modifier
                    .clip(if (isLcarsStudio) RoundedCornerShape(15.dp) else CircleShape)
                    .background(if (isLcarsStudio) Color.Black else Color.White.copy(alpha = 0.06f))
                    .padding(3.dp),
                horizontalArrangement = Arrangement.spacedBy(3.dp),
                verticalAlignment = Alignment.CenterVertically
            ) {
                Row(
                    modifier = Modifier
                        .height(30.dp)
                        .clip(
                            if (isLcarsStudio) RoundedCornerShape(topStart = 15.dp, bottomStart = 15.dp, topEnd = 4.dp, bottomEnd = 4.dp)
                            else CircleShape
                        )
                        .background(
                            if (activeTab == 0) (if (isLcarsStudio) lpStudio.primary else ThemeColors.accentBlue)
                            else (if (isLcarsStudio) lpStudio.surfaceElevated else Color.Transparent)
                        )
                        .clickable {
                            if (isLcarsStudio) LcarsSoundEngine.play(LcarsSoundEngine.SoundEffect.TAB)
                            onSelectTab(0)
                        }
                        .padding(horizontal = 10.dp),
                    horizontalArrangement = Arrangement.spacedBy(4.dp),
                    verticalAlignment = Alignment.CenterVertically
                ) {
                    Icon(
                        Icons.Rounded.AutoAwesome,
                        null,
                        tint = if (isLcarsStudio) (if (activeTab == 0) lpStudio.textOnPill else lpStudio.textPrimary) else Color.White,
                        modifier = Modifier.size(12.dp)
                    )
                    Text(
                        if (isLcarsStudio) "CO-PILOT" else "Co-Pilot",
                        color = if (isLcarsStudio) (if (activeTab == 0) lpStudio.textOnPill else lpStudio.textPrimary) else Color.White,
                        fontFamily = if (isLcarsStudio) LcarsFontFamily else null,
                        fontSize = 11.5.sp,
                        fontWeight = FontWeight.Bold,
                        maxLines = 1,
                        softWrap = false
                    )
                }

                Row(
                    modifier = Modifier
                        .height(30.dp)
                        .clip(
                            if (isLcarsStudio) RoundedCornerShape(topStart = 4.dp, bottomStart = 4.dp, topEnd = 15.dp, bottomEnd = 15.dp)
                            else CircleShape
                        )
                        .background(
                            if (activeTab == 1) (if (isLcarsStudio) lpStudio.secondary else ThemeColors.accentBlue)
                            else (if (isLcarsStudio) lpStudio.surfaceElevated else Color.Transparent)
                        )
                        .clickable {
                            if (isLcarsStudio) LcarsSoundEngine.play(LcarsSoundEngine.SoundEffect.TAB)
                            onSelectTab(1)
                        }
                        .padding(horizontal = 10.dp),
                    horizontalArrangement = Arrangement.spacedBy(4.dp),
                    verticalAlignment = Alignment.CenterVertically
                ) {
                    Text(
                        if (isLcarsStudio) "VAULT" else "Vault",
                        color = if (isLcarsStudio) (if (activeTab == 1) lpStudio.textOnPill else lpStudio.textPrimary) else Color.White,
                        fontFamily = if (isLcarsStudio) LcarsFontFamily else null,
                        fontSize = 11.5.sp,
                        fontWeight = FontWeight.Bold,
                        maxLines = 1,
                        softWrap = false
                    )
                    if (clips.isNotEmpty()) {
                        Text(
                            "${clips.size}",
                            color = if (isLcarsStudio && activeTab == 1) lpStudio.textOnPill else Color.White,
                            fontFamily = if (isLcarsStudio) LcarsFontFamily else null,
                            fontSize = 10.sp,
                            fontWeight = FontWeight.Bold,
                            maxLines = 1,
                            softWrap = false,
                            modifier = Modifier
                                .clip(CircleShape)
                                .background(
                                    if (isLcarsStudio && activeTab == 1) Color.Black.copy(alpha = 0.22f)
                                    else Color.White.copy(alpha = if (activeTab == 1) 0.22f else 0.12f)
                                )
                                .padding(horizontal = 5.dp, vertical = 1.dp)
                        )
                    }
                }
            }

            Row(horizontalArrangement = Arrangement.spacedBy(6.dp), verticalAlignment = Alignment.CenterVertically) {
                Box(
                    modifier = Modifier
                        .size(28.dp)
                        .clip(CircleShape)
                        .background(Color.White.copy(alpha = 0.08f))
                        .clickable(onClick = onOpenPhotoViewer),
                    contentAlignment = Alignment.Center
                ) {
                    Icon(
                        Icons.Rounded.Image,
                        contentDescription = "Photo Viewer",
                        tint = ThemeColors.accentCyan,
                        modifier = Modifier.size(15.dp)
                    )
                }

                Box(
                    modifier = Modifier
                        .width(1.dp)
                        .height(16.dp)
                        .background(Color.White.copy(alpha = 0.16f))
                )

                Box(
                    modifier = Modifier
                        .size(28.dp)
                        .clip(CircleShape)
                        .background(Color.White.copy(alpha = 0.08f))
                        .clickable(onClick = onOpenHistory),
                    contentAlignment = Alignment.Center
                ) {
                    Icon(
                        Icons.Rounded.History,
                        contentDescription = "Local Browsing History",
                        tint = Color.White.copy(alpha = 0.85f),
                        modifier = Modifier.size(15.dp)
                    )
                }

                Box(
                    modifier = Modifier
                        .size(28.dp)
                        .clip(CircleShape)
                        .background(Color.White.copy(alpha = 0.08f))
                        .clickable(onClick = onOpenTrash),
                    contentAlignment = Alignment.Center
                ) {
                    Icon(
                        Icons.Rounded.DeleteOutline,
                        contentDescription = "Vault Trash",
                        tint = if (headerTotalTrashedCount > 0) Color(0xFFFCA5A5) else Color.White.copy(alpha = 0.85f),
                        modifier = Modifier.size(15.dp)
                    )
                    if (headerTotalTrashedCount > 0) {
                        Box(
                            modifier = Modifier
                                .align(Alignment.TopEnd)
                                .padding(3.dp)
                                .size(6.dp)
                                .clip(CircleShape)
                                .background(Color(0xFFEF4444))
                        )
                    }
                }

                if (canToggleFloatingMode && onToggleFloatingMode != null) {
                    Box(
                        modifier = Modifier
                            .size(28.dp)
                            .clip(CircleShape)
                            .background(Color.White.copy(alpha = 0.08f))
                            .clickable(onClick = onToggleFloatingMode),
                        contentAlignment = Alignment.Center
                    ) {
                        Icon(
                            if (isFloatingMode) Icons.Rounded.VerticalSplit else Icons.Rounded.Layers,
                            contentDescription = if (isFloatingMode) "Dock Studio" else "Float Studio",
                            tint = Color.White.copy(alpha = 0.85f),
                            modifier = Modifier.size(15.dp)
                        )
                    }
                }

                Box(
                    modifier = Modifier
                        .size(28.dp)
                        .clip(CircleShape)
                        .background(Color.White.copy(alpha = 0.08f))
                        .clickable(onClick = onClose),
                    contentAlignment = Alignment.Center
                ) {
                    Icon(Icons.Rounded.Close, "Close", tint = Color.White.copy(alpha = 0.78f), modifier = Modifier.size(16.dp))
                }
            }
        }

        if (isLcarsStudio) {
            LcarsSegmentedRule(
                palette = lpStudio,
                height = 14.dp,
                label = if (activeTab == 0) "SCIENCE // CO-PILOT" else "DATA // VAULT",
                rightEndCap = true,
                modifier = Modifier.fillMaxWidth().padding(horizontal = 12.dp)
            )
        } else {
            HorizontalDivider(color = Color.White.copy(alpha = 0.08f))
        }

        if (activeTab == 0) {
            Row(
                modifier = Modifier.fillMaxWidth().horizontalScroll(rememberScrollState()).padding(horizontal = 14.dp, vertical = 10.dp),
                horizontalArrangement = Arrangement.spacedBy(8.dp)
            ) {
                PrismCoPilotAction.entries.forEach { action ->
                    PrismPillChip(action.title, Color(action.accentHex).copy(alpha = 0.16f), Color.White) {
                        if (currentUrl.isNotBlank() && !isGeneratingTurn) onRunCoPilotAction(action)
                    }
                }
            }

            LazyColumn(
                modifier = Modifier.weight(1f).fillMaxWidth(),
                contentPadding = PaddingValues(14.dp),
                verticalArrangement = Arrangement.spacedBy(10.dp)
            ) {
                if (isGeneratingTurn) {
                    item {
                        Row(horizontalArrangement = Arrangement.spacedBy(10.dp), verticalAlignment = Alignment.CenterVertically) {
                            CircularProgressIndicator(modifier = Modifier.size(18.dp), strokeWidth = 2.dp, color = ThemeColors.accentCyan)
                            Text("Synthesizing page insights...", color = ThemeColors.textSecondary, fontSize = 12.5.sp)
                        }
                    }
                }
                if (turns.isEmpty() && !isGeneratingTurn) {
                    item {
                        Text(
                            text = if (currentUrl.isBlank()) "Open any web page to generate summaries, extract tasks to TagDoS, or ask questions."
                            else "Tap a quick chip above or ask anything about \"$pageTitle\".",
                            color = ThemeColors.textSecondary,
                            fontSize = 12.5.sp
                        )
                    }
                }
                items(turns, key = { it.id }) { turn ->
                    Column(
                        modifier = Modifier
                            .fillMaxWidth()
                            .clip(RoundedCornerShape(14.dp))
                            .background(Color.White.copy(alpha = 0.06f))
                            .padding(12.dp),
                        verticalArrangement = Arrangement.spacedBy(8.dp)
                    ) {
                        Text(turn.prompt, color = ThemeColors.accentCyan, fontSize = 12.sp, fontWeight = FontWeight.Bold)
                        Text(turn.responseMarkdown, color = Color.White, fontSize = 12.5.sp)
                        turn.keyBullets.forEach { b ->
                            Text("• $b", color = Color.White.copy(alpha = 0.86f), fontSize = 12.sp)
                        }
                        Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                            PrismPillChip("Save to Vault", ThemeColors.accentCyan.copy(alpha = 0.16f), ThemeColors.accentCyan) {
                                prismRepository.saveAiSummaryClip(turn)
                            }
                            if (turn.extractedTasks.isNotEmpty()) {
                                PrismPillChip("→ TagDoS", Color(0xFFFFB300).copy(alpha = 0.16f), Color(0xFFFFB300)) {
                                    onSendTasksToTagdos(turn.extractedTasks)
                                }
                            }
                        }
                    }
                }
            }

            Row(
                modifier = Modifier
                    .fillMaxWidth()
                    .padding(12.dp)
                    .clip(RoundedCornerShape(14.dp))
                    .background(Color.White.copy(alpha = 0.08f))
                    .padding(horizontal = 12.dp, vertical = 9.dp),
                horizontalArrangement = Arrangement.spacedBy(8.dp),
                verticalAlignment = Alignment.CenterVertically
            ) {
                BasicTextField(
                    value = customQuestion,
                    onValueChange = { customQuestion = it },
                    singleLine = true,
                    textStyle = TextStyle(color = Color.White, fontSize = 13.sp),
                    cursorBrush = SolidColor(ThemeColors.accentCyan),
                    modifier = Modifier.weight(1f),
                    decorationBox = { inner ->
                        if (customQuestion.isEmpty()) Text("Ask about this page...", color = ThemeColors.textSecondary, fontSize = 13.sp)
                        inner()
                    }
                )
                Icon(
                    Icons.Rounded.Send,
                    contentDescription = "Send",
                    tint = if (customQuestion.isNotBlank() && currentUrl.isNotBlank()) ThemeColors.accentCyan else Color.White.copy(alpha = 0.25f),
                    modifier = Modifier.size(20.dp).clickable(enabled = customQuestion.isNotBlank() && currentUrl.isNotBlank()) {
                        val q = customQuestion
                        customQuestion = ""
                        onSubmitCustomQuestion(q)
                    }
                )
            }
        } else {
            val folders by prismRepository.folders.collectAsState()
            val trashedClips by prismRepository.trashedClips.collectAsState()
            val focusedClipId by prismRepository.focusedVaultClipId.collectAsState()

            val vaultListState = rememberLazyListState()
            var inspectedClipImage by remember { mutableStateOf<Triple<String, String?, Bitmap?>?>(null) }

            var vaultScope by remember { mutableStateOf("all") } // "all", "unfiled", or folderId
            var isMultiSelectMode by remember { mutableStateOf(false) }
            var selectedClipIds by remember { mutableStateOf(setOf<String>()) }
            var showFolderEditorDialog by remember { mutableStateOf(false) }
            var editingFolderTarget by remember { mutableStateOf<PrismFolder?>(null) }
            var draftParentId by remember { mutableStateOf<String?>(null) }
            var draftFolderName by remember { mutableStateOf(PrismFolder.DEFAULT_NAME) }
            var draftFolderColorHex by remember { mutableStateOf(PrismFolder.DEFAULT_COLOR_HEX) }
            var folderPendingDelete by remember { mutableStateOf<PrismFolder?>(null) }
            var showConfirmBulkDelete by remember { mutableStateOf(false) }
            var moveClipsTargets by remember { mutableStateOf<List<String>?>(null) }

            val currentFolderId = vaultScope.takeIf { it != "all" && it != "unfiled" }
            val visibleChildFolders = remember(folders, vaultScope) {
                when (vaultScope) {
                    "all" -> folders.filter { it.parentId == null }
                    "unfiled" -> emptyList()
                    else -> folders.filter { it.parentId == vaultScope }
                }
            }
            val breadcrumbFolders = remember(folders, currentFolderId) {
                if (currentFolderId != null) prismRepository.folderBreadcrumb(currentFolderId) else emptyList()
            }

            val filtered = remember(clips, folders, vaultScope, selectedType, searchQuery) {
                val q = searchQuery.trim()
                val subtreeIds = currentFolderId?.let { prismRepository.descendantFolderIds(it) }
                clips.filter { c ->
                    val matchesScope = when (vaultScope) {
                        "all" -> true
                        "unfiled" -> c.folderId == null
                        else -> if (q.isEmpty()) c.folderId == currentFolderId else (c.folderId != null && subtreeIds?.contains(c.folderId) == true)
                    }
                    matchesScope &&
                        (selectedType == null || c.parsedType == selectedType) &&
                        (q.isBlank() || "${c.title} ${c.domain} ${c.contentText} ${c.userNote}".contains(q, ignoreCase = true))
                }
            }

            val vaultLocalOnly by prismRepository.isLocalOnlyMode.collectAsState()
            Row(
                modifier = Modifier
                    .fillMaxWidth()
                    .padding(horizontal = 14.dp, vertical = 8.dp),
                horizontalArrangement = Arrangement.spacedBy(8.dp),
                verticalAlignment = Alignment.CenterVertically
            ) {
                Row(
                    modifier = Modifier
                        .weight(1f)
                        .clip(RoundedCornerShape(10.dp))
                        .background(Color.White.copy(alpha = 0.07f))
                        .padding(horizontal = 10.dp, vertical = 8.dp),
                    horizontalArrangement = Arrangement.spacedBy(8.dp),
                    verticalAlignment = Alignment.CenterVertically
                ) {
                    Icon(Icons.Rounded.Search, null, tint = ThemeColors.textSecondary, modifier = Modifier.size(15.dp))
                    BasicTextField(
                        value = searchQuery,
                        onValueChange = { searchQuery = it },
                        singleLine = true,
                        textStyle = TextStyle(color = Color.White, fontSize = 13.sp),
                        cursorBrush = SolidColor(ThemeColors.accentCyan),
                        modifier = Modifier.weight(1f),
                        decorationBox = { inner ->
                            if (searchQuery.isEmpty()) Text("Search clips...", color = ThemeColors.textSecondary, fontSize = 12.5.sp)
                            inner()
                        }
                    )
                }
                Row(
                    modifier = Modifier
                        .clip(CircleShape)
                        .background(if (vaultLocalOnly) Color(0xFF10B981).copy(alpha = 0.18f) else Color.White.copy(alpha = 0.07f))
                        .border(1.dp, if (vaultLocalOnly) Color(0xFF10B981).copy(alpha = 0.45f) else Color.Transparent, CircleShape)
                        .clickable { prismRepository.setLocalOnlyMode(!vaultLocalOnly) }
                        .padding(horizontal = 9.dp, vertical = 7.dp),
                    horizontalArrangement = Arrangement.spacedBy(4.dp),
                    verticalAlignment = Alignment.CenterVertically
                ) {
                    Icon(
                        Icons.Rounded.Shield,
                        contentDescription = if (vaultLocalOnly) "Local-Only Mode" else "Cloud Sync Active",
                        tint = if (vaultLocalOnly) Color(0xFF10B981) else ThemeColors.textSecondary,
                        modifier = Modifier.size(13.dp)
                    )
                    Text(
                        if (vaultLocalOnly) "Local" else "Cloud",
                        color = if (vaultLocalOnly) Color(0xFF10B981) else ThemeColors.textSecondary,
                        fontSize = 11.sp,
                        fontWeight = FontWeight.SemiBold,
                        maxLines = 1,
                        softWrap = false
                    )
                }
            }

            // Hierarchical Folder Scope Strip (`All`, `Unfiled`, `+ Folder`, `Select`)
            Row(
                modifier = Modifier
                    .fillMaxWidth()
                    .horizontalScroll(rememberScrollState())
                    .padding(horizontal = 14.dp, vertical = 4.dp),
                horizontalArrangement = Arrangement.spacedBy(6.dp),
                verticalAlignment = Alignment.CenterVertically
            ) {
                PrismPillChip(
                    "All (${clips.size})",
                    if (vaultScope == "all") ThemeColors.accentCyan else Color.White.copy(alpha = 0.07f),
                    if (vaultScope == "all") Color.Black else Color.White.copy(alpha = 0.85f)
                ) { vaultScope = "all" }

                val unfiledCount = clips.count { it.folderId == null }
                PrismPillChip(
                    "Unfiled ($unfiledCount)",
                    if (vaultScope == "unfiled") ThemeColors.accentCyan else Color.White.copy(alpha = 0.07f),
                    if (vaultScope == "unfiled") Color.Black else Color.White.copy(alpha = 0.85f)
                ) { vaultScope = "unfiled" }

                Row(
                    modifier = Modifier
                        .clip(CircleShape)
                        .background(Color.White.copy(alpha = 0.09f))
                        .clickable {
                            editingFolderTarget = null
                            draftParentId = currentFolderId
                            draftFolderName = PrismFolder.DEFAULT_NAME
                            draftFolderColorHex = PrismFolder.DEFAULT_COLOR_HEX
                            showFolderEditorDialog = true
                        }
                        .padding(horizontal = 10.dp, vertical = 5.dp),
                    horizontalArrangement = Arrangement.spacedBy(4.dp),
                    verticalAlignment = Alignment.CenterVertically
                ) {
                    Icon(Icons.Rounded.CreateNewFolder, null, tint = Color.White, modifier = Modifier.size(13.dp))
                    Text("Folder", color = Color.White, fontSize = 11.sp, fontWeight = FontWeight.Bold, maxLines = 1, softWrap = false)
                }

                PrismPillChip(
                    if (isMultiSelectMode) "Done" else "Select",
                    if (isMultiSelectMode) ThemeColors.accentCyan else ThemeColors.accentCyan.copy(alpha = 0.14f),
                    if (isMultiSelectMode) Color.Black else ThemeColors.accentCyan
                ) {
                    isMultiSelectMode = !isMultiSelectMode
                    if (!isMultiSelectMode) selectedClipIds = emptySet()
                }
            }

            if (breadcrumbFolders.isNotEmpty()) {
                Row(
                    modifier = Modifier
                        .fillMaxWidth()
                        .horizontalScroll(rememberScrollState())
                        .padding(horizontal = 14.dp, vertical = 4.dp),
                    horizontalArrangement = Arrangement.spacedBy(5.dp),
                    verticalAlignment = Alignment.CenterVertically
                ) {
                    Icon(
                        Icons.Rounded.Home,
                        contentDescription = "All Folders",
                        tint = ThemeColors.accentCyan,
                        modifier = Modifier.size(15.dp).clickable { vaultScope = "all" }
                    )
                    breadcrumbFolders.forEach { crumb ->
                        Icon(Icons.Rounded.ChevronRight, null, tint = ThemeColors.textSecondary, modifier = Modifier.size(13.dp))
                        val isCurrent = crumb.id == currentFolderId
                        Row(
                            modifier = Modifier
                                .clip(CircleShape)
                                .clickable { vaultScope = crumb.id }
                                .padding(horizontal = 4.dp, vertical = 2.dp),
                            horizontalArrangement = Arrangement.spacedBy(4.dp),
                            verticalAlignment = Alignment.CenterVertically
                        ) {
                            Icon(Icons.Rounded.Folder, null, tint = parseHexColorSafe(crumb.colorHex), modifier = Modifier.size(13.dp))
                            Text(
                                crumb.name,
                                color = if (isCurrent) Color.White else Color.White.copy(alpha = 0.72f),
                                fontSize = 11.5.sp,
                                fontWeight = if (isCurrent) FontWeight.Bold else FontWeight.Medium,
                                maxLines = 1,
                                softWrap = false
                            )
                        }
                    }
                }
            }

            if (isMultiSelectMode) {
                Row(
                    modifier = Modifier
                        .fillMaxWidth()
                        .padding(horizontal = 14.dp, vertical = 4.dp)
                        .clip(RoundedCornerShape(10.dp))
                        .background(Color.White.copy(alpha = 0.06f))
                        .horizontalScroll(rememberScrollState())
                        .padding(horizontal = 10.dp, vertical = 6.dp),
                    horizontalArrangement = Arrangement.spacedBy(8.dp),
                    verticalAlignment = Alignment.CenterVertically
                ) {
                    val visibleIds = filtered.map { it.id }.toSet()
                    val allSelected = visibleIds.isNotEmpty() && visibleIds.all { selectedClipIds.contains(it) }
                    Text(
                        if (allSelected) "Clear All" else "Select All",
                        color = Color.White,
                        fontSize = 11.5.sp,
                        fontWeight = FontWeight.SemiBold,
                        maxLines = 1,
                        softWrap = false,
                        modifier = Modifier.clickable {
                            selectedClipIds = if (allSelected) selectedClipIds - visibleIds else selectedClipIds + visibleIds
                        }
                    )
                    Text("${selectedClipIds.size} selected", color = ThemeColors.textSecondary, fontSize = 11.sp, maxLines = 1, softWrap = false)
                    PrismPillChip(
                        "Move (${selectedClipIds.size})",
                        if (selectedClipIds.isEmpty()) Color.White.copy(alpha = 0.18f) else ThemeColors.accentCyan,
                        Color.Black
                    ) {
                        if (selectedClipIds.isNotEmpty()) {
                            moveClipsTargets = selectedClipIds.toList()
                        }
                    }
                    PrismPillChip(
                        "Delete (${selectedClipIds.size})",
                        if (selectedClipIds.isEmpty()) Color.White.copy(alpha = 0.12f) else Color(0xFFEF4444).copy(alpha = 0.24f),
                        if (selectedClipIds.isEmpty()) Color.White.copy(alpha = 0.45f) else Color(0xFFFF6B6B)
                    ) {
                        if (selectedClipIds.isNotEmpty()) {
                            showConfirmBulkDelete = true
                        }
                    }
                }
            }

            Row(
                modifier = Modifier.fillMaxWidth().horizontalScroll(rememberScrollState()).padding(horizontal = 14.dp, vertical = 4.dp),
                horizontalArrangement = Arrangement.spacedBy(6.dp)
            ) {
                PrismPillChip("All", if (selectedType == null) ThemeColors.accentCyan.copy(alpha = 0.24f) else Color.White.copy(alpha = 0.06f), Color.White) {
                    selectedType = null
                }
                PrismClipType.entries.forEach { t ->
                    PrismPillChip(t.displayName, if (selectedType == t) Color(t.accentHex).copy(alpha = 0.28f) else Color.White.copy(alpha = 0.06f), Color.White) {
                        selectedType = if (selectedType == t) null else t
                    }
                }
            }

            LazyColumn(
                state = vaultListState,
                modifier = Modifier.weight(1f).fillMaxWidth(),
                contentPadding = PaddingValues(14.dp),
                verticalArrangement = Arrangement.spacedBy(10.dp)
            ) {
                if (searchQuery.isBlank() && visibleChildFolders.isNotEmpty()) {
                    items(visibleChildFolders, key = { "folder_${it.id}" }) { folder ->
                        val count = prismRepository.clipCount(folder.id, includeSubfolders = true)
                        val subCount = folders.count { it.parentId == folder.id }
                        val fColor = parseHexColorSafe(folder.colorHex)
                        var showFolderMenu by remember(folder.id) { mutableStateOf(false) }

                        Row(
                            modifier = Modifier
                                .fillMaxWidth()
                                .clip(RoundedCornerShape(12.dp))
                                .background(Color.White.copy(alpha = 0.05f))
                                .border(1.dp, fColor.copy(alpha = 0.30f), RoundedCornerShape(12.dp))
                                .clickable { vaultScope = folder.id }
                                .padding(horizontal = 11.dp, vertical = 9.dp),
                            horizontalArrangement = Arrangement.spacedBy(10.dp),
                            verticalAlignment = Alignment.CenterVertically
                        ) {
                            Icon(Icons.Rounded.Folder, null, tint = fColor, modifier = Modifier.size(20.dp))
                            Column(modifier = Modifier.weight(1f)) {
                                Text(folder.name, color = Color.White, fontSize = 13.sp, fontWeight = FontWeight.SemiBold, maxLines = 1, overflow = TextOverflow.Ellipsis)
                                Text(
                                    if (subCount > 0) "$count clips · $subCount subfolders" else "$count clips",
                                    color = ThemeColors.textSecondary,
                                    fontSize = 10.5.sp
                                )
                            }
                            Box {
                                Icon(
                                    Icons.Rounded.MoreVert,
                                    contentDescription = "Folder options",
                                    tint = Color.White.copy(alpha = 0.65f),
                                    modifier = Modifier.size(18.dp).clickable { showFolderMenu = true }
                                )
                                DropdownMenu(
                                    expanded = showFolderMenu,
                                    onDismissRequest = { showFolderMenu = false }
                                ) {
                                    DropdownMenuItem(
                                        text = { Text("New Subfolder") },
                                        onClick = {
                                            showFolderMenu = false
                                            editingFolderTarget = null
                                            draftParentId = folder.id
                                            draftFolderName = PrismFolder.DEFAULT_NAME
                                            draftFolderColorHex = PrismFolder.DEFAULT_COLOR_HEX
                                            showFolderEditorDialog = true
                                        }
                                    )
                                    DropdownMenuItem(
                                        text = { Text("Rename / Color") },
                                        onClick = {
                                            showFolderMenu = false
                                            editingFolderTarget = folder
                                            draftParentId = folder.parentId
                                            draftFolderName = folder.name
                                            draftFolderColorHex = folder.colorHex
                                            showFolderEditorDialog = true
                                        }
                                    )
                                    DropdownMenuItem(
                                        text = { Text("Delete Folder…") },
                                        onClick = {
                                            showFolderMenu = false
                                            folderPendingDelete = folder
                                        }
                                    )
                                }
                            }
                            Icon(Icons.Rounded.ChevronRight, null, tint = ThemeColors.textSecondary, modifier = Modifier.size(16.dp))
                        }
                    }
                }

                items(filtered, key = { it.id }) { clip ->
                    val isSelected = selectedClipIds.contains(clip.id)
                    val assignedFolder = remember(folders, clip.folderId) { prismRepository.folderById(clip.folderId) }
                    val activeDomainMatch = lastOpenedClipId == clip.id &&
                        clip.domain.isNotBlank() &&
                        PrismSearchEngine.extractCleanDomain(currentUrl).equals(clip.domain, ignoreCase = true)
                    val isActiveInCurrentTab = currentUrl.isNotBlank() &&
                        (clip.matchesActiveUrl(currentUrl) || activeDomainMatch)
                    val isHighlighted = if (isMultiSelectMode) isSelected else isActiveInCurrentTab

                    Column(
                        modifier = Modifier
                            .fillMaxWidth()
                            .clip(RoundedCornerShape(14.dp))
                            .background(if (isHighlighted) ThemeColors.accentCyan.opacityCompat(0.14f) else Color.White.copy(alpha = 0.06f))
                            .border(
                                if (!isMultiSelectMode && isActiveInCurrentTab) 1.5.dp else 1.dp,
                                if (isHighlighted) ThemeColors.accentCyan.copy(alpha = if (isMultiSelectMode) 0.6f else 0.85f) else Color.Transparent,
                                RoundedCornerShape(14.dp)
                            )
                            .clickable {
                                if (isMultiSelectMode) {
                                    selectedClipIds = if (isSelected) selectedClipIds - clip.id else selectedClipIds + clip.id
                                } else if (clip.sourceUrl.isNotBlank()) {
                                    lastOpenedClipId = clip.id
                                    onOpenUrl(clip.sourceUrl)
                                }
                            }
                            .padding(12.dp),
                        verticalArrangement = Arrangement.spacedBy(8.dp)
                    ) {
                        Row(modifier = Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.SpaceBetween, verticalAlignment = Alignment.CenterVertically) {
                            Row(
                                horizontalArrangement = Arrangement.spacedBy(6.dp),
                                verticalAlignment = Alignment.CenterVertically,
                                modifier = Modifier.weight(1f)
                            ) {
                                if (isMultiSelectMode) {
                                    Icon(
                                        if (isSelected) Icons.Rounded.CheckCircle else Icons.Rounded.RadioButtonUnchecked,
                                        null,
                                        tint = if (isSelected) ThemeColors.accentCyan else Color.White.copy(alpha = 0.45f),
                                        modifier = Modifier.size(18.dp)
                                    )
                                }
                                Text(clip.domain.ifBlank { clip.parsedType.displayName }, color = Color(clip.parsedType.accentHex), fontSize = 11.sp, fontWeight = FontWeight.Bold, maxLines = 1, overflow = TextOverflow.Ellipsis)
                                if (prismRepository.isLocalOnlyClip(clip.id)) {
                                    Icon(
                                        Icons.Rounded.Shield,
                                        contentDescription = "Local-Only Clip",
                                        tint = Color(0xFF10B981),
                                        modifier = Modifier.size(11.dp)
                                    )
                                }
                                if (!isMultiSelectMode && isActiveInCurrentTab) {
                                    Row(
                                        modifier = Modifier
                                            .clip(CircleShape)
                                            .background(ThemeColors.accentCyan.opacityCompat(0.18f))
                                            .padding(horizontal = 6.dp, vertical = 2.dp),
                                        horizontalArrangement = Arrangement.spacedBy(4.dp),
                                        verticalAlignment = Alignment.CenterVertically
                                    ) {
                                        Box(
                                            modifier = Modifier
                                                .size(5.dp)
                                                .clip(CircleShape)
                                                .background(ThemeColors.accentCyan)
                                        )
                                        Text("Active", color = ThemeColors.accentCyan, fontSize = 9.5.sp, fontWeight = FontWeight.Bold, maxLines = 1)
                                    }
                                }
                                if (assignedFolder != null && vaultScope == "all") {
                                    Row(
                                        modifier = Modifier
                                            .clip(CircleShape)
                                            .background(parseHexColorSafe(assignedFolder.colorHex).copy(alpha = 0.18f))
                                            .padding(horizontal = 6.dp, vertical = 2.dp),
                                        horizontalArrangement = Arrangement.spacedBy(3.dp),
                                        verticalAlignment = Alignment.CenterVertically
                                    ) {
                                        Icon(Icons.Rounded.Folder, null, tint = parseHexColorSafe(assignedFolder.colorHex), modifier = Modifier.size(10.dp))
                                        Text(assignedFolder.name, color = Color.White.copy(alpha = 0.85f), fontSize = 9.5.sp, fontWeight = FontWeight.SemiBold, maxLines = 1)
                                    }
                                }
                            }
                            Row(horizontalArrangement = Arrangement.spacedBy(10.dp), verticalAlignment = Alignment.CenterVertically) {
                                Icon(
                                    Icons.Rounded.Folder,
                                    contentDescription = "Move to Folder",
                                    tint = if (assignedFolder != null) parseHexColorSafe(assignedFolder.colorHex) else Color.White.copy(alpha = 0.55f),
                                    modifier = Modifier.size(16.dp).clickable { moveClipsTargets = listOf(clip.id) }
                                )
                                Icon(
                                    if (clip.isFavorite) Icons.Rounded.Star else Icons.Rounded.StarBorder,
                                    null,
                                    tint = if (clip.isFavorite) Color(0xFFFFD166) else Color.White.copy(alpha = 0.45f),
                                    modifier = Modifier.size(16.dp).clickable { prismRepository.toggleFavoriteClip(clip.id) }
                                )
                                Icon(
                                    Icons.Rounded.DeleteOutline,
                                    null,
                                    tint = Color.White.copy(alpha = 0.45f),
                                    modifier = Modifier.size(16.dp).clickable { prismRepository.deleteClip(clip) }
                                )
                            }
                        }

                        val linkThumbUrl = clip.resolvedLinkThumbnailUrl
                        Row(
                            modifier = Modifier.fillMaxWidth(),
                            horizontalArrangement = Arrangement.spacedBy(10.dp),
                            verticalAlignment = Alignment.Top
                        ) {
                            Column(
                                modifier = Modifier.weight(1f),
                                verticalArrangement = Arrangement.spacedBy(6.dp)
                            ) {
                                Text(
                                    clip.title,
                                    color = Color.White,
                                    fontSize = 13.5.sp,
                                    fontWeight = FontWeight.Bold,
                                    maxLines = 2,
                                    overflow = TextOverflow.Ellipsis
                                )
                                if (clip.parsedType != PrismClipType.Image && clip.contentText.isNotBlank()) {
                                    Text(clip.contentText, color = Color.White.copy(alpha = 0.86f), fontSize = 12.sp, maxLines = 5, overflow = TextOverflow.Ellipsis)
                                }
                            }
                            if (!linkThumbUrl.isNullOrBlank()) {
                                AndroidLinkThumbnail(
                                    url = linkThumbUrl,
                                    onClick = { loadedBmp ->
                                        inspectedClipImage = Triple(clip.title, linkThumbUrl, loadedBmp)
                                    }
                                )
                            }
                        }

                        if (clip.parsedType == PrismClipType.Image) {
                            PrismClipThumbnailAndroid(
                                clip = clip,
                                repository = prismRepository,
                                onClick = { loadedBmp ->
                                    inspectedClipImage = Triple(clip.title, clip.sourceUrl.takeIf { it.isNotBlank() }, loadedBmp)
                                }
                            )
                            if (clip.contentText.isNotBlank()) {
                                Text(clip.contentText, color = Color.White.copy(alpha = 0.86f), fontSize = 12.sp, maxLines = 5, overflow = TextOverflow.Ellipsis)
                            }
                        }

                        Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                            PrismPillChip("→ TagDoS", Color(0xFFFFB300).copy(alpha = 0.15f), Color(0xFFFFB300)) {
                                onSendClipToTagdos(clip)
                            }
                            PrismPillChip("Read Later", ThemeColors.accentCyan.copy(alpha = 0.15f), ThemeColors.accentCyan) {
                                onSendToReadLater(clip)
                            }
                        }
                    }
                }
            }

            if (showFolderEditorDialog) {
                AlertDialog(
                    onDismissRequest = { showFolderEditorDialog = false },
                    title = { Text(if (editingFolderTarget == null) "New Vault Folder" else "Edit Vault Folder") },
                    text = {
                        Column(verticalArrangement = Arrangement.spacedBy(12.dp)) {
                            OutlinedTextField(
                                value = draftFolderName,
                                onValueChange = { draftFolderName = it },
                                label = { Text("Folder Name") },
                                singleLine = true
                            )
                            Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                                PrismFolder.PALETTE_HEXES.forEach { hex ->
                                    val c = parseHexColorSafe(hex)
                                    val active = draftFolderColorHex.equals(hex, ignoreCase = true)
                                    Box(
                                        modifier = Modifier
                                            .size(24.dp)
                                            .clip(CircleShape)
                                            .background(c)
                                            .border(if (active) 2.5.dp else 0.dp, Color.White, CircleShape)
                                            .clickable { draftFolderColorHex = hex }
                                    )
                                }
                            }
                        }
                    },
                    confirmButton = {
                        TextButton(onClick = {
                            val target = editingFolderTarget
                            if (target != null) {
                                prismRepository.updateFolder(target.id, name = draftFolderName, colorHex = draftFolderColorHex)
                            } else {
                                val created = prismRepository.createFolder(name = draftFolderName, parentId = draftParentId, colorHex = draftFolderColorHex)
                                vaultScope = created.id
                            }
                            showFolderEditorDialog = false
                        }) { Text(if (editingFolderTarget == null) "Create" else "Save") }
                    },
                    dismissButton = {
                        TextButton(onClick = { showFolderEditorDialog = false }) { Text("Cancel") }
                    }
                )
            }

            folderPendingDelete?.let { delFolder ->
                val nestedClips = prismRepository.clipCount(delFolder.id, includeSubfolders = true)
                val subtreeIds = prismRepository.descendantFolderIds(delFolder.id)
                val hasContents = nestedClips > 0 || subtreeIds.size > 1
                AlertDialog(
                    onDismissRequest = { folderPendingDelete = null },
                    title = { Text("Delete Folder \"${delFolder.name}\"?") },
                    text = {
                        Column(verticalArrangement = Arrangement.spacedBy(10.dp)) {
                            Text(
                                if (hasContents) {
                                    "Choose whether to keep the $nestedClips clip(s) inside (moving them up to the parent level) or move the folder and its contents to Vault Trash."
                                } else {
                                    "This moves the empty folder to Vault Trash."
                                }
                            )
                            Row(
                                modifier = Modifier
                                    .fillMaxWidth()
                                    .clip(RoundedCornerShape(10.dp))
                                    .background(Color.White.copy(alpha = 0.08f))
                                    .clickable {
                                        if (vaultScope == delFolder.id) {
                                            vaultScope = delFolder.parentId ?: "all"
                                        }
                                        prismRepository.deleteFolder(delFolder.id, deleteContents = false)
                                        folderPendingDelete = null
                                    }
                                    .padding(horizontal = 12.dp, vertical = 10.dp),
                                verticalAlignment = Alignment.CenterVertically
                            ) {
                                Text("Delete Folder Only (Keep Clips)", color = Color.White, fontWeight = FontWeight.SemiBold, fontSize = 13.sp)
                            }
                            if (hasContents) {
                                Row(
                                    modifier = Modifier
                                        .fillMaxWidth()
                                        .clip(RoundedCornerShape(10.dp))
                                        .background(Color(0xFFEF4444).copy(alpha = 0.22f))
                                        .clickable {
                                            if (subtreeIds.contains(vaultScope)) {
                                                vaultScope = delFolder.parentId ?: "all"
                                            }
                                            prismRepository.deleteFolder(delFolder.id, deleteContents = true)
                                            folderPendingDelete = null
                                        }
                                        .padding(horizontal = 12.dp, vertical = 10.dp),
                                    verticalAlignment = Alignment.CenterVertically
                                ) {
                                    Text("Delete Folder & $nestedClips Clip(s)", color = Color(0xFFFF6B6B), fontWeight = FontWeight.Bold, fontSize = 13.sp)
                                }
                            }
                        }
                    },
                    confirmButton = {},
                    dismissButton = {
                        TextButton(onClick = { folderPendingDelete = null }) { Text("Cancel") }
                    }
                )
            }

            if (showConfirmBulkDelete) {
                AlertDialog(
                    onDismissRequest = { showConfirmBulkDelete = false },
                    title = { Text("Delete ${selectedClipIds.size} Selected Clip(s)?") },
                    text = { Text("Selected clips will be moved to Vault Trash and can be restored within 30 days.") },
                    confirmButton = {
                        TextButton(onClick = {
                            prismRepository.deleteClips(selectedClipIds)
                            selectedClipIds = emptySet()
                            isMultiSelectMode = false
                            showConfirmBulkDelete = false
                        }) { Text("Delete", color = Color(0xFFEF4444)) }
                    },
                    dismissButton = {
                        TextButton(onClick = { showConfirmBulkDelete = false }) { Text("Cancel") }
                    }
                )
            }

            moveClipsTargets?.let { targetIds ->
                val hierarchy = remember(folders) { prismRepository.flattenedFolderHierarchy() }
                AlertDialog(
                    onDismissRequest = { moveClipsTargets = null },
                    title = { Text("Move ${targetIds.size} ${if (targetIds.size == 1) "Clip" else "Clips"}") },
                    text = {
                        Column(
                            modifier = Modifier.heightIn(max = 320.dp).verticalScroll(rememberScrollState()),
                            verticalArrangement = Arrangement.spacedBy(6.dp)
                        ) {
                            Row(
                                modifier = Modifier
                                    .fillMaxWidth()
                                    .clip(RoundedCornerShape(10.dp))
                                    .background(Color.White.copy(alpha = 0.07f))
                                    .clickable {
                                        prismRepository.moveClips(targetIds, null)
                                        moveClipsTargets = null
                                        selectedClipIds = emptySet()
                                        isMultiSelectMode = false
                                    }
                                    .padding(10.dp),
                                horizontalArrangement = Arrangement.spacedBy(8.dp),
                                verticalAlignment = Alignment.CenterVertically
                            ) {
                                Icon(Icons.Rounded.Home, null, tint = ThemeColors.accentCyan, modifier = Modifier.size(16.dp))
                                Text("Unfiled (Root)", fontWeight = FontWeight.SemiBold)
                            }

                            hierarchy.forEach { node ->
                                Row(
                                    modifier = Modifier
                                        .fillMaxWidth()
                                        .padding(start = (node.depth * 14).dp)
                                        .clip(RoundedCornerShape(10.dp))
                                        .background(Color.White.copy(alpha = 0.05f))
                                        .clickable {
                                            prismRepository.moveClips(targetIds, node.folder.id)
                                            moveClipsTargets = null
                                            selectedClipIds = emptySet()
                                            isMultiSelectMode = false
                                        }
                                        .padding(10.dp),
                                    horizontalArrangement = Arrangement.spacedBy(8.dp),
                                    verticalAlignment = Alignment.CenterVertically
                                ) {
                                    Icon(Icons.Rounded.Folder, null, tint = parseHexColorSafe(node.folder.colorHex), modifier = Modifier.size(16.dp))
                                    Text(node.folder.name, maxLines = 1, overflow = TextOverflow.Ellipsis)
                                }
                            }
                        }
                    },
                    confirmButton = {
                        TextButton(onClick = {
                            moveClipsTargets = null
                            editingFolderTarget = null
                            draftParentId = currentFolderId
                            draftFolderName = PrismFolder.DEFAULT_NAME
                            draftFolderColorHex = PrismFolder.DEFAULT_COLOR_HEX
                            showFolderEditorDialog = true
                        }) { Text("+ New Folder") }
                    },
                    dismissButton = {
                        TextButton(onClick = { moveClipsTargets = null }) { Text("Cancel") }
                    }
                )
            }

            LaunchedEffect(focusedClipId) {
                val targetId = focusedClipId ?: return@LaunchedEffect
                val targetClip = clips.firstOrNull { it.id == targetId }
                if (targetClip != null) {
                    lastOpenedClipId = targetId
                    searchQuery = ""
                    selectedType = null
                    vaultScope = targetClip.folderId ?: "all"
                    delay(90)
                    val targetFolderScope = targetClip.folderId ?: "all"
                    val matchingList = clips.filter { c ->
                        when (targetFolderScope) {
                            "all" -> true
                            "unfiled" -> c.folderId.isNullOrBlank()
                            else -> c.folderId == targetFolderScope
                        }
                    }
                    val clipIdx = matchingList.indexOfFirst { it.id == targetId }
                    if (clipIdx >= 0) {
                        val headerFolders = folders.count { f ->
                            when (targetFolderScope) {
                                "all" -> f.parentId.isNullOrBlank()
                                "unfiled" -> false
                                else -> f.parentId == targetFolderScope
                            }
                        }
                        vaultListState.animateScrollToItem((headerFolders + clipIdx).coerceAtLeast(0))
                    }
                    delay(350)
                    prismRepository.clearFocusedVaultClip()
                }
            }

            inspectedClipImage?.let { (imgTitle, imgUrl, imgBmp) ->
                AndroidEphemeralImageInspectorDialog(
                    title = imgTitle,
                    imageUrl = imgUrl,
                    initialBitmap = imgBmp,
                    onDismiss = { inspectedClipImage = null }
                )
            }
        }
    }
}

@Composable
private fun AndroidOmniboxSuggestionCard(
    suggestions: List<PrismOmniboxSuggestion>,
    onSelect: (PrismOmniboxSuggestion) -> Unit,
    onForget: (PrismOmniboxSuggestion) -> Unit,
    modifier: Modifier = Modifier
) {
    Column(
        modifier = modifier
            .clip(RoundedCornerShape(16.dp))
            .background(ThemeColors.panelSurface.copy(alpha = 0.97f))
            .border(1.dp, Color.White.copy(alpha = 0.16f), RoundedCornerShape(16.dp))
            .padding(6.dp),
        verticalArrangement = Arrangement.spacedBy(2.dp)
    ) {
        suggestions.forEach { item ->
            val icon = when (item.source) {
                PrismSuggestionSource.Pinned -> Icons.Rounded.PushPin
                PrismSuggestionSource.Vault -> Icons.Rounded.Bookmark
                PrismSuggestionSource.History -> Icons.Rounded.History
            }
            val tint = when (item.source) {
                PrismSuggestionSource.Pinned -> Color(0xFFFFD166)
                PrismSuggestionSource.Vault -> ThemeColors.accentCyan
                PrismSuggestionSource.History -> Color.White.copy(alpha = 0.72f)
            }
            Row(
                modifier = Modifier
                    .fillMaxWidth()
                    .clip(RoundedCornerShape(10.dp))
                    .clickable { onSelect(item) }
                    .padding(horizontal = 10.dp, vertical = 7.dp),
                horizontalArrangement = Arrangement.spacedBy(8.dp),
                verticalAlignment = Alignment.CenterVertically
            ) {
                Icon(icon, null, tint = tint, modifier = Modifier.size(15.dp))
                Column(modifier = Modifier.weight(1f)) {
                    Text(item.title, color = Color.White, fontSize = 12.5.sp, fontWeight = FontWeight.SemiBold, maxLines = 1, overflow = TextOverflow.Ellipsis)
                    Text(item.url, color = ThemeColors.textSecondary, fontSize = 10.5.sp, maxLines = 1, overflow = TextOverflow.Ellipsis)
                }
                Text(
                    item.source.label,
                    color = Color.White.copy(alpha = 0.72f),
                    fontSize = 9.5.sp,
                    modifier = Modifier.clip(CircleShape).background(Color.White.copy(alpha = 0.08f)).padding(horizontal = 6.dp, vertical = 2.dp)
                )
                Box(
                    modifier = Modifier
                        .size(22.dp)
                        .clip(CircleShape)
                        .background(Color.White.copy(alpha = 0.08f))
                        .clickable { onForget(item) },
                    contentAlignment = Alignment.Center
                ) {
                    Icon(
                        Icons.Rounded.Close,
                        contentDescription = "Forget Suggestion",
                        tint = Color.White.copy(alpha = 0.72f),
                        modifier = Modifier.size(12.dp)
                    )
                }
            }
        }
    }
}

@Composable
private fun AndroidTrashItemRow(
    isMultiSelect: Boolean,
    isSelected: Boolean,
    title: String,
    subtitle: String,
    tint: Color,
    updatedAtIso: String?,
    onToggleSelect: () -> Unit,
    onRestore: () -> Unit,
    onDeleteForever: () -> Unit
) {
    val updatedMs = remember(updatedAtIso) {
        try {
            if (updatedAtIso.isNullOrBlank()) System.currentTimeMillis()
            else java.time.Instant.parse(updatedAtIso).toEpochMilli()
        } catch (_: Exception) {
            System.currentTimeMillis()
        }
    }
    val daysLeft = PrismTrashRetention.daysRemaining(updatedMs)
    Row(
        modifier = Modifier
            .fillMaxWidth()
            .clip(RoundedCornerShape(12.dp))
            .background(Color.White.copy(alpha = 0.05f))
            .padding(horizontal = 10.dp, vertical = 8.dp),
        horizontalArrangement = Arrangement.spacedBy(10.dp),
        verticalAlignment = Alignment.CenterVertically
    ) {
        if (isMultiSelect) {
            Icon(
                if (isSelected) Icons.Rounded.CheckCircle else Icons.Rounded.RadioButtonUnchecked,
                null,
                tint = if (isSelected) ThemeColors.accentCyan else Color.White.copy(alpha = 0.45f),
                modifier = Modifier.size(18.dp).clickable(onClick = onToggleSelect)
            )
        }
        Column(modifier = Modifier.weight(1f), verticalArrangement = Arrangement.spacedBy(2.dp)) {
            Text(title, color = Color.White, fontSize = 13.sp, fontWeight = FontWeight.SemiBold, maxLines = 1, overflow = TextOverflow.Ellipsis)
            Text("$subtitle · ${daysLeft}d left", color = tint.copy(alpha = 0.85f), fontSize = 10.5.sp, maxLines = 1, overflow = TextOverflow.Ellipsis)
        }
        PrismPillChip("Restore", ThemeColors.accentCyan, Color.Black, onClick = onRestore)
        Icon(
            Icons.Rounded.DeleteOutline,
            contentDescription = "Delete Forever",
            tint = Color(0xFFEF4444),
            modifier = Modifier.size(18.dp).clickable(onClick = onDeleteForever)
        )
    }
}

private fun parseHexColorSafe(hex: String): Color {
    return try {
        val clean = hex.trim().removePrefix("#")
        val parsed = clean.toLong(16)
        if (clean.length <= 6) Color(parsed or 0xFF000000L) else Color(parsed)
    } catch (_: Exception) {
        Color(0xFF0A84FF)
    }
}

@Composable
private fun PrismContextSheetRow(
    icon: androidx.compose.ui.graphics.vector.ImageVector,
    label: String,
    tint: Color,
    onClick: () -> Unit
) {
    Row(
        modifier = Modifier
            .fillMaxWidth()
            .clip(RoundedCornerShape(12.dp))
            .background(Color.White.copy(alpha = 0.06f))
            .clickable(onClick = onClick)
            .padding(horizontal = 14.dp, vertical = 12.dp),
        horizontalArrangement = Arrangement.spacedBy(12.dp),
        verticalAlignment = Alignment.CenterVertically
    ) {
        Icon(icon, contentDescription = label, tint = tint, modifier = Modifier.size(18.dp))
        Text(label, color = Color.White, fontSize = 14.sp, fontWeight = FontWeight.Medium)
    }
}

@Composable
private fun PrismClipThumbnailAndroid(
    clip: PrismClip,
    repository: PrismRepository,
    onClick: ((Bitmap?) -> Unit)? = null
) {
    var bmp by remember(clip.id) { mutableStateOf<Bitmap?>(null) }
    LaunchedEffect(clip.id) {
        val file = repository.loadOrDownloadClipImage(clip)
        if (file != null && file.exists()) {
            bmp = BitmapFactory.decodeFile(file.absolutePath)
        }
    }
    bmp?.let { decoded ->
        Image(
            bitmap = decoded.asImageBitmap(),
            contentDescription = clip.title,
            modifier = Modifier
                .fillMaxWidth()
                .heightIn(max = 170.dp)
                .clip(RoundedCornerShape(10.dp))
                .then(if (onClick != null) Modifier.clickable { onClick(decoded) } else Modifier)
        )
    }
}

private val androidLinkThumbnailCache = object : LruCache<String, Bitmap>(40) {}

@Composable
private fun AndroidLinkThumbnail(
    url: String,
    onClick: ((Bitmap?) -> Unit)? = null
) {
    var bmp by remember(url) { mutableStateOf(androidLinkThumbnailCache.get(url)) }
    LaunchedEffect(url) {
        if (bmp != null) return@LaunchedEffect
        val loaded = withContext(Dispatchers.IO) {
            runCatching {
                val conn = (URL(url).openConnection() as HttpURLConnection).apply {
                    connectTimeout = 6000
                    readTimeout = 6000
                    instanceFollowRedirects = true
                    setRequestProperty("User-Agent", "Mozilla/5.0 DailyPrism/1.0")
                }
                conn.inputStream.use { stream ->
                    val bytes = stream.readBytes()
                    if (bytes.isEmpty() || bytes.size > 4_000_000) return@use null
                    val bounds = BitmapFactory.Options().apply { inJustDecodeBounds = true }
                    BitmapFactory.decodeByteArray(bytes, 0, bytes.size, bounds)
                    var sample = 1
                    while (bounds.outWidth / sample > 224 && bounds.outHeight / sample > 224) {
                        sample *= 2
                    }
                    BitmapFactory.decodeByteArray(
                        bytes,
                        0,
                        bytes.size,
                        BitmapFactory.Options().apply { inSampleSize = sample }
                    )
                }
            }.getOrNull()
        }
        if (loaded != null) {
            androidLinkThumbnailCache.put(url, loaded)
            bmp = loaded
        }
    }
    bmp?.let { decoded ->
        Image(
            bitmap = decoded.asImageBitmap(),
            contentDescription = null,
            contentScale = ContentScale.Crop,
            modifier = Modifier
                .size(56.dp)
                .clip(RoundedCornerShape(10.dp))
                .border(1.dp, Color.White.copy(alpha = 0.14f), RoundedCornerShape(10.dp))
                .then(if (onClick != null) Modifier.clickable { onClick(decoded) } else Modifier)
        )
    }
}

@Composable
private fun AndroidEphemeralImageInspectorDialog(
    title: String,
    imageUrl: String? = null,
    initialBitmap: Bitmap? = null,
    onDismiss: () -> Unit
) {
    val context = LocalContext.current
    val scope = rememberCoroutineScope()

    var baseBitmap by remember(imageUrl, initialBitmap) { mutableStateOf(initialBitmap) }
    var workingBitmap by remember(imageUrl, initialBitmap) { mutableStateOf(initialBitmap) }
    var isLoading by remember(imageUrl, initialBitmap) { mutableStateOf(initialBitmap == null && !imageUrl.isNullOrBlank()) }
    var statusBanner by remember { mutableStateOf<String?>(null) }

    var zoomScale by remember { mutableFloatStateOf(1f) }
    var panOffset by remember { mutableStateOf(Offset.Zero) }
    var isCropMode by remember { mutableStateOf(false) }
    var cropStartNorm by remember { mutableStateOf<Offset?>(null) }
    var cropEndNorm by remember { mutableStateOf<Offset?>(null) }
    var viewportSize by remember { mutableStateOf(IntSize(1, 1)) }

    LaunchedEffect(imageUrl, initialBitmap) {
        if (initialBitmap == null && !imageUrl.isNullOrBlank()) {
            isLoading = true
            val loaded = withContext(Dispatchers.IO) {
                runCatching {
                    val conn = (URL(imageUrl).openConnection() as HttpURLConnection).apply {
                        connectTimeout = 8000
                        readTimeout = 10000
                        instanceFollowRedirects = true
                        setRequestProperty("User-Agent", "Mozilla/5.0 DailyPrism/1.0")
                    }
                    conn.inputStream.use { stream ->
                        val bytes = stream.readBytes()
                        BitmapFactory.decodeByteArray(bytes, 0, bytes.size)
                    }
                }.getOrNull()
            }
            baseBitmap = loaded
            workingBitmap = loaded
            isLoading = false
        }
    }

    fun rotateWorking(degrees: Float) {
        val current = workingBitmap ?: return
        val matrix = Matrix().apply { postRotate(degrees) }
        workingBitmap = Bitmap.createBitmap(current, 0, 0, current.width, current.height, matrix, true)
        zoomScale = 1f
        panOffset = Offset.Zero
        cropStartNorm = null
        cropEndNorm = null
    }

    fun applyCrop() {
        val current = workingBitmap ?: return
        val s = cropStartNorm ?: return
        val e = cropEndNorm ?: return
        val minX = min(s.x, e.x).coerceIn(0f, 1f)
        val maxX = max(s.x, e.x).coerceIn(0f, 1f)
        val minY = min(s.y, e.y).coerceIn(0f, 1f)
        val maxY = max(s.y, e.y).coerceIn(0f, 1f)
        if (maxX - minX < 0.04f || maxY - minY < 0.04f) return

        val pxX = (minX * current.width).roundToInt().coerceIn(0, current.width - 1)
        val pxY = (minY * current.height).roundToInt().coerceIn(0, current.height - 1)
        val pxW = ((maxX - minX) * current.width).roundToInt().coerceIn(1, current.width - pxX)
        val pxH = ((maxY - minY) * current.height).roundToInt().coerceIn(1, current.height - pxY)
        workingBitmap = Bitmap.createBitmap(current, pxX, pxY, pxW, pxH)
        isCropMode = false
        cropStartNorm = null
        cropEndNorm = null
        zoomScale = 1f
        panOffset = Offset.Zero
    }

    Dialog(
        onDismissRequest = onDismiss,
        properties = DialogProperties(usePlatformDefaultWidth = false)
    ) {
        Column(
            modifier = Modifier
                .fillMaxSize()
                .background(ThemeColors.panelCanvas)
                .navigationBarsPadding()
                .padding(14.dp),
            verticalArrangement = Arrangement.spacedBy(10.dp)
        ) {
            Row(
                modifier = Modifier.fillMaxWidth(),
                horizontalArrangement = Arrangement.spacedBy(8.dp),
                verticalAlignment = Alignment.CenterVertically
            ) {
                Column(modifier = Modifier.weight(1f)) {
                    Text(
                        title.ifBlank { "Image Inspector" },
                        color = Color.White,
                        fontSize = 14.5.sp,
                        fontWeight = FontWeight.Bold,
                        maxLines = 1,
                        overflow = TextOverflow.Ellipsis
                    )
                    Text(
                        "Ephemeral edits · does NOT create Vault duplicates",
                        color = ThemeColors.textSecondary,
                        fontSize = 11.sp,
                        maxLines = 1,
                        overflow = TextOverflow.Ellipsis
                    )
                }
                Text(
                    "${(zoomScale * 100f).roundToInt()}%",
                    color = ThemeColors.accentCyan,
                    fontSize = 11.5.sp,
                    fontWeight = FontWeight.Bold,
                    modifier = Modifier
                        .clip(CircleShape)
                        .background(ThemeColors.accentCyan.opacityCompat(0.16f))
                        .clickable {
                            zoomScale = 1f
                            panOffset = Offset.Zero
                        }
                        .padding(horizontal = 9.dp, vertical = 4.dp)
                )
                IconButton(onClick = onDismiss, modifier = Modifier.size(32.dp)) {
                    Icon(Icons.Rounded.Close, "Close", tint = Color.White)
                }
            }

            if (!statusBanner.isNullOrBlank()) {
                Text(
                    statusBanner ?: "",
                    color = Color(0xFF10B981),
                    fontSize = 12.sp,
                    fontWeight = FontWeight.SemiBold
                )
            }

            val currentZoom by rememberUpdatedState(zoomScale)
            val currentPan by rememberUpdatedState(panOffset)
            val currentViewportSize by rememberUpdatedState(viewportSize)
            val currentBitmap by rememberUpdatedState(workingBitmap)
            val transformState = rememberTransformableState { zoomChange, offsetChange, _ ->
                if (!isCropMode) {
                    val bmp = currentBitmap
                    val nextZoom = (zoomScale * zoomChange).coerceIn(1f, 6f)
                    zoomScale = nextZoom
                    panOffset = if (nextZoom > 1.02f && bmp != null) {
                        clampPhotoPan(panOffset + offsetChange, nextZoom, currentViewportSize, bmp.width, bmp.height)
                    } else {
                        Offset.Zero
                    }
                }
            }

            Box(
                modifier = Modifier
                    .weight(1f)
                    .fillMaxWidth()
                    .clip(RoundedCornerShape(16.dp))
                    .clipToBounds()
                    .background(Color.Black.copy(alpha = 0.55f))
                    .border(1.dp, Color.White.copy(alpha = 0.12f), RoundedCornerShape(16.dp))
                    .onSizeChanged { viewportSize = it }
                    .then(
                        if (isCropMode) {
                            Modifier.pointerInput(workingBitmap, viewportSize) {
                                detectDragGestures(
                                    onDragStart = { start ->
                                        val w = viewportSize.width.coerceAtLeast(1).toFloat()
                                        val h = viewportSize.height.coerceAtLeast(1).toFloat()
                                        val norm = Offset((start.x / w).coerceIn(0f, 1f), (start.y / h).coerceIn(0f, 1f))
                                        cropStartNorm = norm
                                        cropEndNorm = norm
                                    },
                                    onDrag = { change, _ ->
                                        change.consume()
                                        val w = viewportSize.width.coerceAtLeast(1).toFloat()
                                        val h = viewportSize.height.coerceAtLeast(1).toFloat()
                                        cropEndNorm = Offset(
                                            (change.position.x / w).coerceIn(0f, 1f),
                                            (change.position.y / h).coerceIn(0f, 1f)
                                        )
                                    }
                                )
                            }
                        } else {
                            Modifier
                                .transformable(
                                    state = transformState,
                                    canPan = { zoomScale > 1.05f }
                                )
                                .pointerInput(Unit) {
                                    detectTapGestures(onDoubleTap = { tapOffset ->
                                        val bmp = currentBitmap ?: return@detectTapGestures
                                        val (nextZoom, nextPan) = computeDoubleTapZoom(
                                            tapOffset = tapOffset,
                                            currentScale = currentZoom,
                                            currentPan = currentPan,
                                            canvasSize = currentViewportSize,
                                            bmpWidth = bmp.width,
                                            bmpHeight = bmp.height
                                        )
                                        zoomScale = nextZoom
                                        panOffset = nextPan
                                    })
                                }
                        }
                    ),
                contentAlignment = Alignment.Center
            ) {
                if (isLoading) {
                    CircularProgressIndicator(color = ThemeColors.accentCyan)
                } else if (workingBitmap != null) {
                    val bmp = workingBitmap!!
                    Image(
                        bitmap = bmp.asImageBitmap(),
                        contentDescription = title,
                        contentScale = if (isCropMode) ContentScale.FillBounds else ContentScale.Fit,
                        modifier = Modifier
                            .fillMaxSize()
                            .graphicsLayer(
                                scaleX = zoomScale,
                                scaleY = zoomScale,
                                translationX = panOffset.x,
                                translationY = panOffset.y
                            )
                    )
                    if (isCropMode && cropStartNorm != null && cropEndNorm != null) {
                        ComposeCanvas(modifier = Modifier.fillMaxSize()) {
                            val s = cropStartNorm!!
                            val e = cropEndNorm!!
                            val left = min(s.x, e.x) * size.width
                            val top = min(s.y, e.y) * size.height
                            val w = abs(e.x - s.x) * size.width
                            val h = abs(e.y - s.y) * size.height
                            drawRect(
                                color = Color(0xFF10B981).copy(alpha = 0.22f),
                                topLeft = Offset(left, top),
                                size = Size(w, h)
                            )
                            drawRect(
                                color = Color(0xFF10B981),
                                topLeft = Offset(left, top),
                                size = Size(w, h),
                                style = Stroke(
                                    width = 4f,
                                    pathEffect = PathEffect.dashPathEffect(floatArrayOf(12f, 8f), 0f)
                                )
                            )
                        }
                    }
                } else {
                    Text("Could not load image", color = ThemeColors.textSecondary, fontSize = 13.sp)
                }
            }

            Row(
                modifier = Modifier
                    .fillMaxWidth()
                    .horizontalScroll(rememberScrollState()),
                horizontalArrangement = Arrangement.spacedBy(8.dp),
                verticalAlignment = Alignment.CenterVertically
            ) {
                PrismPillChip("Zoom -", Color.White.copy(alpha = 0.08f), Color.White) {
                    val next = (zoomScale - 0.25f).coerceAtLeast(1f)
                    zoomScale = next
                    val bmp = workingBitmap
                    panOffset = if (next <= 1.02f || bmp == null) Offset.Zero else clampPhotoPan(panOffset, next, viewportSize, bmp.width, bmp.height)
                }
                PrismPillChip("100%", Color.White.copy(alpha = 0.08f), ThemeColors.accentCyan) {
                    zoomScale = 1f
                    panOffset = Offset.Zero
                }
                PrismPillChip("Zoom +", Color.White.copy(alpha = 0.08f), Color.White) {
                    val next = (zoomScale + 0.25f).coerceAtMost(6f)
                    zoomScale = next
                    val bmp = workingBitmap
                    if (bmp != null) {
                        panOffset = clampPhotoPan(panOffset, next, viewportSize, bmp.width, bmp.height)
                    }
                }
                PrismPillChip("Rotate -90°", Color.White.copy(alpha = 0.08f), Color.White) {
                    rotateWorking(-90f)
                }
                PrismPillChip("Rotate +90°", Color.White.copy(alpha = 0.08f), Color.White) {
                    rotateWorking(90f)
                }
                PrismPillChip("Flip H", Color.White.copy(alpha = 0.08f), Color.White) {
                    val cur = workingBitmap ?: return@PrismPillChip
                    val m = Matrix().apply { postScale(-1f, 1f) }
                    workingBitmap = Bitmap.createBitmap(cur, 0, 0, cur.width, cur.height, m, true)
                    zoomScale = 1f; panOffset = Offset.Zero; cropStartNorm = null; cropEndNorm = null
                }
                PrismPillChip("Flip V", Color.White.copy(alpha = 0.08f), Color.White) {
                    val cur = workingBitmap ?: return@PrismPillChip
                    val m = Matrix().apply { postScale(1f, -1f) }
                    workingBitmap = Bitmap.createBitmap(cur, 0, 0, cur.width, cur.height, m, true)
                    zoomScale = 1f; panOffset = Offset.Zero; cropStartNorm = null; cropEndNorm = null
                }
                PrismPillChip(
                    if (isCropMode) "Cancel Crop" else "Crop",
                    if (isCropMode) Color(0xFF10B981).copy(alpha = 0.24f) else Color.White.copy(alpha = 0.08f),
                    if (isCropMode) Color(0xFF10B981) else Color.White
                ) {
                    isCropMode = !isCropMode
                    if (isCropMode) {
                        zoomScale = 1f
                        panOffset = Offset.Zero
                    }
                    cropStartNorm = null
                    cropEndNorm = null
                }
                if (isCropMode && cropStartNorm != null && cropEndNorm != null) {
                    PrismPillChip("Apply Crop", Color(0xFF10B981), Color.Black) {
                        applyCrop()
                    }
                }
                PrismPillChip("Reset", Color.White.copy(alpha = 0.08f), Color.White) {
                    workingBitmap = baseBitmap
                    zoomScale = 1f
                    panOffset = Offset.Zero
                    isCropMode = false
                    cropStartNorm = null
                    cropEndNorm = null
                }
                PrismPillChip("Save Copy", ThemeColors.accentCyan, Color.Black) {
                    val bmp = workingBitmap ?: return@PrismPillChip
                    scope.launch {
                        val saved = withContext(Dispatchers.IO) {
                            saveBitmapToGalleryAndroid(context, bmp, title)
                        }
                        statusBanner = if (saved) "Saved Copy to Pictures/DailyPrism" else "Failed to save copy"
                    }
                }
            }
        }
    }
}

private fun saveBitmapToGalleryAndroid(context: Context, bitmap: Bitmap, title: String): Boolean {
    return runCatching {
        val safeTitle = title.replace(Regex("[^a-zA-Z0-9._-]"), "_").ifBlank { "prism_image" }.take(36)
        val fileName = "${safeTitle}_${System.currentTimeMillis()}.png"
        val values = ContentValues().apply {
            put(MediaStore.Images.Media.DISPLAY_NAME, fileName)
            put(MediaStore.Images.Media.MIME_TYPE, "image/png")
            if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.Q) {
                put(MediaStore.Images.Media.RELATIVE_PATH, "${Environment.DIRECTORY_PICTURES}/DailyPrism")
                put(MediaStore.Images.Media.IS_PENDING, 1)
            }
        }
        val resolver = context.contentResolver
        val uri = resolver.insert(MediaStore.Images.Media.EXTERNAL_CONTENT_URI, values) ?: return false
        resolver.openOutputStream(uri)?.use { out ->
            bitmap.compress(Bitmap.CompressFormat.PNG, 100, out)
        }
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.Q) {
            values.clear()
            values.put(MediaStore.Images.Media.IS_PENDING, 0)
            resolver.update(uri, values, null, null)
        }
        true
    }.getOrDefault(false)
}

@OptIn(ExperimentalMaterial3Api::class)
@Composable
private fun AndroidVaultTrashSheet(
    prismRepository: PrismRepository,
    onDismiss: () -> Unit
) {
    val trashedClips by prismRepository.trashedClips.collectAsState()
    val trashedFolders by prismRepository.trashedFolders.collectAsState()
    val trashedPins by prismRepository.trashedPinnedSites.collectAsState()
    val isLoadingTrash by prismRepository.isLoadingTrash.collectAsState()
    val totalTrashedCount = trashedClips.size + trashedFolders.size + trashedPins.size

    var trashFilterTab by remember { mutableStateOf("all") }
    var trashMultiSelect by remember { mutableStateOf(false) }
    var selectedTrashKeys by remember { mutableStateOf(setOf<String>()) }
    var confirmEmptyTrash by remember { mutableStateOf(false) }

    LaunchedEffect(Unit) {
        prismRepository.loadRemoteTrash()
    }

    val isLcarsTrash = LocalDailySkin.current.isLcars
    val lpTrash = LocalLcarsPalette.current
    ModalBottomSheet(
        onDismissRequest = onDismiss,
        containerColor = if (isLcarsTrash) Color.Black else ThemeColors.panelSurface
    ) {
        Column(
            modifier = Modifier
                .fillMaxWidth()
                .heightIn(min = 360.dp, max = 640.dp)
                .navigationBarsPadding()
                .padding(horizontal = 16.dp, vertical = 8.dp),
            verticalArrangement = Arrangement.spacedBy(10.dp)
        ) {
            if (isLcarsTrash) {
                LcarsSegmentedRule(
                    palette = lpTrash,
                    height = 14.dp,
                    label = "VAULT // TRASH ARCHIVE",
                    rightEndCap = true,
                    modifier = Modifier.fillMaxWidth()
                )
            }
            Row(
                modifier = Modifier.fillMaxWidth(),
                horizontalArrangement = Arrangement.SpaceBetween,
                verticalAlignment = Alignment.CenterVertically
            ) {
                Row(horizontalArrangement = Arrangement.spacedBy(8.dp), verticalAlignment = Alignment.CenterVertically) {
                    Icon(Icons.Rounded.DeleteSweep, null, tint = ThemeColors.accentCyan, modifier = Modifier.size(18.dp))
                    Text("Vault Trash", color = Color.White, fontSize = 15.sp, fontWeight = FontWeight.Bold)
                    if (isLoadingTrash) {
                        CircularProgressIndicator(modifier = Modifier.size(14.dp), strokeWidth = 2.dp, color = ThemeColors.accentCyan)
                    }
                }
                Row(horizontalArrangement = Arrangement.spacedBy(10.dp), verticalAlignment = Alignment.CenterVertically) {
                    if (totalTrashedCount > 0) {
                        PrismPillChip(
                            if (trashMultiSelect) "Done" else "Select",
                            if (trashMultiSelect) ThemeColors.accentCyan else ThemeColors.accentCyan.copy(alpha = 0.14f),
                            if (trashMultiSelect) Color.Black else ThemeColors.accentCyan
                        ) {
                            trashMultiSelect = !trashMultiSelect
                            if (!trashMultiSelect) selectedTrashKeys = emptySet()
                        }
                        Text(
                            "Empty",
                            color = Color(0xFFEF4444),
                            fontSize = 12.5.sp,
                            fontWeight = FontWeight.Bold,
                            modifier = Modifier.clickable { confirmEmptyTrash = true }
                        )
                    }
                }
            }

            Row(
                modifier = Modifier.fillMaxWidth().horizontalScroll(rememberScrollState()),
                horizontalArrangement = Arrangement.spacedBy(6.dp)
            ) {
                PrismPillChip("All ($totalTrashedCount)", if (trashFilterTab == "all") ThemeColors.accentCyan else Color.White.copy(alpha = 0.08f), if (trashFilterTab == "all") Color.Black else Color.White) { trashFilterTab = "all" }
                PrismPillChip("Clips (${trashedClips.size})", if (trashFilterTab == "clips") ThemeColors.accentCyan else Color.White.copy(alpha = 0.08f), if (trashFilterTab == "clips") Color.Black else Color.White) { trashFilterTab = "clips" }
                PrismPillChip("Folders (${trashedFolders.size})", if (trashFilterTab == "folders") ThemeColors.accentCyan else Color.White.copy(alpha = 0.08f), if (trashFilterTab == "folders") Color.Black else Color.White) { trashFilterTab = "folders" }
                PrismPillChip("Pins (${trashedPins.size})", if (trashFilterTab == "pins") ThemeColors.accentCyan else Color.White.copy(alpha = 0.08f), if (trashFilterTab == "pins") Color.Black else Color.White) { trashFilterTab = "pins" }
            }

            Text(
                "Deleted items stay recoverable for 30 days, then are permanently purged automatically.",
                color = ThemeColors.textSecondary,
                fontSize = 11.sp
            )

            if (trashMultiSelect && selectedTrashKeys.isNotEmpty()) {
                Row(
                    modifier = Modifier.fillMaxWidth().clip(RoundedCornerShape(10.dp)).background(Color.White.copy(alpha = 0.06f)).padding(horizontal = 10.dp, vertical = 6.dp),
                    horizontalArrangement = Arrangement.SpaceBetween,
                    verticalAlignment = Alignment.CenterVertically
                ) {
                    Text("${selectedTrashKeys.size} selected", color = Color.White, fontSize = 11.5.sp)
                    Row(horizontalArrangement = Arrangement.spacedBy(6.dp)) {
                        PrismPillChip("Restore", ThemeColors.accentCyan, Color.Black) {
                            selectedTrashKeys.forEach { key ->
                                val parts = key.split(":", limit = 2)
                                if (parts.size == 2) {
                                    when (parts[0]) {
                                        "c" -> prismRepository.restoreClip(parts[1])
                                        "f" -> prismRepository.restoreFolder(parts[1])
                                        "p" -> prismRepository.restorePinnedSite(parts[1])
                                    }
                                }
                            }
                            selectedTrashKeys = emptySet()
                            trashMultiSelect = false
                        }
                        PrismPillChip("Delete", Color(0xFFEF4444), Color.White) {
                            val cIds = selectedTrashKeys.filter { it.startsWith("c:") }.map { it.removePrefix("c:") }
                            val fIds = selectedTrashKeys.filter { it.startsWith("f:") }.map { it.removePrefix("f:") }
                            val pIds = selectedTrashKeys.filter { it.startsWith("p:") }.map { it.removePrefix("p:") }
                            prismRepository.permanentlyDeleteTrashItems(cIds, fIds, pIds)
                            selectedTrashKeys = emptySet()
                            trashMultiSelect = false
                        }
                    }
                }
            }

            LazyColumn(
                modifier = Modifier.weight(1f).fillMaxWidth(),
                verticalArrangement = Arrangement.spacedBy(8.dp)
            ) {
                if (totalTrashedCount == 0) {
                    item {
                        Text("Trash is empty.", color = ThemeColors.textSecondary, fontSize = 12.5.sp, modifier = Modifier.padding(24.dp))
                    }
                } else {
                    if (trashFilterTab == "all" || trashFilterTab == "clips") {
                        items(trashedClips, key = { "tc_${it.id}" }) { tc ->
                            val k = "c:${tc.id}"
                            AndroidTrashItemRow(
                                isMultiSelect = trashMultiSelect,
                                isSelected = selectedTrashKeys.contains(k),
                                title = tc.title,
                                subtitle = "${tc.parsedType.displayName} · ${tc.domain}",
                                tint = Color(tc.parsedType.accentHex),
                                updatedAtIso = tc.updatedAt,
                                onToggleSelect = {
                                    selectedTrashKeys = if (selectedTrashKeys.contains(k)) selectedTrashKeys - k else selectedTrashKeys + k
                                },
                                onRestore = { prismRepository.restoreClip(tc.id) },
                                onDeleteForever = { prismRepository.permanentlyDeleteTrashItems(clipIds = listOf(tc.id)) }
                            )
                        }
                    }
                    if (trashFilterTab == "all" || trashFilterTab == "folders") {
                        items(trashedFolders, key = { "tf_${it.id}" }) { tf ->
                            val k = "f:${tf.id}"
                            AndroidTrashItemRow(
                                isMultiSelect = trashMultiSelect,
                                isSelected = selectedTrashKeys.contains(k),
                                title = tf.name,
                                subtitle = "Folder",
                                tint = parseHexColorSafe(tf.colorHex),
                                updatedAtIso = tf.updatedAt,
                                onToggleSelect = {
                                    selectedTrashKeys = if (selectedTrashKeys.contains(k)) selectedTrashKeys - k else selectedTrashKeys + k
                                },
                                onRestore = { prismRepository.restoreFolder(tf.id) },
                                onDeleteForever = { prismRepository.permanentlyDeleteTrashItems(folderIds = listOf(tf.id)) }
                            )
                        }
                    }
                    if (trashFilterTab == "all" || trashFilterTab == "pins") {
                        items(trashedPins, key = { "tp_${it.id}" }) { tp ->
                            val k = "p:${tp.id}"
                            AndroidTrashItemRow(
                                isMultiSelect = trashMultiSelect,
                                isSelected = selectedTrashKeys.contains(k),
                                title = tp.title,
                                subtitle = "Pinned Site · ${tp.domain}",
                                tint = Color(0xFFFFD166),
                                updatedAtIso = tp.updatedAt,
                                onToggleSelect = {
                                    selectedTrashKeys = if (selectedTrashKeys.contains(k)) selectedTrashKeys - k else selectedTrashKeys + k
                                },
                                onRestore = { prismRepository.restorePinnedSite(tp.id) },
                                onDeleteForever = { prismRepository.permanentlyDeleteTrashItems(pinIds = listOf(tp.id)) }
                            )
                        }
                    }
                }
            }
        }
    }

    if (confirmEmptyTrash) {
        AlertDialog(
            onDismissRequest = { confirmEmptyTrash = false },
            title = { Text("Empty Trash Permanently?") },
            text = { Text("This permanently removes ${trashedClips.size} clip(s), ${trashedFolders.size} folder(s), and ${trashedPins.size} pinned site(s) from Supabase and Storage. Active Vault items stay untouched.") },
            confirmButton = {
                TextButton(onClick = {
                    prismRepository.emptyTrash()
                    confirmEmptyTrash = false
                }) { Text("Empty Trash", color = Color(0xFFEF4444)) }
            },
            dismissButton = {
                TextButton(onClick = { confirmEmptyTrash = false }) { Text("Cancel") }
            }
        )
    }
}

@Composable
private fun PrismPillChip(label: String, bg: Color, fg: Color, onClick: () -> Unit) {
    Box(
        modifier = Modifier
            .clip(CircleShape)
            .background(bg)
            .clickable(onClick = onClick)
            .padding(horizontal = 10.dp, vertical = 5.dp)
    ) {
        Text(label, color = fg, fontSize = 11.sp, fontWeight = FontWeight.Bold, maxLines = 1, softWrap = false)
    }
}
