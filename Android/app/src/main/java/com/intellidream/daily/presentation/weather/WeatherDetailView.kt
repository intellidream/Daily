package com.intellidream.daily.presentation.weather

import androidx.compose.foundation.background
import androidx.compose.foundation.border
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
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.automirrored.rounded.ArrowBack
import androidx.compose.material.icons.automirrored.rounded.KeyboardArrowLeft
import androidx.compose.material.icons.rounded.Air
import androidx.compose.material.icons.rounded.ArrowDownward
import androidx.compose.material.icons.rounded.ArrowUpward
import androidx.compose.material.icons.rounded.Cloud
import androidx.compose.material.icons.rounded.Compress
import androidx.compose.material.icons.rounded.LocationOn
import androidx.compose.material.icons.rounded.MyLocation
import androidx.compose.material.icons.rounded.NightsStay
import androidx.compose.material.icons.rounded.Search
import androidx.compose.material.icons.rounded.Visibility
import androidx.compose.material.icons.rounded.WaterDrop
import androidx.compose.material.icons.rounded.WbSunny
import androidx.compose.material.icons.rounded.Wifi
import androidx.compose.material3.CircularProgressIndicator
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.Icon
import androidx.compose.material3.Text
import androidx.compose.material3.pulltorefresh.PullToRefreshBox
import androidx.compose.material3.pulltorefresh.PullToRefreshDefaults
import androidx.compose.material3.pulltorefresh.rememberPullToRefreshState
import androidx.compose.ui.hapticfeedback.HapticFeedbackType
import androidx.compose.ui.platform.LocalHapticFeedback
import kotlinx.coroutines.delay
import kotlinx.coroutines.launch
import com.intellidream.daily.designsystem.DailyLiquidLoadingIndicator
import android.Manifest
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.setValue
import androidx.compose.ui.platform.LocalContext
import com.intellidream.daily.location.AndroidLocationManager
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import com.intellidream.daily.designsystem.GlassButton
import com.intellidream.daily.designsystem.GlassCard
import com.intellidream.daily.designsystem.LcarsFontFamily
import com.intellidream.daily.designsystem.LcarsSegmentedRule
import com.intellidream.daily.designsystem.LcarsSoundEngine
import com.intellidream.daily.designsystem.LocalDailySkin
import com.intellidream.daily.designsystem.LocalLcarsPalette
import com.intellidream.daily.designsystem.ThemeColors
import com.intellidream.daily.model.AppSettings
import com.intellidream.daily.model.DailyForecastSummary
import com.intellidream.daily.model.ForecastItem
import com.intellidream.daily.model.LocationSource
import com.intellidream.daily.model.WeatherConditionHelper
import com.intellidream.daily.model.WeatherResponse
import com.intellidream.daily.network.WeatherRepository
import java.text.SimpleDateFormat
import java.util.Date
import java.util.Locale
import kotlin.math.roundToInt

@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun WeatherDetailView(
    weather: WeatherResponse?,
    hourlyForecasts: List<ForecastItem>,
    dailySummaries: List<DailyForecastSummary>,
    locationName: String,
    locationSource: LocationSource,
    isAutoLocation: Boolean,
    isLoading: Boolean,
    errorMessage: String?,
    settings: AppSettings,
    weatherRepository: WeatherRepository,
    onNavigateBack: () -> Unit,
    onRefreshWeather: () -> Unit,
    onNavigateToCosmos: () -> Unit = {},
    onSelectManualLocation: (Double, Double, String) -> Unit,
    onResetToAutoLocation: () -> Unit,
    modifier: Modifier = Modifier,
    horizontalPadding: androidx.compose.ui.unit.Dp = 20.dp
) {
    var showingSearchSheet by remember { mutableStateOf(false) }
    val scrollState = rememberScrollState()
    val context = LocalContext.current

    val haptic = LocalHapticFeedback.current
    val coroutineScope = rememberCoroutineScope()
    var isRefreshing by remember { mutableStateOf(false) }
    val pullRefreshState = rememberPullToRefreshState()

    val permissionLauncher = rememberLauncherForActivityResult(
        contract = ActivityResultContracts.RequestMultiplePermissions()
    ) { permissions ->
        val granted = permissions[Manifest.permission.ACCESS_FINE_LOCATION] == true ||
                permissions[Manifest.permission.ACCESS_COARSE_LOCATION] == true
        if (granted) {
            onRefreshWeather()
        }
    }

    LaunchedEffect(Unit) {
        if (isAutoLocation && !AndroidLocationManager.hasLocationPermission(context)) {
            permissionLauncher.launch(
                arrayOf(
                    Manifest.permission.ACCESS_FINE_LOCATION,
                    Manifest.permission.ACCESS_COARSE_LOCATION
                )
            )
        }
    }

    val unitSymbol = settings.weatherUnitSystem.tempSymbol
    val speedUnit = if (settings.weatherUnitSystem == com.intellidream.daily.model.WeatherUnitSystem.Metric) "m/s" else "mph"
    val dateFormatter = remember { SimpleDateFormat("EEE, MMM d", Locale.getDefault()) }
    val timeFormatter = remember { SimpleDateFormat("HH:mm", Locale.getDefault()) }

    val isLcars = LocalDailySkin.current.isLcars
    val p = LocalLcarsPalette.current

    PullToRefreshBox(
        isRefreshing = isRefreshing,
        onRefresh = {
            haptic.performHapticFeedback(HapticFeedbackType.LongPress)
            isRefreshing = true
            onRefreshWeather()
            coroutineScope.launch {
                delay(500)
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
                color = if (isLcars) p.primary else ThemeColors.accentCyan
            )
        },
        modifier = modifier
            .fillMaxSize()
            .then(if (isLcars) Modifier.background(Color.Black) else Modifier)
    ) {
        Column(
            modifier = Modifier
                .fillMaxSize()
                .padding(horizontal = horizontalPadding, vertical = 8.dp)
        ) {
        // Top Location Bar
        TopLocationBar(
            cityName = locationName,
            formattedDate = dateFormatter.format(Date()),
            locationSource = locationSource,
            isAutoLocation = isAutoLocation,
            onBackClick = onNavigateBack,
            onSearchClick = { showingSearchSheet = true },
            onCosmosClick = onNavigateToCosmos,
            onResetToAutoLocation = onResetToAutoLocation
        )

        Spacer(modifier = Modifier.height(16.dp))

        Column(
            modifier = Modifier
                .fillMaxSize()
                .verticalScroll(scrollState)
                .padding(bottom = 110.dp), // Clear floating navigation capsule
            verticalArrangement = Arrangement.spacedBy(18.dp)
        ) {
            // Location Permission Prompt Banner if needed
            if (isAutoLocation && locationSource != LocationSource.GPS && !AndroidLocationManager.hasLocationPermission(context)) {
                GlassCard(
                    modifier = Modifier
                        .fillMaxWidth()
                        .border(1.dp, ThemeColors.accentCyan.copy(alpha = 0.35f), RoundedCornerShape(16.dp))
                        .clickable {
                            permissionLauncher.launch(
                                arrayOf(
                                    Manifest.permission.ACCESS_FINE_LOCATION,
                                    Manifest.permission.ACCESS_COARSE_LOCATION
                                )
                            )
                        },
                    cornerRadius = 16.dp,
                    padding = 14.dp
                ) {
                    Row(
                        modifier = Modifier.fillMaxWidth(),
                        verticalAlignment = Alignment.CenterVertically,
                        horizontalArrangement = Arrangement.spacedBy(12.dp)
                    ) {
                        Box(
                            modifier = Modifier
                                .size(36.dp)
                                .clip(CircleShape)
                                .background(ThemeColors.accentCyan.copy(alpha = 0.2f)),
                            contentAlignment = Alignment.Center
                        ) {
                            Icon(
                                imageVector = Icons.Rounded.MyLocation,
                                contentDescription = null,
                                tint = ThemeColors.accentCyan,
                                modifier = Modifier.size(20.dp)
                            )
                        }
                        Column(modifier = Modifier.weight(1f)) {
                            Text(
                                text = "Enable Exact GPS Location",
                                color = Color.White,
                                fontSize = 14.sp,
                                fontWeight = FontWeight.Bold
                            )
                            Text(
                                text = "Get hyper-local temperature, precipitation & radar",
                                color = Color.White.copy(alpha = 0.65f),
                                fontSize = 12.sp
                            )
                        }
                        GlassButton(
                            onClick = {
                                permissionLauncher.launch(
                                    arrayOf(
                                        Manifest.permission.ACCESS_FINE_LOCATION,
                                        Manifest.permission.ACCESS_COARSE_LOCATION
                                    )
                                )
                            },
                            cornerRadius = 10.dp,
                            paddingHorizontal = 12.dp,
                            paddingVertical = 6.dp
                        ) {
                            Text(
                                text = "Allow",
                                color = ThemeColors.accentCyan,
                                fontSize = 12.sp,
                                fontWeight = FontWeight.SemiBold
                            )
                        }
                    }
                }
            }

            if (weather != null) {
                // Hero Weather Card
                HeroWeatherCard(
                    weather = weather,
                    unitSymbol = unitSymbol
                )

                // 24-Hour Forecast Carousel
                if (hourlyForecasts.isNotEmpty()) {
                    HourlyForecastCarousel(
                        items = hourlyForecasts,
                        unitSymbol = unitSymbol
                    )
                }

                // 5-Day Forecast Card
                if (dailySummaries.isNotEmpty()) {
                    DailyForecastCard(
                        summaries = dailySummaries,
                        unitSymbol = unitSymbol
                    )
                }

                // 2x3 Atmospheric Metrics Grid
                AtmosphericGrid(
                    weather = weather,
                    speedUnit = speedUnit,
                    timeFormatter = timeFormatter
                )
            } else if (isLoading) {
                // Loading Placeholder
                LoadingCard()
            } else if (!errorMessage.isNullOrEmpty()) {
                // Error Card
                ErrorCard(
                    message = errorMessage,
                    onRetry = onRefreshWeather
                )
            }
        }
    }
    }

    if (showingSearchSheet) {
        CitySearchBottomSheet(
            weatherRepository = weatherRepository,
            isAutoLocation = isAutoLocation,
            onDismiss = { showingSearchSheet = false },
            onSelectLocation = onSelectManualLocation,
            onResetToAutoLocation = onResetToAutoLocation
        )
    }
}

@Composable
private fun TopLocationBar(
    cityName: String,
    formattedDate: String,
    locationSource: LocationSource,
    isAutoLocation: Boolean,
    onBackClick: () -> Unit,
    onSearchClick: () -> Unit,
    onCosmosClick: () -> Unit,
    onResetToAutoLocation: () -> Unit
) {
    val isLcars = LocalDailySkin.current.isLcars
    val p = LocalLcarsPalette.current
    Column(
        modifier = Modifier.fillMaxWidth(),
        verticalArrangement = Arrangement.spacedBy(if (isLcars) 6.dp else 0.dp)
    ) {
        Row(
            modifier = Modifier.fillMaxWidth(),
            verticalAlignment = Alignment.CenterVertically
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
                            onBackClick()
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
                        .clickable(onClick = onBackClick),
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

            Spacer(modifier = Modifier.width(12.dp))

            // Centered Location & Date
            Column(
                modifier = Modifier.weight(1f),
                horizontalAlignment = Alignment.CenterHorizontally
            ) {
                Row(
                    verticalAlignment = Alignment.CenterVertically,
                    horizontalArrangement = Arrangement.spacedBy(6.dp)
                ) {
                    Text(
                        text = if (isLcars) cityName.uppercase(Locale.getDefault()) else cityName,
                        fontFamily = if (isLcars) LcarsFontFamily else null,
                        color = if (isLcars) p.primary else Color.White,
                        fontSize = 18.sp,
                        fontWeight = FontWeight.Bold,
                        maxLines = 1
                    )

                    // Location Source Chip
                    val (badgeIcon, badgeText) = when (locationSource) {
                        LocationSource.GPS -> Pair(Icons.Rounded.LocationOn, "GPS")
                        LocationSource.IP -> Pair(Icons.Rounded.Wifi, "NET")
                        LocationSource.Manual -> Pair(Icons.Rounded.LocationOn, "CUSTOM")
                        LocationSource.Unknown -> Pair(Icons.Rounded.LocationOn, "AUTO")
                    }

                    Row(
                        modifier = Modifier
                            .clip(if (isLcars) RoundedCornerShape(4.dp) else CircleShape)
                            .background(if (isLcars) p.secondary else ThemeColors.accentCyan.copy(alpha = 0.18f))
                            .padding(horizontal = 6.dp, vertical = 2.dp),
                        verticalAlignment = Alignment.CenterVertically,
                        horizontalArrangement = Arrangement.spacedBy(3.dp)
                    ) {
                        Icon(
                            imageVector = badgeIcon,
                            contentDescription = null,
                            tint = if (isLcars) p.textOnPill else ThemeColors.accentCyan,
                            modifier = Modifier.size(9.dp)
                        )
                        Text(
                            text = badgeText,
                            fontFamily = if (isLcars) LcarsFontFamily else null,
                            color = if (isLcars) p.textOnPill else ThemeColors.accentCyan,
                            fontSize = 9.sp,
                            fontWeight = FontWeight.Bold
                        )
                    }
                }

                Text(
                    text = if (isLcars) formattedDate.uppercase(Locale.getDefault()) else formattedDate,
                    fontFamily = if (isLcars) LcarsFontFamily else null,
                    color = if (isLcars) p.textMuted else Color.White.copy(alpha = 0.6f),
                    fontSize = 12.sp,
                    fontWeight = FontWeight.Medium
                )
            }

            Spacer(modifier = Modifier.width(12.dp))

            // Right Quick Actions
            Row(
                verticalAlignment = Alignment.CenterVertically,
                horizontalArrangement = Arrangement.spacedBy(if (isLcars) 4.dp else 8.dp)
            ) {
                if (!isAutoLocation) {
                    Box(
                        modifier = Modifier
                            .size(if (isLcars) 32.dp else 36.dp)
                            .clip(if (isLcars) RoundedCornerShape(4.dp) else CircleShape)
                            .background(if (isLcars) p.accentInfo else Color.White.copy(alpha = 0.08f))
                            .then(if (isLcars) Modifier else Modifier.border(1.dp, Color.White.copy(alpha = 0.12f), CircleShape))
                            .clickable {
                                if (isLcars) LcarsSoundEngine.play(LcarsSoundEngine.SoundEffect.TAP)
                                onResetToAutoLocation()
                            },
                        contentAlignment = Alignment.Center
                    ) {
                        Icon(
                            imageVector = Icons.Rounded.MyLocation,
                            contentDescription = "Reset Location",
                            tint = if (isLcars) p.textOnPill else ThemeColors.accentCyan,
                            modifier = Modifier.size(16.dp)
                        )
                    }
                }

                Box(
                    modifier = Modifier
                        .size(if (isLcars) 32.dp else 36.dp)
                        .clip(if (isLcars) RoundedCornerShape(4.dp) else CircleShape)
                        .background(if (isLcars) p.quaternary else Color(0xFF7C4DFF).copy(alpha = 0.20f))
                        .then(if (isLcars) Modifier else Modifier.border(1.dp, Color(0xFFB388FF).copy(alpha = 0.35f), CircleShape))
                        .clickable {
                            if (isLcars) LcarsSoundEngine.play(LcarsSoundEngine.SoundEffect.TAP)
                            onCosmosClick()
                        },
                    contentAlignment = Alignment.Center
                ) {
                    Icon(
                        imageVector = Icons.Rounded.NightsStay,
                        contentDescription = "Cosmos Observatory",
                        tint = if (isLcars) p.textOnPill else Color(0xFFB388FF),
                        modifier = Modifier.size(16.dp)
                    )
                }

                Box(
                    modifier = Modifier
                        .size(if (isLcars) 32.dp else 36.dp)
                        .clip(
                            if (isLcars) RoundedCornerShape(topStart = 3.dp, bottomStart = 3.dp, topEnd = 16.dp, bottomEnd = 16.dp)
                            else CircleShape
                        )
                        .background(if (isLcars) p.tertiary else Color.White.copy(alpha = 0.08f))
                        .then(if (isLcars) Modifier else Modifier.border(1.dp, Color.White.copy(alpha = 0.12f), CircleShape))
                        .clickable {
                            if (isLcars) LcarsSoundEngine.play(LcarsSoundEngine.SoundEffect.TAP)
                            onSearchClick()
                        },
                    contentAlignment = Alignment.Center
                ) {
                    Icon(
                        imageVector = Icons.Rounded.Search,
                        contentDescription = "Search Location",
                        tint = if (isLcars) p.textOnPill else Color.White,
                        modifier = Modifier.size(16.dp)
                    )
                }
            }
        }
        if (isLcars) {
            LcarsSegmentedRule(
                palette = p,
                height = 14.dp,
                label = "METEOROLOGY // ENV",
                rightEndCap = true,
                modifier = Modifier.fillMaxWidth()
            )
        }
    }
}

@Composable
private fun HeroWeatherCard(
    weather: WeatherResponse,
    unitSymbol: String
) {
    val condition = weather.weather.firstOrNull()
    val iconCode = condition?.icon ?: "01d"
    val icon = getWeatherIcon(iconCode)
    val desc = condition?.description?.replaceFirstChar { it.uppercase() } ?: "Clear"
    val temp = weather.main.temp.roundToInt()
    val feelsLike = weather.main.feelsLike?.roundToInt() ?: temp
    val tempMin = weather.main.tempMin.roundToInt()
    val tempMax = weather.main.tempMax.roundToInt()
    val ambientColor = Color(WeatherConditionHelper.conditionColorHex(iconCode))

    GlassCard(
        modifier = Modifier.fillMaxWidth(),
        cornerRadius = 24.dp,
        padding = 22.dp
    ) {
        Column(
            modifier = Modifier.fillMaxWidth(),
            verticalArrangement = Arrangement.spacedBy(16.dp)
        ) {
            // Top Condition Pill & High/Low Range
            Row(
                modifier = Modifier.fillMaxWidth(),
                horizontalArrangement = Arrangement.SpaceBetween,
                verticalAlignment = Alignment.CenterVertically
            ) {
                Text(
                    text = desc,
                    color = Color.White,
                    fontSize = 18.sp,
                    fontWeight = FontWeight.SemiBold
                )

                Row(
                    modifier = Modifier
                        .clip(CircleShape)
                        .background(Color.White.copy(alpha = 0.08f))
                        .padding(horizontal = 10.dp, vertical = 5.dp),
                    verticalAlignment = Alignment.CenterVertically,
                    horizontalArrangement = Arrangement.spacedBy(8.dp)
                ) {
                    Row(
                        verticalAlignment = Alignment.CenterVertically,
                        horizontalArrangement = Arrangement.spacedBy(3.dp)
                    ) {
                        Icon(
                            imageVector = Icons.Rounded.ArrowDownward,
                            contentDescription = null,
                            tint = ThemeColors.accentBlue,
                            modifier = Modifier.size(11.dp)
                        )
                        Text(
                            text = "$tempMin°",
                            color = Color.White.copy(alpha = 0.85f),
                            fontSize = 13.sp,
                            fontWeight = FontWeight.SemiBold
                        )
                    }

                    Row(
                        verticalAlignment = Alignment.CenterVertically,
                        horizontalArrangement = Arrangement.spacedBy(3.dp)
                    ) {
                        Icon(
                            imageVector = Icons.Rounded.ArrowUpward,
                            contentDescription = null,
                            tint = Color(0xFFFFD166),
                            modifier = Modifier.size(11.dp)
                        )
                        Text(
                            text = "$tempMax°",
                            color = Color.White.copy(alpha = 0.85f),
                            fontSize = 13.sp,
                            fontWeight = FontWeight.SemiBold
                        )
                    }
                }
            }

            // Middle: Temperature & Ambient Icon
            Row(
                modifier = Modifier.fillMaxWidth(),
                verticalAlignment = Alignment.CenterVertically,
                horizontalArrangement = Arrangement.SpaceBetween
            ) {
                Column(verticalArrangement = Arrangement.spacedBy(2.dp)) {
                    Text(
                        text = "$temp°",
                        color = Color.White,
                        fontSize = 68.sp,
                        fontWeight = FontWeight.Bold,
                        lineHeight = 72.sp
                    )

                    Row(
                        verticalAlignment = Alignment.CenterVertically,
                        horizontalArrangement = Arrangement.spacedBy(6.dp)
                    ) {
                        Text(
                            text = "FEELS LIKE",
                            color = Color.White.copy(alpha = 0.5f),
                            fontSize = 10.sp,
                            fontWeight = FontWeight.Bold,
                            letterSpacing = 0.6.sp
                        )
                        Text(
                            text = "$feelsLike$unitSymbol",
                            color = Color.White.copy(alpha = 0.9f),
                            fontSize = 14.sp,
                            fontWeight = FontWeight.Bold
                        )
                    }
                }

                // Ambient Icon
                Box(
                    modifier = Modifier.size(80.dp),
                    contentAlignment = Alignment.Center
                ) {
                    Box(
                        modifier = Modifier
                            .size(70.dp)
                            .background(
                                brush = Brush.radialGradient(
                                    colors = listOf(
                                        ambientColor.copy(alpha = 0.35f),
                                        Color.Transparent
                                    )
                                ),
                                shape = CircleShape
                            )
                    )

                    Icon(
                        imageVector = icon,
                        contentDescription = null,
                        tint = ambientColor,
                        modifier = Modifier.size(60.dp)
                    )
                }
            }
        }
    }
}

@Composable
private fun AtmosphericGrid(
    weather: WeatherResponse,
    speedUnit: String,
    timeFormatter: SimpleDateFormat
) {
    val windSpeed = weather.wind?.speed ?: 0.0
    val windDir = weather.wind?.cardinalDirection ?: "N/A"
    val humidity = weather.main.humidity
    val pressure = weather.main.pressure
    val visibilityKm = (weather.visibility ?: 10000) / 1000.0
    val clouds = weather.clouds?.all ?: 0

    val sunriseDate = weather.sys?.sunrise?.let { Date(it * 1000L) }
    val sunsetDate = weather.sys?.sunset?.let { Date(it * 1000L) }
    val sunriseStr = sunriseDate?.let { timeFormatter.format(it) } ?: "--:--"
    val sunsetStr = sunsetDate?.let { timeFormatter.format(it) } ?: "--:--"

    Column(
        modifier = Modifier.fillMaxWidth(),
        verticalArrangement = Arrangement.spacedBy(14.dp)
    ) {
        // Row 1: Wind & Humidity
        Row(
            modifier = Modifier.fillMaxWidth(),
            horizontalArrangement = Arrangement.spacedBy(14.dp)
        ) {
            Box(modifier = Modifier.weight(1f)) {
                AtmosphericMetricTile(
                    icon = Icons.Rounded.Air,
                    title = "Wind",
                    value = String.format(Locale.US, "%.1f", windSpeed),
                    unit = speedUnit,
                    subtitle = "Direction: $windDir",
                    accentColor = ThemeColors.accentCyan
                )
            }
            Box(modifier = Modifier.weight(1f)) {
                AtmosphericMetricTile(
                    icon = Icons.Rounded.WaterDrop,
                    title = "Humidity",
                    value = "$humidity",
                    unit = "%",
                    subtitle = if (humidity > 65) "High moisture" else if (humidity < 35) "Dry air" else "Comfortable",
                    accentColor = ThemeColors.accentBlue
                )
            }
        }

        // Row 2: Pressure & Visibility
        Row(
            modifier = Modifier.fillMaxWidth(),
            horizontalArrangement = Arrangement.spacedBy(14.dp)
        ) {
            Box(modifier = Modifier.weight(1f)) {
                AtmosphericMetricTile(
                    icon = Icons.Rounded.Compress,
                    title = "Pressure",
                    value = "$pressure",
                    unit = "hPa",
                    subtitle = if (pressure >= 1013) "High pressure" else "Low pressure",
                    accentColor = Color(0xFF7FF0D5)
                )
            }
            Box(modifier = Modifier.weight(1f)) {
                AtmosphericMetricTile(
                    icon = Icons.Rounded.Visibility,
                    title = "Visibility",
                    value = String.format(Locale.US, "%.0f", visibilityKm),
                    unit = "km",
                    subtitle = if (visibilityKm >= 10.0) "Clear view" else "Reduced visibility",
                    accentColor = Color(0xFFA0B2C6)
                )
            }
        }

        // Row 3: Clouds & Sun Schedule
        Row(
            modifier = Modifier.fillMaxWidth(),
            horizontalArrangement = Arrangement.spacedBy(14.dp)
        ) {
            Box(modifier = Modifier.weight(1f)) {
                AtmosphericMetricTile(
                    icon = Icons.Rounded.Cloud,
                    title = "Clouds",
                    value = "$clouds",
                    unit = "%",
                    subtitle = if (clouds > 70) "Overcast skies" else if (clouds > 30) "Partly cloudy" else "Clear skies",
                    accentColor = Color(0xFF90A4AE)
                )
            }
            Box(modifier = Modifier.weight(1f)) {
                AtmosphericMetricTile(
                    icon = Icons.Rounded.WbSunny,
                    title = "Sun Schedule",
                    value = sunriseStr,
                    unit = "↑",
                    subtitle = "Sunset: $sunsetStr ↓",
                    accentColor = Color(0xFFFFD166)
                )
            }
        }
    }
}

@Composable
private fun LoadingCard() {
    GlassCard(
        modifier = Modifier.fillMaxWidth(),
        cornerRadius = 24.dp,
        padding = 32.dp
    ) {
        Column(
            modifier = Modifier
                .fillMaxWidth()
                .padding(vertical = 24.dp),
            horizontalAlignment = Alignment.CenterHorizontally,
            verticalArrangement = Arrangement.spacedBy(16.dp)
        ) {
            DailyLiquidLoadingIndicator(
                size = 52.dp,
                label = "Measuring atmospheric telemetry..."
            )
        }
    }
}

@Composable
private fun ErrorCard(
    message: String,
    onRetry: () -> Unit
) {
    GlassCard(
        modifier = Modifier.fillMaxWidth(),
        cornerRadius = 24.dp,
        padding = 24.dp
    ) {
        Column(
            modifier = Modifier.fillMaxWidth(),
            horizontalAlignment = Alignment.CenterHorizontally,
            verticalArrangement = Arrangement.spacedBy(12.dp)
        ) {
            Text(
                text = "Unable to Load Weather",
                color = Color.White,
                fontSize = 16.sp,
                fontWeight = FontWeight.Bold
            )
            Text(
                text = message,
                color = Color.White.copy(alpha = 0.7f),
                fontSize = 13.sp
            )
            GlassButton(
                onClick = onRetry,
                cornerRadius = 12.dp,
                paddingHorizontal = 16.dp,
                paddingVertical = 8.dp
            ) {
                Text(
                    text = "Try Again",
                    color = ThemeColors.accentCyan,
                    fontSize = 14.sp,
                    fontWeight = FontWeight.SemiBold
                )
            }
        }
    }
}
