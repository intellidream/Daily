package com.intellidream.daily.glance

import android.content.Context
import android.content.Intent
import android.net.Uri
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.unit.DpSize
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.glance.GlanceId
import androidx.glance.GlanceModifier
import androidx.glance.GlanceTheme
import androidx.glance.Image
import androidx.glance.ImageProvider
import androidx.glance.LocalSize
import androidx.glance.action.actionParametersOf
import androidx.glance.action.clickable
import androidx.glance.appwidget.GlanceAppWidget
import androidx.glance.appwidget.GlanceAppWidgetReceiver
import androidx.glance.appwidget.SizeMode
import androidx.glance.appwidget.action.actionRunCallback
import androidx.glance.appwidget.action.actionStartActivity
import androidx.glance.appwidget.appWidgetBackground
import androidx.glance.appwidget.cornerRadius
import androidx.glance.appwidget.provideContent
import androidx.glance.background
import androidx.glance.layout.Alignment
import androidx.glance.layout.Box
import androidx.glance.layout.Column
import androidx.glance.layout.Row
import androidx.glance.layout.Spacer
import androidx.glance.layout.fillMaxHeight
import androidx.glance.layout.fillMaxSize
import androidx.glance.layout.fillMaxWidth
import androidx.glance.layout.height
import androidx.glance.layout.padding
import androidx.glance.layout.size
import androidx.glance.layout.width
import androidx.glance.text.FontWeight
import androidx.glance.text.Text
import androidx.glance.text.TextStyle
import androidx.glance.unit.ColorProvider
import com.intellidream.daily.DailyApp
import com.intellidream.daily.MainActivity
import com.intellidream.daily.R
import kotlin.math.roundToInt

class DailyMoneyGlanceReceiver : GlanceAppWidgetReceiver() {
    override val glanceAppWidget: GlanceAppWidget = DailyMoneyGlanceWidget()
}

class DailyMoneyGlanceWidget : GlanceAppWidget() {

    override val sizeMode: SizeMode = SizeMode.Exact

    override suspend fun provideGlance(context: Context, id: GlanceId) {
        val app = runCatching { DailyApp.instance }.getOrNull()
        val parsed = app?.smartLedgerRepository?.parsedLedger?.value

        val allItems = parsed?.sections?.flatMap { it.items } ?: emptyList()
        val cardItem = allItems.firstOrNull { it.displayName.contains("Card", true) || it.key.contains("Card", true) }
        val cashItem = allItems.firstOrNull { it.displayName.contains("Cash", true) || it.key.contains("Cash", true) }

        val cardAmount = cardItem?.calculatedAmount ?: 15100.0
        val cashAmount = cashItem?.calculatedAmount ?: 900.0
        val depositsTotal = parsed?.depositTotal ?: 127156.47
        val netWorthLei = parsed?.netWorth ?: (depositsTotal + cardAmount + cashAmount)
        val netWorthEUR = parsed?.netWorthEUR ?: (netWorthLei / 5.0)

        val incomingTotal = parsed?.incomingTotal ?: 16000.0
        val outgoingTotal = parsed?.outgoingTotal ?: 16000.0

        val outgoingSection = parsed?.sections?.firstOrNull { it.name.equals("Outgoing", ignoreCase = true) }
        val topOutgoing = outgoingSection?.items
            ?.filter { !it.isPureNote && it.calculatedAmount > 0 }
            ?.sortedByDescending { it.calculatedAmount }
            ?.take(3)
            ?.map { it.displayName to it.calculatedAmount }
            ?.ifEmpty { null }
            ?: listOf(
                "Vacante" to 6800.0,
                "Rata" to 4900.0,
                "Cora" to 1000.0
            )

        val formattedEUR = WidgetVisualGraphics.formatCompactEUR(netWorthEUR)

        val launchIntent = Intent(context, MainActivity::class.java).apply {
            action = "com.intellidream.daily.ACTION_OPEN_FINANCES_MONEY"
            data = Uri.parse("daily://finances/money")
            flags = Intent.FLAG_ACTIVITY_NEW_TASK or Intent.FLAG_ACTIVITY_CLEAR_TOP
            putExtra(MainActivity.EXTRA_TARGET_TAB, MainActivity.TAB_FINANCES)
        }

        provideContent {
            val size = LocalSize.current
            val skin = readGlanceSkin(context)
            val isLcars = skin.isLcars
            GlanceTheme {
                LcarsGlanceWidgetRoot(
                    skin = skin,
                    title = "MONEY",
                    trailingBadge = formattedEUR,
                    trailingBadgeColorInt = android.graphics.Color.parseColor("#00E5FF"),
                    size = size,
                    launchIntent = launchIntent
                ) {
                    when {
                        size.width >= 200.dp && size.height >= 215.dp -> LargeMoneyLayout(
                            netWorthLei = netWorthLei,
                            netWorthEUR = netWorthEUR,
                            depositsTotal = depositsTotal,
                            incomingTotal = incomingTotal,
                            outgoingTotal = outgoingTotal,
                            cardAmount = cardAmount,
                            cashAmount = cashAmount,
                            topOutgoing = topOutgoing,
                            isLcars = isLcars
                        )
                        size.width >= 200.dp -> MediumMoneyLayout(
                            netWorthLei = netWorthLei,
                            formattedEUR = formattedEUR,
                            incomingTotal = incomingTotal,
                            outgoingTotal = outgoingTotal,
                            cardAmount = cardAmount,
                            cashAmount = cashAmount,
                            isLcars = isLcars
                        )
                        else -> SmallMoneyLayout(
                            netWorthLei = netWorthLei,
                            netWorthEUR = netWorthEUR,
                            cardAmount = cardAmount,
                            cashAmount = cashAmount,
                            isLcars = isLcars
                        )
                    }
                }
            }
        }
    }

    // =========================================================================
    // MARK: - 1. SMALL LAYOUT (systemSmall: 2x2)
    // =========================================================================
    @androidx.compose.runtime.Composable
    private fun SmallMoneyLayout(
        netWorthLei: Double,
        netWorthEUR: Double,
        cardAmount: Double,
        cashAmount: Double,
        isLcars: Boolean = false
    ) {
        val watermarkBitmap = if (!isLcars) WidgetVisualGraphics.createVectorIconBitmap(
            icon = WidgetIconType.WALLET, sizePx = 120, colorInt = android.graphics.Color.parseColor("#00E676"), opacity = 0.07f
        ) else null

        Box(modifier = GlanceModifier.fillMaxSize()) {
            if (watermarkBitmap != null) {
                Box(modifier = GlanceModifier.fillMaxSize().padding(end = 2.dp), contentAlignment = Alignment.CenterEnd) {
                    Image(provider = ImageProvider(watermarkBitmap), contentDescription = null, modifier = GlanceModifier.size(46.dp))
                }
            }

            Column(
                modifier = GlanceModifier.fillMaxSize().padding(
                    start = if (isLcars) 4.dp else 12.dp,
                    end = if (isLcars) 4.dp else 12.dp,
                    top = if (isLcars) 4.dp else 10.dp,
                    bottom = if (isLcars) 4.dp else 12.dp
                )
            ) {
                Row(modifier = GlanceModifier.fillMaxWidth(), verticalAlignment = Alignment.Top) {
                    Column {
                        Text(text = "${WidgetVisualGraphics.formatCompactNumber(netWorthLei)} Lei", style = TextStyle(color = ColorProvider(Color.White), fontSize = if (isLcars) 18.sp else 16.sp, fontWeight = FontWeight.Bold))
                        Text(text = "NET WORTH", style = TextStyle(color = ColorProvider(if (isLcars) Color(0xFFFFCC99) else Color(0x73FFFFFF)), fontSize = 8.5.sp, fontWeight = FontWeight.Bold))
                    }
                    if (!isLcars) {
                        Spacer(modifier = GlanceModifier.defaultWeight())
                        Box(modifier = GlanceModifier.background(Color(0x2E00E5FF)).cornerRadius(10.dp).padding(horizontal = 5.5.dp, vertical = 2.5.dp)) {
                            Text(text = WidgetVisualGraphics.formatCompactEUR(netWorthEUR), style = TextStyle(color = ColorProvider(Color(0xFF00E5FF)), fontSize = 9.5.sp, fontWeight = FontWeight.Bold))
                        }
                    }
                }

                Spacer(modifier = GlanceModifier.defaultWeight())

                Column(modifier = if (isLcars) GlanceModifier.fillMaxWidth() else GlanceModifier) {
                    if (isLcars) {
                        LcarsGlanceDataBay(accentColor = Color(0xFF00E5FF), modifier = GlanceModifier.fillMaxWidth()) {
                            Text(text = "CARD ${WidgetVisualGraphics.formatCompactNumber(cardAmount)}", style = TextStyle(color = ColorProvider(Color.White), fontSize = 10.sp, fontWeight = FontWeight.Bold))
                        }
                        Spacer(modifier = GlanceModifier.height(3.dp))
                        LcarsGlanceDataBay(accentColor = Color(0xFF00E676), modifier = GlanceModifier.fillMaxWidth()) {
                            Text(text = "CASH ${WidgetVisualGraphics.formatCompactNumber(cashAmount)}", style = TextStyle(color = ColorProvider(Color.White), fontSize = 10.sp, fontWeight = FontWeight.Bold))
                        }
                    } else {
                        Text(text = "Card ${WidgetVisualGraphics.formatCompactNumber(cardAmount)}", style = TextStyle(color = ColorProvider(Color(0xFF00E5FF)), fontSize = 10.sp, fontWeight = FontWeight.Bold))
                        Spacer(modifier = GlanceModifier.height(2.dp))
                        Text(text = "Cash ${WidgetVisualGraphics.formatCompactNumber(cashAmount)}", style = TextStyle(color = ColorProvider(Color(0xFF00E676)), fontSize = 10.sp, fontWeight = FontWeight.Bold))
                    }
                }

                Spacer(modifier = GlanceModifier.defaultWeight())

                Row(modifier = GlanceModifier.fillMaxWidth(), verticalAlignment = Alignment.CenterVertically) {
                    MoneyActionButton(label = if (isLcars) "-100 CRD" else "-100 Crd", color = Color(if (isLcars) 0xFFFF5C75 else 0xFFFF2D55), account = "Card", delta = -100.0, height = 24.dp, isLcars = isLcars, modifier = GlanceModifier.defaultWeight())
                    Spacer(modifier = GlanceModifier.width(if (isLcars) 3.dp else 4.dp))
                    MoneyActionButton(label = if (isLcars) "+100 CRD" else "+100 Crd", color = Color(if (isLcars) 0xFF34D399 else 0xFF00E676), account = "Card", delta = 100.0, height = 24.dp, isLcars = isLcars, modifier = GlanceModifier.defaultWeight())
                }
            }
        }
    }

    // =========================================================================
    // MARK: - 2. MEDIUM LAYOUT (systemMedium: 4x2)
    // =========================================================================
    @androidx.compose.runtime.Composable
    private fun MediumMoneyLayout(
        netWorthLei: Double,
        formattedEUR: String,
        incomingTotal: Double,
        outgoingTotal: Double,
        cardAmount: Double,
        cashAmount: Double,
        isLcars: Boolean = false
    ) {
        val walletIcon = WidgetVisualGraphics.createVectorIconBitmap(
            icon = WidgetIconType.WALLET, sizePx = 36, colorInt = android.graphics.Color.parseColor("#00E676")
        )

        Column(modifier = GlanceModifier.fillMaxSize().padding(if (isLcars) 6.dp else 12.dp)) {
            if (!isLcars) {
                Row(modifier = GlanceModifier.fillMaxWidth(), verticalAlignment = Alignment.CenterVertically) {
                    Image(provider = ImageProvider(walletIcon), contentDescription = null, modifier = GlanceModifier.size(15.dp))
                    Spacer(modifier = GlanceModifier.defaultWeight())
                    Text(text = formattedEUR, style = TextStyle(color = ColorProvider(Color(0xFF00E5FF)), fontSize = 11.sp, fontWeight = FontWeight.Bold))
                }
                Spacer(modifier = GlanceModifier.height(8.dp))
            }

            Row(modifier = GlanceModifier.fillMaxWidth(), verticalAlignment = Alignment.CenterVertically) {
                Column(
                    modifier = GlanceModifier.defaultWeight()
                        .then(if (isLcars) GlanceModifier.background(Color(0xFF0B0E16)).cornerRadius(4.dp).padding(6.dp) else GlanceModifier)
                ) {
                    Text(text = "NET WORTH", style = TextStyle(color = ColorProvider(if (isLcars) Color(0xFFFF9900) else Color(0x73FFFFFF)), fontSize = 8.5.sp, fontWeight = FontWeight.Bold))
                    Text(text = "${WidgetVisualGraphics.formatCompactNumber(netWorthLei)} Lei", style = TextStyle(color = ColorProvider(Color.White), fontSize = 14.sp, fontWeight = FontWeight.Bold))
                }
                if (isLcars) Spacer(modifier = GlanceModifier.width(4.dp))
                else Box(modifier = GlanceModifier.width(1.dp).height(28.dp).background(Color(0x1FFFFFFF))) {}

                Column(
                    modifier = GlanceModifier.defaultWeight()
                        .then(if (isLcars) GlanceModifier.background(Color(0xFF0B0E16)).cornerRadius(4.dp).padding(6.dp) else GlanceModifier.padding(start = 8.dp))
                ) {
                    Text(text = "FLOW (IN/OUT)", style = TextStyle(color = ColorProvider(if (isLcars) Color(0xFF34D399) else Color(0x73FFFFFF)), fontSize = 8.5.sp, fontWeight = FontWeight.Bold))
                    Text(text = "${WidgetVisualGraphics.formatCompactNumber(incomingTotal)} / ${WidgetVisualGraphics.formatCompactNumber(outgoingTotal)}", style = TextStyle(color = ColorProvider(Color.White), fontSize = 11.5.sp, fontWeight = FontWeight.Bold))
                }
                if (isLcars) Spacer(modifier = GlanceModifier.width(4.dp))
                else Box(modifier = GlanceModifier.width(1.dp).height(28.dp).background(Color(0x1FFFFFFF))) {}

                Column(
                    modifier = GlanceModifier.defaultWeight()
                        .then(if (isLcars) GlanceModifier.background(Color(0xFF0B0E16)).cornerRadius(4.dp).padding(6.dp) else GlanceModifier.padding(start = 8.dp))
                ) {
                    Text(text = "LIQUID", style = TextStyle(color = ColorProvider(if (isLcars) Color(0xFF00E5FF) else Color(0x73FFFFFF)), fontSize = 8.5.sp, fontWeight = FontWeight.Bold))
                    Text(text = "${WidgetVisualGraphics.formatCompactNumber(cardAmount)} · ${WidgetVisualGraphics.formatCompactNumber(cashAmount)}", style = TextStyle(color = ColorProvider(Color(0xFF00E5FF)), fontSize = 11.sp, fontWeight = FontWeight.Bold))
                }
            }

            Spacer(modifier = GlanceModifier.defaultWeight())

            Row(modifier = GlanceModifier.fillMaxWidth(), verticalAlignment = Alignment.CenterVertically) {
                MoneyActionButton(if (isLcars) "-100 CRD" else "-100 Crd", Color(if (isLcars) 0xFFFF5C75 else 0xFFFF2D55), "Card", -100.0, 24.dp, isLcars, GlanceModifier.defaultWeight())
                Spacer(modifier = GlanceModifier.width(if (isLcars) 3.dp else 6.dp))
                MoneyActionButton(if (isLcars) "-100 CSH" else "-100 Csh", Color(if (isLcars) 0xFFFF9933 else 0xFFFF2D55), "Cash", -100.0, 24.dp, isLcars, GlanceModifier.defaultWeight())
                Spacer(modifier = GlanceModifier.width(if (isLcars) 3.dp else 6.dp))
                MoneyActionButton(if (isLcars) "+100 CRD" else "+100 Crd", Color(if (isLcars) 0xFF34D399 else 0xFF00E676), "Card", 100.0, 24.dp, isLcars, GlanceModifier.defaultWeight())
            }
        }
    }

    // =========================================================================
    // MARK: - 3. LARGE LAYOUT (systemLarge: 4x4)
    // =========================================================================
    @androidx.compose.runtime.Composable
    private fun LargeMoneyLayout(
        netWorthLei: Double,
        netWorthEUR: Double,
        depositsTotal: Double,
        incomingTotal: Double,
        outgoingTotal: Double,
        cardAmount: Double,
        cashAmount: Double,
        topOutgoing: List<Pair<String, Double>>,
        isLcars: Boolean = false
    ) {
        val walletIcon = WidgetVisualGraphics.createVectorIconBitmap(
            icon = WidgetIconType.WALLET, sizePx = 48, colorInt = android.graphics.Color.parseColor("#00E676")
        )
        val spendRatio = if (incomingTotal > 0) (outgoingTotal / incomingTotal).toFloat().coerceIn(0f, 1f) else 0f
        val barBitmap = if (isLcars) {
            WidgetVisualGraphics.createLcarsSegmentedBarBitmap(
                widthPx = 300,
                heightPx = 14,
                progress = spendRatio,
                activeColorInt = android.graphics.Color.parseColor(if (spendRatio > 0.9f) "#FF5C75" else "#FFB800"),
                segments = 18
            )
        } else null

        Column(modifier = GlanceModifier.fillMaxSize().padding(if (isLcars) 8.dp else 14.dp)) {
            if (!isLcars) {
                Row(modifier = GlanceModifier.fillMaxWidth(), verticalAlignment = Alignment.CenterVertically) {
                    Image(provider = ImageProvider(walletIcon), contentDescription = null, modifier = GlanceModifier.size(20.dp))
                    Spacer(modifier = GlanceModifier.defaultWeight())
                    Text(text = WidgetVisualGraphics.formatCompactEUR(netWorthEUR), style = TextStyle(color = ColorProvider(Color(0xFF00E5FF)), fontSize = 12.sp, fontWeight = FontWeight.Bold))
                }
                Spacer(modifier = GlanceModifier.height(10.dp))
            }

            Row(
                modifier = GlanceModifier.fillMaxWidth()
                    .then(if (isLcars) GlanceModifier.background(Color(0xFF0B0E16)).cornerRadius(4.dp).padding(9.dp) else GlanceModifier),
                verticalAlignment = Alignment.CenterVertically
            ) {
                Column {
                    Text(text = "NET WORTH", style = TextStyle(color = ColorProvider(if (isLcars) Color(0xFFFF9900) else Color(0x73FFFFFF)), fontSize = 9.sp, fontWeight = FontWeight.Bold))
                    Text(text = "${WidgetVisualGraphics.formatCompactNumber(netWorthLei)} Lei", style = TextStyle(color = ColorProvider(Color.White), fontSize = 20.sp, fontWeight = FontWeight.Bold))
                }
                Spacer(modifier = GlanceModifier.defaultWeight())
                Column(horizontalAlignment = Alignment.End) {
                    Text(text = "DEP ${WidgetVisualGraphics.formatCompactNumber(depositsTotal)} Lei", style = TextStyle(color = ColorProvider(Color(0xFFCC99CC)), fontSize = 10.5.sp, fontWeight = FontWeight.Bold))
                    Spacer(modifier = GlanceModifier.height(2.dp))
                    Text(text = "LIQ ${WidgetVisualGraphics.formatCompactNumber(cardAmount)} / ${WidgetVisualGraphics.formatCompactNumber(cashAmount)}", style = TextStyle(color = ColorProvider(Color(0xFF00E5FF)), fontSize = 10.5.sp, fontWeight = FontWeight.Bold))
                }
            }

            if (barBitmap != null) {
                Spacer(modifier = GlanceModifier.height(8.dp))
                Row(modifier = GlanceModifier.fillMaxWidth()) {
                    Text(text = "CYCLE SPEND RATIO", style = TextStyle(color = ColorProvider(Color(0xFF94A3B8)), fontSize = 8.5.sp, fontWeight = FontWeight.Bold))
                    Spacer(modifier = GlanceModifier.defaultWeight())
                    Text(text = "${(spendRatio * 100).toInt()}%", style = TextStyle(color = ColorProvider(Color(0xFFFFB800)), fontSize = 8.5.sp, fontWeight = FontWeight.Bold))
                }
                Spacer(modifier = GlanceModifier.height(3.dp))
                Image(provider = ImageProvider(barBitmap), contentDescription = null, modifier = GlanceModifier.fillMaxWidth().height(9.dp))
            } else {
                Spacer(modifier = GlanceModifier.height(10.dp))
                Box(modifier = GlanceModifier.fillMaxWidth().height(1.dp).background(Color(0x1FFFFFFF))) {}
            }

            Spacer(modifier = GlanceModifier.height(8.dp))

            Column(modifier = GlanceModifier.fillMaxWidth()) {
                Text(text = "TOP OUTGOING ALLOCATIONS", style = TextStyle(color = ColorProvider(if (isLcars) Color(0xFFFF5C75) else Color(0x73FFFFFF)), fontSize = 9.sp, fontWeight = FontWeight.Bold))
                Spacer(modifier = GlanceModifier.height(5.dp))
                Row(modifier = GlanceModifier.fillMaxWidth()) {
                    for ((name, amount) in topOutgoing) {
                        Box(
                            modifier = GlanceModifier.background(if (isLcars) Color(0xFF0B0E16) else Color(0x14FFFFFF)).cornerRadius(if (isLcars) 4.dp else 12.dp).padding(horizontal = 7.dp, vertical = 4.dp)
                        ) {
                            Row(verticalAlignment = Alignment.CenterVertically) {
                                Text(text = name, style = TextStyle(color = ColorProvider(Color.White), fontSize = 10.sp, fontWeight = FontWeight.Medium))
                                Spacer(modifier = GlanceModifier.width(4.dp))
                                Text(text = WidgetVisualGraphics.formatCompactNumber(amount), style = TextStyle(color = ColorProvider(Color(if (isLcars) 0xFFFF5C75 else 0xFFFF2D55)), fontSize = 10.sp, fontWeight = FontWeight.Bold))
                            }
                        }
                        Spacer(modifier = GlanceModifier.width(5.dp))
                    }
                }
            }

            Spacer(modifier = GlanceModifier.defaultWeight())

            Column(modifier = GlanceModifier.fillMaxWidth()) {
                if (!isLcars) {
                    Box(modifier = GlanceModifier.fillMaxWidth().height(1.dp).background(Color(0x1FFFFFFF))) {}
                    Spacer(modifier = GlanceModifier.height(10.dp))
                }
                Row(modifier = GlanceModifier.fillMaxWidth(), verticalAlignment = Alignment.CenterVertically) {
                    MoneyActionButton(if (isLcars) "-100 CARD" else "-100 Card", Color(if (isLcars) 0xFFFF5C75 else 0xFFFF2D55), "Card", -100.0, 32.dp, isLcars, GlanceModifier.defaultWeight())
                    Spacer(modifier = GlanceModifier.width(if (isLcars) 3.dp else 6.dp))
                    MoneyActionButton(if (isLcars) "-100 CASH" else "-100 Cash", Color(if (isLcars) 0xFFFF9933 else 0xFFFF2D55), "Cash", -100.0, 32.dp, isLcars, GlanceModifier.defaultWeight())
                    Spacer(modifier = GlanceModifier.width(if (isLcars) 3.dp else 6.dp))
                    MoneyActionButton(if (isLcars) "+100 CARD" else "+100 Card", Color(if (isLcars) 0xFF34D399 else 0xFF00E676), "Card", 100.0, 32.dp, isLcars, GlanceModifier.defaultWeight())
                }
            }
        }
    }

    // =========================================================================
    // MARK: - Action Button Component
    // =========================================================================
    @androidx.compose.runtime.Composable
    private fun MoneyActionButton(
        label: String,
        color: Color,
        account: String,
        delta: Double,
        height: androidx.compose.ui.unit.Dp,
        isLcars: Boolean = false,
        modifier: GlanceModifier = GlanceModifier
    ) {
        val bgTint = if (isLcars) color else color.copy(alpha = 0.14f)
        val fgColor = if (isLcars) Color.Black else color
        Box(
            modifier = modifier
                .height(height)
                .background(bgTint)
                .cornerRadius(if (isLcars) 4.dp else height / 2)
                .clickable(
                    actionRunCallback<AdjustLedgerActionCallback>(
                        actionParametersOf(
                            AdjustLedgerActionCallback.AccountKey to account,
                            AdjustLedgerActionCallback.DeltaKey to delta
                        )
                    )
                ),
            contentAlignment = Alignment.Center
        ) {
            Text(
                text = label,
                style = TextStyle(
                    color = ColorProvider(fgColor),
                    fontSize = if (height >= 30.dp) 11.sp else (if (isLcars) 9.sp else 10.sp),
                    fontWeight = FontWeight.Bold
                ),
                maxLines = 1
            )
        }
    }
}
