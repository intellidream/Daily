package com.intellidream.daily.presentation.prism

import android.content.ContentResolver
import android.content.ContentValues
import android.content.Context
import android.content.Intent
import android.graphics.Bitmap
import android.graphics.BitmapFactory
import android.graphics.Matrix
import android.net.Uri
import android.os.Build
import android.os.Environment
import android.provider.DocumentsContract
import android.provider.MediaStore
import android.util.LruCache
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.contract.ActivityResultContracts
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
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.aspectRatio
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.grid.GridCells
import androidx.compose.foundation.lazy.grid.LazyVerticalGrid
import androidx.compose.foundation.lazy.grid.itemsIndexed
import androidx.compose.foundation.lazy.itemsIndexed
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.BasicTextField
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.automirrored.rounded.ArrowBack
import androidx.compose.material.icons.automirrored.rounded.ViewList
import androidx.compose.material.icons.rounded.ChevronLeft
import androidx.compose.material.icons.rounded.ChevronRight
import androidx.compose.material.icons.rounded.Close
import androidx.compose.material.icons.rounded.CreateNewFolder
import androidx.compose.material.icons.rounded.Crop
import androidx.compose.material.icons.rounded.Download
import androidx.compose.material.icons.rounded.Flip
import androidx.compose.material.icons.rounded.Folder
import androidx.compose.material.icons.rounded.GridView
import androidx.compose.material.icons.rounded.Image
import androidx.compose.material.icons.rounded.Info
import androidx.compose.material.icons.rounded.PhotoLibrary
import androidx.compose.material.icons.rounded.Refresh
import androidx.compose.material.icons.rounded.RotateLeft
import androidx.compose.material.icons.rounded.RotateRight
import androidx.compose.material.icons.rounded.Search
import androidx.compose.material.icons.rounded.SwapVert
import androidx.compose.material.icons.rounded.TableRows
import androidx.compose.material.icons.rounded.ZoomIn
import androidx.compose.material.icons.rounded.ZoomOut
import androidx.compose.material3.CircularProgressIndicator
import androidx.compose.material3.DropdownMenu
import androidx.compose.material3.DropdownMenuItem
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.DisposableEffect
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableFloatStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.rememberUpdatedState
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.draw.clipToBounds
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.geometry.Size
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.PathEffect
import androidx.compose.ui.graphics.SolidColor
import androidx.compose.ui.graphics.asImageBitmap
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.compose.ui.graphics.graphicsLayer
import androidx.compose.ui.input.pointer.pointerInput
import androidx.compose.ui.layout.ContentScale
import androidx.compose.ui.layout.onSizeChanged
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.text.TextStyle
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.IntSize
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import com.intellidream.daily.database.PrismRepository
import com.intellidream.daily.model.PrismClip
import com.intellidream.daily.model.PrismClipType
import com.intellidream.daily.designsystem.ThemeColors
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext
import java.io.File
import java.net.HttpURLConnection
import java.net.URL
import java.text.SimpleDateFormat
import java.util.Date
import java.util.Locale
import kotlin.math.abs
import kotlin.math.max
import kotlin.math.min
import kotlin.math.roundToInt

internal fun computePhotoFitSize(canvasSize: IntSize, bmpWidth: Int, bmpHeight: Int): Size {
    if (canvasSize.width <= 0 || canvasSize.height <= 0 || bmpWidth <= 0 || bmpHeight <= 0) {
        return Size.Zero
    }
    val cw = canvasSize.width.toFloat()
    val ch = canvasSize.height.toFloat()
    val imgAspect = bmpWidth.toFloat() / bmpHeight.toFloat().coerceAtLeast(1f)
    val boxAspect = cw / ch.coerceAtLeast(1f)
    return if (imgAspect > boxAspect) {
        Size(cw, cw / imgAspect)
    } else {
        Size(ch * imgAspect, ch)
    }
}

internal fun clampPhotoPan(
    pan: Offset,
    scale: Float,
    canvasSize: IntSize,
    bmpWidth: Int,
    bmpHeight: Int
): Offset {
    if (scale <= 1.01f) return Offset.Zero
    val fit = computePhotoFitSize(canvasSize, bmpWidth, bmpHeight)
    if (fit.width <= 0f || fit.height <= 0f) return Offset.Zero
    val maxX = ((fit.width * scale - canvasSize.width) / 2f).coerceAtLeast(0f)
    val maxY = ((fit.height * scale - canvasSize.height) / 2f).coerceAtLeast(0f)
    return Offset(
        x = pan.x.coerceIn(-maxX, maxX),
        y = pan.y.coerceIn(-maxY, maxY)
    )
}

internal fun computeDoubleTapZoom(
    tapOffset: Offset,
    currentScale: Float,
    currentPan: Offset,
    canvasSize: IntSize,
    bmpWidth: Int,
    bmpHeight: Int
): Pair<Float, Offset> {
    if (currentScale > 1.15f) return 1f to Offset.Zero
    val s1 = currentScale.coerceAtLeast(0.01f)
    val s2 = 2.5f
    val ux = tapOffset.x - canvasSize.width / 2f
    val uy = tapOffset.y - canvasSize.height / 2f
    val imgX = (ux - currentPan.x) / s1
    val imgY = (uy - currentPan.y) / s1
    val rawPan = Offset(-imgX * s2, -imgY * s2)
    return s2 to clampPhotoPan(rawPan, s2, canvasSize, bmpWidth, bmpHeight)
}

private enum class AndroidPhotoSource(val label: String) {
    VAULT("Vault"),
    LOCAL("Local Folder")
}

private enum class AndroidPhotoViewMode(val label: String) {
    THUMBNAILS("Grid"),
    LIST("List"),
    DETAILS("Details")
}

private enum class AndroidPhotoSortOption(val label: String) {
    DATE_NEWEST("Newest"),
    DATE_OLDEST("Oldest"),
    NAME_ASC("Name A–Z"),
    NAME_DESC("Name Z–A"),
    SIZE_LARGEST("Size Largest")
}

private data class AndroidPhotoItem(
    val id: String,
    val title: String,
    val sourceLabel: String,
    val modifiedAtMs: Long,
    val sizeBytes: Long?,
    val width: Int?,
    val height: Int?,
    val localFile: File?,
    val contentUri: Uri?,
    val remoteUrl: String?,
    val vaultClip: PrismClip?
) {
    val dimensionsText: String
        get() = if (width != null && height != null && width > 0 && height > 0) "${width}×${height}" else "—"

    val sizeText: String
        get() = sizeBytes?.let { formatBytesCompact(it) } ?: "—"
}

private object AndroidPhotoThumbCache {
    private const val MAX_BYTES = 24 * 1024 * 1024
    val cache = object : LruCache<String, Bitmap>(MAX_BYTES) {
        override fun sizeOf(key: String, value: Bitmap): Int = value.byteCount
    }
}

private val supportedAndroidImageExts = setOf(
    "jpg", "jpeg", "png", "webp", "gif", "heic", "heif", "bmp", "avif"
)

private fun formatBytesCompact(bytes: Long): String {
    if (bytes < 0L) return "—"
    if (bytes < 1024L) return "$bytes B"
    val kb = bytes / 1024.0
    if (kb < 1024.0) return String.format(Locale.US, "%.0f KB", kb)
    val mb = kb / 1024.0
    if (mb < 1024.0) return String.format(Locale.US, "%.1f MB", mb)
    return String.format(Locale.US, "%.2f GB", mb / 1024.0)
}

private fun calculateInSampleSize(rawW: Int, rawH: Int, targetMax: Int): Int {
    var inSampleSize = 1
    var longest = max(rawW, rawH)
    while (longest / inSampleSize > targetMax * 2) {
        inSampleSize *= 2
    }
    return inSampleSize.coerceAtLeast(1)
}

private fun decodeSampledBytes(bytes: ByteArray, maxPixel: Int): Bitmap? {
    val bounds = BitmapFactory.Options().apply { inJustDecodeBounds = true }
    BitmapFactory.decodeByteArray(bytes, 0, bytes.size, bounds)
    if (bounds.outWidth <= 0 || bounds.outHeight <= 0) return null
    val opts = BitmapFactory.Options().apply {
        inSampleSize = calculateInSampleSize(bounds.outWidth, bounds.outHeight, maxPixel)
    }
    return runCatching { BitmapFactory.decodeByteArray(bytes, 0, bytes.size, opts) }.getOrNull()
}

private fun decodeSampledFile(file: File, maxPixel: Int): Bitmap? {
    if (!file.exists()) return null
    val bounds = BitmapFactory.Options().apply { inJustDecodeBounds = true }
    BitmapFactory.decodeFile(file.absolutePath, bounds)
    if (bounds.outWidth <= 0 || bounds.outHeight <= 0) return null
    val opts = BitmapFactory.Options().apply {
        inSampleSize = calculateInSampleSize(bounds.outWidth, bounds.outHeight, maxPixel)
    }
    return runCatching { BitmapFactory.decodeFile(file.absolutePath, opts) }.getOrNull()
}

private fun decodeSampledUri(resolver: ContentResolver, uri: Uri, maxPixel: Int): Bitmap? {
    return runCatching {
        val bounds = BitmapFactory.Options().apply { inJustDecodeBounds = true }
        resolver.openInputStream(uri)?.use { BitmapFactory.decodeStream(it, null, bounds) }
        if (bounds.outWidth <= 0 || bounds.outHeight <= 0) return null
        val opts = BitmapFactory.Options().apply {
            inSampleSize = calculateInSampleSize(bounds.outWidth, bounds.outHeight, maxPixel)
        }
        resolver.openInputStream(uri)?.use { BitmapFactory.decodeStream(it, null, opts) }
    }.getOrNull()
}

private fun scanSafFolderImages(context: Context, treeUri: Uri): Pair<String, List<AndroidPhotoItem>> {
    val resolver = context.contentResolver
    val docId = DocumentsContract.getTreeDocumentId(treeUri)
    val childrenUri = DocumentsContract.buildChildDocumentsUriUsingTree(treeUri, docId)
    val folderLabel = docId.substringAfterLast(':').substringAfterLast('/').ifBlank { "Local Folder" }
    val projection = arrayOf(
        DocumentsContract.Document.COLUMN_DOCUMENT_ID,
        DocumentsContract.Document.COLUMN_DISPLAY_NAME,
        DocumentsContract.Document.COLUMN_MIME_TYPE,
        DocumentsContract.Document.COLUMN_SIZE,
        DocumentsContract.Document.COLUMN_LAST_MODIFIED
    )
    val results = mutableListOf<AndroidPhotoItem>()
    runCatching {
        resolver.query(childrenUri, projection, null, null, null)?.use { cursor ->
            val idIdx = cursor.getColumnIndex(DocumentsContract.Document.COLUMN_DOCUMENT_ID)
            val nameIdx = cursor.getColumnIndex(DocumentsContract.Document.COLUMN_DISPLAY_NAME)
            val mimeIdx = cursor.getColumnIndex(DocumentsContract.Document.COLUMN_MIME_TYPE)
            val sizeIdx = cursor.getColumnIndex(DocumentsContract.Document.COLUMN_SIZE)
            val modIdx = cursor.getColumnIndex(DocumentsContract.Document.COLUMN_LAST_MODIFIED)
            while (cursor.moveToNext()) {
                val childId = if (idIdx >= 0) cursor.getString(idIdx) ?: continue else continue
                val name = if (nameIdx >= 0) cursor.getString(nameIdx) ?: "Image" else "Image"
                val mime = if (mimeIdx >= 0) cursor.getString(mimeIdx).orEmpty() else ""
                val ext = name.substringAfterLast('.', "").lowercase(Locale.ROOT)
                val isImg = mime.startsWith("image/", ignoreCase = true) || ext in supportedAndroidImageExts
                if (!isImg) continue
                val sizeVal = if (sizeIdx >= 0 && !cursor.isNull(sizeIdx)) cursor.getLong(sizeIdx) else null
                val modVal = if (modIdx >= 0 && !cursor.isNull(modIdx)) cursor.getLong(modIdx) else 0L
                val childUri = DocumentsContract.buildDocumentUriUsingTree(treeUri, childId)
                results.add(
                    AndroidPhotoItem(
                        id = "saf:$childUri",
                        title = name,
                        sourceLabel = folderLabel,
                        modifiedAtMs = modVal,
                        sizeBytes = sizeVal,
                        width = null,
                        height = null,
                        localFile = null,
                        contentUri = childUri,
                        remoteUrl = null,
                        vaultClip = null
                    )
                )
            }
        }
    }
    return folderLabel to results
}

private fun savePhotoBitmapCopy(context: Context, bitmap: Bitmap, title: String): Boolean {
    return runCatching {
        val safeTitle = title.replace(Regex("[^a-zA-Z0-9._-]"), "_").ifBlank { "prism_photo" }.take(36)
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

@Composable
internal fun PrismPhotoViewerView(
    prismRepository: PrismRepository,
    showBackToBrowserButton: Boolean = false,
    onBackToBrowser: () -> Unit = {},
    modifier: Modifier = Modifier
) {
    val context = LocalContext.current
    val scope = rememberCoroutineScope()
    val clips by prismRepository.clips.collectAsState()
    val folders by prismRepository.folders.collectAsState()

    var sourceMode by remember { mutableStateOf(AndroidPhotoSource.VAULT) }
    var vaultFolderScope by remember { mutableStateOf("all") }
    var localTreeUri by remember { mutableStateOf<Uri?>(null) }
    var localFolderLabel by remember { mutableStateOf("Local Folder") }
    var localItems by remember { mutableStateOf<List<AndroidPhotoItem>>(emptyList()) }
    var isScanningLocal by remember { mutableStateOf(false) }

    var viewMode by remember { mutableStateOf(AndroidPhotoViewMode.THUMBNAILS) }
    var sortOption by remember { mutableStateOf(AndroidPhotoSortOption.DATE_NEWEST) }
    var showSortMenu by remember { mutableStateOf(false) }
    var showFolderMenu by remember { mutableStateOf(false) }
    var searchQuery by remember { mutableStateOf("") }
    var showInfoBar by remember { mutableStateOf(true) }

    // Lightbox State
    var activeLightboxIndex by remember { mutableStateOf<Int?>(null) }
    var baseBitmap by remember { mutableStateOf<Bitmap?>(null) }
    var workingBitmap by remember { mutableStateOf<Bitmap?>(null) }
    var activeLoadedBytes by remember { mutableStateOf<Long?>(null) }
    var isLoadingFull by remember { mutableStateOf(false) }
    var zoomScale by remember { mutableFloatStateOf(1f) }
    var panOffset by remember { mutableStateOf(Offset.Zero) }
    var isCropMode by remember { mutableStateOf(false) }
    var cropStartNorm by remember { mutableStateOf<Offset?>(null) }
    var cropEndNorm by remember { mutableStateOf<Offset?>(null) }
    var statusBanner by remember { mutableStateOf<String?>(null) }

    val folderPickerLauncher = rememberLauncherForActivityResult(
        contract = ActivityResultContracts.OpenDocumentTree()
    ) { uri ->
        if (uri != null) {
            runCatching {
                context.contentResolver.takePersistableUriPermission(
                    uri,
                    Intent.FLAG_GRANT_READ_URI_PERMISSION
                )
            }
            localTreeUri = uri
            isScanningLocal = true
            AndroidPhotoThumbCache.cache.evictAll()
            scope.launch {
                val (label, found) = withContext(Dispatchers.IO) {
                    scanSafFolderImages(context, uri)
                }
                localFolderLabel = label
                localItems = found
                isScanningLocal = false
            }
        }
    }

    val vaultItems = remember(clips, folders, vaultFolderScope) {
        val folderNames = folders.associate { it.id to it.name }
        clips.filter { clip ->
            val isPhoto = clip.parsedType == PrismClipType.Image || clip.resolvedLinkThumbnailUrl != null
            if (!isPhoto) return@filter false
            when (vaultFolderScope) {
                "all" -> true
                "unfiled" -> clip.folderId == null
                else -> clip.folderId == vaultFolderScope
            }
        }.map { clip ->
            val localFile = prismRepository.localClipImageFile(clip.id).takeIf { it.exists() }
            val folderName = clip.folderId?.let { folderNames[it] } ?: "Unfiled"
            val ts = runCatching {
                clip.createdAt?.take(19)?.let {
                    SimpleDateFormat("yyyy-MM-dd'T'HH:mm:ss", Locale.US).parse(it)?.time
                } ?: 0L
            }.getOrDefault(0L)
            AndroidPhotoItem(
                id = "vault:${clip.id}",
                title = clip.title.ifBlank { clip.domain },
                sourceLabel = "Vault · $folderName",
                modifiedAtMs = ts,
                sizeBytes = localFile?.length(),
                width = clip.imageWidth,
                height = clip.imageHeight,
                localFile = localFile,
                contentUri = null,
                remoteUrl = clip.resolvedLinkThumbnailUrl ?: clip.previewImageUrl,
                vaultClip = clip
            )
        }
    }

    val displayedItems = remember(sourceMode, vaultItems, localItems, searchQuery, sortOption) {
        val raw = if (sourceMode == AndroidPhotoSource.VAULT) vaultItems else localItems
        val q = searchQuery.trim().lowercase(Locale.ROOT)
        val filtered = if (q.isEmpty()) raw else raw.filter {
            it.title.lowercase(Locale.ROOT).contains(q) || it.sourceLabel.lowercase(Locale.ROOT).contains(q)
        }
        when (sortOption) {
            AndroidPhotoSortOption.DATE_NEWEST -> filtered.sortedByDescending { it.modifiedAtMs }
            AndroidPhotoSortOption.DATE_OLDEST -> filtered.sortedBy { it.modifiedAtMs }
            AndroidPhotoSortOption.NAME_ASC -> filtered.sortedBy { it.title.lowercase(Locale.ROOT) }
            AndroidPhotoSortOption.NAME_DESC -> filtered.sortedByDescending { it.title.lowercase(Locale.ROOT) }
            AndroidPhotoSortOption.SIZE_LARGEST -> filtered.sortedByDescending { it.sizeBytes ?: -1L }
        }
    }

    DisposableEffect(Unit) {
        onDispose {
            baseBitmap = null
            workingBitmap = null
        }
    }

    fun openLightboxAt(index: Int) {
        if (index !in displayedItems.indices) return
        val target = displayedItems[index]
        activeLightboxIndex = index
        baseBitmap = null
        workingBitmap = null
        activeLoadedBytes = target.sizeBytes
        zoomScale = 1f
        panOffset = Offset.Zero
        isCropMode = false
        cropStartNorm = null
        cropEndNorm = null
        statusBanner = null
        isLoadingFull = true
        scope.launch {
            val loaded = withContext(Dispatchers.IO) {
                var bmp: Bitmap? = null
                var byteLen: Long? = target.sizeBytes
                if (target.localFile != null && target.localFile.exists()) {
                    byteLen = target.localFile.length()
                    bmp = decodeSampledFile(target.localFile, 2400)
                } else if (target.contentUri != null) {
                    bmp = decodeSampledUri(context.contentResolver, target.contentUri, 2400)
                } else if (target.vaultClip != null) {
                    val downloaded = prismRepository.loadOrDownloadClipImage(target.vaultClip)
                    if (downloaded != null && downloaded.exists()) {
                        byteLen = downloaded.length()
                        bmp = decodeSampledFile(downloaded, 2400)
                    }
                }
                if (bmp == null && !target.remoteUrl.isNullOrBlank()) {
                    runCatching {
                        val conn = (URL(target.remoteUrl).openConnection() as HttpURLConnection).apply {
                            connectTimeout = 8000
                            readTimeout = 10000
                            instanceFollowRedirects = true
                            setRequestProperty("User-Agent", "Mozilla/5.0 DailyPrism/1.0")
                        }
                        conn.inputStream.use { s ->
                            val bytes = s.readBytes()
                            byteLen = bytes.size.toLong()
                            bmp = decodeSampledBytes(bytes, 2400)
                        }
                    }
                }
                bmp to byteLen
            }
            if (activeLightboxIndex == index) {
                baseBitmap = loaded.first
                workingBitmap = loaded.first
                activeLoadedBytes = loaded.second ?: target.sizeBytes
                isLoadingFull = false
            }
        }
    }

    fun closeLightbox() {
        activeLightboxIndex = null
        baseBitmap = null
        workingBitmap = null
        zoomScale = 1f
        panOffset = Offset.Zero
        isCropMode = false
        cropStartNorm = null
        cropEndNorm = null
    }

    fun transformWorking(degrees: Float = 0f, flipH: Boolean = false, flipV: Boolean = false, label: String) {
        val current = workingBitmap ?: return
        val matrix = Matrix().apply {
            if (degrees != 0f) postRotate(degrees)
            if (flipH || flipV) postScale(if (flipH) -1f else 1f, if (flipV) -1f else 1f)
        }
        workingBitmap = Bitmap.createBitmap(current, 0, 0, current.width, current.height, matrix, true)
        zoomScale = 1f
        panOffset = Offset.Zero
        cropStartNorm = null
        cropEndNorm = null
        statusBanner = label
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
        statusBanner = "Cropped to ${pxW}×${pxH}"
    }

    val lbIdx = activeLightboxIndex
    if (lbIdx != null && lbIdx in displayedItems.indices) {
        val item = displayedItems[lbIdx]
        val canPrev = lbIdx > 0
        val canNext = lbIdx + 1 < displayedItems.size
        var canvasSize by remember { mutableStateOf(IntSize.Zero) }
        val currentZoom by rememberUpdatedState(zoomScale)
        val currentPan by rememberUpdatedState(panOffset)
        val currentCanvasSize by rememberUpdatedState(canvasSize)
        val currentBitmap by rememberUpdatedState(workingBitmap)
        val transformState = rememberTransformableState { zoomChange, panChange, _ ->
            if (!isCropMode) {
                val bmp = currentBitmap
                val nextZoom = (zoomScale * zoomChange).coerceIn(1f, 6f)
                zoomScale = nextZoom
                panOffset = if (nextZoom > 1.02f && bmp != null) {
                    clampPhotoPan(panOffset + panChange, nextZoom, currentCanvasSize, bmp.width, bmp.height)
                } else {
                    Offset.Zero
                }
            }
        }

        Column(modifier = modifier.fillMaxSize().background(Color.Black)) {
            Row(
                modifier = Modifier.fillMaxWidth().background(ThemeColors.panelElevated).padding(horizontal = 8.dp, vertical = 6.dp),
                horizontalArrangement = Arrangement.spacedBy(6.dp),
                verticalAlignment = Alignment.CenterVertically
            ) {
                IconButton(onClick = ::closeLightbox, modifier = Modifier.size(34.dp)) {
                    Icon(Icons.AutoMirrored.Rounded.ArrowBack, "Grid", tint = Color.White)
                }
                Text("${lbIdx + 1} / ${displayedItems.size}", color = Color.White.copy(alpha = 0.85f), fontSize = 12.sp, fontWeight = FontWeight.SemiBold)
                Spacer(modifier = Modifier.weight(1f))
                IconButton(onClick = { showInfoBar = !showInfoBar }, modifier = Modifier.size(34.dp)) {
                    Icon(Icons.Rounded.Info, "Info", tint = if (showInfoBar) ThemeColors.accentCyan else Color.White.copy(alpha = 0.7f))
                }
                PrismPillChip("Save Copy", ThemeColors.accentCyan, Color.Black) {
                    val bmp = workingBitmap ?: return@PrismPillChip
                    scope.launch {
                        val saved = withContext(Dispatchers.IO) { savePhotoBitmapCopy(context, bmp, item.title) }
                        statusBanner = if (saved) "Saved Copy to Pictures/DailyPrism" else "Save Copy failed"
                    }
                }
            }

            Box(
                modifier = Modifier
                    .weight(1f)
                    .fillMaxWidth()
                    .clipToBounds()
                    .onSizeChanged { canvasSize = it }
                    .transformable(
                        state = transformState,
                        canPan = { zoomScale > 1.05f },
                        enabled = !isCropMode
                    )
                    .pointerInput(lbIdx, displayedItems.size, zoomScale, isCropMode) {
                        if (!isCropMode && zoomScale <= 1.05f) {
                            var dragTotal = 0f
                            detectHorizontalDragGestures(
                                onDragStart = { dragTotal = 0f },
                                onHorizontalDrag = { _, delta -> dragTotal += delta },
                                onDragEnd = {
                                    if (dragTotal > 80f && canPrev) openLightboxAt(lbIdx - 1)
                                    else if (dragTotal < -80f && canNext) openLightboxAt(lbIdx + 1)
                                }
                            )
                        }
                    }
                    .pointerInput(isCropMode) {
                        if (!isCropMode) {
                            detectTapGestures(onDoubleTap = { tapOffset ->
                                val bmp = currentBitmap ?: return@detectTapGestures
                                val (nextZoom, nextPan) = computeDoubleTapZoom(
                                    tapOffset = tapOffset,
                                    currentScale = currentZoom,
                                    currentPan = currentPan,
                                    canvasSize = currentCanvasSize,
                                    bmpWidth = bmp.width,
                                    bmpHeight = bmp.height
                                )
                                zoomScale = nextZoom
                                panOffset = nextPan
                            })
                        }
                    }
                    .pointerInput(isCropMode, canvasSize) {
                        if (isCropMode) {
                            detectDragGestures(
                                onDragStart = { offset ->
                                    if (canvasSize.width > 0 && canvasSize.height > 0) {
                                        val norm = Offset(offset.x / canvasSize.width, offset.y / canvasSize.height)
                                        cropStartNorm = norm
                                        cropEndNorm = norm
                                    }
                                },
                                onDrag = { change, _ ->
                                    change.consume()
                                    if (canvasSize.width > 0 && canvasSize.height > 0) {
                                        cropEndNorm = Offset(
                                            (change.position.x / canvasSize.width).coerceIn(0f, 1f),
                                            (change.position.y / canvasSize.height).coerceIn(0f, 1f)
                                        )
                                    }
                                }
                            )
                        }
                    },
                contentAlignment = Alignment.Center
            ) {
                val bmp = workingBitmap
                if (bmp != null) {
                    Image(
                        bitmap = bmp.asImageBitmap(),
                        contentDescription = item.title,
                        contentScale = ContentScale.Fit,
                        modifier = Modifier
                            .fillMaxSize()
                            .graphicsLayer(
                                scaleX = zoomScale,
                                scaleY = zoomScale,
                                translationX = panOffset.x,
                                translationY = panOffset.y
                            )
                    )
                    val s = cropStartNorm
                    val e = cropEndNorm
                    if (isCropMode && s != null && e != null) {
                        ComposeCanvas(modifier = Modifier.fillMaxSize()) {
                            val left = min(s.x, e.x) * size.width
                            val top = min(s.y, e.y) * size.height
                            val w = abs(e.x - s.x) * size.width
                            val h = abs(e.y - s.y) * size.height
                            drawRect(Color(0x3300E5FF), topLeft = Offset(left, top), size = Size(w, h))
                            drawRect(
                                Color(0xFF00E5FF),
                                topLeft = Offset(left, top),
                                size = Size(w, h),
                                style = Stroke(width = 3f, pathEffect = PathEffect.dashPathEffect(floatArrayOf(12f, 8f)))
                            )
                        }
                    }
                } else if (isLoadingFull) {
                    CircularProgressIndicator(color = ThemeColors.accentCyan)
                } else {
                    Text("Unable to load photo", color = ThemeColors.textSecondary, fontSize = 13.sp)
                }

                // Prev / Next chevrons
                Row(
                    modifier = Modifier.fillMaxWidth().padding(horizontal = 8.dp),
                    horizontalArrangement = Arrangement.SpaceBetween,
                    verticalAlignment = Alignment.CenterVertically
                ) {
                    Box(
                        modifier = Modifier
                            .size(36.dp)
                            .clip(RoundedCornerShape(10.dp))
                            .background(Color.Black.copy(alpha = 0.45f))
                            .clickable(enabled = canPrev) { openLightboxAt(lbIdx - 1) },
                        contentAlignment = Alignment.Center
                    ) {
                        Icon(Icons.Rounded.ChevronLeft, "Previous", tint = Color.White.copy(alpha = if (canPrev) 0.9f else 0.2f))
                    }
                    Box(
                        modifier = Modifier
                            .size(36.dp)
                            .clip(RoundedCornerShape(10.dp))
                            .background(Color.Black.copy(alpha = 0.45f))
                            .clickable(enabled = canNext) { openLightboxAt(lbIdx + 1) },
                        contentAlignment = Alignment.Center
                    ) {
                        Icon(Icons.Rounded.ChevronRight, "Next", tint = Color.White.copy(alpha = if (canNext) 0.9f else 0.2f))
                    }
                }
            }

            Column(
                modifier = Modifier.fillMaxWidth().background(ThemeColors.panelElevated).padding(vertical = 8.dp),
                verticalArrangement = Arrangement.spacedBy(6.dp)
            ) {
                if (showInfoBar) {
                    Row(
                        modifier = Modifier.fillMaxWidth().padding(horizontal = 12.dp),
                        horizontalArrangement = Arrangement.spacedBy(8.dp),
                        verticalAlignment = Alignment.CenterVertically
                    ) {
                        Text(item.title, color = Color.White, fontSize = 11.sp, fontWeight = FontWeight.SemiBold, maxLines = 1, overflow = TextOverflow.Ellipsis, modifier = Modifier.weight(1f))
                        workingBitmap?.let { Text("${it.width}×${it.height}", color = Color.White.copy(alpha = 0.7f), fontSize = 10.5.sp) }
                        activeLoadedBytes?.let { Text(formatBytesCompact(it), color = Color.White.copy(alpha = 0.58f), fontSize = 10.5.sp) }
                        statusBanner?.let { Text(it, color = ThemeColors.accentCyan, fontSize = 10.5.sp, fontWeight = FontWeight.SemiBold) }
                    }
                }

                Row(
                    modifier = Modifier.fillMaxWidth().horizontalScroll(rememberScrollState()).padding(horizontal = 12.dp),
                    horizontalArrangement = Arrangement.spacedBy(6.dp),
                    verticalAlignment = Alignment.CenterVertically
                ) {
                    PrismPillChip("-", Color.White.copy(alpha = 0.08f), Color.White) {
                        val next = (zoomScale - 0.25f).coerceAtLeast(1f)
                        zoomScale = next
                        val bmp = workingBitmap
                        panOffset = if (next <= 1.02f || bmp == null) Offset.Zero else clampPhotoPan(panOffset, next, canvasSize, bmp.width, bmp.height)
                    }
                    PrismPillChip("${(zoomScale * 100).roundToInt()}%", Color.White.copy(alpha = 0.08f), ThemeColors.accentCyan) {
                        zoomScale = 1f
                        panOffset = Offset.Zero
                    }
                    PrismPillChip("+", Color.White.copy(alpha = 0.08f), Color.White) {
                        val next = (zoomScale + 0.25f).coerceAtMost(6f)
                        zoomScale = next
                        val bmp = workingBitmap
                        if (bmp != null) {
                            panOffset = clampPhotoPan(panOffset, next, canvasSize, bmp.width, bmp.height)
                        }
                    }
                    PrismPillChip("-90°", Color.White.copy(alpha = 0.08f), Color.White) {
                        transformWorking(degrees = -90f, label = "Rotated -90°")
                    }
                    PrismPillChip("+90°", Color.White.copy(alpha = 0.08f), Color.White) {
                        transformWorking(degrees = 90f, label = "Rotated +90°")
                    }
                    PrismPillChip("Flip H", Color.White.copy(alpha = 0.08f), Color.White) {
                        transformWorking(flipH = true, label = "Flipped H")
                    }
                    PrismPillChip("Flip V", Color.White.copy(alpha = 0.08f), Color.White) {
                        transformWorking(flipV = true, label = "Flipped V")
                    }
                    PrismPillChip(
                        if (isCropMode) "Cancel" else "Crop",
                        if (isCropMode) Color(0xFF10B981).copy(alpha = 0.24f) else Color.White.copy(alpha = 0.08f),
                        if (isCropMode) Color(0xFF10B981) else Color.White
                    ) {
                        isCropMode = !isCropMode
                        if (isCropMode) { zoomScale = 1f; panOffset = Offset.Zero }
                        cropStartNorm = null
                        cropEndNorm = null
                    }
                    if (isCropMode && cropStartNorm != null && cropEndNorm != null) {
                        PrismPillChip("Apply Crop", Color(0xFF10B981), Color.Black) { applyCrop() }
                    }
                    PrismPillChip("Reset", Color.White.copy(alpha = 0.08f), Color.White) {
                        workingBitmap = baseBitmap
                        zoomScale = 1f
                        panOffset = Offset.Zero
                        isCropMode = false
                        cropStartNorm = null
                        cropEndNorm = null
                        statusBanner = "Restored"
                    }
                }
            }
        }
        return
    }

    // Browse Mode
    Column(modifier = modifier.fillMaxSize().background(ThemeColors.panelCanvas)) {
        Column(
            modifier = Modifier.fillMaxWidth().background(ThemeColors.panelElevated).padding(horizontal = 12.dp, vertical = 8.dp),
            verticalArrangement = Arrangement.spacedBy(7.dp)
        ) {
            Row(
                modifier = Modifier.fillMaxWidth().horizontalScroll(rememberScrollState()),
                horizontalArrangement = Arrangement.spacedBy(6.dp),
                verticalAlignment = Alignment.CenterVertically
            ) {
                if (showBackToBrowserButton) {
                    PrismPillChip("← Browser", ThemeColors.accentCyan, Color.Black) {
                        onBackToBrowser()
                    }
                }

                PrismPillChip(
                    "Vault",
                    if (sourceMode == AndroidPhotoSource.VAULT) ThemeColors.accentCyan else Color.White.copy(alpha = 0.08f),
                    if (sourceMode == AndroidPhotoSource.VAULT) Color.Black else Color.White
                ) { sourceMode = AndroidPhotoSource.VAULT }

                PrismPillChip(
                    "Local Folder",
                    if (sourceMode == AndroidPhotoSource.LOCAL) ThemeColors.accentCyan else Color.White.copy(alpha = 0.08f),
                    if (sourceMode == AndroidPhotoSource.LOCAL) Color.Black else Color.White
                ) { sourceMode = AndroidPhotoSource.LOCAL }

                if (sourceMode == AndroidPhotoSource.VAULT) {
                    Box {
                        val scopeLabel = when (vaultFolderScope) {
                            "all" -> "All Photos"
                            "unfiled" -> "Unfiled"
                            else -> folders.firstOrNull { it.id == vaultFolderScope }?.name ?: "Folder"
                        }
                        PrismPillChip(scopeLabel, Color.White.copy(alpha = 0.10f), Color.White) { showFolderMenu = true }
                        DropdownMenu(expanded = showFolderMenu, onDismissRequest = { showFolderMenu = false }) {
                            DropdownMenuItem(text = { Text("All Photos") }, onClick = { vaultFolderScope = "all"; showFolderMenu = false })
                            DropdownMenuItem(text = { Text("Unfiled") }, onClick = { vaultFolderScope = "unfiled"; showFolderMenu = false })
                            folders.forEach { f ->
                                DropdownMenuItem(text = { Text(f.name) }, onClick = { vaultFolderScope = f.id; showFolderMenu = false })
                            }
                        }
                    }
                } else {
                    PrismPillChip(
                        if (localTreeUri != null) localFolderLabel else "Choose Folder…",
                        Color.White.copy(alpha = 0.10f),
                        ThemeColors.accentCyan
                    ) { folderPickerLauncher.launch(null) }
                }

                Box {
                    PrismPillChip("Sort: ${sortOption.label}", Color.White.copy(alpha = 0.08f), Color.White) { showSortMenu = true }
                    DropdownMenu(expanded = showSortMenu, onDismissRequest = { showSortMenu = false }) {
                        AndroidPhotoSortOption.entries.forEach { opt ->
                            DropdownMenuItem(
                                text = { Text("${opt.label}${if (opt == sortOption) " ✓" else ""}") },
                                onClick = { sortOption = opt; showSortMenu = false }
                            )
                        }
                    }
                }

                Row(
                    modifier = Modifier.clip(RoundedCornerShape(8.dp)).background(Color.White.copy(alpha = 0.07f)).padding(2.dp),
                    horizontalArrangement = Arrangement.spacedBy(2.dp)
                ) {
                    AndroidPhotoViewMode.entries.forEach { mode ->
                        val icon = when (mode) {
                            AndroidPhotoViewMode.THUMBNAILS -> Icons.Rounded.GridView
                            AndroidPhotoViewMode.LIST -> Icons.AutoMirrored.Rounded.ViewList
                            AndroidPhotoViewMode.DETAILS -> Icons.Rounded.TableRows
                        }
                        Box(
                            modifier = Modifier
                                .size(26.dp)
                                .clip(RoundedCornerShape(6.dp))
                                .background(if (viewMode == mode) ThemeColors.accentCyan else Color.Transparent)
                                .clickable { viewMode = mode },
                            contentAlignment = Alignment.Center
                        ) {
                            Icon(icon, mode.label, tint = if (viewMode == mode) Color.Black else Color.White.copy(alpha = 0.8f), modifier = Modifier.size(15.dp))
                        }
                    }
                }
            }

            Row(horizontalArrangement = Arrangement.spacedBy(8.dp), verticalAlignment = Alignment.CenterVertically) {
                Row(
                    modifier = Modifier.weight(1f).clip(CircleShape).background(Color.White.copy(alpha = 0.07f)).padding(horizontal = 10.dp, vertical = 6.dp),
                    horizontalArrangement = Arrangement.spacedBy(6.dp),
                    verticalAlignment = Alignment.CenterVertically
                ) {
                    Icon(Icons.Rounded.Search, null, tint = Color.White.copy(alpha = 0.45f), modifier = Modifier.size(14.dp))
                    BasicTextField(
                        value = searchQuery,
                        onValueChange = { searchQuery = it },
                        singleLine = true,
                        textStyle = TextStyle(color = Color.White, fontSize = 12.sp),
                        cursorBrush = SolidColor(ThemeColors.accentCyan),
                        modifier = Modifier.weight(1f),
                        decorationBox = { inner ->
                            if (searchQuery.isEmpty()) Text("Filter photos…", color = Color.White.copy(alpha = 0.42f), fontSize = 12.sp)
                            inner()
                        }
                    )
                    if (searchQuery.isNotEmpty()) {
                        Icon(Icons.Rounded.Close, null, tint = Color.White.copy(alpha = 0.5f), modifier = Modifier.size(14.dp).clickable { searchQuery = "" })
                    }
                }
                Text("${displayedItems.size}", color = ThemeColors.accentCyan, fontSize = 11.sp, fontWeight = FontWeight.Bold)
                if (isScanningLocal) CircularProgressIndicator(modifier = Modifier.size(14.dp), strokeWidth = 2.dp, color = ThemeColors.accentCyan)
            }
        }

        HorizontalDivider(color = Color.White.copy(alpha = 0.08f))

        when {
            sourceMode == AndroidPhotoSource.LOCAL && localTreeUri == null -> {
                Box(modifier = Modifier.fillMaxSize(), contentAlignment = Alignment.Center) {
                    Column(horizontalAlignment = Alignment.CenterHorizontally, verticalArrangement = Arrangement.spacedBy(10.dp), modifier = Modifier.padding(24.dp)) {
                        Icon(Icons.Rounded.Folder, null, tint = ThemeColors.accentCyan, modifier = Modifier.size(40.dp))
                        Text("Select a Local Folder", color = Color.White, fontSize = 15.sp, fontWeight = FontWeight.SemiBold)
                        Text("Browse & edit device photos with zero cloud egress.", color = ThemeColors.textSecondary, fontSize = 12.sp)
                        PrismPillChip("Choose Folder…", ThemeColors.accentCyan, Color.Black) { folderPickerLauncher.launch(null) }
                    }
                }
            }
            displayedItems.isEmpty() -> {
                Box(modifier = Modifier.fillMaxSize(), contentAlignment = Alignment.Center) {
                    Text("No photos found.", color = ThemeColors.textSecondary, fontSize = 13.sp)
                }
            }
            viewMode == AndroidPhotoViewMode.THUMBNAILS -> {
                LazyVerticalGrid(
                    columns = GridCells.Adaptive(minSize = 116.dp),
                    contentPadding = PaddingValues(12.dp),
                    horizontalArrangement = Arrangement.spacedBy(10.dp),
                    verticalArrangement = Arrangement.spacedBy(10.dp),
                    modifier = Modifier.fillMaxSize()
                ) {
                    itemsIndexed(displayedItems, key = { _, item -> item.id }) { idx, item ->
                        Column(
                            modifier = Modifier
                                .clip(RoundedCornerShape(12.dp))
                                .background(Color.White.copy(alpha = 0.05f))
                                .border(1.dp, Color.White.copy(alpha = 0.07f), RoundedCornerShape(12.dp))
                                .clickable { openLightboxAt(idx) }
                                .padding(6.dp),
                            verticalArrangement = Arrangement.spacedBy(5.dp)
                        ) {
                            AndroidPhotoThumb(item = item, prismRepository = prismRepository, modifier = Modifier.fillMaxWidth().aspectRatio(1.15f).clip(RoundedCornerShape(8.dp)))
                            Text(item.title, color = Color.White, fontSize = 10.5.sp, fontWeight = FontWeight.SemiBold, maxLines = 1, overflow = TextOverflow.Ellipsis)
                        }
                    }
                }
            }
            viewMode == AndroidPhotoViewMode.LIST -> {
                LazyColumn(
                    contentPadding = PaddingValues(12.dp),
                    verticalArrangement = Arrangement.spacedBy(6.dp),
                    modifier = Modifier.fillMaxSize()
                ) {
                    itemsIndexed(displayedItems, key = { _, item -> item.id }) { idx, item ->
                        Row(
                            modifier = Modifier
                                .fillMaxWidth()
                                .clip(RoundedCornerShape(10.dp))
                                .background(Color.White.copy(alpha = 0.045f))
                                .clickable { openLightboxAt(idx) }
                                .padding(8.dp),
                            horizontalArrangement = Arrangement.spacedBy(10.dp),
                            verticalAlignment = Alignment.CenterVertically
                        ) {
                            AndroidPhotoThumb(item = item, prismRepository = prismRepository, modifier = Modifier.size(48.dp).clip(RoundedCornerShape(8.dp)))
                            Column(modifier = Modifier.weight(1f)) {
                                Text(item.title, color = Color.White, fontSize = 12.sp, fontWeight = FontWeight.SemiBold, maxLines = 1, overflow = TextOverflow.Ellipsis)
                                Text("${item.sourceLabel} · ${item.dimensionsText}", color = ThemeColors.textSecondary, fontSize = 10.5.sp, maxLines = 1)
                            }
                            Text(item.sizeText, color = Color.White.copy(alpha = 0.55f), fontSize = 10.5.sp)
                        }
                    }
                }
            }
            else -> {
                LazyColumn(
                    contentPadding = PaddingValues(10.dp),
                    verticalArrangement = Arrangement.spacedBy(3.dp),
                    modifier = Modifier.fillMaxSize()
                ) {
                    itemsIndexed(displayedItems, key = { _, item -> item.id }) { idx, item ->
                        Row(
                            modifier = Modifier
                                .fillMaxWidth()
                                .clip(RoundedCornerShape(6.dp))
                                .background(if (idx % 2 == 0) Color.White.copy(alpha = 0.03f) else Color.Transparent)
                                .clickable { openLightboxAt(idx) }
                                .padding(horizontal = 8.dp, vertical = 6.dp),
                            horizontalArrangement = Arrangement.spacedBy(8.dp),
                            verticalAlignment = Alignment.CenterVertically
                        ) {
                            AndroidPhotoThumb(item = item, prismRepository = prismRepository, modifier = Modifier.size(34.dp, 28.dp).clip(RoundedCornerShape(5.dp)))
                            Column(modifier = Modifier.weight(1f)) {
                                Text(item.title, color = Color.White, fontSize = 11.sp, fontWeight = FontWeight.Medium, maxLines = 1, overflow = TextOverflow.Ellipsis)
                                Text(item.sourceLabel, color = ThemeColors.textSecondary, fontSize = 9.5.sp, maxLines = 1)
                            }
                            Column(horizontalAlignment = Alignment.End) {
                                Text(item.dimensionsText, color = Color.White.copy(alpha = 0.72f), fontSize = 10.sp)
                                Text(item.sizeText, color = Color.White.copy(alpha = 0.50f), fontSize = 9.5.sp)
                            }
                        }
                    }
                }
            }
        }
    }
}

@Composable
private fun AndroidPhotoThumb(
    item: AndroidPhotoItem,
    prismRepository: PrismRepository,
    modifier: Modifier = Modifier
) {
    val context = LocalContext.current
    var bitmap by remember(item.id) { mutableStateOf(AndroidPhotoThumbCache.cache.get(item.id)) }

    LaunchedEffect(item.id) {
        if (bitmap != null) return@LaunchedEffect
        val loaded = withContext(Dispatchers.IO) {
            when {
                item.localFile != null && item.localFile.exists() -> decodeSampledFile(item.localFile, 320)
                item.contentUri != null -> decodeSampledUri(context.contentResolver, item.contentUri, 320)
                !item.remoteUrl.isNullOrBlank() -> runCatching {
                    val conn = (URL(item.remoteUrl).openConnection() as HttpURLConnection).apply {
                        connectTimeout = 6000
                        readTimeout = 8000
                        instanceFollowRedirects = true
                        setRequestProperty("User-Agent", "Mozilla/5.0 DailyPrism/1.0")
                    }
                    conn.inputStream.use { decodeSampledBytes(it.readBytes(), 320) }
                }.getOrNull()
                else -> null
            }
        }
        if (loaded != null) {
            AndroidPhotoThumbCache.cache.put(item.id, loaded)
            bitmap = loaded
        }
    }

    Box(modifier = modifier.background(Color.White.copy(alpha = 0.05f)), contentAlignment = Alignment.Center) {
        val bmp = bitmap
        if (bmp != null) {
            Image(
                bitmap = bmp.asImageBitmap(),
                contentDescription = item.title,
                contentScale = ContentScale.Crop,
                modifier = Modifier.fillMaxSize()
            )
        } else {
            Icon(Icons.Rounded.Image, null, tint = Color.White.copy(alpha = 0.25f), modifier = Modifier.size(18.dp))
        }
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
