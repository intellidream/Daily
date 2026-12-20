package com.intellidream.daily.presentation.finances

import androidx.compose.animation.Crossfade
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxHeight
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.statusBarsPadding
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.automirrored.rounded.KeyboardArrowLeft
import androidx.compose.material.icons.automirrored.rounded.TrendingUp
import androidx.compose.material.icons.rounded.AccountBalanceWallet
import androidx.compose.material.icons.rounded.Public
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.pulltorefresh.PullToRefreshBox
import androidx.compose.material3.pulltorefresh.PullToRefreshDefaults
import androidx.compose.material3.pulltorefresh.rememberPullToRefreshState
import androidx.compose.ui.hapticfeedback.HapticFeedbackType
import androidx.compose.ui.platform.LocalHapticFeedback
import androidx.compose.runtime.rememberCoroutineScope
import kotlinx.coroutines.launch
import com.intellidream.daily.database.FinanceDataRepository
import com.intellidream.daily.database.SmartLedgerRepository
import com.intellidream.daily.designsystem.LcarsFontFamily
import com.intellidream.daily.designsystem.LcarsSegmentedRule
import com.intellidream.daily.designsystem.LcarsSoundEngine
import com.intellidream.daily.designsystem.LocalDailySkin
import com.intellidream.daily.designsystem.LocalLcarsPalette
import com.intellidream.daily.designsystem.ThemeColors
import java.util.Locale
import com.intellidream.daily.model.FinanceSubTab
import com.intellidream.daily.model.SmartLedgerItem

@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun FinancesMainView(
    smartLedgerRepository: SmartLedgerRepository,
    financeDataRepository: FinanceDataRepository,
    onNavigateBack: () -> Unit,
    modifier: Modifier = Modifier,
    horizontalPadding: androidx.compose.ui.unit.Dp = 20.dp,
    applyStatusBarsPadding: Boolean = true
) {
    val activeSubTab by financeDataRepository.activeSubTab.collectAsStateWithLifecycle()

    var showingEditorSheet by remember { mutableStateOf(false) }
    var selectedAdjustItem by remember { mutableStateOf<SmartLedgerItem?>(null) }
    var showingAddItemSheet by remember { mutableStateOf(false) }
    var targetSectionForNewItem by remember { mutableStateOf("Outgoing") }

    val haptic = LocalHapticFeedback.current
    val coroutineScope = rememberCoroutineScope()
    var isRefreshing by remember { mutableStateOf(false) }
    val pullRefreshState = rememberPullToRefreshState()

    val isLcars = LocalDailySkin.current.isLcars
    val p = LocalLcarsPalette.current

    PullToRefreshBox(
        isRefreshing = isRefreshing,
        onRefresh = {
            haptic.performHapticFeedback(HapticFeedbackType.LongPress)
            isRefreshing = true
            coroutineScope.launch {
                kotlinx.coroutines.delay(400)
                isRefreshing = false
            }
        },
        state = pullRefreshState,
        indicator = {
            PullToRefreshDefaults.Indicator(
                state = pullRefreshState,
                isRefreshing = isRefreshing,
                modifier = Modifier.align(Alignment.TopCenter),
                containerColor = if (isLcars) p.surfaceElevated else ThemeColors.panelElevated,
                color = if (isLcars) p.primary else ThemeColors.accentGreen
            )
        },
        modifier = modifier
            .fillMaxSize()
            .then(
                if (isLcars) Modifier.background(Color.Black)
                else Modifier.background(brush = ThemeColors.backgroundGradient)
            )
            .then(if (applyStatusBarsPadding) Modifier.statusBarsPadding() else Modifier)
    ) {
        Column(modifier = Modifier.fillMaxSize()) {
            // Header Bar (exact 36dp Health Hub parity)
            Column(
                modifier = Modifier
                    .fillMaxWidth()
                    .padding(horizontal = horizontalPadding, vertical = 12.dp),
                verticalArrangement = Arrangement.spacedBy(if (isLcars) 6.dp else 0.dp)
            ) {
                Row(
                    modifier = Modifier.fillMaxWidth(),
                    horizontalArrangement = Arrangement.spacedBy(if (isLcars) 6.dp else 10.dp),
                    verticalAlignment = Alignment.CenterVertically
                ) {
                    // Back Button
                    if (isLcars) {
                        val backShape = remember {
                            RoundedCornerShape(topStart = 16.dp, bottomStart = 16.dp, topEnd = 3.dp, bottomEnd = 3.dp)
                        }
                        Row(
                            modifier = Modifier
                                .height(34.dp)
                                .clip(backShape)
                                .background(p.primary)
                                .clickable {
                                    LcarsSoundEngine.play(LcarsSoundEngine.SoundEffect.BACK)
                                    onNavigateBack()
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
                                .clickable(onClick = onNavigateBack),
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

                    // Sub-Tab Switcher
                    val lcarsTabShape = remember {
                        RoundedCornerShape(topStart = 12.dp, bottomStart = 12.dp, topEnd = 3.dp, bottomEnd = 3.dp)
                    }
                    Row(
                        modifier = Modifier
                            .weight(1f)
                            .height(if (isLcars) 34.dp else 36.dp)
                            .then(
                                if (isLcars) Modifier
                                else Modifier
                                    .clip(CircleShape)
                                    .background(Color.White.copy(alpha = 0.06f))
                                    .border(1.dp, Color.White.copy(alpha = 0.10f), CircleShape)
                                    .padding(3.dp)
                            ),
                        horizontalArrangement = Arrangement.spacedBy(if (isLcars) 4.dp else 0.dp),
                        verticalAlignment = Alignment.CenterVertically
                    ) {
                        FinanceSubTab.entries.forEachIndexed { idx, tab ->
                            val isSelected = activeSubTab == tab
                            val tabColor = p.pillColor(idx + 1)
                            val icon = when (tab) {
                                FinanceSubTab.World -> Icons.Rounded.Public
                                FinanceSubTab.Stocks -> Icons.AutoMirrored.Rounded.TrendingUp
                                FinanceSubTab.Money -> Icons.Rounded.AccountBalanceWallet
                            }

                            if (isLcars) {
                                Row(
                                    modifier = Modifier
                                        .weight(1f)
                                        .fillMaxHeight()
                                        .clip(lcarsTabShape)
                                        .background(if (isSelected) tabColor else p.surfaceElevated)
                                        .clickable {
                                            LcarsSoundEngine.play(LcarsSoundEngine.SoundEffect.TAB)
                                            financeDataRepository.setActiveSubTab(tab)
                                        },
                                    verticalAlignment = Alignment.CenterVertically
                                ) {
                                    if (!isSelected) {
                                        Box(
                                            modifier = Modifier
                                                .width(4.dp)
                                                .fillMaxHeight()
                                                .background(tabColor)
                                        )
                                    }
                                    Row(
                                        modifier = Modifier.weight(1f),
                                        horizontalArrangement = Arrangement.spacedBy(4.dp, Alignment.CenterHorizontally),
                                        verticalAlignment = Alignment.CenterVertically
                                    ) {
                                        Icon(
                                            imageVector = icon,
                                            contentDescription = null,
                                            tint = if (isSelected) p.textOnPill else tabColor,
                                            modifier = Modifier.size(12.dp)
                                        )
                                        Text(
                                            text = tab.title.uppercase(Locale.getDefault()),
                                            color = if (isSelected) p.textOnPill else p.textPrimary,
                                            fontFamily = LcarsFontFamily,
                                            fontSize = 12.sp,
                                            fontWeight = FontWeight.Bold
                                        )
                                    }
                                }
                            } else {
                                Box(
                                    modifier = Modifier
                                        .weight(1f)
                                        .fillMaxHeight()
                                        .clip(CircleShape)
                                        .background(
                                            if (isSelected) {
                                                Brush.linearGradient(
                                                    listOf(
                                                        ThemeColors.accentGreen.copy(alpha = 0.70f),
                                                        ThemeColors.accentGreen.copy(alpha = 0.40f)
                                                    )
                                                )
                                            } else Brush.linearGradient(listOf(Color.Transparent, Color.Transparent))
                                        )
                                        .then(
                                            if (isSelected) {
                                                Modifier.border(1.dp, Color.White.copy(alpha = 0.35f), CircleShape)
                                            } else Modifier
                                        )
                                        .clickable { financeDataRepository.setActiveSubTab(tab) },
                                    contentAlignment = Alignment.Center
                                ) {
                                    Row(
                                        horizontalArrangement = Arrangement.spacedBy(4.dp),
                                        verticalAlignment = Alignment.CenterVertically
                                    ) {
                                        Icon(
                                            imageVector = icon,
                                            contentDescription = null,
                                            tint = if (isSelected) Color.White else ThemeColors.fgMutedDark,
                                            modifier = Modifier.size(13.dp)
                                        )
                                        Text(
                                            text = tab.title,
                                            color = if (isSelected) Color.White else ThemeColors.fgMutedDark,
                                            fontSize = 13.sp,
                                            fontWeight = FontWeight.SemiBold
                                        )
                                    }
                                }
                            }
                        }
                    }
                }
                if (isLcars) {
                    LcarsSegmentedRule(
                        palette = p,
                        height = 14.dp,
                        label = "TREASURY // LEDGER",
                        rightEndCap = true,
                        modifier = Modifier.fillMaxWidth()
                    )
                }
            }

            val tabs = FinanceSubTab.entries
            val currentTabIndex = tabs.indexOf(activeSubTab)

            // Scrollable Content
            LazyColumn(
                modifier = Modifier
                    .fillMaxSize()
                    .padding(horizontal = horizontalPadding),
                verticalArrangement = Arrangement.spacedBy(16.dp)
            ) {
                item {
                    Spacer(modifier = Modifier.height(4.dp))
                }

                item {
                    Crossfade(targetState = activeSubTab, label = "financeSubTabTransition") { tab ->
                        when (tab) {
                            FinanceSubTab.World -> {
                                val macroIndicators by financeDataRepository.macroIndicators.collectAsStateWithLifecycle()
                                val heatmapData by financeDataRepository.heatmapData.collectAsStateWithLifecycle()
                                WorldSectionView(
                                    macroIndicators = macroIndicators,
                                    heatmapData = heatmapData
                                )
                            }
                            FinanceSubTab.Stocks -> {
                                val watchlistQuotes by financeDataRepository.watchlistQuotes.collectAsStateWithLifecycle()
                                StocksSectionView(
                                    quotes = watchlistQuotes
                                )
                            }
                            FinanceSubTab.Money -> {
                                val ledger by smartLedgerRepository.parsedLedger.collectAsStateWithLifecycle()
                                MoneySectionView(
                                    ledger = ledger,
                                    onOpenEditor = { showingEditorSheet = true },
                                    onSelectItem = { selectedAdjustItem = it },
                                    onAddItem = { sec ->
                                        targetSectionForNewItem = sec
                                        showingAddItemSheet = true
                                    },
                                    onAdjustItem = { item, delta ->
                                        smartLedgerRepository.adjustItem(item.lineIndex, delta)
                                    }
                                )
                            }
                        }
                    }
                }

                item {
                    Spacer(modifier = Modifier.height(110.dp)) // Clearance for bottom floating capsule
                }
            }
        }

        // Sheets
        if (showingEditorSheet) {
            val rawText by smartLedgerRepository.rawText.collectAsStateWithLifecycle()
            SmartLedgerEditorSheet(
                initialText = rawText,
                onSave = { smartLedgerRepository.saveLedgerText(it) },
                onDismiss = { showingEditorSheet = false }
            )
        }

        selectedAdjustItem?.let { item ->
            SmartLedgerQuickAdjustSheet(
                item = item,
                onSaveAmount = { newRaw ->
                    smartLedgerRepository.setItemAmount(item.lineIndex, newRaw)
                },
                onDelete = {
                    smartLedgerRepository.deleteItem(item.lineIndex)
                },
                onDismiss = { selectedAdjustItem = null }
            )
        }

        if (showingAddItemSheet) {
            AddLedgerItemSheet(
                defaultSectionName = targetSectionForNewItem,
                onAddItem = { sec, key, amount, note ->
                    smartLedgerRepository.addItem(sec, key, amount, note)
                },
                onDismiss = { showingAddItemSheet = false }
            )
        }
    }
}
