package com.intellidream.daily.presentation.feedback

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
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.rounded.Add
import androidx.compose.material.icons.rounded.DeleteForever
import androidx.compose.material.icons.rounded.KeyboardArrowUp
import androidx.compose.material.icons.rounded.Refresh
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.CircularProgressIndicator
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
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
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.text.font.FontFamily
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.compose.ui.window.Dialog
import androidx.compose.ui.window.DialogProperties
import com.intellidream.daily.designsystem.GlassCard
import com.intellidream.daily.designsystem.ThemeColors
import com.intellidream.daily.model.FeedbackKind
import com.intellidream.daily.model.FeedbackModule
import com.intellidream.daily.model.FeedbackStatus
import com.intellidream.daily.model.MyFeedbackItem
import com.intellidream.daily.model.ProposalStatus
import com.intellidream.daily.network.FeedbackRepository
import kotlinx.coroutines.launch

enum class AndroidFeedbackUserTab(val title: String) {
    MY_FEEDBACK("My Feedback"),
    FEATURE_BOARD("Feature Board")
}

@Composable
fun FeedbackHubUserSheet(
    initialTab: AndroidFeedbackUserTab = AndroidFeedbackUserTab.MY_FEEDBACK,
    isAuthenticated: Boolean = true,
    onDismiss: () -> Unit
) {
    val context = LocalContext.current
    val scope = rememberCoroutineScope()
    val repo = remember { FeedbackRepository.shared.also { it.initializeIfNeeded(context) } }

    var selectedTab by remember { mutableStateOf(initialTab) }
    var proposalFilter by remember { mutableStateOf("all") }
    var showCaptureSheet by remember { mutableStateOf(false) }
    var deleteTarget by remember { mutableStateOf<MyFeedbackItem?>(null) }
    var deleteError by remember { mutableStateOf<String?>(null) }

    val myFeedback by repo.myFeedback.collectAsState()
    val isLoadingMine by repo.isLoadingMyFeedback.collectAsState()
    val proposals by repo.proposals.collectAsState()
    val isLoadingProps by repo.isLoadingProposals.collectAsState()
    val repoError by repo.lastErrorMessage.collectAsState()

    LaunchedEffect(isAuthenticated) {
        if (isAuthenticated) {
            repo.fetchMyFeedback()
            repo.fetchProposals()
        }
    }

    if (showCaptureSheet) {
        FeedbackQuickCaptureSheet(
            initialModule = FeedbackModule.SETTINGS,
            isAuthenticated = isAuthenticated,
            onDismiss = { showCaptureSheet = false }
        )
    }

    deleteTarget?.let { target ->
        AlertDialog(
            onDismissRequest = { deleteTarget = null },
            title = { Text("Delete permanently (GDPR Art. 17)?") },
            text = { Text("Removes feedback text, diagnostics, and all attached screenshots or audio from cloud storage.") },
            confirmButton = {
                TextButton(onClick = {
                    scope.launch {
                        try {
                            repo.deleteMyFeedback(target.id)
                        } catch (e: Exception) {
                            deleteError = e.message
                        } finally {
                            deleteTarget = null
                        }
                    }
                }) {
                    Text("Delete", color = Color.Red, fontWeight = FontWeight.Bold)
                }
            },
            dismissButton = {
                TextButton(onClick = { deleteTarget = null }) { Text("Cancel") }
            }
        )
    }

    Dialog(onDismissRequest = onDismiss, properties = DialogProperties(usePlatformDefaultWidth = false)) {
        Box(
            modifier = Modifier
                .fillMaxSize()
                .background(Brush.verticalGradient(listOf(ThemeColors.bgStop0, ThemeColors.bgStop1, ThemeColors.bgStop2)))
                .statusBarsPadding()
                .navigationBarsPadding()
        ) {
            Column(modifier = Modifier.fillMaxSize()) {
                Row(
                    modifier = Modifier
                        .fillMaxWidth()
                        .padding(horizontal = 16.dp, vertical = 12.dp),
                    horizontalArrangement = Arrangement.SpaceBetween,
                    verticalAlignment = Alignment.CenterVertically
                ) {
                    TextButton(onClick = onDismiss) { Text("Done", color = ThemeColors.textSecondary) }
                    Text("Feedback Hub", color = Color.White, fontSize = 17.sp, fontWeight = FontWeight.Bold)
                    Row {
                        IconButton(onClick = {
                            scope.launch {
                                if (selectedTab == AndroidFeedbackUserTab.MY_FEEDBACK) {
                                    repo.fetchMyFeedback(forceRefresh = true)
                                } else {
                                    repo.fetchProposals(forceRefresh = true)
                                }
                            }
                        }) {
                            Icon(Icons.Rounded.Refresh, contentDescription = "Refresh", tint = ThemeColors.accentCyan)
                        }
                        IconButton(onClick = { showCaptureSheet = true }) {
                            Icon(Icons.Rounded.Add, contentDescription = "New Feedback", tint = ThemeColors.accentCyan)
                        }
                    }
                }

                // Segmented tabs
                Row(
                    modifier = Modifier
                        .fillMaxWidth()
                        .padding(horizontal = 16.dp),
                    horizontalArrangement = Arrangement.spacedBy(8.dp)
                ) {
                    AndroidFeedbackUserTab.entries.forEach { tab ->
                        val sel = selectedTab == tab
                        Box(
                            modifier = Modifier
                                .weight(1f)
                                .clip(RoundedCornerShape(10.dp))
                                .background(if (sel) ThemeColors.accentCyan.copy(alpha = 0.25f) else Color.White.copy(alpha = 0.06f))
                                .border(1.dp, if (sel) ThemeColors.accentCyan else Color.White.copy(alpha = 0.1f), RoundedCornerShape(10.dp))
                                .clickable { selectedTab = tab }
                                .padding(vertical = 10.dp),
                            contentAlignment = Alignment.Center
                        ) {
                            Text(tab.title, color = if (sel) Color.White else ThemeColors.textSecondary, fontSize = 13.sp, fontWeight = FontWeight.SemiBold, maxLines = 1)
                        }
                    }
                }

                (deleteError ?: repoError)?.let { err ->
                    Text(
                        err,
                        color = Color(0xFFFF6B6B),
                        fontSize = 12.sp,
                        modifier = Modifier
                            .fillMaxWidth()
                            .padding(horizontal = 16.dp, vertical = 6.dp)
                            .clip(RoundedCornerShape(8.dp))
                            .background(Color(0x28EF4444))
                            .padding(horizontal = 10.dp, vertical = 7.dp)
                    )
                }

                Column(
                    modifier = Modifier
                        .weight(1f)
                        .verticalScroll(rememberScrollState())
                        .padding(16.dp),
                    verticalArrangement = Arrangement.spacedBy(12.dp)
                ) {
                    if (!isAuthenticated) {
                        GlassCard(modifier = Modifier.fillMaxWidth(), cornerRadius = 14.dp, padding = 16.dp) {
                            Text(
                                "Sign in to DayOne to view your submitted feedback, delete items under GDPR, and vote on the Feature Board.",
                                color = ThemeColors.textSecondary,
                                fontSize = 13.sp
                            )
                        }
                    } else if (selectedTab == AndroidFeedbackUserTab.MY_FEEDBACK) {
                        if (isLoadingMine && myFeedback.isEmpty()) {
                            Box(modifier = Modifier.fillMaxWidth().padding(40.dp), contentAlignment = Alignment.Center) {
                                CircularProgressIndicator(color = ThemeColors.accentCyan)
                            }
                        } else if (myFeedback.isEmpty()) {
                            GlassCard(modifier = Modifier.fillMaxWidth(), cornerRadius = 14.dp, padding = 16.dp) {
                                Text("No identified feedback yet. Anonymous submissions are never linked to your account.", color = ThemeColors.textSecondary, fontSize = 13.sp)
                            }
                        } else {
                            myFeedback.forEach { item ->
                                GlassCard(modifier = Modifier.fillMaxWidth(), cornerRadius = 14.dp, padding = 14.dp) {
                                    Column(verticalArrangement = Arrangement.spacedBy(8.dp)) {
                                        Row(
                                            modifier = Modifier.fillMaxWidth(),
                                            horizontalArrangement = Arrangement.SpaceBetween,
                                            verticalAlignment = Alignment.CenterVertically
                                        ) {
                                            Text(
                                                "${FeedbackKind.fromWire(item.kind).displayName} · ${FeedbackModule.fromWire(item.module).displayName}",
                                                color = ThemeColors.accentCyan,
                                                fontSize = 11.5.sp,
                                                fontWeight = FontWeight.SemiBold
                                            )
                                            Text(
                                                FeedbackStatus.fromWire(item.status).displayName,
                                                color = ThemeColors.accentCyan,
                                                fontSize = 10.5.sp,
                                                fontWeight = FontWeight.Bold,
                                                modifier = Modifier
                                                    .clip(CircleShape)
                                                    .background(ThemeColors.accentCyan.copy(alpha = 0.15f))
                                                    .padding(horizontal = 8.dp, vertical = 3.dp)
                                            )
                                        }
                                        Text(item.title.ifBlank { "Feedback" }, color = Color.White, fontSize = 14.sp, fontWeight = FontWeight.SemiBold)
                                        Text(item.body, color = Color.White.copy(alpha = 0.85f), fontSize = 12.5.sp, maxLines = 4)

                                        item.publicReply?.takeIf { it.isNotBlank() }?.let { reply ->
                                            Column(
                                                modifier = Modifier
                                                    .fillMaxWidth()
                                                    .clip(RoundedCornerShape(10.dp))
                                                    .background(ThemeColors.success.copy(alpha = 0.12f))
                                                    .padding(10.dp)
                                            ) {
                                                Text("Admin Reply", color = ThemeColors.success, fontSize = 11.sp, fontWeight = FontWeight.Bold)
                                                Text(reply, color = Color.White, fontSize = 12.sp)
                                            }
                                        }

                                        Row(
                                            modifier = Modifier.fillMaxWidth(),
                                            horizontalArrangement = Arrangement.SpaceBetween,
                                            verticalAlignment = Alignment.CenterVertically
                                        ) {
                                            Text(item.createdAt.take(10), color = ThemeColors.textMuted, fontSize = 11.sp, fontFamily = FontFamily.Monospace)
                                            Row(
                                                modifier = Modifier.clickable { deleteTarget = item },
                                                verticalAlignment = Alignment.CenterVertically,
                                                horizontalArrangement = Arrangement.spacedBy(4.dp)
                                            ) {
                                                Icon(Icons.Rounded.DeleteForever, contentDescription = null, tint = Color(0xFFFF6B6B), modifier = Modifier.size(16.dp))
                                                Text("Delete (GDPR)", color = Color(0xFFFF6B6B), fontSize = 11.5.sp, fontWeight = FontWeight.SemiBold)
                                            }
                                        }
                                    }
                                }
                            }
                        }
                    } else {
                        Row(
                            modifier = Modifier.horizontalScroll(rememberScrollState()),
                            horizontalArrangement = Arrangement.spacedBy(8.dp)
                        ) {
                            listOf("all" to "All")
                                .plus(ProposalStatus.entries.map { it.wireValue to it.displayName })
                                .forEach { (wire, label) ->
                                    val sel = proposalFilter == wire
                                    Box(
                                        modifier = Modifier
                                            .clip(CircleShape)
                                            .background(if (sel) ThemeColors.accentCyan.copy(alpha = 0.28f) else Color.White.copy(alpha = 0.06f))
                                            .clickable { proposalFilter = wire }
                                            .padding(horizontal = 10.dp, vertical = 5.dp)
                                    ) {
                                        Text(label, color = if (sel) Color.White else ThemeColors.textSecondary, fontSize = 11.5.sp, fontWeight = FontWeight.SemiBold)
                                    }
                                }
                        }

                        val filtered = proposals.filter { proposalFilter == "all" || it.status == proposalFilter }
                        if (isLoadingProps && proposals.isEmpty()) {
                            Box(modifier = Modifier.fillMaxWidth().padding(40.dp), contentAlignment = Alignment.Center) {
                                CircularProgressIndicator(color = ThemeColors.accentCyan)
                            }
                        } else if (filtered.isEmpty()) {
                            GlassCard(modifier = Modifier.fillMaxWidth(), cornerRadius = 14.dp, padding = 16.dp) {
                                Text("No feature proposals in this filter yet.", color = ThemeColors.textSecondary, fontSize = 13.sp)
                            }
                        } else {
                            filtered.forEach { prop ->
                                GlassCard(modifier = Modifier.fillMaxWidth(), cornerRadius = 14.dp, padding = 14.dp) {
                                    Row(horizontalArrangement = Arrangement.spacedBy(12.dp), verticalAlignment = Alignment.Top) {
                                        Column(
                                            modifier = Modifier
                                                .width(48.dp)
                                                .clip(RoundedCornerShape(10.dp))
                                                .background(if (prop.hasUserVoted) ThemeColors.accentCyan.copy(alpha = 0.22f) else Color.White.copy(alpha = 0.06f))
                                                .clickable { scope.launch { repo.toggleVote(prop.id) } }
                                                .padding(vertical = 6.dp),
                                            horizontalAlignment = Alignment.CenterHorizontally
                                        ) {
                                            Icon(
                                                Icons.Rounded.KeyboardArrowUp,
                                                contentDescription = "Upvote",
                                                tint = if (prop.hasUserVoted) ThemeColors.accentCyan else Color.White.copy(alpha = 0.8f)
                                            )
                                            Text(
                                                "${prop.voteCount}",
                                                color = if (prop.hasUserVoted) ThemeColors.accentCyan else Color.White,
                                                fontSize = 13.sp,
                                                fontWeight = FontWeight.Bold
                                            )
                                        }
                                        Column(modifier = Modifier.weight(1f), verticalArrangement = Arrangement.spacedBy(4.dp)) {
                                            Row(
                                                modifier = Modifier.fillMaxWidth(),
                                                horizontalArrangement = Arrangement.SpaceBetween
                                            ) {
                                                Text(FeedbackModule.fromWire(prop.module).displayName, color = ThemeColors.accentCyan, fontSize = 11.sp, fontWeight = FontWeight.SemiBold)
                                                Text(ProposalStatus.fromWire(prop.status).displayName, color = ThemeColors.textSecondary, fontSize = 10.5.sp, fontWeight = FontWeight.Bold)
                                            }
                                            Text(prop.title, color = Color.White, fontSize = 14.sp, fontWeight = FontWeight.SemiBold)
                                            Text(prop.description, color = ThemeColors.textSecondary, fontSize = 12.sp)
                                        }
                                    }
                                }
                            }
                        }
                    }
                }
            }
        }
    }
}
