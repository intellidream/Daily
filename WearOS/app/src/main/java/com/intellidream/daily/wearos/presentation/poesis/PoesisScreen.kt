package com.intellidream.daily.wearos.presentation.poesis

import android.app.Activity
import android.content.Intent
import android.speech.RecognizerIntent
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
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
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.filled.AutoStories
import androidx.compose.material.icons.filled.Mic
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.text.font.FontFamily
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.wear.compose.material.Icon
import androidx.wear.compose.material.Text
import androidx.wear.compose.material.dialog.Dialog
import com.google.android.horologist.annotations.ExperimentalHorologistApi
import com.google.android.horologist.compose.layout.ScalingLazyColumn
import com.google.android.horologist.compose.layout.ScalingLazyColumnState
import com.google.android.horologist.compose.layout.ScreenScaffold
import com.google.android.horologist.compose.layout.rememberResponsiveColumnState
import com.intellidream.daily.wearos.data.WatchPoesisEntry
import com.intellidream.daily.wearos.data.WatchPoesisRepository
import com.intellidream.daily.wearos.data.WearPoesisVoiceProcessor
import com.intellidream.daily.wearos.presentation.theme.LcarsPillShape
import com.intellidream.daily.wearos.presentation.theme.LocalWearSkin
import com.intellidream.daily.wearos.presentation.theme.WearLcarsHeaderPill
import kotlinx.coroutines.launch

private val PoesisAccent = Color(0xFFC4B5FD)
private val PoesisCardShape = RoundedCornerShape(14.dp)

@OptIn(ExperimentalHorologistApi::class)
@Composable
fun PoesisScreen(isPageActive: Boolean = true) {
    val context = LocalContext.current
    val scope = rememberCoroutineScope()
    val skin = LocalWearSkin.current
    val repo = remember(context) { WatchPoesisRepository.getInstance(context) }
    val entries by repo.entries.collectAsState()
    val isSyncing by repo.isSyncing.collectAsState()

    var voiceLang by remember { mutableStateOf(repo.voiceLanguageTag) }
    var draftText by remember { mutableStateOf("") }
    var selectedEntry by remember { mutableStateOf<WatchPoesisEntry?>(null) }
    var loadedBody by remember { mutableStateOf<String?>(null) }
    var isPeekingSelected by remember { mutableStateOf(false) }

    val columnState = rememberResponsiveColumnState(
        rotaryMode = ScalingLazyColumnState.RotaryMode.Scroll
    )

    val speechLauncher = rememberLauncherForActivityResult(
        contract = ActivityResultContracts.StartActivityForResult()
    ) { result ->
        if (result.resultCode == Activity.RESULT_OK) {
            val spoken = result.data
                ?.getStringArrayListExtra(RecognizerIntent.EXTRA_RESULTS)
                ?.firstOrNull()
                ?.trim()
                .orEmpty()
            if (spoken.isNotEmpty()) {
                val processed = WearPoesisVoiceProcessor.process(spoken)
                draftText = if (draftText.isEmpty()) processed else "$draftText\n$processed"
            }
        }
    }

    LaunchedEffect(isPageActive) {
        if (isPageActive) {
            repo.syncList(force = false)
        }
    }

    val headerTitle = remember(skin.isLcars) { if (skin.isLcars) "PERSONAL LOG" else "Poesis" }
    val cardShape = remember(skin.isLcars) { if (skin.isLcars) LcarsPillShape else PoesisCardShape }
    val cardBg = remember(skin.isLcars, skin.surface) { if (skin.isLcars) skin.surface else Color(0xFF151226) }
    val accent = remember(skin.isLcars, skin.accent) { if (skin.isLcars) skin.accent else PoesisAccent }
    val langLabel = remember(voiceLang) { if (voiceLang.startsWith("en")) "EN" else "RO" }

    val launchVoice: () -> Unit = {
        val intent = Intent(RecognizerIntent.ACTION_RECOGNIZE_SPEECH).apply {
            putExtra(RecognizerIntent.EXTRA_LANGUAGE_MODEL, RecognizerIntent.LANGUAGE_MODEL_FREE_FORM)
            putExtra(RecognizerIntent.EXTRA_LANGUAGE, voiceLang)
            putExtra(RecognizerIntent.EXTRA_LANGUAGE_PREFERENCE, voiceLang)
            putExtra(RecognizerIntent.EXTRA_PROMPT, if (langLabel == "RO") "Dictează vers / jurnal" else "Dictate verse / log")
        }
        runCatching { speechLauncher.launch(intent) }
    }

    ScreenScaffold(scrollState = columnState) {
        ScalingLazyColumn(
            columnState = columnState,
            modifier = Modifier.fillMaxSize()
        ) {
            item {
                if (skin.isLcars) {
                    WearLcarsHeaderPill(
                        title = headerTitle,
                        accent = accent,
                        code = if (isSyncing) "SYNC" else langLabel
                    )
                } else {
                    Row(
                        verticalAlignment = Alignment.CenterVertically,
                        horizontalArrangement = Arrangement.Center,
                        modifier = Modifier.padding(top = 4.dp, bottom = 2.dp)
                    ) {
                        Icon(Icons.Filled.AutoStories, null, tint = accent, modifier = Modifier.size(15.dp))
                        Spacer(Modifier.width(5.dp))
                        Text(headerTitle, fontSize = 15.sp, fontWeight = FontWeight.Bold, color = Color.White, maxLines = 1, softWrap = false)
                    }
                }
            }

            // Dictate + RO/EN Toggle Row (Zero-Wrap Action Chips!)
            item {
                Row(
                    modifier = Modifier.fillMaxWidth().padding(horizontal = 8.dp),
                    horizontalArrangement = Arrangement.spacedBy(6.dp, Alignment.CenterHorizontally),
                    verticalAlignment = Alignment.CenterVertically
                ) {
                    Row(
                        modifier = Modifier
                            .clip(cardShape)
                            .background(accent)
                            .clickable(onClick = launchVoice)
                            .padding(horizontal = 12.dp, vertical = 7.dp),
                        verticalAlignment = Alignment.CenterVertically
                    ) {
                        Icon(Icons.Filled.Mic, null, tint = Color.Black, modifier = Modifier.size(13.dp))
                        Spacer(Modifier.width(4.dp))
                        Text("Dictate", color = Color.Black, fontSize = 11.sp, fontWeight = FontWeight.Bold, maxLines = 1, softWrap = false)
                    }

                    Box(
                        modifier = Modifier
                            .clip(CircleShape)
                            .background(Color.White.copy(alpha = 0.14f))
                            .clickable {
                                val next = if (voiceLang.startsWith("en")) "ro-RO" else "en-US"
                                voiceLang = next
                                repo.voiceLanguageTag = next
                            }
                            .padding(horizontal = 10.dp, vertical = 7.dp),
                        contentAlignment = Alignment.Center
                    ) {
                        Text(langLabel, color = Color.White, fontSize = 11.sp, fontWeight = FontWeight.Bold, fontFamily = FontFamily.Monospace, maxLines = 1, softWrap = false)
                    }
                }
            }

            // Draft Confirmation Card
            if (draftText.isNotEmpty()) {
                item {
                    Column(
                        modifier = Modifier
                            .fillMaxWidth()
                            .padding(horizontal = 8.dp)
                            .clip(cardShape)
                            .background(Color(0xFF211B3B))
                            .padding(10.dp),
                        verticalArrangement = Arrangement.spacedBy(6.dp)
                    ) {
                        Text(draftText, color = Color.White, fontSize = 11.sp, lineHeight = 14.sp, maxLines = 4, overflow = TextOverflow.Ellipsis)
                        Row(horizontalArrangement = Arrangement.spacedBy(6.dp)) {
                            Box(
                                modifier = Modifier
                                    .clip(CircleShape)
                                    .background(accent)
                                    .clickable {
                                        val t = draftText
                                        draftText = ""
                                        scope.launch { repo.saveVoiceDraft(t) }
                                    }
                                    .padding(horizontal = 9.dp, vertical = 4.dp)
                            ) {
                                Text("Save", color = Color.Black, fontSize = 10.sp, fontWeight = FontWeight.Bold, maxLines = 1, softWrap = false)
                            }
                            Box(
                                modifier = Modifier
                                    .clip(CircleShape)
                                    .background(Color.White.copy(alpha = 0.16f))
                                    .clickable {
                                        draftText += "\n\n"
                                        launchVoice()
                                    }
                                    .padding(horizontal = 8.dp, vertical = 4.dp)
                            ) {
                                Text("+ Stanza", color = Color.White, fontSize = 10.sp, maxLines = 1, softWrap = false)
                            }
                            Box(
                                modifier = Modifier
                                    .clip(CircleShape)
                                    .background(Color(0xFFEF4444).copy(alpha = 0.25f))
                                    .clickable { draftText = "" }
                                    .padding(horizontal = 7.dp, vertical = 4.dp)
                            ) {
                                Text("Clear", color = Color(0xFFFF8A80), fontSize = 10.sp, maxLines = 1, softWrap = false)
                            }
                        }
                    }
                }
            }

            // Cached Entries
            items(entries.size, key = { entries[it].id }) { idx ->
                val item = entries[idx]
                Column(
                    modifier = Modifier
                        .fillMaxWidth()
                        .padding(horizontal = 8.dp)
                        .clip(cardShape)
                        .background(cardBg)
                        .clickable {
                            isPeekingSelected = false
                            selectedEntry = item
                            loadedBody = item.body
                            scope.launch { loadedBody = repo.fetchFullBody(item.id) }
                        }
                        .padding(horizontal = 10.dp, vertical = 8.dp),
                    verticalArrangement = Arrangement.spacedBy(2.dp)
                ) {
                    Text(
                        text = if (skin.isLcars) "SD ${item.stardate}" else item.entryKind.uppercase(),
                        color = accent,
                        fontSize = 8.5.sp,
                        fontWeight = FontWeight.Bold,
                        fontFamily = FontFamily.Monospace,
                        maxLines = 1,
                        softWrap = false
                    )
                    Text(
                        text = if (item.isVeiled) "✦ ✦ ✦" else item.displayTitle,
                        color = if (item.isVeiled) Color.White.copy(alpha = 0.65f) else Color.White,
                        fontSize = 12.sp,
                        fontWeight = FontWeight.Bold,
                        maxLines = 1,
                        overflow = TextOverflow.Ellipsis
                    )
                    if (!item.isVeiled && item.excerpt.isNotEmpty()) {
                        Text(item.excerpt, color = Color.White.copy(alpha = 0.7f), fontSize = 10.sp, lineHeight = 13.sp, maxLines = 2, overflow = TextOverflow.Ellipsis)
                    }
                }
            }
        }
    }

    selectedEntry?.let { entry ->
        val masked = entry.isVeiled && !isPeekingSelected
        Dialog(showDialog = true, onDismissRequest = { selectedEntry = null }) {
            Column(
                modifier = Modifier
                    .fillMaxSize()
                    .background(Color.Black)
                    .padding(horizontal = 16.dp, vertical = 22.dp),
                verticalArrangement = Arrangement.spacedBy(6.dp)
            ) {
                Text("SD ${entry.stardate}", color = accent, fontSize = 9.sp, fontFamily = FontFamily.Monospace)
                Text(if (masked) "✦ Loreen Veiled ✦" else entry.displayTitle, color = Color.White, fontSize = 13.5.sp, fontWeight = FontWeight.Bold, maxLines = 2)
                Text(
                    text = if (masked) "Tap Reveal to view this private entry." else (loadedBody ?: entry.excerpt),
                    color = Color.White.copy(alpha = if (masked) 0.65f else 0.9f),
                    fontSize = 11.sp,
                    lineHeight = 15.sp,
                    maxLines = 12,
                    overflow = TextOverflow.Ellipsis
                )
                Spacer(Modifier.height(6.dp))
                Row(horizontalArrangement = Arrangement.spacedBy(6.dp)) {
                    if (entry.isVeiled) {
                        Box(
                            modifier = Modifier.clip(CircleShape).background(Color.White.copy(alpha = 0.16f)).clickable { isPeekingSelected = !isPeekingSelected }.padding(horizontal = 10.dp, vertical = 5.dp)
                        ) {
                            Text(if (isPeekingSelected) "Hide" else "Reveal", color = Color.White, fontSize = 10.5.sp, fontWeight = FontWeight.Bold, maxLines = 1, softWrap = false)
                        }
                    }
                    Box(
                        modifier = Modifier.clip(CircleShape).background(accent).clickable { selectedEntry = null }.padding(horizontal = 12.dp, vertical = 5.dp)
                    ) {
                        Text("Close", color = Color.Black, fontSize = 10.5.sp, fontWeight = FontWeight.Bold, maxLines = 1, softWrap = false)
                    }
                }
            }
        }
    }
}
