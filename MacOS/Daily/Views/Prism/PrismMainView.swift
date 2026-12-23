import SwiftUI
import WebKit
import AppKit
import UniformTypeIdentifiers
import DailyCore

/// Primary Assisted Web & Capture Studio Hub (`daily://prism`) for macOS.
public struct PrismMainView: View {
    public let isInPopOutWindow: Bool
    public let onNavigateBack: () -> Void
    public let onToggleFullResearchMode: (() -> Void)?
    public let isFullResearchModeExternal: Bool

    @StateObject private var engine = PrismWebEngineModel()
    @ObservedObject private var prismStore = PrismStore.shared
    @ObservedObject private var settingsService = SettingsService.shared
    @ObservedObject private var windowManager = PrismWindowManager.shared

    @State private var omniboxText: String = ""
    @FocusState private var isOmniboxFocused: Bool

    @State private var isSideStudioVisible: Bool = false
    @State private var studioFloatOverride: Bool? = nil
    @State private var activeStudioTab: PrismStudioTab = .copilot
    @State private var isRetractableVerticalDrawerOpen: Bool = false

    @State private var isRegionCropMode: Bool = false
    @State private var cropDragStart: CGPoint? = nil
    @State private var cropDragCurrent: CGPoint? = nil

    @State private var showingAddPinSheet: Bool = false
    @State private var newPinTitle: String = ""
    @State private var newPinUrl: String = ""
    @State private var showHistorySheet: Bool = false
    @State private var showTrashSheet: Bool = false
    @State private var historySearchQuery: String = ""
    @State private var draggingTabId: UUID? = nil
    @State private var inspectedImageInput: PrismEphemeralImageInput? = nil
    @State private var isPhotoViewerTabActive: Bool = false

    public init(
        isInPopOutWindow: Bool = false,
        defaultResearchSplit: Bool = false,
        isFullResearchModeExternal: Bool = false,
        onToggleFullResearchMode: (() -> Void)? = nil,
        onNavigateBack: @escaping () -> Void
    ) {
        self.isInPopOutWindow = isInPopOutWindow
        self.isFullResearchModeExternal = isFullResearchModeExternal
        self.onToggleFullResearchMode = onToggleFullResearchMode
        self.onNavigateBack = onNavigateBack
        self._isSideStudioVisible = State(initialValue: defaultResearchSplit || isFullResearchModeExternal)
    }

    public var body: some View {
        Group {
            if !isInPopOutWindow && windowManager.isPopOutWindowActive {
                detachedPopOutPlaceholderView
            } else {
                activePrismWorkspaceView
            }
        }
    }

    private var activePrismWorkspaceView: some View {
        GeometryReader { rootGeo in
            let containerWidth = rootGeo.size.width
            let isSpaciousBar = containerWidth >= 760
            let isHalfPaneMode = !isInPopOutWindow && !isFullResearchModeExternal && (onToggleFullResearchMode != nil)
            let canToggleFloatingMode = containerWidth >= 760
            let defaultFloating = isHalfPaneMode || containerWidth < 800
            let isFloatingStudio = canToggleFloatingMode ? (studioFloatOverride ?? defaultFloating) : true

            let useVerticalTabs = settingsService.settings.prismVerticalTabsEnabled
            let canPinVerticalTabs = containerWidth >= 820
            let isFixedVerticalTabs = useVerticalTabs && canPinVerticalTabs && settingsService.settings.prismVerticalTabsPinned
            let isFloatingVerticalTabs = useVerticalTabs && !isFixedVerticalTabs

            VStack(spacing: 0) {
                topNavigationChrome(
                    containerWidth: containerWidth,
                    isSpaciousBar: isSpaciousBar,
                    useVerticalTabs: useVerticalTabs,
                    isFixedVerticalTabs: isFixedVerticalTabs,
                    isFloatingVerticalTabs: isFloatingVerticalTabs
                )

                if !useVerticalTabs {
                    tabStripBar
                }

                if engine.isLoading {
                    ProgressView(value: max(0.08, min(1.0, engine.estimatedProgress)))
                        .progressViewStyle(.linear)
                        .tint(ThemeColors.accentCyan)
                        .frame(height: 2)
                } else {
                    Rectangle()
                        .fill(Color.white.opacity(0.08))
                        .frame(height: 1)
                }

                // Main Split Canvas: [Fixed Vertical Tabs] + Live Web + [Docked Studio] with Floating Overlays
                ZStack {
                    HStack(spacing: 0) {
                        if isFixedVerticalTabs {
                            verticalTabsSidebar(isFloating: false, canPin: canPinVerticalTabs)
                                .frame(width: 226)
                                .frame(maxHeight: .infinity)
                                .transition(.move(edge: .leading).combined(with: .opacity))

                            Rectangle()
                                .fill(Color.white.opacity(0.10))
                                .frame(width: 1)
                        }

                        ZStack(alignment: .topTrailing) {
                            mainWebOrStartCanvas

                            if engine.isStandaloneImagePage && !isPhotoViewerTabActive {
                                Button {
                                    Task { @MainActor in
                                        let data = await engine.fetchStandaloneImageData()
                                        PrismWindowManager.shared.openImageEditorWindow(
                                            input: PrismEphemeralImageInput(
                                                title: engine.pageTitle.isEmpty ? "Image Preview" : engine.pageTitle,
                                                initialData: data,
                                                remoteUrl: engine.currentURLString
                                            )
                                        )
                                    }
                                } label: {
                                    Label("Inspect / Rotate / Crop", systemImage: "crop.rotate")
                                        .font(.system(size: 11.5, weight: .semibold))
                                        .foregroundColor(.white)
                                        .padding(.horizontal, 12)
                                        .padding(.vertical, 7)
                                        .background(ThemeColors.panelElevated.opacity(0.90), in: Capsule())
                                        .overlay(Capsule().strokeBorder(ThemeColors.accentCyan.opacity(0.55), lineWidth: 1))
                                }
                                .buttonStyle(.plain)
                                .padding(14)
                                .help("Zoom, Rotate, Crop or Save Copy (no Vault duplicate)")
                            }

                            if isPhotoViewerTabActive {
                                PrismPhotoViewerView(
                                    isStandaloneWindow: false,
                                    onPopOutWindow: {
                                        PrismWindowManager.shared.openPhotoViewerWindow()
                                    }
                                )
                                .frame(maxWidth: .infinity, maxHeight: .infinity)
                                .background(ThemeColors.panelCanvas)
                            }
                        }
                        .frame(maxWidth: .infinity, maxHeight: .infinity)
                        .onChange(of: prismStore.isPhotoViewerPinned) { _, pinned in
                            if !pinned && isPhotoViewerTabActive {
                                isPhotoViewerTabActive = false
                            }
                        }

                        if isSideStudioVisible && !isFloatingStudio {
                            Rectangle()
                                .fill(Color.white.opacity(0.10))
                                .frame(width: 1)

                            PrismSideStudioPane(
                                activeStudioTab: $activeStudioTab,
                                engine: engine,
                                onOpenUrlInPrism: { url, title in
                                    openUrlInCurrentTab(url, title: title)
                                },
                                onOpenPhotoViewer: {
                                    openPhotoViewerSmart()
                                },
                                onOpenHistory: {
                                    showHistorySheet = true
                                },
                                onOpenTrash: {
                                    showTrashSheet = true
                                },
                                onClosePane: {
                                    withAnimation(.spring(response: 0.3, dampingFraction: 0.82)) {
                                        isSideStudioVisible = false
                                    }
                                },
                                canToggleFloatingMode: canToggleFloatingMode,
                                isFloatingMode: false,
                                onToggleFloatingMode: {
                                    withAnimation(.spring(response: 0.3, dampingFraction: 0.82)) {
                                        studioFloatOverride = true
                                    }
                                }
                            )
                            .frame(width: max(310, min(420, containerWidth * 0.35)))
                            .transition(.move(edge: .trailing).combined(with: .opacity))
                        }
                    }

                    // Retractable Floating Left Vertical Tabs Overlay
                    if isFloatingVerticalTabs && isRetractableVerticalDrawerOpen {
                        HStack(spacing: 0) {
                            verticalTabsSidebar(isFloating: true, canPin: canPinVerticalTabs)
                                .frame(width: min(264, max(210, containerWidth - 40)))
                                .frame(maxHeight: .infinity)
                                .background(ThemeColors.panelSurface.opacity(0.97), in: RoundedRectangle(cornerRadius: 16, style: .continuous))
                                .clipShape(RoundedRectangle(cornerRadius: 16, style: .continuous))
                                .overlay(
                                    RoundedRectangle(cornerRadius: 16, style: .continuous)
                                        .strokeBorder(Color.white.opacity(0.16), lineWidth: 1)
                                )
                                .shadow(color: Color.black.opacity(0.55), radius: 22, x: 4, y: 6)
                                .padding(10)

                            Spacer(minLength: 0)
                        }
                        .frame(maxWidth: .infinity, maxHeight: .infinity)
                        .background(
                            Color.black.opacity(0.28)
                                .contentShape(Rectangle())
                                .onTapGesture {
                                    withAnimation(.spring(response: 0.28, dampingFraction: 0.84)) {
                                        isRetractableVerticalDrawerOpen = false
                                    }
                                }
                        )
                        .transition(.move(edge: .leading).combined(with: .opacity))
                    }

                    // Floating Right Studio Overlay
                    if isSideStudioVisible && isFloatingStudio {
                        HStack(spacing: 0) {
                            Spacer(minLength: 0)

                            PrismSideStudioPane(
                                activeStudioTab: $activeStudioTab,
                                engine: engine,
                                onOpenUrlInPrism: { url, title in
                                    openUrlInCurrentTab(url, title: title)
                                },
                                onOpenPhotoViewer: {
                                    openPhotoViewerSmart()
                                },
                                onOpenHistory: {
                                    showHistorySheet = true
                                },
                                onOpenTrash: {
                                    showTrashSheet = true
                                },
                                onClosePane: {
                                    withAnimation(.spring(response: 0.3, dampingFraction: 0.82)) {
                                        isSideStudioVisible = false
                                    }
                                },
                                canToggleFloatingMode: canToggleFloatingMode,
                                isFloatingMode: true,
                                onToggleFloatingMode: {
                                    withAnimation(.spring(response: 0.3, dampingFraction: 0.82)) {
                                        studioFloatOverride = false
                                    }
                                }
                            )
                            .frame(width: min(370, max(290, containerWidth - 24)))
                            .frame(maxHeight: .infinity)
                            .background(ThemeColors.panelSurface.opacity(0.96), in: RoundedRectangle(cornerRadius: 16, style: .continuous))
                            .clipShape(RoundedRectangle(cornerRadius: 16, style: .continuous))
                            .overlay(
                                RoundedRectangle(cornerRadius: 16, style: .continuous)
                                    .strokeBorder(Color.white.opacity(0.16), lineWidth: 1)
                            )
                            .shadow(color: Color.black.opacity(0.55), radius: 22, x: -4, y: 6)
                            .padding(10)
                        }
                        .frame(maxWidth: .infinity, maxHeight: .infinity)
                        .background(
                            Color.black.opacity(0.28)
                                .contentShape(Rectangle())
                                .onTapGesture {
                                    withAnimation(.spring(response: 0.28, dampingFraction: 0.84)) {
                                        isSideStudioVisible = false
                                    }
                                }
                        )
                        .transition(.move(edge: .trailing).combined(with: .opacity))
                    }
                }
                .frame(maxWidth: .infinity, maxHeight: .infinity)
            }
        }
        .overlay(alignment: .bottom) {
            if let toast = engine.toastMessage {
                Text(toast)
                    .font(.system(size: 12, weight: .semibold))
                    .foregroundColor(.white)
                    .padding(.horizontal, 14)
                    .padding(.vertical, 8)
                    .background(Color.black.opacity(0.82), in: Capsule())
                    .overlay(Capsule().strokeBorder(ThemeColors.accentCyan.opacity(0.45), lineWidth: 1))
                    .padding(.bottom, 22)
                    .transition(.move(edge: .bottom).combined(with: .opacity))
            }
        }
        .onAppear {
            prismStore.inspectClipboardForUrl()
            engine.syncWithActiveTab(prismStore.activeTab)
            omniboxText = prismStore.activeTab?.url ?? ""
            consumePendingNavigationIfNeeded()
            Task { @MainActor in
                await prismStore.syncWithSupabase()
            }
        }
        .onDisappear {
            engine.pauseBackgroundMedia()
        }
        .onChange(of: prismStore.activeTabId) { _, _ in
            engine.syncWithActiveTab(prismStore.activeTab)
            if !isOmniboxFocused {
                omniboxText = prismStore.activeTab?.url ?? ""
            }
        }
        .onChange(of: engine.currentURLString) { _, newUrl in
            if !isOmniboxFocused {
                omniboxText = newUrl
            }
        }
        .onChange(of: prismStore.pendingNavigationRequest) { _, _ in
            consumePendingNavigationIfNeeded()
        }
        .onChange(of: isFullResearchModeExternal) { _, _ in
            studioFloatOverride = nil
        }
        .onChange(of: settingsService.settings.prismTabSleepMinutes) { _, _ in
            engine.enforceTabSleepPolicy()
        }
        .sheet(isPresented: Binding(
            get: { engine.oauthPopupWebView != nil },
            set: { if !$0 { engine.oauthPopupWebView = nil } }
        )) {
            oauthPopupModalSheet
        }
        .sheet(isPresented: $showingAddPinSheet) {
            addPinnedSiteSheet
        }
        .sheet(isPresented: $showHistorySheet) {
            historySheet
        }
        .sheet(isPresented: $showTrashSheet) {
            PrismVaultTrashSheet(engine: engine)
        }
        .onChange(of: engine.pendingInspectImageRequest?.id) { _, _ in
            if let req = engine.pendingInspectImageRequest {
                engine.pendingInspectImageRequest = nil
                PrismWindowManager.shared.openImageEditorWindow(input: req)
            }
        }
        .background {
            Group {
                Button("") {
                    if let reopened = prismStore.reopenLastClosedTab() {
                        omniboxText = reopened.url
                        engine.showToast("Reopened \(reopened.title)")
                    }
                }
                .keyboardShortcut("t", modifiers: [.command, .shift])

                Button("") {
                    showHistorySheet = true
                }
                .keyboardShortcut("y", modifiers: [.command])

                Button("") {
                    isOmniboxFocused = true
                }
                .keyboardShortcut("l", modifiers: [.command])

                Button("") {
                    isPhotoViewerTabActive = false
                    prismStore.openNewTab()
                    omniboxText = ""
                    isOmniboxFocused = true
                }
                .keyboardShortcut("t", modifiers: [.command])

                Button("") {
                    isPhotoViewerTabActive = false
                    prismStore.openNewTab(isPrivate: true)
                    omniboxText = ""
                    isOmniboxFocused = true
                }
                .keyboardShortcut("n", modifiers: [.command, .shift])

                Button("") {
                    if prismStore.tabs.count > 1, let aid = prismStore.activeTabId {
                        prismStore.closeTab(aid)
                    } else if !engine.currentURLString.isEmpty {
                        prismStore.updateActiveTabMetadata(url: "", title: "Start Page", isReaderMode: false)
                        engine.syncWithActiveTab(prismStore.activeTab)
                        omniboxText = ""
                    }
                }
                .keyboardShortcut("w", modifiers: [.command])

                Button("") {
                    if engine.canGoBack || engine.isReaderModeActive {
                        engine.goBack()
                    }
                }
                .keyboardShortcut("[", modifiers: [.command])

                Button("") {
                    if engine.canGoBack || engine.isReaderModeActive {
                        engine.goBack()
                    }
                }
                .keyboardShortcut(.leftArrow, modifiers: [.command])

                Button("") {
                    if engine.canGoForward {
                        engine.goForward()
                    }
                }
                .keyboardShortcut("]", modifiers: [.command])

                Button("") {
                    if engine.canGoForward {
                        engine.goForward()
                    }
                }
                .keyboardShortcut(.rightArrow, modifiers: [.command])

                Button("") { engine.zoomIn() }
                    .keyboardShortcut("=", modifiers: [.command])

                Button("") { engine.zoomOut() }
                    .keyboardShortcut("-", modifiers: [.command])

                Button("") { engine.resetZoom() }
                    .keyboardShortcut("0", modifiers: [.command, .option])

                Button("") {
                    toggleSaveCurrentUrlInVault()
                }
                .keyboardShortcut("d", modifiers: [.command])

                Button("") {
                    prismStore.selectNextTab()
                }
                .keyboardShortcut(.tab, modifiers: [.control])

                Button("") {
                    prismStore.selectPreviousTab()
                }
                .keyboardShortcut(.tab, modifiers: [.control, .shift])
            }
            .frame(width: 0, height: 0)
            .opacity(0.001)
        }
    }

    // MARK: - Detached Pop-Out Memory Saver View

    private var detachedPopOutPlaceholderView: some View {
        VStack(spacing: 18) {
            Spacer()

            ZStack {
                Circle()
                    .fill(ThemeColors.accentCyan.opacity(0.12))
                    .frame(width: 84, height: 84)

                Image(systemName: "macwindow.on.rectangle")
                    .font(.system(size: 36, weight: .semibold))
                    .foregroundColor(ThemeColors.accentCyan)
            }

            VStack(spacing: 8) {
                Text("Prism is Active in Pop-Out Window")
                    .font(.system(size: 19, weight: .bold))
                    .foregroundColor(.white)

                Text("Your research canvas and live web session are currently detached into a separate floating window.\nBackground WebView is hibernated to save system memory and battery.")
                    .font(.system(size: 12.5))
                    .foregroundColor(ThemeColors.fgMutedDark)
                    .multilineTextAlignment(.center)
                    .frame(maxWidth: 480)
            }

            HStack(spacing: 12) {
                Button {
                    windowManager.focusPopOutWindow()
                } label: {
                    HStack(spacing: 6) {
                        Image(systemName: "macwindow")
                            .font(.system(size: 12.5, weight: .semibold))
                        Text("Bring Window to Front")
                            .font(.system(size: 12.5, weight: .semibold))
                    }
                    .foregroundColor(.black)
                    .padding(.horizontal, 16)
                    .padding(.vertical, 8)
                    .background(ThemeColors.accentCyan, in: Capsule())
                }
                .buttonStyle(.plain)

                Button {
                    windowManager.closePopOutWindow()
                } label: {
                    HStack(spacing: 6) {
                        Image(systemName: "arrow.down.right.and.arrow.up.left")
                            .font(.system(size: 12, weight: .semibold))
                        Text("Dock Back Here")
                            .font(.system(size: 12.5, weight: .semibold))
                    }
                    .foregroundColor(.white)
                    .padding(.horizontal, 16)
                    .padding(.vertical, 8)
                    .background(Color.white.opacity(0.10), in: Capsule())
                    .overlay(Capsule().strokeBorder(Color.white.opacity(0.16), lineWidth: 1))
                }
                .buttonStyle(.plain)
            }
            .padding(.top, 4)

            Spacer()
        }
        .frame(maxWidth: .infinity, maxHeight: .infinity)
        .background(ThemeColors.panelCanvas.opacity(0.92))
    }

    private func openPhotoViewerSmart() {
        if prismStore.isPhotoViewerPinned {
            isPhotoViewerTabActive = true
        } else {
            PrismWindowManager.shared.openPhotoViewerWindow()
        }
    }

    private func openUrlInCurrentTab(_ rawUrl: String, title: String? = nil) {
        guard let resolved = PrismSearchEngine.resolveOmniboxInput(rawUrl, engine: settingsService.settings.prismSearchEngine) else {
            return
        }
        let finalUrl = resolved.absoluteString
        isPhotoViewerTabActive = false
        let cleanTitle = title?.trimmingCharacters(in: .whitespacesAndNewlines)
        prismStore.updateActiveTabMetadata(url: finalUrl, title: (cleanTitle?.isEmpty == false) ? cleanTitle : nil)
        engine.syncWithActiveTab(prismStore.activeTab)
        engine.loadURLString(finalUrl)
        omniboxText = finalUrl
    }

    private func consumePendingNavigationIfNeeded() {
        guard let req = prismStore.pendingNavigationRequest else { return }
        prismStore.pendingNavigationRequest = nil
        engine.syncWithActiveTab(prismStore.activeTab)
        if engine.currentURLString != req.url {
            engine.loadURLString(req.url)
        }
        omniboxText = req.url
        if let autoAction = req.autoTriggerCoPilot {
            isSideStudioVisible = true
            activeStudioTab = .copilot
            Task { @MainActor in
                try? await Task.sleep(nanoseconds: 1_500_000_000)
                let ctx = await engine.extractPageContext()
                _ = await PrismCoPilotService.shared.runAction(
                    autoAction,
                    pageTitle: ctx.title,
                    pageUrl: req.url,
                    bodyText: ctx.bodyText,
                    apiKey: settingsService.settings.geminiApiKey
                )
            }
        }
    }

    // MARK: - Top Navigation Chrome & Smart Omnibox

    private func topNavigationChrome(
        containerWidth: CGFloat,
        isSpaciousBar: Bool,
        useVerticalTabs: Bool,
        isFixedVerticalTabs: Bool,
        isFloatingVerticalTabs: Bool
    ) -> some View {
        let skin = settingsService.settings.uiSkin
        let isLcars = skin.isLcars
        let p = LCARSPalette.forSkin(skin)
        return VStack(spacing: isLcars ? 4 : 0) {
        HStack(spacing: 6) {
            if isInPopOutWindow {
                Spacer().frame(width: 76) // Clearance for macOS traffic lights in pop-out window
            } else {
                Button {
                    if isLcars { LCARSSoundEngine.shared.play(.back) }
                    onNavigateBack()
                } label: {
                    if isLcars {
                        HStack(spacing: 3) {
                            Image(systemName: "chevron.left").font(.system(size: 10.5, weight: .black))
                            Text("BACK").font(.lcars(size: 11, weight: .bold))
                        }
                        .foregroundColor(p.textOnPill)
                        .padding(.horizontal, 10)
                        .frame(height: 30)
                        .background(UnevenRoundedRectangle(topLeadingRadius: 15, bottomLeadingRadius: 15, bottomTrailingRadius: 3, topTrailingRadius: 3, style: .continuous).fill(p.primary))
                    } else {
                        Image(systemName: "chevron.left")
                            .font(.system(size: 13, weight: .bold))
                            .foregroundColor(.white)
                            .frame(width: 30, height: 30)
                            .background(Circle().fill(Color.white.opacity(0.08)))
                            .overlay(Circle().strokeBorder(Color.white.opacity(0.12), lineWidth: 1))
                    }
                }
                .buttonStyle(.plain)
                .help("Back to Workspace")
            }

            // Vertical Tabs Sidebar Toggle / Retractable Drawer Trigger
            Button {
                withAnimation(.spring(response: 0.28, dampingFraction: 0.84)) {
                    if !useVerticalTabs {
                        settingsService.update { $0.prismVerticalTabsEnabled = true }
                        isRetractableVerticalDrawerOpen = true
                    } else if isFloatingVerticalTabs {
                        isRetractableVerticalDrawerOpen.toggle()
                    } else {
                        settingsService.update { $0.prismVerticalTabsPinned = false }
                        isRetractableVerticalDrawerOpen = false
                    }
                }
            } label: {
                HStack(spacing: 4) {
                    Image(systemName: "sidebar.left")
                        .font(.system(size: 12, weight: .semibold))
                    if isFloatingVerticalTabs && !isRetractableVerticalDrawerOpen {
                        Text("\(prismStore.tabs.count)")
                            .font(.system(size: 10, weight: .bold, design: .rounded))
                            .lineLimit(1)
                    }
                }
                .fixedSize(horizontal: true, vertical: false)
                .foregroundColor(useVerticalTabs ? ThemeColors.accentCyan : .white.opacity(0.85))
                .padding(.horizontal, (isFloatingVerticalTabs && !isRetractableVerticalDrawerOpen) ? 8 : 0)
                .frame(minWidth: 28, minHeight: 28)
                .frame(height: 28)
                .background(
                    (useVerticalTabs ? ThemeColors.accentCyan.opacity(0.16) : Color.white.opacity(0.07)),
                    in: Capsule()
                )
            }
            .buttonStyle(.plain)
            .help(
                !useVerticalTabs
                ? "Switch to Vertical Tabs Sidebar"
                : (isFloatingVerticalTabs ? "Toggle Vertical Tabs Drawer (\(prismStore.tabs.count) tabs)" : "Retract Fixed Vertical Tabs Sidebar")
            )

            // Back / (Optional Forward) / Reload Controls
            HStack(spacing: 4) {
                chromeIconButton(icon: "arrow.left", enabled: engine.canGoBack || engine.isReaderModeActive, help: "Back") {
                    engine.goBack()
                }
                if isSpaciousBar {
                    chromeIconButton(icon: "arrow.right", enabled: engine.canGoForward, help: "Forward") {
                        engine.goForward()
                    }
                }
                chromeIconButton(
                    icon: engine.isLoading ? "xmark" : "arrow.clockwise",
                    enabled: !(prismStore.activeTab?.isStartPage ?? true),
                    help: engine.isLoading ? "Stop" : "Reload"
                ) {
                    engine.reloadOrStop()
                }
            }

            // Smart Omnibox
            smartOmniboxBar
                .frame(minWidth: 110, maxWidth: .infinity)
                .layoutPriority(1)

            // Action Controls
            HStack(spacing: 5) {
                if abs(engine.pageZoom - 1.0) > 0.02 {
                    Button {
                        engine.resetZoom()
                    } label: {
                        Text("\(Int(round(engine.pageZoom * 100)))%")
                            .font(.system(size: 10.5, weight: .bold))
                            .foregroundColor(ThemeColors.accentCyan)
                            .padding(.horizontal, 7)
                            .padding(.vertical, 4)
                            .background(ThemeColors.accentCyan.opacity(0.14), in: Capsule())
                    }
                    .buttonStyle(.plain)
                    .help("Reset Page Zoom (100%)")
                }

                if isSpaciousBar && !engine.currentURLString.isEmpty {
                    let isSavedInVault = prismStore.activeClip(matchingUrl: engine.currentURLString) != nil
                    // Save / Remove Link Toggle in Vault
                    chromeIconButton(
                        icon: isSavedInVault ? "bookmark.fill" : "bookmark",
                        tint: isSavedInVault ? ThemeColors.accentCyan : .white.opacity(0.85),
                        help: isSavedInVault ? "Remove Link from Prism Vault (⌘D)" : "Save Link to Prism Vault (⌘D)"
                    ) {
                        toggleSaveCurrentUrlInVault()
                    }

                    // 1-Tap Reader Mode
                    chromeIconButton(
                        icon: engine.isReaderModeActive ? "doc.richtext.fill" : "doc.text.magnifyingglass",
                        tint: engine.isReaderModeActive ? ThemeColors.accentCyan : .white.opacity(0.85),
                        help: "Toggle Distraction-Free Reader Mode"
                    ) {
                        engine.toggleReaderMode()
                    }

                    // Viewport Region Crop
                    chromeIconButton(
                        icon: "crop",
                        tint: isRegionCropMode ? Color(hex: "#10B981") : .white.opacity(0.85),
                        help: "Drag to Capture Visual Region / Chart"
                    ) {
                        withAnimation(.easeInOut(duration: 0.2)) {
                            isRegionCropMode.toggle()
                            cropDragStart = nil
                            cropDragCurrent = nil
                        }
                    }
                }

                // Full Research Split Toggle (expands Prism across full window when inside Dual-Pane)
                if let onToggleFullResearchMode = onToggleFullResearchMode {
                    chromeIconButton(
                        icon: isFullResearchModeExternal ? "arrow.down.right.and.arrow.up.left" : "rectangle.split.2x1.fill",
                        tint: isFullResearchModeExternal ? ThemeColors.accentCyan : .white.opacity(0.85),
                        help: isFullResearchModeExternal ? "Restore Master Cockpit" : "Full Research Split (65% Web + 35% Studio)"
                    ) {
                        onToggleFullResearchMode()
                        if !isFullResearchModeExternal {
                            isSideStudioVisible = true
                        }
                    }
                }

                // Assisted Co-Pilot & Vault Studio Toggle (safeguarded against multi-line expansion)
                Button {
                    withAnimation(.spring(response: 0.3, dampingFraction: 0.82)) {
                        isSideStudioVisible.toggle()
                    }
                } label: {
                    if isSpaciousBar {
                        ViewThatFits(in: .horizontal) {
                            HStack(spacing: 5) {
                                Image(systemName: "sparkles")
                                    .font(.system(size: 11.5, weight: .bold))
                                Text("Studio")
                                    .font(.system(size: 11.5, weight: .semibold))
                                    .lineLimit(1)
                                if !prismStore.clips.isEmpty {
                                    Text("\(prismStore.clips.count)")
                                        .font(.system(size: 9.5, weight: .bold, design: .rounded))
                                        .lineLimit(1)
                                        .padding(.horizontal, 5)
                                        .padding(.vertical, 1)
                                        .background(Color.white.opacity(0.18), in: Capsule())
                                }
                            }
                            .fixedSize(horizontal: true, vertical: false)

                            HStack(spacing: 4) {
                                Image(systemName: "sparkles")
                                    .font(.system(size: 11.5, weight: .bold))
                                if !prismStore.clips.isEmpty {
                                    Text("\(prismStore.clips.count)")
                                        .font(.system(size: 9.5, weight: .bold, design: .rounded))
                                        .lineLimit(1)
                                        .padding(.horizontal, 5)
                                        .padding(.vertical, 1)
                                        .background(Color.white.opacity(0.18), in: Capsule())
                                }
                            }
                            .fixedSize(horizontal: true, vertical: false)
                        }
                        .foregroundColor(isSideStudioVisible ? .black : .white)
                        .padding(.horizontal, 10)
                        .frame(height: 28)
                        .background(isSideStudioVisible ? ThemeColors.accentCyan : Color.white.opacity(0.10), in: Capsule())
                    } else {
                        HStack(spacing: 4) {
                            Image(systemName: "sparkles")
                                .font(.system(size: 11.5, weight: .bold))
                            if !prismStore.clips.isEmpty {
                                Text("\(prismStore.clips.count)")
                                    .font(.system(size: 9.5, weight: .bold, design: .rounded))
                                    .lineLimit(1)
                                    .padding(.horizontal, 4)
                                    .padding(.vertical, 1)
                                    .background(Color.white.opacity(0.18), in: Capsule())
                            }
                        }
                        .fixedSize(horizontal: true, vertical: false)
                        .foregroundColor(isSideStudioVisible ? .black : .white)
                        .padding(.horizontal, 9)
                        .frame(height: 28)
                        .background(isSideStudioVisible ? ThemeColors.accentCyan : Color.white.opacity(0.10), in: Capsule())
                    }
                }
                .buttonStyle(.plain)
                .help("Toggle Co-Pilot & Vault Studio")

                if !isInPopOutWindow {
                    chromeIconButton(
                        icon: "macwindow.badge.plus",
                        help: "Pop Out Prism Window"
                    ) {
                        PrismWindowManager.shared.openPopOutWindow()
                    }
                }

                if isSpaciousBar && !engine.currentURLString.isEmpty {
                    chromeIconButton(
                        icon: "arrow.up.forward.app",
                        help: "Open in Default System Browser"
                    ) {
                        engine.openInSystemBrowser()
                    }
                }

                Menu {
                    Button {
                        prismStore.openNewTab()
                        omniboxText = ""
                        isOmniboxFocused = true
                    } label: {
                        Label("New Tab", systemImage: "plus")
                    }

                    Button {
                        prismStore.openNewTab(isPrivate: true)
                        omniboxText = ""
                        isOmniboxFocused = true
                    } label: {
                        Label("New Private Tab", systemImage: "eyeglasses")
                    }

                    Divider()

                    Button {
                        showHistorySheet = true
                    } label: {
                        Label("History", systemImage: "clock.arrow.circlepath")
                    }

                    Button {
                        showTrashSheet = true
                    } label: {
                        Label("Vault Trash", systemImage: "trash")
                    }

                    if let lastClosed = prismStore.recentlyClosedTabs.first {
                        Button {
                            _ = prismStore.reopenLastClosedTab()
                            engine.showToast("Reopened \(lastClosed.title)")
                        } label: {
                            Label("Reopen Closed Tab (\(lastClosed.domain.isEmpty ? lastClosed.title : lastClosed.domain))", systemImage: "arrow.uturn.backward.circle")
                        }
                    }

                    Divider()

                    Button {
                        openPhotoViewerSmart()
                    } label: {
                        Label("Photo Viewer", systemImage: "photo.on.rectangle.angled")
                    }

                    Toggle(isOn: Binding(
                        get: { prismStore.isPhotoViewerPinned },
                        set: { val in
                            prismStore.setPhotoViewerPinned(val)
                            if !val { isPhotoViewerTabActive = false }
                        }
                    )) {
                        Label("Pin Photos Tab", systemImage: "pin")
                    }

                    Divider()

                    Toggle(isOn: Binding(
                        get: { prismStore.isLocalOnlyMode },
                        set: { prismStore.setLocalOnlyMode($0) }
                    )) {
                        Label("Local-Only Mode (No Cloud Sync)", systemImage: prismStore.isLocalOnlyMode ? "lock.shield.fill" : "lock.shield")
                    }

                    Divider()

                    Button {
                        withAnimation(.spring(response: 0.28, dampingFraction: 0.84)) {
                            let next = !settingsService.settings.prismVerticalTabsEnabled
                            settingsService.update { $0.prismVerticalTabsEnabled = next }
                            if next {
                                isRetractableVerticalDrawerOpen = true
                            }
                        }
                    } label: {
                        Label(
                            useVerticalTabs ? "Use Horizontal Tab Bar" : "Use Vertical Tabs Sidebar",
                            systemImage: useVerticalTabs ? "rectangle.topthird.inset.filled" : "sidebar.left"
                        )
                    }

                    if useVerticalTabs && containerWidth >= 820 {
                        Button {
                            withAnimation(.spring(response: 0.28, dampingFraction: 0.84)) {
                                let nextPinned = !settingsService.settings.prismVerticalTabsPinned
                                settingsService.update { $0.prismVerticalTabsPinned = nextPinned }
                                isRetractableVerticalDrawerOpen = !nextPinned
                            }
                        } label: {
                            Label(
                                settingsService.settings.prismVerticalTabsPinned ? "Float / Retract Sidebar" : "Pin Left Sidebar Fixed",
                                systemImage: settingsService.settings.prismVerticalTabsPinned ? "pin.slash" : "pin"
                            )
                        }
                    }

                    Menu("Auto-Sleep Inactive Tabs (\(PrismTabState.shortSleepLabel(for: settingsService.settings.prismTabSleepMinutes)))") {
                        ForEach(PrismTabState.supportedSleepMinutes, id: \.self) { mins in
                            Button {
                                settingsService.update { $0.prismTabSleepMinutes = mins }
                                engine.enforceTabSleepPolicy()
                            } label: {
                                HStack {
                                    Text(PrismTabState.sleepTimeoutLabel(for: mins))
                                    if settingsService.settings.prismTabSleepMinutes == mins {
                                        Image(systemName: "checkmark")
                                    }
                                }
                            }
                        }
                    }

                    Button {
                        engine.sleepAllInactiveTabs()
                    } label: {
                        Label("Sleep Inactive Tabs Now (\(max(0, engine.liveWebViewCount - 1)) live)", systemImage: "moon.zzz")
                    }
                    .disabled(engine.liveWebViewCount <= 1)

                    if !isSpaciousBar {
                        Divider()

                        if engine.canGoForward {
                            Button {
                                engine.goForward()
                            } label: {
                                Label("Forward", systemImage: "arrow.right")
                            }
                        }

                        if !engine.currentURLString.isEmpty {
                            let isSavedInVault = prismStore.activeClip(matchingUrl: engine.currentURLString) != nil
                            Button {
                                toggleSaveCurrentUrlInVault()
                            } label: {
                                Label(isSavedInVault ? "Remove Link from Prism Vault" : "Save Link to Prism Vault", systemImage: isSavedInVault ? "bookmark.slash" : "bookmark.fill")
                            }

                            Button {
                                engine.toggleReaderMode()
                            } label: {
                                Label(engine.isReaderModeActive ? "Exit Reader Mode" : "Reader Mode", systemImage: "doc.text.magnifyingglass")
                            }

                            Button {
                                withAnimation(.easeInOut(duration: 0.2)) {
                                    isRegionCropMode.toggle()
                                    cropDragStart = nil
                                    cropDragCurrent = nil
                                }
                            } label: {
                                Label("Capture Visual Region", systemImage: "crop")
                            }

                            let pinned = prismStore.isPinned(url: engine.currentURLString)
                            Button {
                                prismStore.togglePinSite(title: engine.pageTitle, url: engine.currentURLString)
                                engine.showToast(pinned ? "Removed from Speed Dial" : "Pinned to Speed Dial")
                            } label: {
                                Label(pinned ? "Unpin from Speed Dial" : "Pin to Speed Dial", systemImage: pinned ? "pin.slash" : "pin")
                            }

                            if let rssUrl = engine.detectedRssUrl {
                                let subscribed = prismStore.isFeedSubscribedInNews(feedUrl: rssUrl)
                                Button {
                                    if !subscribed {
                                        prismStore.subscribeFeedInNews(
                                            feedUrl: rssUrl,
                                            title: engine.detectedRssTitle ?? engine.pageTitle,
                                            siteUrl: engine.currentURLString
                                        )
                                        engine.showToast("Subscribed in News Hub!")
                                    }
                                } label: {
                                    Label(subscribed ? "Subscribed in News Hub" : "Subscribe RSS in News Hub", systemImage: subscribed ? "checkmark.circle.fill" : "dot.radiowaves.up.forward")
                                }
                                .disabled(subscribed)
                            }

                            Divider()

                            Button {
                                engine.openInSystemBrowser()
                            } label: {
                                Label("Open in Default System Browser", systemImage: "arrow.up.forward.app")
                            }
                        }

                        Divider()

                        Toggle(isOn: Binding(
                            get: { settingsService.settings.prismOpenNewTabsInBackground },
                            set: { val in settingsService.update { $0.prismOpenNewTabsInBackground = val } }
                        )) {
                            Label("Open New Tabs in Background", systemImage: "rectangle.stack")
                        }

                        Menu("Page Zoom (\(Int(round(engine.pageZoom * 100)))%)") {
                            Button { engine.zoomIn() } label: { Label("Zoom In (⌘+)", systemImage: "plus.magnifyingglass") }
                            Button { engine.zoomOut() } label: { Label("Zoom Out (⌘-)", systemImage: "minus.magnifyingglass") }
                            Button { engine.resetZoom() } label: { Label("Actual Size 100% (⌘⌥0)", systemImage: "1.magnifyingglass") }
                        }

                        Menu("Search Engine (\(settingsService.settings.prismSearchEngine.displayName))") {
                            ForEach(PrismSearchEngine.allCases, id: \.self) { se in
                                Button {
                                    settingsService.update { $0.prismSearchEngine = se }
                                } label: {
                                    HStack {
                                        Text(se.displayName)
                                        if settingsService.settings.prismSearchEngine == se {
                                            Image(systemName: "checkmark")
                                        }
                                    }
                                }
                            }
                        }
                    }
                } label: {
                    Image(systemName: "ellipsis")
                        .font(.system(size: 12.5, weight: .bold))
                        .foregroundColor(.white.opacity(0.88))
                        .frame(width: 28, height: 28)
                        .background(Color.white.opacity(0.08), in: Circle())
                }
                .menuStyle(.borderlessButton)
                .menuIndicator(.hidden)
                .fixedSize()
                .help("Tabs, Sleep & Page Tools")
            }
        }
        if isLcars {
            LCARSSegmentedRule(palette: p, height: 3, label: "HOLO-VIEWER // PRISM", rightEndCap: true)
        }
        }
        .padding(.top, isInPopOutWindow ? 6 : 8)
        .padding(.bottom, isInPopOutWindow ? 6 : 8)
        .padding(.horizontal, 12)
        .clipped()
    }

    private var smartOmniboxBar: some View {
        let isPrivate = prismStore.activeTab?.isPrivate == true
        return HStack(spacing: 6) {
            // Search Engine Picker
            Menu {
                ForEach(PrismSearchEngine.allCases, id: \.self) { se in
                    Button {
                        settingsService.update { $0.prismSearchEngine = se }
                    } label: {
                        HStack {
                            Text(se.displayName)
                            if settingsService.settings.prismSearchEngine == se {
                                Image(systemName: "checkmark")
                            }
                        }
                    }
                }
            } label: {
                Image(systemName: settingsService.settings.prismSearchEngine.iconName)
                    .font(.system(size: 12, weight: .semibold))
                    .foregroundColor(ThemeColors.accentCyan)
                    .frame(width: 22, height: 22)
            }
            .menuStyle(.borderlessButton)
            .menuIndicator(.hidden)
            .frame(width: 22, height: 22)
            .fixedSize()
            .help("Search Engine: \(settingsService.settings.prismSearchEngine.displayName)")

            // Prism Shield Toggle Badge
            Button {
                engine.toggleShieldForCurrentDomain()
            } label: {
                Image(systemName: engine.isShieldActiveForCurrentDomain ? "shield.lefthalf.filled.badge.checkmark" : "shield.slash")
                    .font(.system(size: 12, weight: .semibold))
                    .foregroundColor(engine.isShieldActiveForCurrentDomain ? Color(hex: "#10B981") : ThemeColors.fgMutedDark)
                    .frame(width: 22, height: 22)
            }
            .buttonStyle(.plain)
            .fixedSize()
            .help(engine.isShieldActiveForCurrentDomain ? "Prism Ad/Tracker Shield Active (Click to pause for site)" : "Prism Shield Paused for Site")

            if isPrivate {
                Image(systemName: "eyeglasses")
                    .font(.system(size: 11.5, weight: .bold))
                    .foregroundColor(Color(hex: "#A855F7"))
                    .frame(width: 20, height: 20)
                    .background(Color(hex: "#A855F7").opacity(0.18), in: Circle())
                    .fixedSize()
                    .help("Private Tab — Ephemeral Session (Zero Cache/History)")
            }

            TextField("Search or enter URL...", text: $omniboxText)
                .textFieldStyle(.plain)
                .font(.system(size: 12.5))
                .foregroundColor(.white)
                .lineLimit(1)
                .frame(minWidth: 40, maxWidth: .infinity)
                .focused($isOmniboxFocused)
                .onSubmit {
                    isOmniboxFocused = false
                    engine.loadOmniboxInput(omniboxText)
                }
                .popover(
                    isPresented: Binding(
                        get: {
                            isOmniboxFocused && !prismStore.omniboxSuggestions(for: omniboxText).isEmpty
                        },
                        set: { presented in
                            if !presented { isOmniboxFocused = false }
                        }
                    ),
                    attachmentAnchor: .rect(.bounds),
                    arrowEdge: .bottom
                ) {
                    omniboxAutocompletePopover
                }

            // Compact Icon-Only Auto-Sniffed RSS / News Hub Badge
            if let rssUrl = engine.detectedRssUrl {
                let subscribed = prismStore.isFeedSubscribedInNews(feedUrl: rssUrl)
                Button {
                    if !subscribed {
                        prismStore.subscribeFeedInNews(
                            feedUrl: rssUrl,
                            title: engine.detectedRssTitle ?? engine.pageTitle,
                            siteUrl: engine.currentURLString
                        )
                        engine.showToast("Subscribed in News Hub!")
                    }
                } label: {
                    Image(systemName: subscribed ? "checkmark.circle.fill" : "dot.radiowaves.up.forward")
                        .font(.system(size: 11, weight: .bold))
                        .foregroundColor(subscribed ? Color(hex: "#10B981").opacity(0.85) : Color(hex: "#10B981"))
                        .frame(width: 22, height: 22)
                        .background(Color(hex: "#10B981").opacity(subscribed ? 0.10 : 0.20), in: Circle())
                }
                .buttonStyle(.plain)
                .fixedSize()
                .help(subscribed ? "RSS Feed Subscribed in News Hub" : "Subscribe to Site's RSS Feed in News Hub")
            }

            // Pin to Speed Dial
            if !engine.currentURLString.isEmpty {
                let pinned = prismStore.isPinned(url: engine.currentURLString)
                Button {
                    prismStore.togglePinSite(title: engine.pageTitle, url: engine.currentURLString)
                    engine.showToast(pinned ? "Removed from Speed Dial" : "Pinned to Speed Dial")
                } label: {
                    Image(systemName: pinned ? "pin.fill" : "pin")
                        .font(.system(size: 11.5, weight: .semibold))
                        .foregroundColor(pinned ? Color(hex: "#FFD166") : .white.opacity(0.55))
                        .frame(width: 22, height: 22)
                }
                .buttonStyle(.plain)
                .fixedSize()
                .help(pinned ? "Unpin Site" : "Pin Site to Speed Dial")
            }
        }
        .padding(.horizontal, 10)
        .frame(height: 34)
        .background(Color.white.opacity(0.08), in: Capsule())
        .overlay(
            Capsule().strokeBorder(
                isOmniboxFocused
                ? ThemeColors.accentCyan.opacity(0.65)
                : (isPrivate ? Color(hex: "#A855F7").opacity(0.50) : Color.white.opacity(0.14)),
                lineWidth: 1
            )
        )
    }

    private func chromeIconButton(
        icon: String,
        enabled: Bool = true,
        tint: Color = .white.opacity(0.85),
        help: String,
        action: @escaping () -> Void
    ) -> some View {
        Button(action: action) {
            Image(systemName: icon)
                .font(.system(size: 12, weight: .semibold))
                .foregroundColor(enabled ? tint : .white.opacity(0.25))
                .frame(width: 28, height: 28)
                .background(Color.white.opacity(0.07), in: Circle())
        }
        .buttonStyle(.plain)
        .disabled(!enabled)
        .help(help)
    }

    // MARK: - Horizontal Tab Strip (with Mouse Nav + Sleep Badges) & Vertical Tabs Sidebar

    private var activeTabIndex: Int? {
        guard let activeId = prismStore.activeTabId else { return nil }
        return prismStore.tabs.firstIndex(where: { $0.id == activeId })
    }

    private var tabStripBar: some View {
        ScrollViewReader { proxy in
            HStack(spacing: 6) {
                if prismStore.tabs.count > 1 {
                    let canPrev = (activeTabIndex ?? 0) > 0
                    Button {
                        prismStore.selectPreviousTab()
                    } label: {
                        Image(systemName: "chevron.left")
                            .font(.system(size: 10.5, weight: .bold))
                            .foregroundColor(canPrev ? .white.opacity(0.85) : .white.opacity(0.24))
                            .frame(width: 22, height: 24)
                            .background(Color.white.opacity(0.07), in: Circle())
                    }
                    .buttonStyle(.plain)
                    .disabled(!canPrev)
                    .help("Previous Tab")
                }

                ScrollView(.horizontal, showsIndicators: false) {
                    HStack(spacing: 6) {
                        // Pinnable Non-Closable Photo Viewer Tab (0 MB WebView RAM)
                        if prismStore.isPhotoViewerPinned {
                            Button {
                                isPhotoViewerTabActive = true
                            } label: {
                                HStack(spacing: 5) {
                                    Image(systemName: "photo.on.rectangle.angled")
                                        .font(.system(size: 10.5, weight: .semibold))
                                        .foregroundColor(isPhotoViewerTabActive ? .black : ThemeColors.accentCyan)
                                    Text("Photos")
                                        .font(.system(size: 11.5, weight: .semibold))
                                        .foregroundColor(isPhotoViewerTabActive ? .black : .white.opacity(0.88))
                                        .lineLimit(1)
                                }
                                .padding(.horizontal, 10)
                                .padding(.vertical, 5)
                                .fixedSize(horizontal: true, vertical: false)
                                .background(
                                    isPhotoViewerTabActive ? ThemeColors.accentCyan : Color.white.opacity(0.08),
                                    in: Capsule()
                                )
                                .overlay(
                                    Capsule().strokeBorder(
                                        isPhotoViewerTabActive ? ThemeColors.accentCyan : ThemeColors.accentCyan.opacity(0.30),
                                        lineWidth: 1
                                    )
                                )
                            }
                            .buttonStyle(.plain)
                            .help("Pinned Photo Viewer (Vault & Local Folders)")
                            .contextMenu {
                                Button {
                                    PrismWindowManager.shared.openPhotoViewerWindow()
                                } label: {
                                    Label("Open Photo Viewer in Separate Window", systemImage: "macwindow.badge.plus")
                                }
                                Divider()
                                Button {
                                    prismStore.setPhotoViewerPinned(false)
                                    isPhotoViewerTabActive = false
                                } label: {
                                    Label("Unpin Photos Tab", systemImage: "pin.slash")
                                }
                            }
                        }

                        ForEach(prismStore.tabs) { tab in
                            let isActive = (!isPhotoViewerTabActive && prismStore.activeTabId == tab.id)
                            let matchingClip = prismStore.activeClip(matchingUrl: tab.url)
                            HStack(spacing: 6) {
                                Button {
                                    isPhotoViewerTabActive = false
                                    prismStore.selectTab(tab.id)
                                    if matchingClip != nil {
                                        prismStore.focusVaultClipIfPresent(forUrl: tab.url)
                                        if isSideStudioVisible { activeStudioTab = .vault }
                                    }
                                } label: {
                                    HStack(spacing: 5) {
                                        Image(systemName: tab.isPrivate ? "eyeglasses" : (tab.isStartPage ? "sparkles" : "globe"))
                                            .font(.system(size: 10.5, weight: .semibold))
                                            .foregroundColor(tab.isPrivate ? Color(hex: "#A855F7") : (isActive ? ThemeColors.accentCyan : ThemeColors.fgMutedDark))

                                        Text(tab.title.isEmpty ? "Tab" : tab.title)
                                            .font(.system(size: 11.5, weight: isActive ? .semibold : .medium))
                                            .foregroundColor(isActive ? .white : (tab.isHibernated ? .white.opacity(0.52) : .white.opacity(0.75)))
                                            .lineLimit(1)
                                            .frame(maxWidth: 140, alignment: .leading)

                                        if matchingClip != nil {
                                            Image(systemName: "bookmark.fill")
                                                .font(.system(size: 9, weight: .bold))
                                                .foregroundColor(ThemeColors.accentCyan)
                                                .help("Saved in Prism Vault — click to locate")
                                        }

                                        if tab.isHibernated && !tab.isStartPage {
                                            Image(systemName: "moon.zzz")
                                                .font(.system(size: 9.5, weight: .semibold))
                                                .foregroundColor(.white.opacity(0.45))
                                                .help("Sleeping in background (0% RAM) — click to wake")
                                        }
                                    }
                                }
                                .buttonStyle(.plain)

                                if prismStore.tabs.count > 1 {
                                    Button {
                                        prismStore.closeTab(tab.id)
                                    } label: {
                                        Image(systemName: "xmark")
                                            .font(.system(size: 9, weight: .bold))
                                            .foregroundColor(.white.opacity(0.5))
                                    }
                                    .buttonStyle(.plain)
                                }
                            }
                            .id(tab.id)
                            .padding(.horizontal, 10)
                            .padding(.vertical, 5)
                            .fixedSize(horizontal: true, vertical: false)
                            .background(
                                isActive
                                ? ThemeColors.accentBlue.opacity(0.24)
                                : Color.white.opacity(0.05),
                                in: Capsule()
                            )
                            .overlay(
                                Capsule().strokeBorder(
                                    isActive ? ThemeColors.accentCyan.opacity(0.45) : Color.white.opacity(0.08),
                                    lineWidth: 1
                                )
                            )
                            .onDrag {
                                draggingTabId = tab.id
                                return NSItemProvider(object: tab.id.uuidString as NSString)
                            }
                            .onDrop(of: [UTType.text], delegate: PrismTabDropDelegate(
                                targetTabId: tab.id,
                                draggingTabId: $draggingTabId,
                                onReorder: { fromId, toId in
                                    withAnimation(.easeInOut(duration: 0.16)) {
                                        prismStore.moveTab(id: fromId, beforeTargetId: toId)
                                    }
                                }
                            ))
                            .contextMenu {
                                tabContextMenuItems(for: tab, isActive: isActive)
                            }
                        }
                    }
                    .padding(.vertical, 2)
                }
                .onAppear {
                    if let activeId = prismStore.activeTabId {
                        proxy.scrollTo(activeId, anchor: .center)
                    }
                }
                .onChange(of: prismStore.activeTabId) { _, newId in
                    if let newId = newId {
                        withAnimation(.easeInOut(duration: 0.2)) {
                            proxy.scrollTo(newId, anchor: .center)
                        }
                    }
                }

                if prismStore.tabs.count > 1 {
                    let canNext = ((activeTabIndex ?? 0) + 1) < prismStore.tabs.count
                    Button {
                        prismStore.selectNextTab()
                    } label: {
                        Image(systemName: "chevron.right")
                            .font(.system(size: 10.5, weight: .bold))
                            .foregroundColor(canNext ? .white.opacity(0.85) : .white.opacity(0.24))
                            .frame(width: 22, height: 24)
                            .background(Color.white.opacity(0.07), in: Circle())
                    }
                    .buttonStyle(.plain)
                    .disabled(!canNext)
                    .help("Next Tab")
                }

                Button {
                    isPhotoViewerTabActive = false
                    prismStore.openNewTab()
                    omniboxText = ""
                    isOmniboxFocused = true
                } label: {
                    Image(systemName: "plus")
                        .font(.system(size: 11, weight: .bold))
                        .foregroundColor(.white.opacity(0.85))
                        .frame(width: 24, height: 24)
                        .background(Color.white.opacity(0.08), in: Circle())
                }
                .buttonStyle(.plain)
                .help("New Tab")

                Button {
                    isPhotoViewerTabActive = false
                    prismStore.openNewTab(isPrivate: true)
                    omniboxText = ""
                    isOmniboxFocused = true
                } label: {
                    Image(systemName: "eyeglasses")
                        .font(.system(size: 11, weight: .bold))
                        .foregroundColor(Color(hex: "#A855F7"))
                        .frame(width: 24, height: 24)
                        .background(Color(hex: "#A855F7").opacity(0.15), in: Circle())
                }
                .buttonStyle(.plain)
                .help("New Ephemeral Private Tab (Zero Cache/History)")
            }
            .padding(.horizontal, 12)
            .padding(.bottom, 6)
        }
    }

    @ViewBuilder
    private func tabContextMenuItems(for tab: PrismTabState, isActive: Bool) -> some View {
        Button {
            prismStore.duplicateTab(tab.id)
        } label: {
            Label("Duplicate Tab", systemImage: "plus.square.on.square")
        }

        Button {
            prismStore.openNewTab()
            omniboxText = ""
            isOmniboxFocused = true
        } label: {
            Label("New Tab", systemImage: "plus")
        }

        Button {
            prismStore.openNewTab(isPrivate: true)
            omniboxText = ""
            isOmniboxFocused = true
        } label: {
            Label("New Private Tab", systemImage: "eyeglasses")
        }

        if !isActive && !tab.isHibernated && !tab.isStartPage {
            Button {
                engine.sleepTab(tab.id)
                engine.showToast("Tab put to sleep")
            } label: {
                Label("Put Tab to Sleep", systemImage: "moon.zzz")
            }
        }

        if let idx = prismStore.tabs.firstIndex(where: { $0.id == tab.id }), prismStore.tabs.count > 1 {
            Divider()
            if idx > 0 {
                Button {
                    withAnimation(.easeInOut(duration: 0.16)) { prismStore.moveTab(id: tab.id, offset: -1) }
                } label: {
                    Label("Move Tab Earlier", systemImage: "arrow.left")
                }
            }
            if idx + 1 < prismStore.tabs.count {
                Button {
                    withAnimation(.easeInOut(duration: 0.16)) { prismStore.moveTab(id: tab.id, offset: 1) }
                } label: {
                    Label("Move Tab Later", systemImage: "arrow.right")
                }
            }
        }

        Divider()

        if prismStore.tabs.count > 1 {
            Button(role: .destructive) {
                prismStore.closeTab(tab.id)
            } label: {
                Label("Close Tab", systemImage: "xmark")
            }

            Button(role: .destructive) {
                prismStore.closeOtherTabs(except: tab.id)
            } label: {
                Label("Close Other Tabs", systemImage: "xmark.circle")
            }
        }
    }

    private func verticalTabsSidebar(isFloating: Bool, canPin: Bool) -> some View {
        VStack(spacing: 0) {
            // Sidebar Header
            HStack(spacing: 6) {
                Text("Tabs (\(prismStore.tabs.count))")
                    .font(.system(size: 12, weight: .bold, design: .rounded))
                    .foregroundColor(.white)
                    .lineLimit(1)

                Text("\(engine.liveWebViewCount) live")
                    .font(.system(size: 9.5, weight: .semibold, design: .rounded))
                    .foregroundColor(ThemeColors.accentCyan)
                    .padding(.horizontal, 6)
                    .padding(.vertical, 2)
                    .background(ThemeColors.accentCyan.opacity(0.14), in: Capsule())
                    .fixedSize()

                Spacer(minLength: 4)

                if canPin {
                    Button {
                        withAnimation(.spring(response: 0.28, dampingFraction: 0.84)) {
                            let nextPinned = !settingsService.settings.prismVerticalTabsPinned
                            settingsService.update { $0.prismVerticalTabsPinned = nextPinned }
                            isRetractableVerticalDrawerOpen = !nextPinned
                        }
                    } label: {
                        Image(systemName: isFloating ? "pin" : "pin.fill")
                            .font(.system(size: 11, weight: .semibold))
                            .foregroundColor(isFloating ? .white.opacity(0.75) : ThemeColors.accentCyan)
                            .frame(width: 24, height: 24)
                            .background(Color.white.opacity(0.08), in: Circle())
                    }
                    .buttonStyle(.plain)
                    .help(isFloating ? "Pin Fixed Left Sidebar" : "Switch to Retractable Floating Sidebar")
                }

                Button {
                    withAnimation(.spring(response: 0.28, dampingFraction: 0.84)) {
                        settingsService.update { $0.prismVerticalTabsEnabled = false }
                        isRetractableVerticalDrawerOpen = false
                    }
                } label: {
                    Image(systemName: "rectangle.topthird.inset.filled")
                        .font(.system(size: 11, weight: .semibold))
                        .foregroundColor(.white.opacity(0.75))
                        .frame(width: 24, height: 24)
                        .background(Color.white.opacity(0.08), in: Circle())
                }
                .buttonStyle(.plain)
                .help("Switch Back to Horizontal Tab Strip")

                if isFloating {
                    Button {
                        withAnimation(.spring(response: 0.28, dampingFraction: 0.84)) {
                            isRetractableVerticalDrawerOpen = false
                        }
                    } label: {
                        Image(systemName: "xmark")
                            .font(.system(size: 10.5, weight: .bold))
                            .foregroundColor(.white.opacity(0.8))
                            .frame(width: 24, height: 24)
                            .background(Color.white.opacity(0.08), in: Circle())
                    }
                    .buttonStyle(.plain)
                    .help("Retract Sidebar")
                }
            }
            .padding(.horizontal, 10)
            .padding(.vertical, 9)

            Rectangle().fill(Color.white.opacity(0.08)).frame(height: 1)

            // Scrollable Vertical Tabs List
            ScrollViewReader { proxy in
                ScrollView(.vertical, showsIndicators: false) {
                    LazyVStack(spacing: 4) {
                        // Pinnable Non-Closable Photo Viewer Row
                        if prismStore.isPhotoViewerPinned {
                            Button {
                                isPhotoViewerTabActive = true
                                if isFloating {
                                    withAnimation(.spring(response: 0.26, dampingFraction: 0.85)) {
                                        isRetractableVerticalDrawerOpen = false
                                    }
                                }
                            } label: {
                                HStack(spacing: 8) {
                                    Image(systemName: "photo.on.rectangle.angled")
                                        .font(.system(size: 11.5, weight: .semibold))
                                        .foregroundColor(isPhotoViewerTabActive ? .black : ThemeColors.accentCyan)
                                        .frame(width: 18)

                                    VStack(alignment: .leading, spacing: 1) {
                                        Text("Photos")
                                            .font(.system(size: 11.5, weight: .semibold))
                                            .foregroundColor(isPhotoViewerTabActive ? .black : .white.opacity(0.90))
                                            .lineLimit(1)
                                        Text("Vault & Local")
                                            .font(.system(size: 9.5))
                                            .foregroundColor(isPhotoViewerTabActive ? .black.opacity(0.68) : .white.opacity(0.42))
                                            .lineLimit(1)
                                    }

                                    Spacer(minLength: 4)

                                    Image(systemName: "pin.fill")
                                        .font(.system(size: 8.5, weight: .bold))
                                        .foregroundColor(isPhotoViewerTabActive ? .black.opacity(0.65) : ThemeColors.accentCyan.opacity(0.75))
                                }
                                .frame(maxWidth: .infinity, alignment: .leading)
                                .padding(.horizontal, 9)
                                .padding(.vertical, 7)
                                .contentShape(RoundedRectangle(cornerRadius: 10, style: .continuous))
                                .background(
                                    isPhotoViewerTabActive ? ThemeColors.accentCyan : Color.white.opacity(0.06),
                                    in: RoundedRectangle(cornerRadius: 10, style: .continuous)
                                )
                                .overlay(
                                    RoundedRectangle(cornerRadius: 10, style: .continuous)
                                        .strokeBorder(
                                            isPhotoViewerTabActive ? ThemeColors.accentCyan : ThemeColors.accentCyan.opacity(0.28),
                                            lineWidth: 1
                                        )
                                )
                            }
                            .buttonStyle(.plain)
                            .contextMenu {
                                Button {
                                    PrismWindowManager.shared.openPhotoViewerWindow()
                                } label: {
                                    Label("Open Photo Viewer in Separate Window", systemImage: "macwindow.badge.plus")
                                }
                                Divider()
                                Button {
                                    prismStore.setPhotoViewerPinned(false)
                                    isPhotoViewerTabActive = false
                                } label: {
                                    Label("Unpin Photos Tab", systemImage: "pin.slash")
                                }
                            }
                        }

                        ForEach(prismStore.tabs) { tab in
                            let isActive = (!isPhotoViewerTabActive && prismStore.activeTabId == tab.id)
                            let matchingClip = prismStore.activeClip(matchingUrl: tab.url)
                            HStack(spacing: 8) {
                                Button {
                                    isPhotoViewerTabActive = false
                                    prismStore.selectTab(tab.id)
                                    if matchingClip != nil {
                                        prismStore.focusVaultClipIfPresent(forUrl: tab.url)
                                        if isSideStudioVisible { activeStudioTab = .vault }
                                    }
                                    if isFloating {
                                        withAnimation(.spring(response: 0.26, dampingFraction: 0.85)) {
                                            isRetractableVerticalDrawerOpen = false
                                        }
                                    }
                                } label: {
                                    HStack(spacing: 8) {
                                        Image(systemName: tab.isPrivate ? "eyeglasses" : (tab.isStartPage ? "sparkles" : "globe"))
                                            .font(.system(size: 11.5, weight: .semibold))
                                            .foregroundColor(tab.isPrivate ? Color(hex: "#A855F7") : (isActive ? ThemeColors.accentCyan : ThemeColors.fgMutedDark))
                                            .frame(width: 18)

                                        VStack(alignment: .leading, spacing: 1) {
                                            Text(tab.title.isEmpty ? "Tab" : tab.title)
                                                .font(.system(size: 11.5, weight: isActive ? .semibold : .medium))
                                                .foregroundColor(isActive ? .white : (tab.isHibernated ? .white.opacity(0.55) : .white.opacity(0.84)))
                                                .lineLimit(1)

                                            if !tab.domain.isEmpty {
                                                Text(tab.domain)
                                                    .font(.system(size: 9.5))
                                                    .foregroundColor(.white.opacity(0.42))
                                                    .lineLimit(1)
                                            }
                                        }

                                        Spacer(minLength: 4)

                                        if matchingClip != nil {
                                            Image(systemName: "bookmark.fill")
                                                .font(.system(size: 9.5, weight: .bold))
                                                .foregroundColor(ThemeColors.accentCyan)
                                                .help("Saved in Prism Vault — click to locate")
                                        }

                                        if tab.isHibernated && !tab.isStartPage {
                                            Image(systemName: "moon.zzz")
                                                .font(.system(size: 10, weight: .semibold))
                                                .foregroundColor(.white.opacity(0.42))
                                                .help("Sleeping (0% RAM)")
                                        }
                                    }
                                    .frame(maxWidth: .infinity, alignment: .leading)
                                    .contentShape(Rectangle())
                                }
                                .buttonStyle(.plain)

                                if prismStore.tabs.count > 1 {
                                    Button {
                                        prismStore.closeTab(tab.id)
                                    } label: {
                                        Image(systemName: "xmark")
                                            .font(.system(size: 9, weight: .bold))
                                            .foregroundColor(.white.opacity(0.45))
                                            .frame(width: 18, height: 18)
                                    }
                                    .buttonStyle(.plain)
                                }
                            }
                            .id(tab.id)
                            .padding(.horizontal, 9)
                            .padding(.vertical, 7)
                            .contentShape(RoundedRectangle(cornerRadius: 10))
                            .onDrag {
                                draggingTabId = tab.id
                                return NSItemProvider(object: tab.id.uuidString as NSString)
                            }
                            .onDrop(of: [UTType.text], delegate: PrismTabDropDelegate(
                                targetTabId: tab.id,
                                draggingTabId: $draggingTabId,
                                onReorder: { fromId, toId in
                                    withAnimation(.easeInOut(duration: 0.16)) {
                                        prismStore.moveTab(id: fromId, beforeTargetId: toId)
                                    }
                                }
                            ))
                            .background(
                                isActive
                                ? ThemeColors.accentBlue.opacity(0.26)
                                : Color.white.opacity(0.04),
                                in: RoundedRectangle(cornerRadius: 10, style: .continuous)
                            )
                            .overlay(
                                RoundedRectangle(cornerRadius: 10, style: .continuous)
                                    .strokeBorder(isActive ? ThemeColors.accentCyan.opacity(0.45) : Color.white.opacity(0.06), lineWidth: 1)
                            )
                            .contextMenu {
                                tabContextMenuItems(for: tab, isActive: isActive)
                            }
                        }
                    }
                    .padding(8)
                }
                .onAppear {
                    if let activeId = prismStore.activeTabId {
                        proxy.scrollTo(activeId, anchor: .center)
                    }
                }
                .onChange(of: prismStore.activeTabId) { _, newId in
                    if let newId = newId {
                        withAnimation(.easeInOut(duration: 0.2)) {
                            proxy.scrollTo(newId, anchor: .center)
                        }
                    }
                }
            }

            Rectangle().fill(Color.white.opacity(0.08)).frame(height: 1)

            // Sidebar Footer: New Tab, Private Tab & Configurable Sleep Timeout
            HStack(spacing: 6) {
                Button {
                    isPhotoViewerTabActive = false
                    prismStore.openNewTab()
                    omniboxText = ""
                    isOmniboxFocused = true
                    if isFloating {
                        isRetractableVerticalDrawerOpen = false
                    }
                } label: {
                    HStack(spacing: 4) {
                        Image(systemName: "plus")
                            .font(.system(size: 11, weight: .bold))
                        Text("New Tab")
                            .font(.system(size: 11, weight: .semibold))
                            .lineLimit(1)
                    }
                    .foregroundColor(.black)
                    .padding(.horizontal, 10)
                    .frame(height: 26)
                    .background(ThemeColors.accentCyan, in: Capsule())
                }
                .buttonStyle(.plain)

                Button {
                    isPhotoViewerTabActive = false
                    prismStore.openNewTab(isPrivate: true)
                    omniboxText = ""
                    isOmniboxFocused = true
                    if isFloating {
                        isRetractableVerticalDrawerOpen = false
                    }
                } label: {
                    Image(systemName: "eyeglasses")
                        .font(.system(size: 11, weight: .bold))
                        .foregroundColor(Color(hex: "#A855F7"))
                        .frame(width: 26, height: 26)
                        .background(Color(hex: "#A855F7").opacity(0.16), in: Circle())
                }
                .buttonStyle(.plain)
                .help("New Private Tab")

                Spacer(minLength: 2)

                Menu {
                    ForEach(PrismTabState.supportedSleepMinutes, id: \.self) { mins in
                        Button {
                            settingsService.update { $0.prismTabSleepMinutes = mins }
                            engine.enforceTabSleepPolicy()
                        } label: {
                            HStack {
                                Text("Sleep: \(PrismTabState.sleepTimeoutLabel(for: mins))")
                                if settingsService.settings.prismTabSleepMinutes == mins {
                                    Image(systemName: "checkmark")
                                }
                            }
                        }
                    }

                    Divider()

                    Button {
                        engine.sleepAllInactiveTabs()
                    } label: {
                        Label("Sleep Inactive Now", systemImage: "moon.zzz")
                    }
                    .disabled(engine.liveWebViewCount <= 1)
                } label: {
                    HStack(spacing: 3) {
                        Image(systemName: "moon.zzz")
                            .font(.system(size: 10.5, weight: .semibold))
                        Text(PrismTabState.shortSleepLabel(for: settingsService.settings.prismTabSleepMinutes))
                            .font(.system(size: 10.5, weight: .bold, design: .rounded))
                            .lineLimit(1)
                    }
                    .fixedSize()
                    .foregroundColor(.white.opacity(0.82))
                    .padding(.horizontal, 7)
                    .frame(height: 26)
                    .background(Color.white.opacity(0.08), in: Capsule())
                }
                .menuStyle(.borderlessButton)
                .menuIndicator(.hidden)
                .fixedSize()
                .help("Configure Tab Auto-Sleep Timeout")
            }
            .padding(8)
        }
        .background(ThemeColors.panelCanvas.opacity(isFloating ? 0.0 : 0.72))
    }

    // MARK: - Start Page vs Live WebView + FloatingOverlays

    @ViewBuilder
    private var mainWebOrStartCanvas: some View {
        if prismStore.activeTab?.isStartPage ?? true {
            prismStartPageView
        } else if engine.isReaderModeActive {
            readerModeCanvas
        } else {
            GeometryReader { webGeo in
                ZStack(alignment: .topLeading) {
                    PrismHostedWebView(webView: engine.activeWebView)
                        .frame(maxWidth: .infinity, maxHeight: .infinity)

                    // Floating Liquid Glass Selection Pill
                    if let sel = engine.selectionState {
                        floatingSelectionPill(sel: sel, in: webGeo.size)
                    }

                    // Alt+Click Image Quick Save Pill
                    if let img = engine.imageCandidate {
                        quickImageSaveBanner(img)
                    }

                    // Interactive Viewport Region Crop Overlay
                    if isRegionCropMode {
                        regionCropOverlay(in: webGeo.size)
                    }
                }
            }
        }
    }

    private var prismStartPageView: some View {
        let skin = settingsService.settings.uiSkin
        let isLcars = skin.isLcars
        let p = LCARSPalette.forSkin(skin)
        return ScrollView(.vertical, showsIndicators: false) {
            VStack(alignment: .leading, spacing: 24) {
                if isLcars {
                    LCARSSegmentedRule(palette: p, height: 3, label: "PRISM // NEW TAB", rightEndCap: true)
                }
                // Smart Clipboard Detected URL Banner
                if let candidate = prismStore.clipboardCandidateUrl {
                    HStack(spacing: 10) {
                        Image(systemName: "doc.on.clipboard.fill")
                            .foregroundColor(isLcars ? p.primary : ThemeColors.accentCyan)
                        VStack(alignment: .leading, spacing: 2) {
                            Text(isLcars ? "LINK DETECTED ON CLIPBOARD" : "Link detected on Clipboard")
                                .font(isLcars ? .lcars(size: 12, weight: .bold) : .system(size: 12, weight: .bold))
                                .foregroundColor(isLcars ? p.textPrimary : .white)
                            Text(candidate)
                                .font(.system(size: 11))
                                .foregroundColor(isLcars ? p.textMuted : ThemeColors.fgMutedDark)
                                .lineLimit(1)
                        }
                        Spacer()
                        Button(isLcars ? "OPEN" : "Open") {
                            if isLcars { LCARSSoundEngine.shared.play(.engage) }
                            let target = candidate
                            prismStore.dismissClipboardCandidate()
                            engine.loadOmniboxInput(target)
                        }
                        .font(isLcars ? .lcars(size: 11.5, weight: .bold) : .system(size: 11.5, weight: .bold))
                        .foregroundColor(isLcars ? p.textOnPill : .black)
                        .padding(.horizontal, 12)
                        .padding(.vertical, 6)
                        .background(isLcars ? p.primary : ThemeColors.accentCyan, in: Capsule())
                        .buttonStyle(.plain)

                        Button(isLcars ? "SAVE CLIP" : "Save Clip") {
                            if isLcars { LCARSSoundEngine.shared.play(.confirm) }
                            let target = candidate
                            prismStore.dismissClipboardCandidate()
                            prismStore.saveLinkClip(url: target, title: PrismSearchEngine.extractCleanDomain(from: target))
                            engine.showToast("Saved Clipboard Link to Vault")
                        }
                        .font(isLcars ? .lcars(size: 11.5, weight: .bold) : .system(size: 11.5, weight: .semibold))
                        .foregroundColor(isLcars ? p.textOnPill : .white)
                        .padding(.horizontal, 12)
                        .padding(.vertical, 6)
                        .background(isLcars ? p.secondary : Color.white.opacity(0.10), in: Capsule())
                        .buttonStyle(.plain)

                        Button {
                            prismStore.dismissClipboardCandidate()
                        } label: {
                            Image(systemName: "xmark")
                                .font(.system(size: 11, weight: .bold))
                                .foregroundColor(isLcars ? p.textMuted : ThemeColors.fgMutedDark)
                        }
                        .buttonStyle(.plain)
                    }
                    .padding(14)
                    .padding(.leading, isLcars ? 4 : 0)
                    .background {
                        if isLcars {
                            UnevenRoundedRectangle(topLeadingRadius: 2, bottomLeadingRadius: 2, bottomTrailingRadius: 12, topTrailingRadius: 12, style: .continuous)
                                .fill(p.surfaceElevated)
                        } else {
                            RoundedRectangle(cornerRadius: 16).fill(ThemeColors.accentCyan.opacity(0.10))
                        }
                    }
                    .overlay(alignment: .leading) {
                        if isLcars {
                            Rectangle().fill(p.primary).frame(width: 4)
                        }
                    }
                    .overlay {
                        if !isLcars {
                            RoundedRectangle(cornerRadius: 16).strokeBorder(ThemeColors.accentCyan.opacity(0.30), lineWidth: 1)
                        }
                    }
                }

                // Speed Dial Pinned Sites
                VStack(alignment: .leading, spacing: 12) {
                    HStack {
                        Label("Pinned Speed Dial", systemImage: "pin.fill")
                            .font(.system(size: 13.5, weight: .bold, design: .rounded))
                            .foregroundColor(.white)
                        Spacer()
                        Button {
                            newPinTitle = ""
                            newPinUrl = ""
                            showingAddPinSheet = true
                        } label: {
                            Label("Add Site", systemImage: "plus")
                                .font(.system(size: 11.5, weight: .semibold))
                                .foregroundColor(ThemeColors.accentCyan)
                        }
                        .buttonStyle(.plain)
                    }

                    LazyVGrid(columns: [GridItem(.adaptive(minimum: 130), spacing: 12)], spacing: 12) {
                        ForEach(prismStore.pinnedSites) { site in
                            Button {
                                engine.loadOmniboxInput(site.url)
                            } label: {
                                HStack(spacing: 10) {
                                    AsyncImage(url: URL(string: site.iconUrl ?? "")) { phase in
                                        if case .success(let image) = phase {
                                            image.resizable().scaledToFit().frame(width: 20, height: 20).clipShape(RoundedRectangle(cornerRadius: 5))
                                        } else {
                                            Image(systemName: "globe")
                                                .font(.system(size: 15, weight: .semibold))
                                                .foregroundColor(ThemeColors.accentCyan)
                                                .frame(width: 20, height: 20)
                                        }
                                    }
                                    VStack(alignment: .leading, spacing: 2) {
                                        Text(site.title)
                                            .font(.system(size: 12.5, weight: .semibold))
                                            .foregroundColor(.white)
                                            .lineLimit(1)
                                        Text(site.domain)
                                            .font(.system(size: 10))
                                            .foregroundColor(ThemeColors.fgMutedDark)
                                            .lineLimit(1)
                                    }
                                    Spacer(minLength: 0)
                                }
                                .padding(12)
                                .background(Color.white.opacity(0.06), in: RoundedRectangle(cornerRadius: 14))
                                .overlay(RoundedRectangle(cornerRadius: 14).strokeBorder(Color.white.opacity(0.10), lineWidth: 1))
                            }
                            .buttonStyle(.plain)
                            .contextMenu {
                                Button(role: .destructive) {
                                    prismStore.deletePinnedSite(site.id)
                                } label: {
                                    Label("Remove from Speed Dial", systemImage: "trash")
                                }
                            }
                        }
                    }
                }

                // Recent Clippings Preview
                if !prismStore.clips.isEmpty {
                    VStack(alignment: .leading, spacing: 12) {
                        HStack {
                            Label("Recent Vault Clippings", systemImage: "tray.full.fill")
                                .font(.system(size: 13.5, weight: .bold, design: .rounded))
                                .foregroundColor(.white)
                            Spacer()
                            Button("Open Vault →") {
                                withAnimation(.spring(response: 0.3, dampingFraction: 0.82)) {
                                    activeStudioTab = .vault
                                    isSideStudioVisible = true
                                }
                            }
                            .font(.system(size: 11.5, weight: .semibold))
                            .foregroundColor(ThemeColors.accentCyan)
                            .buttonStyle(.plain)
                        }

                        ForEach(prismStore.clips.prefix(5)) { clip in
                            Button {
                                engine.loadOmniboxInput(clip.sourceUrl)
                            } label: {
                                HStack(spacing: 12) {
                                    Image(systemName: clip.clipType.iconName)
                                        .font(.system(size: 13, weight: .semibold))
                                        .foregroundColor(Color(hex: clip.clipType.accentHex))
                                        .frame(width: 30, height: 30)
                                        .background(Color(hex: clip.clipType.accentHex).opacity(0.15), in: Circle())

                                    VStack(alignment: .leading, spacing: 3) {
                                        Text(clip.title)
                                            .font(.system(size: 13, weight: .semibold))
                                            .foregroundColor(.white)
                                            .lineLimit(1)
                                        Text(clip.contentText.isEmpty ? clip.domain : clip.contentText)
                                            .font(.system(size: 11.5))
                                            .foregroundColor(ThemeColors.fgMutedDark)
                                            .lineLimit(1)
                                    }
                                    Spacer()
                                    Text(clip.domain)
                                        .font(.system(size: 10.5, weight: .medium))
                                        .foregroundColor(ThemeColors.fgMutedDark)
                                }
                                .padding(12)
                                .background(Color.white.opacity(0.05), in: RoundedRectangle(cornerRadius: 14))
                            }
                            .buttonStyle(.plain)
                        }
                    }
                }
            }
            .padding(24)
        }
    }

    private var readerModeCanvas: some View {
        ZStack {
            if engine.isExtractingReader {
                VStack(spacing: 12) {
                    ProgressView().tint(ThemeColors.accentCyan)
                    Text("Extracting Distraction-Free View...")
                        .font(.system(size: 12.5, weight: .medium))
                        .foregroundColor(ThemeColors.fgMutedDark)
                }
            } else if let article = engine.extractedReaderArticle {
                ArticleWebView(article: article, isDark: true, fontSizeMultiplier: 1.0)
            }
        }
        .frame(maxWidth: .infinity, maxHeight: .infinity)
    }

    private func floatingSelectionPill(sel: PrismSelectionOverlayState, in size: CGSize) -> some View {
        let clampedX = max(140, min(size.width - 140, sel.centerX))
        let targetY = sel.topY > 54 ? (sel.topY - 26) : min(size.height - 36, sel.bottomY + 26)

        return HStack(spacing: 6) {
            Button {
                prismStore.saveQuoteClip(
                    quoteText: sel.text,
                    sourceUrl: engine.currentURLString,
                    pageTitle: engine.pageTitle
                )
                engine.selectionState = nil
                engine.showToast("Saved Quote to Vault")
            } label: {
                Label("Save Quote", systemImage: "text.quote")
                    .font(.system(size: 11, weight: .bold))
                    .foregroundColor(.black)
                    .padding(.horizontal, 9)
                    .padding(.vertical, 5)
                    .background(ThemeColors.accentCyan, in: Capsule())
            }
            .buttonStyle(.plain)

            Button {
                let clip = prismStore.saveQuoteClip(
                    quoteText: sel.text,
                    sourceUrl: engine.currentURLString,
                    pageTitle: engine.pageTitle
                )
                _ = prismStore.sendClipToTagdos(clip)
                engine.selectionState = nil
                engine.showToast("Sent Quote to TagDoS (#prism)")
            } label: {
                Label("→ TagDoS", systemImage: "checklist")
                    .font(.system(size: 11, weight: .semibold))
                    .foregroundColor(Color(hex: "#FFB300"))
                    .padding(.horizontal, 8)
                    .padding(.vertical, 5)
                    .background(Color.white.opacity(0.10), in: Capsule())
            }
            .buttonStyle(.plain)

            Button {
                let clip = prismStore.saveQuoteClip(
                    quoteText: sel.text,
                    sourceUrl: engine.currentURLString,
                    pageTitle: engine.pageTitle
                )
                let entry = PoesisStore.shared.createFromPrismQuote(clip)
                PoesisStore.shared.pendingOpenEntryId = entry.id
                engine.selectionState = nil
                engine.showToast("Sent Quote to Poesis")
            } label: {
                Label("→ Poesis", systemImage: "text.book.closed.fill")
                    .font(.system(size: 11, weight: .semibold))
                    .foregroundColor(Color(hex: "#C4B5FD"))
                    .padding(.horizontal, 8)
                    .padding(.vertical, 5)
                    .background(Color.white.opacity(0.10), in: Capsule())
            }
            .buttonStyle(.plain)

            Button {
                let text = sel.text
                engine.selectionState = nil
                withAnimation(.spring(response: 0.3, dampingFraction: 0.82)) {
                    activeStudioTab = .copilot
                    isSideStudioVisible = true
                }
                Task { @MainActor in
                    let ctx = await engine.extractPageContext()
                    let turn = await PrismCoPilotService.shared.runAction(
                        .explainSelection,
                        pageTitle: engine.pageTitle,
                        pageUrl: engine.currentURLString,
                        bodyText: ctx.bodyText,
                        selectedText: text,
                        apiKey: settingsService.settings.geminiApiKey
                    )
                    _ = prismStore.saveAISummaryClip(turn: turn)
                    engine.showToast("Explained & Saved in Studio")
                }
            } label: {
                Label("Explain", systemImage: "sparkles")
                    .font(.system(size: 11, weight: .semibold))
                    .foregroundColor(Color(hex: "#A855F7"))
                    .padding(.horizontal, 8)
                    .padding(.vertical, 5)
                    .background(Color.white.opacity(0.10), in: Capsule())
            }
            .buttonStyle(.plain)
        }
        .padding(5)
        .background(ThemeColors.panelSurface.opacity(0.95), in: Capsule())
        .overlay(Capsule().strokeBorder(Color.white.opacity(0.20), lineWidth: 1))
        .shadow(color: Color.black.opacity(0.45), radius: 12, x: 0, y: 4)
        .position(x: clampedX, y: targetY)
    }

    private func quickImageSaveBanner(_ img: PrismImageCandidate) -> some View {
        HStack(spacing: 10) {
            Image(systemName: "photo.badge.plus")
                .foregroundColor(Color(hex: "#10B981"))
            Text(img.alt.isEmpty ? "Save Image to Prism Vault?" : img.alt)
                .font(.system(size: 12, weight: .semibold))
                .foregroundColor(.white)
                .lineLimit(1)
            Button("Save Image") {
                let captured = img
                engine.imageCandidate = nil
                Task {
                    await engine.saveImageToVault(
                        srcUrl: captured.src,
                        alt: captured.alt.isEmpty ? engine.pageTitle : captured.alt
                    )
                }
            }
            .font(.system(size: 11.5, weight: .bold))
            .foregroundColor(.black)
            .padding(.horizontal, 10)
            .padding(.vertical, 5)
            .background(Color(hex: "#10B981"), in: Capsule())
            .buttonStyle(.plain)

            Button {
                engine.imageCandidate = nil
            } label: {
                Image(systemName: "xmark")
                    .font(.system(size: 10.5, weight: .bold))
                    .foregroundColor(.white.opacity(0.65))
            }
            .buttonStyle(.plain)
        }
        .padding(10)
        .background(ThemeColors.panelSurface.opacity(0.94), in: Capsule())
        .overlay(Capsule().strokeBorder(Color(hex: "#10B981").opacity(0.45), lineWidth: 1))
        .padding(14)
    }

    private func regionCropOverlay(in size: CGSize) -> some View {
        ZStack(alignment: .top) {
            Color.black.opacity(0.25)
                .contentShape(Rectangle())
                .gesture(
                    DragGesture(minimumDistance: 4)
                        .onChanged { val in
                            if cropDragStart == nil {
                                cropDragStart = val.startLocation
                            }
                            cropDragCurrent = val.location
                        }
                        .onEnded { val in
                            guard let start = cropDragStart else { return }
                            let end = val.location
                            let rect = CGRect(
                                x: min(start.x, end.x),
                                y: min(start.y, end.y),
                                width: abs(end.x - start.x),
                                height: abs(end.y - start.y)
                            )
                            isRegionCropMode = false
                            cropDragStart = nil
                            cropDragCurrent = nil
                            guard rect.width > 16, rect.height > 16 else { return }
                            Task {
                                if let jpeg = await engine.captureViewportCrop(rectInView: rect, viewBounds: CGRect(origin: .zero, size: size)) {
                                    _ = await prismStore.saveImageClip(
                                        rawImageData: jpeg,
                                        sourceUrl: engine.currentURLString,
                                        title: "\(engine.pageTitle.isEmpty ? "Visual Crop" : engine.pageTitle) (Snapshot)",
                                        tags: ["snapshot"]
                                    )
                                    engine.showToast("Visual Region Saved to Vault")
                                }
                            }
                        }
                )

            if let start = cropDragStart, let cur = cropDragCurrent {
                let rect = CGRect(
                    x: min(start.x, cur.x),
                    y: min(start.y, cur.y),
                    width: abs(cur.x - start.x),
                    height: abs(cur.y - start.y)
                )
                Rectangle()
                    .fill(ThemeColors.accentCyan.opacity(0.14))
                    .overlay(Rectangle().strokeBorder(ThemeColors.accentCyan, style: StrokeStyle(lineWidth: 2, dash: [6, 4])))
                    .frame(width: rect.width, height: rect.height)
                    .position(x: rect.midX, y: rect.midY)
            }

            HStack(spacing: 8) {
                Image(systemName: "crop")
                    .foregroundColor(ThemeColors.accentCyan)
                Text("Drag across any chart, diagram, or region to clip into Vault")
                    .font(.system(size: 12, weight: .semibold))
                    .foregroundColor(.white)
                Button("Cancel") {
                    isRegionCropMode = false
                    cropDragStart = nil
                    cropDragCurrent = nil
                }
                .font(.system(size: 11, weight: .bold))
                .foregroundColor(ThemeColors.accentCyan)
                .buttonStyle(.plain)
            }
            .padding(.horizontal, 14)
            .padding(.vertical, 8)
            .background(Color.black.opacity(0.84), in: Capsule())
            .padding(.top, 12)
        }
    }

    private var oauthPopupModalSheet: some View {
        VStack(spacing: 0) {
            HStack {
                Label(engine.oauthPopupTitle, systemImage: "lock.shield.fill")
                    .font(.system(size: 13, weight: .semibold))
                    .foregroundColor(.white)
                Spacer()
                Button("Close") {
                    engine.oauthPopupWebView = nil
                }
                .foregroundColor(ThemeColors.accentCyan)
                .buttonStyle(.plain)
            }
            .padding(12)
            .background(ThemeColors.panelElevated)

            if let popup = engine.oauthPopupWebView {
                PrismHostedWebView(webView: popup)
                    .frame(maxWidth: .infinity, maxHeight: .infinity)
            }
        }
        .frame(minWidth: 560, idealWidth: 640, minHeight: 620, idealHeight: 700)
    }

    private var addPinnedSiteSheet: some View {
        VStack(alignment: .leading, spacing: 14) {
            Text("Pin Site to Speed Dial")
                .font(.system(size: 16, weight: .bold, design: .rounded))
                .foregroundColor(.white)

            TextField("Title (e.g. Cloudflare Docs)", text: $newPinTitle)
                .textFieldStyle(.roundedBorder)

            TextField("URL (e.g. developers.cloudflare.com)", text: $newPinUrl)
                .textFieldStyle(.roundedBorder)

            HStack {
                Button("Cancel") { showingAddPinSheet = false }
                Spacer()
                Button("Pin Site") {
                    if let resolved = PrismSearchEngine.resolveOmniboxInput(newPinUrl) {
                        prismStore.togglePinSite(title: newPinTitle, url: resolved.absoluteString)
                    }
                    showingAddPinSheet = false
                }
                .buttonStyle(.borderedProminent)
                .disabled(newPinUrl.trimmingCharacters(in: .whitespaces).isEmpty)
            }
        }
        .padding(20)
        .frame(width: 360)
        .background(Color(hex: "#121829"))
    }

    private func toggleSaveCurrentUrlInVault() {
        guard !engine.currentURLString.isEmpty else { return }
        let res = prismStore.toggleSaveLinkClip(
            url: engine.currentURLString,
            title: engine.pageTitle,
            previewImageUrl: engine.ogImageUrl
        )
        switch res {
        case .added:
            engine.showToast("Saved Link to Prism Vault")
        case .restoredAsNew:
            engine.showToast("Restored to Prism Vault as New")
        case .removed:
            engine.showToast("Removed Link from Prism Vault")
        }
    }

    private var omniboxAutocompletePopover: some View {
        let suggestions = prismStore.omniboxSuggestions(for: omniboxText, limit: 7)
        return VStack(alignment: .leading, spacing: 4) {
            ForEach(suggestions) { item in
                HStack(spacing: 6) {
                    Button {
                        isOmniboxFocused = false
                        omniboxText = item.url
                        engine.loadOmniboxInput(item.url)
                    } label: {
                        HStack(spacing: 8) {
                            Image(systemName: item.source.iconName)
                                .font(.system(size: 11, weight: .semibold))
                                .foregroundColor(item.source == .pinned ? Color(hex: "#FFD166") : (item.source == .vault ? ThemeColors.accentCyan : .white.opacity(0.65)))
                                .frame(width: 16)
                            VStack(alignment: .leading, spacing: 1) {
                                Text(item.title)
                                    .font(.system(size: 12, weight: .semibold))
                                    .foregroundColor(.white)
                                    .lineLimit(1)
                                Text(item.url)
                                    .font(.system(size: 10.5))
                                    .foregroundColor(ThemeColors.fgMutedDark)
                                    .lineLimit(1)
                            }
                            Spacer(minLength: 6)
                            Text(item.source.displayLabel)
                                .font(.system(size: 9.5, weight: .semibold))
                                .foregroundColor(.white.opacity(0.70))
                                .padding(.horizontal, 6)
                                .padding(.vertical, 2)
                                .background(Color.white.opacity(0.08), in: Capsule())
                        }
                        .padding(.horizontal, 8)
                        .padding(.vertical, 6)
                        .contentShape(Rectangle())
                    }
                    .buttonStyle(.plain)

                    Button {
                        prismStore.forgetAutocompleteSuggestion(item)
                        engine.showToast(item.source == .history ? "Removed from Local History" : "Hidden from Autocomplete")
                    } label: {
                        Image(systemName: "xmark")
                            .font(.system(size: 10, weight: .bold))
                            .foregroundColor(.white.opacity(0.55))
                            .frame(width: 22, height: 22)
                            .background(Color.white.opacity(0.06), in: Circle())
                    }
                    .buttonStyle(.plain)
                    .help(item.source == .history ? "Forget History Suggestion" : "Dismiss Suggestion from Omnibox")
                }
            }
        }
        .padding(8)
        .frame(width: 400)
        .background(Color(hex: "#0D1426"))
    }

    private var historySheet: some View {
        let skin = settingsService.settings.uiSkin
        let isLcars = skin.isLcars
        let p = LCARSPalette.forSkin(skin)
        let q = historySearchQuery.trimmingCharacters(in: .whitespacesAndNewlines).lowercased()
        let filteredHistory = prismStore.historyEntries.filter { entry in
            guard !q.isEmpty else { return true }
            return entry.title.lowercased().contains(q) || entry.domain.lowercased().contains(q) || entry.url.lowercased().contains(q)
        }
        return VStack(spacing: 0) {
            HStack(spacing: 10) {
                Label(isLcars ? "PRISM // HISTORY" : "Prism History", systemImage: "clock.arrow.circlepath")
                    .font(isLcars ? .lcars(size: 15, weight: .bold) : .system(size: 15, weight: .bold, design: .rounded))
                    .foregroundColor(isLcars ? p.primary : .white)
                Spacer()
                Menu {
                    ForEach(PrismHistoryClearRange.allCases) { range in
                        Button("Clear \(range.rawValue)", role: .destructive) {
                            prismStore.clearHistory(range)
                            engine.showToast("Cleared History (\(range.rawValue))")
                        }
                    }
                    if !prismStore.recentlyClosedTabs.isEmpty {
                        Divider()
                        Button("Clear Recently Closed Tabs", role: .destructive) {
                            prismStore.clearRecentlyClosedTabs()
                            engine.showToast("Cleared Recently Closed Tabs")
                        }
                    }
                } label: {
                    Label(isLcars ? "CLEAR..." : "Clear...", systemImage: "trash")
                        .font(isLcars ? .lcars(size: 11.5, weight: .bold) : .system(size: 11.5, weight: .semibold))
                        .foregroundColor((isLcars ? p.alert : .red).opacity(0.9))
                }
                .menuStyle(.borderlessButton)
                .disabled(prismStore.historyEntries.isEmpty && prismStore.recentlyClosedTabs.isEmpty)

                Button(isLcars ? "DONE" : "Done") {
                    if isLcars { LCARSSoundEngine.shared.play(.back) }
                    showHistorySheet = false
                }
                .buttonStyle(.borderedProminent)
                .tint(isLcars ? p.primary : nil)
                .controlSize(.small)
            }
            .padding(14)
            .background(isLcars ? Color.black : Color.clear)
            if isLcars {
                LCARSSegmentedRule(palette: p, height: 3, label: "ARCHIVE // BROWSING LOG", rightEndCap: true)
                    .padding(.horizontal, 14)
                    .padding(.bottom, 8)
            }

            HStack(spacing: 8) {
                Image(systemName: "magnifyingglass")
                    .font(.system(size: 12))
                    .foregroundColor(isLcars ? p.secondary : ThemeColors.fgMutedDark)
                TextField("Search local browsing history...", text: $historySearchQuery)
                    .textFieldStyle(.plain)
                    .font(.system(size: 12.5))
                    .foregroundColor(isLcars ? p.textPrimary : .white)
            }
            .padding(.horizontal, 10)
            .padding(.vertical, 7)
            .background(isLcars ? p.surfaceElevated : Color.white.opacity(0.07), in: RoundedRectangle(cornerRadius: 10))
            .padding(.horizontal, 14)
            .padding(.bottom, 10)

            Rectangle().fill(isLcars ? p.primary.opacity(0.35) : Color.white.opacity(0.10)).frame(height: 1)

            ScrollView(.vertical, showsIndicators: false) {
                LazyVStack(alignment: .leading, spacing: 10) {
                    if !prismStore.recentlyClosedTabs.isEmpty && q.isEmpty {
                        HStack {
                            Text("Recently Closed Tabs (⌘⇧T)")
                                .font(.system(size: 11, weight: .bold))
                                .foregroundColor(ThemeColors.accentCyan)
                            Spacer()
                            Button("Clear") {
                                prismStore.clearRecentlyClosedTabs()
                                engine.showToast("Cleared Recently Closed Tabs")
                            }
                            .font(.system(size: 11, weight: .semibold))
                            .foregroundColor(.red.opacity(0.9))
                            .buttonStyle(.plain)
                        }
                        .padding(.top, 4)

                        ScrollView(.horizontal, showsIndicators: false) {
                            HStack(spacing: 6) {
                                ForEach(prismStore.recentlyClosedTabs) { closed in
                                    Button {
                                        if let tab = prismStore.reopenClosedTab(closed.id) {
                                            omniboxText = tab.url
                                        }
                                        showHistorySheet = false
                                    } label: {
                                        HStack(spacing: 5) {
                                            Image(systemName: "arrow.uturn.backward.circle.fill")
                                                .font(.system(size: 11))
                                                .foregroundColor(ThemeColors.accentCyan)
                                            Text(closed.title)
                                                .font(.system(size: 11.5, weight: .medium))
                                                .foregroundColor(.white)
                                                .lineLimit(1)
                                        }
                                        .padding(.horizontal, 10)
                                        .padding(.vertical, 6)
                                        .background(Color.white.opacity(0.07), in: Capsule())
                                    }
                                    .buttonStyle(.plain)
                                }
                            }
                        }
                        Divider().background(Color.white.opacity(0.08)).padding(.vertical, 4)
                    }

                    if filteredHistory.isEmpty {
                        VStack(spacing: 8) {
                            Image(systemName: "clock")
                                .font(.system(size: 26))
                                .foregroundColor(ThemeColors.fgMutedDark)
                            Text("No local history entries")
                                .font(.system(size: 13, weight: .semibold))
                                .foregroundColor(.white)
                            Text("Visited non-private sites stay locally on this Mac (0 Supabase egress).")
                                .font(.system(size: 11.5))
                                .foregroundColor(ThemeColors.fgMutedDark)
                                .multilineTextAlignment(.center)
                        }
                        .frame(maxWidth: .infinity)
                        .padding(28)
                    } else {
                        ForEach(filteredHistory) { entry in
                            HStack(spacing: 10) {
                                Button {
                                    _ = prismStore.openNewTab(url: entry.url, title: entry.title)
                                    omniboxText = entry.url
                                    showHistorySheet = false
                                } label: {
                                    VStack(alignment: .leading, spacing: 2) {
                                        Text(entry.title)
                                            .font(.system(size: 12.5, weight: .semibold))
                                            .foregroundColor(.white)
                                            .lineLimit(1)
                                        HStack(spacing: 6) {
                                            Text(entry.domain)
                                                .foregroundColor(ThemeColors.accentCyan)
                                            if entry.visitCount > 1 {
                                                Text("· \(entry.visitCount)×")
                                            }
                                            Text("· \(entry.lastVisitedAt.formatted(date: .abbreviated, time: .shortened))")
                                        }
                                        .font(.system(size: 10.5))
                                        .foregroundColor(ThemeColors.fgMutedDark)
                                        .lineLimit(1)
                                    }
                                    Spacer()
                                }
                                .buttonStyle(.plain)

                                Button {
                                    _ = prismStore.saveLinkClip(url: entry.url, title: entry.title)
                                    engine.showToast("Saved Link to Prism Vault")
                                } label: {
                                    Image(systemName: "bookmark")
                                        .font(.system(size: 11.5))
                                        .foregroundColor(ThemeColors.accentCyan)
                                }
                                .buttonStyle(.plain)
                                .help("Save to Vault")

                                Button {
                                    prismStore.deleteHistoryEntry(entry.id)
                                } label: {
                                    Image(systemName: "trash")
                                        .font(.system(size: 11.5))
                                        .foregroundColor(.white.opacity(0.45))
                                }
                                .buttonStyle(.plain)
                                .help("Delete History Entry")
                            }
                            .padding(.horizontal, 10)
                            .padding(.vertical, 8)
                            .background(Color.white.opacity(0.05), in: RoundedRectangle(cornerRadius: 10))
                        }
                    }
                }
                .padding(14)
            }
        }
        .frame(width: 500, height: 560)
        .background(ThemeColors.panelSurface)
    }
}

private struct PrismTabDropDelegate: DropDelegate {
    let targetTabId: UUID
    @Binding var draggingTabId: UUID?
    let onReorder: (UUID, UUID) -> Void

    func dropEntered(info: DropInfo) {
        guard let draggingId = draggingTabId, draggingId != targetTabId else { return }
        onReorder(draggingId, targetTabId)
    }

    func dropUpdated(info: DropInfo) -> DropProposal? {
        DropProposal(operation: .move)
    }

    func performDrop(info: DropInfo) -> Bool {
        draggingTabId = nil
        return true
    }
}
