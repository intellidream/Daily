package com.intellidream.daily.wearos.presentation

import androidx.compose.foundation.ExperimentalFoundationApi
import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.pager.HorizontalPager
import androidx.compose.foundation.pager.rememberPagerState
import androidx.compose.runtime.Composable
import androidx.compose.runtime.DisposableEffect
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.setValue
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalContext
import androidx.lifecycle.Lifecycle
import androidx.lifecycle.LifecycleEventObserver
import androidx.lifecycle.compose.LocalLifecycleOwner
import androidx.wear.compose.foundation.ExperimentalWearFoundationApi
import androidx.wear.compose.foundation.HierarchicalFocusCoordinator
import androidx.wear.compose.material.MaterialTheme
import com.intellidream.daily.wearos.data.WatchConstellationRepository
import com.intellidream.daily.wearos.data.WatchSessionManager
import com.intellidream.daily.wearos.presentation.about.AboutScreen
import com.intellidream.daily.wearos.presentation.constellation.ConstellationScreen
import com.intellidream.daily.wearos.presentation.dashboard.DashboardScreen
import com.intellidream.daily.wearos.presentation.bubbles.Bubbles7DaysScreen
import com.intellidream.daily.wearos.presentation.bubbles.BubblesScreen
import com.intellidream.daily.wearos.presentation.pairing.PairingScreen
import com.intellidream.daily.wearos.presentation.orbit.OrbitHubScreen
import com.intellidream.daily.wearos.presentation.poesis.PoesisScreen
import com.intellidream.daily.wearos.presentation.positron.PositronScreen
import com.intellidream.daily.wearos.presentation.pulse.PulseScreen
import com.intellidream.daily.wearos.presentation.smokes.Smokes7DaysScreen
import com.intellidream.daily.wearos.presentation.smokes.SmokesScreen
import com.intellidream.daily.wearos.presentation.tagdos.TagdosScreen
import com.intellidream.daily.wearos.presentation.theme.DailyWearTheme
import com.intellidream.daily.wearos.presentation.theme.LocalWearSkin
import com.intellidream.daily.wearos.presentation.theme.RadialLcarsBezelOverlay
import kotlinx.coroutines.launch

@OptIn(ExperimentalFoundationApi::class, ExperimentalWearFoundationApi::class)
@Composable
fun DailyWearApp(targetPage: Int = -1) {
    val context = LocalContext.current
    val sessionManager = remember { WatchSessionManager.getInstance(context) }
    val isAuthenticated by sessionManager.isAuthenticated.collectAsState()
    val isPairing by sessionManager.isPairing.collectAsState()
    val uiSkin by sessionManager.uiSkin.collectAsState()
    val lifecycleOwner = LocalLifecycleOwner.current
    val scope = rememberCoroutineScope()
    val constellationRepo = remember { WatchConstellationRepository.getInstance(context) }

    LaunchedEffect(isAuthenticated) {
        if (isAuthenticated) {
            constellationRepo.ensurePushTokenSynced()
        }
    }

    DisposableEffect(lifecycleOwner) {
        val observer = LifecycleEventObserver { _, event ->
            if (event == Lifecycle.Event.ON_RESUME) {
                sessionManager.onAppResumed()
                if (isAuthenticated) constellationRepo.onAppResumed()
            } else if (event == Lifecycle.Event.ON_PAUSE) {
                constellationRepo.onAppPaused()
            }
        }
        lifecycleOwner.lifecycle.addObserver(observer)
        onDispose {
            lifecycleOwner.lifecycle.removeObserver(observer)
        }
    }

    DailyWearTheme(skin = uiSkin) {
        val tokens = LocalWearSkin.current
        com.google.android.horologist.compose.layout.AppScaffold {
            Box(
                modifier = Modifier
                    .fillMaxSize()
                    .background(if (tokens.isLcars) tokens.canvas else MaterialTheme.colors.background)
            ) {
            if (isAuthenticated) {
                // Core Pager: Dashboard (0), Bubbles (1), Smokes (2), TagDoS (3), Pulse (4), Orbit (5), Constellation (6), Positron (7), Poesis (8), About (9)
                val mappedTarget = if (targetPage in 0..9) targetPage else 0
                val pagerState = rememberPagerState(
                    initialPage = mappedTarget,
                    pageCount = { 10 }
                )

                val currentView = androidx.compose.ui.platform.LocalView.current
                LaunchedEffect(pagerState.currentPage) {
                    constellationRepo.keepAlive()
                }
                var lastPage by remember { mutableStateOf(pagerState.currentPage) }
                LaunchedEffect(pagerState.currentPage) {
                    if (pagerState.currentPage != lastPage) {
                        lastPage = pagerState.currentPage
                        com.intellidream.daily.wearos.util.SoundAndHapticFeedback.playLcarsChirp(
                            context, currentView,
                            cue = if (pagerState.currentPage == 0) com.intellidream.daily.wearos.util.SoundAndHapticFeedback.LcarsCue.BACK
                                  else com.intellidream.daily.wearos.util.SoundAndHapticFeedback.LcarsCue.TAB
                        )
                    }
                }

                LaunchedEffect(targetPage) {
                    if (targetPage in 0..9 && pagerState.currentPage != targetPage) {
                        pagerState.scrollToPage(targetPage)
                    }
                }

                val pendingNavigatePage by constellationRepo.pendingNavigatePage.collectAsState()
                LaunchedEffect(pendingNavigatePage) {
                    if (pendingNavigatePage != null) {
                        val dest = constellationRepo.consumePendingNavigatePage()
                        if (dest != null && dest in 0..9 && pagerState.currentPage != dest) {
                            pagerState.scrollToPage(dest)
                        }
                    }
                }

                HorizontalPager(
                    state = pagerState,
                    beyondViewportPageCount = 0,
                    modifier = Modifier.fillMaxSize()
                ) { page ->
                    val isPageActive = (pagerState.currentPage == page)
                    HierarchicalFocusCoordinator(requiresFocus = { pagerState.currentPage == page && !pagerState.isScrollInProgress }) {
                        when (page) {
                            0 -> DashboardScreen(
                                sessionManager = sessionManager,
                                isPageActive = isPageActive,
                                onNavigateToPage = { dest ->
                                    if (dest in 0..9) {
                                        scope.launch { pagerState.scrollToPage(dest) }
                                    }
                                },
                                onOpenConstellationTarget = { dev ->
                                    constellationRepo.setPendingAutoOpenDevice(dev)
                                    scope.launch { pagerState.scrollToPage(6) }
                                }
                            )
                            1 -> BubblesScreen(sessionManager, isPageActive = isPageActive)
                            2 -> SmokesScreen(sessionManager, isPageActive = isPageActive)
                            3 -> TagdosScreen(isPageActive = isPageActive)
                            4 -> PulseScreen(isPageActive = isPageActive)
                            5 -> OrbitHubScreen(isPageActive = isPageActive)
                            6 -> ConstellationScreen(isPageActive = isPageActive)
                            7 -> PositronScreen(isPageActive = isPageActive)
                            8 -> PoesisScreen(isPageActive = isPageActive)
                            9 -> AboutScreen(sessionManager, isPageActive = isPageActive)
                        }
                    }
                }
            } else {
                PairingScreen(sessionManager)
            }
            // Non-scrolling static Radial LCARS bezel overlay (zero redraws during ScalingLazyColumn scroll)
            RadialLcarsBezelOverlay(tokens = tokens)
        }
    }
}
}
