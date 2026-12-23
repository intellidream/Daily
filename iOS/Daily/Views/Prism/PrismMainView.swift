import SwiftUI
import WebKit
import UIKit
import UniformTypeIdentifiers
import DailyCore

/// Adaptive Assisted Web & Capture Studio Hub (`daily://prism`) for iOS (iPhone & Foldable `SimulaDuo`).
public struct PrismMainView: View {
    public let isFullResearchModeExternal: Bool
    public let onToggleFullResearchMode: (() -> Void)?
    public let onNavigateBack: () -> Void

    @StateObject private var engine = PrismWebEngineModel()
    @ObservedObject private var prismStore = PrismStore.shared
    @ObservedObject private var settingsService = SettingsService.shared

    @State private var omniboxText: String = ""
    @FocusState private var isOmniboxFocused: Bool

    @State private var showingStudioSheet: Bool = false
    @State private var isWideSideStudioVisible: Bool = false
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
    @State private var inspectedImageInput: PrismEphemeralImageInputIOS? = nil
    @State private var isPhotoViewerTabActive: Bool = false

    public init(
        isFullResearchModeExternal: Bool = false,
        onToggleFullResearchMode: (() -> Void)? = nil,
        onNavigateBack: @escaping () -> Void
    ) {
        self.isFullResearchModeExternal = isFullResearchModeExternal
        self.onToggleFullResearchMode = onToggleFullResearchMode
        self.onNavigateBack = onNavigateBack
        self._isWideSideStudioVisible = State(initialValue: isFullResearchModeExternal)
    }

    public var body: some View {
        GeometryReader { rootGeo in
            let containerWidth = rootGeo.size.width
            let isWideLayout = containerWidth >= 680
            let isSpaciousBar = containerWidth >= 780
            let isHalfPaneMode = !isFullResearchModeExternal && (onToggleFullResearchMode != nil)
            let canToggleFloatingMode = containerWidth >= 760
            let defaultFloating = isHalfPaneMode || containerWidth < 800
            let isFloatingStudio = canToggleFloatingMode ? (studioFloatOverride ?? defaultFloating) : true

            let useVerticalTabs = isWideLayout && settingsService.settings.prismVerticalTabsEnabled
            let canPinVerticalTabs = containerWidth >= 820
            let isFixedVerticalTabs = useVerticalTabs && canPinVerticalTabs && settingsService.settings.prismVerticalTabsPinned
            let isFloatingVerticalTabs = useVerticalTabs && !isFixedVerticalTabs

            ZStack(alignment: .bottom) {
                VStack(spacing: 0) {
                    if isWideLayout {
                        wideTopHeaderBar(
                            containerWidth: containerWidth,
                            isSpaciousBar: isSpaciousBar,
                            useVerticalTabs: useVerticalTabs,
                            isFixedVerticalTabs: isFixedVerticalTabs,
                            isFloatingVerticalTabs: isFloatingVerticalTabs
                        )
                    } else {
                        compactPhoneTopHeaderBar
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

                    // Main Content Area (WebView stays in stable HStack node while Vertical Tabs / Studio dock or float)
                    ZStack {
                        HStack(spacing: 0) {
                            if isFixedVerticalTabs {
                                iosVerticalTabsSidebar(isFloating: false, canPin: canPinVerticalTabs)
                                    .frame(width: 224)
                                    .frame(maxHeight: .infinity)
                                    .transition(.move(edge: .leading).combined(with: .opacity))

                                Rectangle()
                                    .fill(Color.white.opacity(0.10))
                                    .frame(width: 1)
                            }

                            ZStack(alignment: .topTrailing) {
                                mainWebOrStartCanvas(isWideLayout: isWideLayout)

                                if engine.isStandaloneImagePage && !isPhotoViewerTabActive {
                                    Button {
                                        Task { @MainActor in
                                            let data = await engine.fetchStandaloneImageData()
                                            inspectedImageInput = PrismEphemeralImageInputIOS(
                                                title: engine.pageTitle.isEmpty ? "Image Preview" : engine.pageTitle,
                                                initialData: data,
                                                remoteUrl: engine.currentURLString
                                            )
                                        }
                                    } label: {
                                        Label("Inspect / Rotate / Crop", systemImage: "crop.rotate")
                                            .font(.system(size: 11.5, weight: .semibold))
                                            .foregroundColor(.white)
                                            .padding(.horizontal, 11)
                                            .padding(.vertical, 6)
                                            .background(ThemeColors.panelElevated.opacity(0.90), in: Capsule())
                                            .overlay(Capsule().strokeBorder(ThemeColors.accentCyan.opacity(0.55), lineWidth: 1))
                                    }
                                    .buttonStyle(.plain)
                                    .padding(12)
                                }

                                if isPhotoViewerTabActive {
                                    PrismPhotoViewerViewIOS(
                                        showBackToBrowserButton: !prismStore.isPhotoViewerPinned,
                                        onBackToBrowser: {
                                            isPhotoViewerTabActive = false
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

                            if isWideLayout && isWideSideStudioVisible && !isFloatingStudio {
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
                                        isPhotoViewerTabActive = true
                                    },
                                    onOpenHistory: {
                                        showHistorySheet = true
                                    },
                                    onOpenTrash: {
                                        showTrashSheet = true
                                    },
                                    onClosePane: {
                                        withAnimation(.spring(response: 0.3, dampingFraction: 0.82)) {
                                            isWideSideStudioVisible = false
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
                                .frame(width: max(300, min(400, containerWidth * 0.36)))
                                .transition(.move(edge: .trailing).combined(with: .opacity))
                            }
                        }

                        if isFloatingVerticalTabs && isRetractableVerticalDrawerOpen {
                            HStack(spacing: 0) {
                                iosVerticalTabsSidebar(isFloating: true, canPin: canPinVerticalTabs)
                                    .frame(width: min(260, max(210, containerWidth - 40)))
                                    .frame(maxHeight: .infinity)
                                    .background(ThemeColors.panelSurface.opacity(0.97), in: RoundedRectangle(cornerRadius: 18, style: .continuous))
                                    .clipShape(RoundedRectangle(cornerRadius: 18, style: .continuous))
                                    .overlay(
                                        RoundedRectangle(cornerRadius: 18, style: .continuous)
                                            .strokeBorder(Color.white.opacity(0.16), lineWidth: 1)
                                    )
                                    .shadow(color: Color.black.opacity(0.55), radius: 22, x: 4, y: 6)
                                    .padding(10)

                                Spacer(minLength: 0)
                            }
                            .frame(maxWidth: .infinity, maxHeight: .infinity)
                            .background(
                                Color.black.opacity(0.32)
                                    .contentShape(Rectangle())
                                    .onTapGesture {
                                        withAnimation(.spring(response: 0.28, dampingFraction: 0.84)) {
                                            isRetractableVerticalDrawerOpen = false
                                        }
                                    }
                            )
                            .transition(.move(edge: .leading).combined(with: .opacity))
                        }

                        if isWideLayout && isWideSideStudioVisible && isFloatingStudio {
                            HStack(spacing: 0) {
                                Spacer(minLength: 0)

                                PrismSideStudioPane(
                                    activeStudioTab: $activeStudioTab,
                                    engine: engine,
                                    onOpenUrlInPrism: { url, title in
                                        openUrlInCurrentTab(url, title: title)
                                    },
                                    onOpenPhotoViewer: {
                                        isPhotoViewerTabActive = true
                                        isWideSideStudioVisible = false
                                    },
                                    onOpenHistory: {
                                        showHistorySheet = true
                                    },
                                    onOpenTrash: {
                                        showTrashSheet = true
                                    },
                                    onClosePane: {
                                        withAnimation(.spring(response: 0.3, dampingFraction: 0.82)) {
                                            isWideSideStudioVisible = false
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
                                .background(ThemeColors.panelSurface.opacity(0.96), in: RoundedRectangle(cornerRadius: 18, style: .continuous))
                                .clipShape(RoundedRectangle(cornerRadius: 18, style: .continuous))
                                .overlay(
                                    RoundedRectangle(cornerRadius: 18, style: .continuous)
                                        .strokeBorder(Color.white.opacity(0.16), lineWidth: 1)
                                )
                                .shadow(color: Color.black.opacity(0.55), radius: 22, x: -4, y: 6)
                                .padding(10)
                            }
                            .frame(maxWidth: .infinity, maxHeight: .infinity)
                            .background(
                                Color.black.opacity(0.32)
                                    .contentShape(Rectangle())
                                    .onTapGesture {
                                        withAnimation(.spring(response: 0.28, dampingFraction: 0.84)) {
                                            isWideSideStudioVisible = false
                                        }
                                    }
                            )
                            .transition(.move(edge: .trailing).combined(with: .opacity))
                        }
                    }
                    .frame(maxWidth: .infinity, maxHeight: .infinity)
                }

                // Ergonomic Bottom Thumb Liquid Glass Omnibox on Compact Phones
                if !isWideLayout {
                    compactBottomThumbOmnibox
                        .padding(.horizontal, 14)
                        .padding(.bottom, 10)
                }

                if let toast = engine.toastMessage {
                    Text(toast)
                        .font(.system(size: 12.5, weight: .semibold))
                        .foregroundColor(.white)
                        .padding(.horizontal, 14)
                        .padding(.vertical, 8)
                        .background(Color.black.opacity(0.86), in: Capsule())
                        .overlay(Capsule().strokeBorder(ThemeColors.accentCyan.opacity(0.45), lineWidth: 1))
                        .padding(.bottom, isWideLayout ? 24 : 74)
                        .transition(.move(edge: .bottom).combined(with: .opacity))
                }
            }
        }
        .onAppear {
            prismStore.consumePendingSharedItems()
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
        .sheet(isPresented: $showingStudioSheet) {
            PrismSideStudioPane(
                activeStudioTab: $activeStudioTab,
                engine: engine,
                onOpenUrlInPrism: { url, title in
                    openUrlInCurrentTab(url, title: title)
                },
                onOpenPhotoViewer: {
                    showingStudioSheet = false
                    isPhotoViewerTabActive = true
                },
                onOpenHistory: {
                    showingStudioSheet = false
                    showHistorySheet = true
                },
                onOpenTrash: {
                    showingStudioSheet = false
                    showTrashSheet = true
                },
                autoCloseOnOpen: true,
                onClosePane: {
                    showingStudioSheet = false
                }
            )
            .presentationDetents([.medium, .large])
            .presentationDragIndicator(.visible)
        }
        .sheet(isPresented: Binding(
            get: { engine.oauthPopupWebView != nil },
            set: { if !$0 { engine.oauthPopupWebView = nil } }
        )) {
            NavigationStack {
                Group {
                    if let popup = engine.oauthPopupWebView {
                        PrismHostedWebView(webView: popup)
                    }
                }
                .navigationTitle(engine.oauthPopupTitle)
                .navigationBarTitleDisplayMode(.inline)
                .toolbar {
                    ToolbarItem(placement: .cancellationAction) {
                        Button("Close") { engine.oauthPopupWebView = nil }
                    }
                }
            }
            .presentationDetents([.large])
        }
        .sheet(isPresented: $showingAddPinSheet) {
            addPinnedSiteSheet
        }
        .sheet(isPresented: $showHistorySheet) {
            iosHistorySheet
        }
        .sheet(isPresented: $showTrashSheet) {
            PrismVaultTrashSheetIOS(engine: engine)
        }
        .sheet(item: $inspectedImageInput) { input in
            PrismEphemeralImageInspectorSheetIOS(input: input)
        }
        .onChange(of: engine.pendingInspectImageRequest?.id) { _, _ in
            if let req = engine.pendingInspectImageRequest {
                engine.pendingInspectImageRequest = nil
                inspectedImageInput = req
            }
        }
        .background {
            Group {
                Button("") { isOmniboxFocused = true }
                    .keyboardShortcut("l", modifiers: [.command])
                Button("") { isPhotoViewerTabActive = false; prismStore.openNewTab(); omniboxText = ""; isOmniboxFocused = true }
                    .keyboardShortcut("t", modifiers: [.command])
                Button("") { isPhotoViewerTabActive = false; prismStore.openNewTab(isPrivate: true); omniboxText = ""; isOmniboxFocused = true }
                    .keyboardShortcut("n", modifiers: [.command, .shift])
                Button("") {
                    if prismStore.tabs.count > 1, let aid = prismStore.activeTabId { prismStore.closeTab(aid) }
                }
                .keyboardShortcut("w", modifiers: [.command])
                Button("") { if let reopened = prismStore.reopenLastClosedTab() { omniboxText = reopened.url } }
                    .keyboardShortcut("t", modifiers: [.command, .shift])
                Button("") { showHistorySheet = true }
                    .keyboardShortcut("y", modifiers: [.command])
                Button("") { if engine.canGoBack || engine.isReaderModeActive { engine.goBack() } }
                    .keyboardShortcut("[", modifiers: [.command])
                Button("") { if engine.canGoForward { engine.goForward() } }
                    .keyboardShortcut("]", modifiers: [.command])
                Button("") { engine.zoomIn() }
                    .keyboardShortcut("=", modifiers: [.command])
                Button("") { engine.zoomOut() }
                    .keyboardShortcut("-", modifiers: [.command])
                Button("") { engine.resetZoom() }
                    .keyboardShortcut("0", modifiers: [.command, .option])
                Button("") { toggleSaveCurrentUrlInVaultIOS() }
                    .keyboardShortcut("d", modifiers: [.command])
            }
            .frame(width: 0, height: 0)
            .opacity(0.001)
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
    }

    // MARK: - Compact Phone Top Bar & Bottom Liquid Glass Omnibox

    private var compactPhoneTopHeaderBar: some View {
        let skin = settingsService.settings.uiSkin
        let isLcars = skin.isLcars
        let p = LCARSPalette.forSkin(skin)
        return VStack(spacing: isLcars ? 4 : 0) {
        HStack(spacing: isLcars ? 6 : 8) {
            Button {
                if isLcars { LCARSSoundEngine.shared.play(.back) }
                onNavigateBack()
            } label: {
                if isLcars {
                    HStack(spacing: 3) {
                        Image(systemName: "chevron.left")
                            .font(.system(size: 11, weight: .black))
                        Text("BACK")
                            .font(.lcars(size: 11, weight: .bold))
                    }
                    .foregroundColor(p.textOnPill)
                    .padding(.horizontal, 10)
                    .frame(height: 30)
                    .background(
                        UnevenRoundedRectangle(topLeadingRadius: 15, bottomLeadingRadius: 15, bottomTrailingRadius: 3, topTrailingRadius: 3, style: .continuous)
                            .fill(p.primary)
                    )
                } else {
                    Image(systemName: "chevron.left")
                        .font(.system(size: 14, weight: .bold))
                        .foregroundColor(.white)
                        .frame(width: 34, height: 34)
                        .background(Circle().fill(Color.white.opacity(0.08)))
                        .overlay(Circle().strokeBorder(Color.white.opacity(0.12), lineWidth: 1))
                }
            }
            .buttonStyle(.plain)

            // Scrollable Tab Pills with Auto-Scroll & Sleep Indicator
            ScrollViewReader { proxy in
                ScrollView(.horizontal, showsIndicators: false) {
                    HStack(spacing: 6) {
                        if prismStore.isPhotoViewerPinned {
                            Button {
                                isPhotoViewerTabActive = true
                            } label: {
                                HStack(spacing: 4) {
                                    Image(systemName: "photo.on.rectangle.angled")
                                        .font(.system(size: 10, weight: .semibold))
                                        .foregroundColor(isPhotoViewerTabActive ? .black : ThemeColors.accentCyan)
                                    Text("Photos")
                                        .font(.system(size: 11.5, weight: .semibold))
                                        .foregroundColor(isPhotoViewerTabActive ? .black : .white.opacity(0.90))
                                        .lineLimit(1)
                                }
                                .padding(.horizontal, 9)
                                .padding(.vertical, 5)
                                .fixedSize(horizontal: true, vertical: false)
                                .background(isPhotoViewerTabActive ? ThemeColors.accentCyan : Color.white.opacity(0.08), in: Capsule())
                            }
                            .buttonStyle(.plain)
                            .contextMenu {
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
                            HStack(spacing: 5) {
                                Button {
                                    isPhotoViewerTabActive = false
                                    prismStore.selectTab(tab.id)
                                } label: {
                                    HStack(spacing: 4) {
                                        Image(systemName: tab.isPrivate ? "eyeglasses" : (tab.isStartPage ? "sparkles" : "globe"))
                                            .font(.system(size: 10, weight: .semibold))
                                            .foregroundColor(tab.isPrivate ? Color(hex: "#A855F7") : (isActive ? ThemeColors.accentCyan : ThemeColors.fgMutedDark))
                                        Text(tab.title.isEmpty ? "Tab" : tab.title)
                                            .font(.system(size: 11.5, weight: isActive ? .semibold : .medium))
                                            .foregroundColor(isActive ? .white : (tab.isHibernated ? .white.opacity(0.52) : .white.opacity(0.75)))
                                            .lineLimit(1)
                                            .frame(maxWidth: 96, alignment: .leading)
                                        if tab.isHibernated && !tab.isStartPage {
                                            Image(systemName: "moon.zzz")
                                                .font(.system(size: 9, weight: .semibold))
                                                .foregroundColor(.white.opacity(0.45))
                                        }
                                    }
                                }
                                .buttonStyle(.plain)

                                if prismStore.tabs.count > 1 && isActive {
                                    Button {
                                        prismStore.closeTab(tab.id)
                                    } label: {
                                        Image(systemName: "xmark")
                                            .font(.system(size: 9, weight: .bold))
                                            .foregroundColor(.white.opacity(0.55))
                                    }
                                    .buttonStyle(.plain)
                                }
                            }
                            .id(tab.id)
                            .padding(.horizontal, 9)
                            .padding(.vertical, 5)
                            .background(isActive ? ThemeColors.accentBlue.opacity(0.26) : Color.white.opacity(0.05), in: Capsule())
                            .contextMenu {
                                iosTabContextMenuItems(for: tab, isActive: isActive)
                            }
                        }
                    }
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

            // New Tab / Private Tab / Tools Menu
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
                        if let tab = prismStore.reopenLastClosedTab() {
                            omniboxText = tab.url
                        }
                    } label: {
                        Label("Reopen Closed Tab (\(lastClosed.domain.isEmpty ? lastClosed.title : lastClosed.domain))", systemImage: "arrow.uturn.backward.circle")
                    }
                }

                Divider()

                Button {
                    isPhotoViewerTabActive = true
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

                if !engine.currentURLString.isEmpty {
                    Divider()

                    Button {
                        engine.toggleReaderMode()
                    } label: {
                        Label(engine.isReaderModeActive ? "Exit Reader Mode" : "Reader Mode", systemImage: "doc.text.magnifyingglass")
                    }

                    Button {
                        isRegionCropMode.toggle()
                    } label: {
                        Label("Capture Visual Region", systemImage: "crop")
                    }

                    Button {
                        prismStore.togglePinSite(title: engine.pageTitle, url: engine.currentURLString)
                    } label: {
                        Label(prismStore.isPinned(url: engine.currentURLString) ? "Unpin from Speed Dial" : "Pin to Speed Dial", systemImage: "pin")
                    }

                    Button {
                        engine.openInSystemBrowser()
                    } label: {
                        Label("Open in Safari", systemImage: "safari")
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
                    Button { engine.zoomIn() } label: { Label("Zoom In", systemImage: "plus.magnifyingglass") }
                    Button { engine.zoomOut() } label: { Label("Zoom Out", systemImage: "minus.magnifyingglass") }
                    Button { engine.resetZoom() } label: { Label("Actual Size (100%)", systemImage: "1.magnifyingglass") }
                }

                Menu("Auto-Sleep Tabs (\(PrismTabState.shortSleepLabel(for: settingsService.settings.prismTabSleepMinutes)))") {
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
                    Label("Sleep Inactive Tabs (\(max(0, engine.liveWebViewCount - 1)) live)", systemImage: "moon.zzz")
                }
                .disabled(engine.liveWebViewCount <= 1)

                Divider()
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
            } label: {
                Image(systemName: "ellipsis.circle.fill")
                    .font(.system(size: 18, weight: .semibold))
                    .foregroundColor(.white.opacity(0.88))
                    .frame(width: 34, height: 34)
            }

            if let onToggleFullResearchMode = onToggleFullResearchMode {
                Button {
                    onToggleFullResearchMode()
                    if !isFullResearchModeExternal {
                        isWideSideStudioVisible = true
                    }
                } label: {
                    Image(systemName: isFullResearchModeExternal ? "arrow.down.right.and.arrow.up.left" : "rectangle.split.2x1.fill")
                        .font(.system(size: 13, weight: .semibold))
                        .foregroundColor(isFullResearchModeExternal ? ThemeColors.accentCyan : .white)
                        .frame(width: 32, height: 32)
                        .background(Color.white.opacity(0.08), in: Circle())
                }
                .buttonStyle(.plain)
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
                        engine.showToast("Subscribed in News!")
                    }
                } label: {
                    Image(systemName: subscribed ? "checkmark.circle.fill" : "dot.radiowaves.up.forward")
                        .font(.system(size: 12, weight: .bold))
                        .foregroundColor(Color(hex: "#10B981"))
                        .frame(width: 28, height: 28)
                        .background(Color(hex: "#10B981").opacity(subscribed ? 0.10 : 0.20), in: Circle())
                }
                .buttonStyle(.plain)
            }
        }
        if isLcars {
            LCARSSegmentedRule(palette: p, height: 3, label: "HOLO-VIEWER // PRISM", rightEndCap: true)
        }
        }
        .padding(.horizontal, 14)
        .padding(.vertical, 8)
    }

    @ViewBuilder
    private var compactBottomThumbOmnibox: some View {
        if engine.isBottomOmniboxCollapsed && !isOmniboxFocused && !engine.currentURLString.isEmpty {
            // Auto-Collapsed Minimal Domain Capsule on Downward Scroll
            Button {
                withAnimation(.spring(response: 0.3, dampingFraction: 0.82)) {
                    engine.isBottomOmniboxCollapsed = false
                }
            } label: {
                HStack(spacing: 6) {
                    Image(systemName: engine.isShieldActiveForCurrentDomain ? "shield.lefthalf.filled" : "globe")
                        .font(.system(size: 11, weight: .semibold))
                        .foregroundColor(ThemeColors.accentCyan)
                    Text(PrismSearchEngine.extractCleanDomain(from: engine.currentURLString))
                        .font(.system(size: 12, weight: .semibold))
                        .foregroundColor(.white.opacity(0.9))
                        .lineLimit(1)
                }
                .padding(.horizontal, 14)
                .padding(.vertical, 7)
                .background(ThemeColors.panelSurface.opacity(0.88), in: Capsule())
                .overlay(Capsule().strokeBorder(Color.white.opacity(0.16), lineWidth: 1))
            }
            .buttonStyle(.plain)
        } else {
            let isPrivate = prismStore.activeTab?.isPrivate == true
            let suggestions = isOmniboxFocused ? prismStore.omniboxSuggestions(for: omniboxText, limit: 5) : []
            VStack(spacing: 8) {
                if !suggestions.isEmpty {
                    omniboxSuggestionCard(suggestions)
                }

                HStack(spacing: 8) {
                Button {
                    engine.goBack()
                } label: {
                    Image(systemName: "chevron.left")
                        .font(.system(size: 13.5, weight: .bold))
                        .foregroundColor((engine.canGoBack || engine.isReaderModeActive) ? .white : .white.opacity(0.28))
                        .frame(width: 30, height: 30)
                }
                .buttonStyle(.plain)
                .disabled(!engine.canGoBack && !engine.isReaderModeActive)

                Button {
                    engine.toggleShieldForCurrentDomain()
                } label: {
                    Image(systemName: engine.isShieldActiveForCurrentDomain ? "shield.lefthalf.filled.badge.checkmark" : "shield.slash")
                        .font(.system(size: 13, weight: .semibold))
                        .foregroundColor(engine.isShieldActiveForCurrentDomain ? Color(hex: "#10B981") : ThemeColors.fgMutedDark)
                        .frame(width: 24, height: 24)
                }
                .buttonStyle(.plain)

                if isPrivate {
                    Image(systemName: "eyeglasses")
                        .font(.system(size: 11.5, weight: .bold))
                        .foregroundColor(Color(hex: "#A855F7"))
                        .frame(width: 20, height: 20)
                        .background(Color(hex: "#A855F7").opacity(0.18), in: Circle())
                        .fixedSize()
                }

                TextField("Search or enter URL...", text: $omniboxText)
                    .font(.system(size: 13.5))
                    .foregroundColor(.white)
                    .lineLimit(1)
                    .autocorrectionDisabled()
                    .textInputAutocapitalization(.never)
                    .keyboardType(.webSearch)
                    .submitLabel(.go)
                    .focused($isOmniboxFocused)
                    .onSubmit {
                        isOmniboxFocused = false
                        engine.loadOmniboxInput(omniboxText)
                    }

                if !engine.currentURLString.isEmpty && !isOmniboxFocused {
                    let isSavedInVault = prismStore.activeClip(matchingUrl: engine.currentURLString) != nil
                    Button {
                        toggleSaveCurrentUrlInVaultIOS()
                    } label: {
                        Image(systemName: isSavedInVault ? "bookmark.fill" : "bookmark")
                            .font(.system(size: 13.5, weight: .semibold))
                            .foregroundColor(isSavedInVault ? ThemeColors.accentCyan : .white.opacity(0.8))
                    }
                    .buttonStyle(.plain)

                    Button {
                        engine.reloadOrStop()
                    } label: {
                        Image(systemName: engine.isLoading ? "xmark" : "arrow.clockwise")
                            .font(.system(size: 12.5, weight: .semibold))
                            .foregroundColor(.white.opacity(0.8))
                    }
                    .buttonStyle(.plain)
                }

                // 1-Tap Studio Sheet Launcher (safeguarded against vertical stretching)
                Button {
                    isOmniboxFocused = false
                    showingStudioSheet = true
                } label: {
                    HStack(spacing: 4) {
                        Image(systemName: "sparkles")
                            .font(.system(size: 12, weight: .bold))
                        if !prismStore.clips.isEmpty {
                            Text("\(prismStore.clips.count)")
                                .font(.system(size: 10.5, weight: .bold, design: .rounded))
                                .lineLimit(1)
                        }
                    }
                    .fixedSize(horizontal: true, vertical: false)
                    .foregroundColor(.black)
                    .padding(.horizontal, 10)
                    .frame(height: 30)
                    .background(ThemeColors.accentCyan, in: Capsule())
                }
                .buttonStyle(.plain)
            }
            .padding(.horizontal, 10)
            .frame(height: 44)
            .background(ThemeColors.panelCanvas.opacity(0.94), in: Capsule())
            .overlay(
                Capsule().strokeBorder(
                    isOmniboxFocused
                    ? ThemeColors.accentCyan.opacity(0.65)
                    : (isPrivate ? Color(hex: "#A855F7").opacity(0.55) : Color.white.opacity(0.16)),
                    lineWidth: 1
                )
            )
            .shadow(color: Color.black.opacity(0.45), radius: 14, x: 0, y: 6)
            .gesture(
                DragGesture(minimumDistance: 28, coordinateSpace: .local)
                    .onEnded { value in
                        guard !isOmniboxFocused,
                              abs(value.translation.width) > 48,
                              abs(value.translation.height) < 38,
                              prismStore.tabs.count > 1 else { return }
                        if value.translation.width < 0 {
                            prismStore.selectNextTab()
                        } else {
                            prismStore.selectPreviousTab()
                        }
                        if settingsService.settings.hapticsEnabled {
                            UIImpactFeedbackGenerator(style: .light).impactOccurred()
                        }
                    }
            )
            }
        }
    }

    // MARK: - Unfolded Foldable / Tablet Top Bar (`SimulaDuo`)

    private var iosActiveTabIndex: Int? {
        guard let activeId = prismStore.activeTabId else { return nil }
        return prismStore.tabs.firstIndex(where: { $0.id == activeId })
    }

    private func wideTopHeaderBar(
        containerWidth: CGFloat,
        isSpaciousBar: Bool,
        useVerticalTabs: Bool,
        isFixedVerticalTabs: Bool,
        isFloatingVerticalTabs: Bool
    ) -> some View {
        let isPrivate = prismStore.activeTab?.isPrivate == true
        let skin = settingsService.settings.uiSkin
        let isLcars = skin.isLcars
        let p = LCARSPalette.forSkin(skin)
        return VStack(spacing: 6) {
            HStack(spacing: 6) {
                Button {
                    if isLcars { LCARSSoundEngine.shared.play(.back) }
                    onNavigateBack()
                } label: {
                    if isLcars {
                        HStack(spacing: 3) {
                            Image(systemName: "chevron.left")
                                .font(.system(size: 11, weight: .black))
                            Text("BACK")
                                .font(.lcars(size: 11, weight: .bold))
                        }
                        .foregroundColor(p.textOnPill)
                        .padding(.horizontal, 10)
                        .frame(height: 30)
                        .background(
                            UnevenRoundedRectangle(topLeadingRadius: 15, bottomLeadingRadius: 15, bottomTrailingRadius: 3, topTrailingRadius: 3, style: .continuous)
                                .fill(p.primary)
                        )
                    } else {
                        Image(systemName: "chevron.left")
                            .font(.system(size: 13.5, weight: .bold))
                            .foregroundColor(.white)
                            .frame(width: 30, height: 30)
                            .background(Circle().fill(Color.white.opacity(0.08)))
                    }
                }
                .buttonStyle(.plain)

                // Vertical Tabs Toggle / Retractable Drawer Trigger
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
                            .font(.system(size: 12.5, weight: .semibold))
                        if isFloatingVerticalTabs && !isRetractableVerticalDrawerOpen {
                            Text("\(prismStore.tabs.count)")
                                .font(.system(size: 10, weight: .bold, design: .rounded))
                                .lineLimit(1)
                        }
                    }
                    .fixedSize(horizontal: true, vertical: false)
                    .foregroundColor(useVerticalTabs ? ThemeColors.accentCyan : .white.opacity(0.85))
                    .padding(.horizontal, (isFloatingVerticalTabs && !isRetractableVerticalDrawerOpen) ? 8 : 0)
                    .frame(minWidth: 30, minHeight: 30)
                    .frame(height: 30)
                    .background(
                        (useVerticalTabs ? ThemeColors.accentCyan.opacity(0.16) : Color.white.opacity(0.08)),
                        in: Capsule()
                    )
                }
                .buttonStyle(.plain)

                Button { engine.goBack() } label: {
                    Image(systemName: "arrow.left")
                        .font(.system(size: 12.5, weight: .semibold))
                        .foregroundColor(engine.canGoBack ? .white : .white.opacity(0.28))
                        .frame(width: 28, height: 28)
                }
                .buttonStyle(.plain)
                .disabled(!engine.canGoBack)

                Button { engine.reloadOrStop() } label: {
                    Image(systemName: engine.isLoading ? "xmark" : "arrow.clockwise")
                        .font(.system(size: 12.5, weight: .semibold))
                        .foregroundColor(.white.opacity(0.85))
                        .frame(width: 28, height: 28)
                }
                .buttonStyle(.plain)

                // Omnibox (strict single-line 34pt capsule)
                HStack(spacing: 6) {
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
                            .frame(width: 20, height: 20)
                    }
                    .fixedSize()

                    Button {
                        engine.toggleShieldForCurrentDomain()
                    } label: {
                        Image(systemName: engine.isShieldActiveForCurrentDomain ? "shield.lefthalf.filled.badge.checkmark" : "shield.slash")
                            .font(.system(size: 12, weight: .semibold))
                            .foregroundColor(engine.isShieldActiveForCurrentDomain ? Color(hex: "#10B981") : ThemeColors.fgMutedDark)
                            .frame(width: 20, height: 20)
                    }
                    .buttonStyle(.plain)
                    .fixedSize()

                    if isPrivate {
                        Image(systemName: "eyeglasses")
                            .font(.system(size: 11.5, weight: .bold))
                            .foregroundColor(Color(hex: "#A855F7"))
                            .frame(width: 20, height: 20)
                            .background(Color(hex: "#A855F7").opacity(0.18), in: Circle())
                            .fixedSize()
                    }

                    TextField("Search or enter URL...", text: $omniboxText)
                        .font(.system(size: 13))
                        .foregroundColor(.white)
                        .lineLimit(1)
                        .frame(minWidth: 60, maxWidth: .infinity)
                        .autocorrectionDisabled()
                        .textInputAutocapitalization(.never)
                        .submitLabel(.go)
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
                            arrowEdge: .top
                        ) {
                            omniboxSuggestionCard(prismStore.omniboxSuggestions(for: omniboxText, limit: 6))
                                .frame(minWidth: 320, maxWidth: 380)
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
                            Image(systemName: subscribed ? "checkmark.circle.fill" : "dot.radiowaves.up.forward")
                                .font(.system(size: 11, weight: .bold))
                                .foregroundColor(Color(hex: "#10B981"))
                                .frame(width: 22, height: 22)
                                .background(Color(hex: "#10B981").opacity(subscribed ? 0.10 : 0.20), in: Circle())
                        }
                        .buttonStyle(.plain)
                        .fixedSize()
                    }

                    if !engine.currentURLString.isEmpty {
                        let pinned = prismStore.isPinned(url: engine.currentURLString)
                        Button {
                            prismStore.togglePinSite(title: engine.pageTitle, url: engine.currentURLString)
                            engine.showToast(pinned ? "Removed from Speed Dial" : "Pinned to Speed Dial")
                        } label: {
                            Image(systemName: pinned ? "pin.fill" : "pin")
                                .font(.system(size: 11.5, weight: .semibold))
                                .foregroundColor(pinned ? Color(hex: "#FFD166") : .white.opacity(0.55))
                                .frame(width: 20, height: 20)
                        }
                        .buttonStyle(.plain)
                        .fixedSize()
                    }
                }
                .padding(.horizontal, 10)
                .frame(height: 34)
                .frame(minWidth: 120, maxWidth: .infinity)
                .layoutPriority(1)
                .background(Color.white.opacity(0.08), in: Capsule())
                .overlay(
                    Capsule().strokeBorder(
                        isOmniboxFocused
                        ? ThemeColors.accentCyan.opacity(0.65)
                        : (isPrivate ? Color(hex: "#A855F7").opacity(0.55) : Color.white.opacity(0.14)),
                        lineWidth: 1
                    )
                )

                if isSpaciousBar && !engine.currentURLString.isEmpty {
                    let isSavedInVault = prismStore.activeClip(matchingUrl: engine.currentURLString) != nil
                    Button {
                        toggleSaveCurrentUrlInVaultIOS()
                    } label: {
                        Image(systemName: isSavedInVault ? "bookmark.fill" : "bookmark")
                            .font(.system(size: 12.5, weight: .semibold))
                            .foregroundColor(isSavedInVault ? ThemeColors.accentCyan : .white.opacity(0.8))
                            .frame(width: 30, height: 30)
                            .background(Color.white.opacity(0.08), in: Circle())
                    }
                    .buttonStyle(.plain)

                    Button {
                        engine.toggleReaderMode()
                    } label: {
                        Image(systemName: engine.isReaderModeActive ? "doc.richtext.fill" : "doc.text.magnifyingglass")
                            .font(.system(size: 12.5, weight: .semibold))
                            .foregroundColor(engine.isReaderModeActive ? ThemeColors.accentCyan : .white)
                            .frame(width: 30, height: 30)
                            .background(Color.white.opacity(0.08), in: Circle())
                    }
                    .buttonStyle(.plain)

                    Button {
                        isRegionCropMode.toggle()
                    } label: {
                        Image(systemName: "crop")
                            .font(.system(size: 12.5, weight: .semibold))
                            .foregroundColor(isRegionCropMode ? Color(hex: "#10B981") : .white)
                            .frame(width: 30, height: 30)
                            .background(Color.white.opacity(0.08), in: Circle())
                    }
                    .buttonStyle(.plain)
                }

                if let onToggleFullResearchMode = onToggleFullResearchMode {
                    Button {
                        onToggleFullResearchMode()
                        if !isFullResearchModeExternal {
                            isWideSideStudioVisible = true
                        }
                    } label: {
                        Image(systemName: isFullResearchModeExternal ? "arrow.down.right.and.arrow.up.left" : "rectangle.split.2x1.fill")
                            .font(.system(size: 12.5, weight: .semibold))
                            .foregroundColor(isFullResearchModeExternal ? ThemeColors.accentCyan : .white)
                            .frame(width: 30, height: 30)
                            .background(Color.white.opacity(0.08), in: Circle())
                    }
                    .buttonStyle(.plain)
                }

                Button {
                    withAnimation(.spring(response: 0.3, dampingFraction: 0.82)) {
                        isWideSideStudioVisible.toggle()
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
                        .foregroundColor(isWideSideStudioVisible ? .black : .white)
                        .padding(.horizontal, 10)
                        .frame(height: 30)
                        .background(isWideSideStudioVisible ? ThemeColors.accentCyan : Color.white.opacity(0.10), in: Capsule())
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
                        .foregroundColor(isWideSideStudioVisible ? .black : .white)
                        .padding(.horizontal, 9)
                        .frame(height: 30)
                        .background(isWideSideStudioVisible ? ThemeColors.accentCyan : Color.white.opacity(0.10), in: Capsule())
                    }
                }
                .buttonStyle(.plain)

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
                            if let tab = prismStore.reopenLastClosedTab() {
                                omniboxText = tab.url
                            }
                        } label: {
                            Label("Reopen Closed Tab", systemImage: "arrow.uturn.backward.circle")
                        }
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

                    Menu("Auto-Sleep Tabs (\(PrismTabState.shortSleepLabel(for: settingsService.settings.prismTabSleepMinutes)))") {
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
                        Label("Sleep Inactive Tabs (\(max(0, engine.liveWebViewCount - 1)) live)", systemImage: "moon.zzz")
                    }
                    .disabled(engine.liveWebViewCount <= 1)

                    Toggle(isOn: Binding(
                        get: { settingsService.settings.prismOpenNewTabsInBackground },
                        set: { val in settingsService.update { $0.prismOpenNewTabsInBackground = val } }
                    )) {
                        Label("Open New Tabs in Background", systemImage: "rectangle.stack")
                    }

                    Menu("Page Zoom (\(Int(round(engine.pageZoom * 100)))%)") {
                        Button { engine.zoomIn() } label: { Label("Zoom In", systemImage: "plus.magnifyingglass") }
                        Button { engine.zoomOut() } label: { Label("Zoom Out", systemImage: "minus.magnifyingglass") }
                        Button { engine.resetZoom() } label: { Label("Actual Size (100%)", systemImage: "1.magnifyingglass") }
                    }

                    Divider()

                    if !isSpaciousBar && !engine.currentURLString.isEmpty {
                        let isSavedInVault = prismStore.activeClip(matchingUrl: engine.currentURLString) != nil
                        Button {
                            toggleSaveCurrentUrlInVaultIOS()
                        } label: {
                            Label(isSavedInVault ? "Remove Link from Vault" : "Save Link to Vault", systemImage: isSavedInVault ? "bookmark.slash" : "bookmark.fill")
                        }

                        Button {
                            engine.toggleReaderMode()
                        } label: {
                            Label(engine.isReaderModeActive ? "Exit Reader Mode" : "Reader Mode", systemImage: "doc.text.magnifyingglass")
                        }

                        Button {
                            isRegionCropMode.toggle()
                        } label: {
                            Label("Capture Visual Region", systemImage: "crop")
                        }

                        Button {
                            prismStore.togglePinSite(title: engine.pageTitle, url: engine.currentURLString)
                        } label: {
                            Label(prismStore.isPinned(url: engine.currentURLString) ? "Unpin from Speed Dial" : "Pin to Speed Dial", systemImage: "pin")
                        }

                        Divider()
                    }

                    if !engine.currentURLString.isEmpty {
                        Button {
                            engine.openInSystemBrowser()
                        } label: {
                            Label("Open in Safari", systemImage: "safari")
                        }
                        Divider()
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
                } label: {
                    Image(systemName: "ellipsis")
                        .font(.system(size: 13, weight: .bold))
                        .foregroundColor(.white.opacity(0.88))
                        .frame(width: 30, height: 30)
                        .background(Color.white.opacity(0.08), in: Circle())
                }
            }
            .padding(.horizontal, 12)
            .padding(.top, 8)
            .clipped()

            // Wide Horizontal Tab Strip (hidden when Vertical Tabs is enabled to reclaim height)
            if !useVerticalTabs {
                ScrollViewReader { proxy in
                    HStack(spacing: 6) {
                        if prismStore.tabs.count > 1 {
                            let canPrev = (iosActiveTabIndex ?? 0) > 0
                            Button {
                                prismStore.selectPreviousTab()
                            } label: {
                                Image(systemName: "chevron.left")
                                    .font(.system(size: 10.5, weight: .bold))
                                    .foregroundColor(canPrev ? .white.opacity(0.85) : .white.opacity(0.24))
                                    .frame(width: 24, height: 24)
                                    .background(Color.white.opacity(0.07), in: Circle())
                            }
                            .buttonStyle(.plain)
                            .disabled(!canPrev)
                        }

                        ScrollView(.horizontal, showsIndicators: false) {
                            HStack(spacing: 6) {
                                if prismStore.isPhotoViewerPinned {
                                    Button {
                                        isPhotoViewerTabActive = true
                                    } label: {
                                        HStack(spacing: 4) {
                                            Image(systemName: "photo.on.rectangle.angled")
                                                .font(.system(size: 10, weight: .semibold))
                                                .foregroundColor(isPhotoViewerTabActive ? .black : ThemeColors.accentCyan)
                                            Text("Photos")
                                                .font(.system(size: 11.5, weight: .semibold))
                                                .foregroundColor(isPhotoViewerTabActive ? .black : .white.opacity(0.90))
                                                .lineLimit(1)
                                        }
                                        .padding(.horizontal, 10)
                                        .padding(.vertical, 5)
                                        .fixedSize(horizontal: true, vertical: false)
                                        .background(isPhotoViewerTabActive ? ThemeColors.accentCyan : Color.white.opacity(0.08), in: Capsule())
                                    }
                                    .buttonStyle(.plain)
                                    .contextMenu {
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
                                    let tabIcon = tab.isPrivate ? "eyeglasses" : (tab.isStartPage ? "sparkles" : "globe")
                                    let tabIconColor: Color = tab.isPrivate ? Color(hex: "#A855F7") : (isActive ? ThemeColors.accentCyan : ThemeColors.fgMutedDark)
                                    let tabTitleColor: Color = isActive ? .white : (tab.isHibernated ? .white.opacity(0.52) : .white.opacity(0.75))
                                    HStack(spacing: 5) {
                                        Button {
                                            isPhotoViewerTabActive = false
                                            prismStore.selectTab(tab.id)
                                            if matchingClip != nil {
                                                prismStore.focusVaultClipIfPresent(forUrl: tab.url)
                                                if isWideSideStudioVisible { activeStudioTab = .vault }
                                            }
                                        } label: {
                                            HStack(spacing: 4) {
                                                Image(systemName: tabIcon)
                                                    .font(.system(size: 10, weight: .semibold))
                                                    .foregroundColor(tabIconColor)

                                                Text(tab.title.isEmpty ? "Tab" : tab.title)
                                                    .font(.system(size: 11.5, weight: isActive ? .semibold : .medium))
                                                    .foregroundColor(tabTitleColor)
                                                    .lineLimit(1)
                                                    .frame(maxWidth: 130, alignment: .leading)

                                                if matchingClip != nil {
                                                    Image(systemName: "bookmark.fill")
                                                        .font(.system(size: 9, weight: .bold))
                                                        .foregroundColor(ThemeColors.accentCyan)
                                                }

                                                if tab.isHibernated && !tab.isStartPage {
                                                    Image(systemName: "moon.zzz")
                                                        .font(.system(size: 9.5, weight: .semibold))
                                                        .foregroundColor(.white.opacity(0.45))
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
                                    .background(isActive ? ThemeColors.accentBlue.opacity(0.24) : Color.white.opacity(0.05), in: Capsule())
                                    .onDrag {
                                        draggingTabId = tab.id
                                        return NSItemProvider(object: tab.id.uuidString as NSString)
                                    }
                                    .onDrop(of: [UTType.text], delegate: PrismTabDropDelegateIOS(
                                        targetTabId: tab.id,
                                        draggingTabId: $draggingTabId,
                                        onReorder: { fromId, toId in
                                            withAnimation(.easeInOut(duration: 0.16)) {
                                                prismStore.moveTab(id: fromId, beforeTargetId: toId)
                                            }
                                        }
                                    ))
                                    .contextMenu {
                                        iosTabContextMenuItems(for: tab, isActive: isActive)
                                    }
                                }
                            }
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
                            let canNext = ((iosActiveTabIndex ?? 0) + 1) < prismStore.tabs.count
                            Button {
                                prismStore.selectNextTab()
                            } label: {
                                Image(systemName: "chevron.right")
                                    .font(.system(size: 10.5, weight: .bold))
                                    .foregroundColor(canNext ? .white.opacity(0.85) : .white.opacity(0.24))
                                    .frame(width: 24, height: 24)
                                    .background(Color.white.opacity(0.07), in: Circle())
                            }
                            .buttonStyle(.plain)
                            .disabled(!canNext)
                        }

                        Button {
                            prismStore.openNewTab()
                            omniboxText = ""
                        } label: {
                            Image(systemName: "plus")
                                .font(.system(size: 11, weight: .bold))
                                .foregroundColor(.white)
                                .frame(width: 24, height: 24)
                                .background(Color.white.opacity(0.08), in: Circle())
                        }
                        .buttonStyle(.plain)

                        Button {
                            prismStore.openNewTab(isPrivate: true)
                            omniboxText = ""
                        } label: {
                            Image(systemName: "eyeglasses")
                                .font(.system(size: 11, weight: .bold))
                                .foregroundColor(Color(hex: "#A855F7"))
                                .frame(width: 24, height: 24)
                                .background(Color(hex: "#A855F7").opacity(0.15), in: Circle())
                        }
                        .buttonStyle(.plain)
                    }
                    .padding(.horizontal, 14)
                    .padding(.bottom, 6)
                }
            }
        }
    }

    @ViewBuilder
    private func iosTabContextMenuItems(for tab: PrismTabState, isActive: Bool) -> some View {
        Button {
            prismStore.duplicateTab(tab.id)
        } label: {
            Label("Duplicate Tab", systemImage: "plus.square.on.square")
        }

        Button {
            prismStore.openNewTab()
        } label: {
            Label("New Tab", systemImage: "plus")
        }

        Button {
            prismStore.openNewTab(isPrivate: true)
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

    private func iosVerticalTabsSidebar(isFloating: Bool, canPin: Bool) -> some View {
        VStack(spacing: 0) {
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
                            .frame(width: 26, height: 26)
                            .background(Color.white.opacity(0.08), in: Circle())
                    }
                    .buttonStyle(.plain)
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
                        .frame(width: 26, height: 26)
                        .background(Color.white.opacity(0.08), in: Circle())
                }
                .buttonStyle(.plain)

                if isFloating {
                    Button {
                        withAnimation(.spring(response: 0.28, dampingFraction: 0.84)) {
                            isRetractableVerticalDrawerOpen = false
                        }
                    } label: {
                        Image(systemName: "xmark")
                            .font(.system(size: 10.5, weight: .bold))
                            .foregroundColor(.white.opacity(0.8))
                            .frame(width: 26, height: 26)
                            .background(Color.white.opacity(0.08), in: Circle())
                    }
                    .buttonStyle(.plain)
                }
            }
            .padding(.horizontal, 10)
            .padding(.vertical, 9)

            Rectangle().fill(Color.white.opacity(0.08)).frame(height: 1)

            ScrollViewReader { proxy in
                ScrollView(.vertical, showsIndicators: false) {
                    LazyVStack(spacing: 4) {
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
                                .background(isPhotoViewerTabActive ? ThemeColors.accentCyan : Color.white.opacity(0.06), in: RoundedRectangle(cornerRadius: 10, style: .continuous))
                                .overlay(
                                    RoundedRectangle(cornerRadius: 10, style: .continuous)
                                        .strokeBorder(isPhotoViewerTabActive ? ThemeColors.accentCyan : ThemeColors.accentCyan.opacity(0.28), lineWidth: 1)
                                )
                            }
                            .buttonStyle(.plain)
                            .contextMenu {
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
                                        if isWideSideStudioVisible { activeStudioTab = .vault }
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
                                        }

                                        if tab.isHibernated && !tab.isStartPage {
                                            Image(systemName: "moon.zzz")
                                                .font(.system(size: 10, weight: .semibold))
                                                .foregroundColor(.white.opacity(0.42))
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
                            .contentShape(RoundedRectangle(cornerRadius: 10, style: .continuous))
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
                            .onDrag {
                                draggingTabId = tab.id
                                return NSItemProvider(object: tab.id.uuidString as NSString)
                            }
                            .onDrop(of: [UTType.text], delegate: PrismTabDropDelegateIOS(
                                targetTabId: tab.id,
                                draggingTabId: $draggingTabId,
                                onReorder: { fromId, toId in
                                    withAnimation(.easeInOut(duration: 0.16)) {
                                        prismStore.moveTab(id: fromId, beforeTargetId: toId)
                                    }
                                }
                            ))
                            .contextMenu {
                                iosTabContextMenuItems(for: tab, isActive: isActive)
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

            HStack(spacing: 6) {
                Button {
                    prismStore.openNewTab()
                    omniboxText = ""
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
                    .frame(height: 28)
                    .background(ThemeColors.accentCyan, in: Capsule())
                }
                .buttonStyle(.plain)

                Button {
                    prismStore.openNewTab(isPrivate: true)
                    omniboxText = ""
                    if isFloating {
                        isRetractableVerticalDrawerOpen = false
                    }
                } label: {
                    Image(systemName: "eyeglasses")
                        .font(.system(size: 11, weight: .bold))
                        .foregroundColor(Color(hex: "#A855F7"))
                        .frame(width: 28, height: 28)
                        .background(Color(hex: "#A855F7").opacity(0.16), in: Circle())
                }
                .buttonStyle(.plain)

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
                    .frame(height: 28)
                    .background(Color.white.opacity(0.08), in: Capsule())
                }
            }
            .padding(8)
        }
        .background(ThemeColors.panelCanvas.opacity(isFloating ? 0.0 : 0.72))
    }

    // MARK: - Main Canvas & Floating Overlays

    @ViewBuilder
    private func mainWebOrStartCanvas(isWideLayout: Bool) -> some View {
        if prismStore.activeTab?.isStartPage ?? true {
            prismStartPageView(isWideLayout: isWideLayout)
        } else if engine.isReaderModeActive {
            ZStack {
                if engine.isExtractingReader {
                    VStack(spacing: 12) {
                        ProgressView().tint(ThemeColors.accentCyan)
                        Text("Extracting Distraction-Free View...")
                            .font(.system(size: 13, weight: .medium))
                            .foregroundColor(ThemeColors.fgMutedDark)
                    }
                } else if let article = engine.extractedReaderArticle {
                    ArticleWebView(article: article, isDark: true, fontSizeMultiplier: 1.0)
                }
            }
        } else {
            GeometryReader { webGeo in
                ZStack(alignment: .topLeading) {
                    PrismHostedWebView(webView: engine.activeWebView)
                        .frame(maxWidth: .infinity, maxHeight: .infinity)

                    if let sel = engine.selectionState {
                        floatingSelectionPill(sel: sel, in: webGeo.size, isWideLayout: isWideLayout)
                    }

                    if let img = engine.imageCandidate {
                        quickImageSaveBanner(img)
                    }

                    if isRegionCropMode {
                        regionCropOverlay(in: webGeo.size)
                    }
                }
            }
        }
    }

    private func prismStartPageView(isWideLayout: Bool) -> some View {
        let skin = settingsService.settings.uiSkin
        let isLcars = skin.isLcars
        let p = LCARSPalette.forSkin(skin)
        return ScrollView(.vertical, showsIndicators: false) {
            VStack(alignment: .leading, spacing: 22) {
                if isLcars {
                    LCARSSegmentedRule(palette: p, height: 3, label: "PRISM // NEW TAB", rightEndCap: true)
                }
                if let candidate = prismStore.clipboardCandidateUrl {
                    HStack(spacing: 10) {
                        Image(systemName: "doc.on.clipboard.fill")
                            .foregroundColor(isLcars ? p.primary : ThemeColors.accentCyan)
                        VStack(alignment: .leading, spacing: 2) {
                            Text(isLcars ? "COPIED LINK DETECTED" : "Copied Link Detected")
                                .font(isLcars ? .lcars(size: 12.5, weight: .bold) : .system(size: 12.5, weight: .bold))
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
                        .font(isLcars ? .lcars(size: 11.5, weight: .bold) : .system(size: 12, weight: .bold))
                        .foregroundColor(isLcars ? p.textOnPill : .black)
                        .padding(.horizontal, 12)
                        .padding(.vertical, 6)
                        .background(isLcars ? p.primary : ThemeColors.accentCyan, in: Capsule())
                        .buttonStyle(.plain)

                        Button(isLcars ? "CLIP" : "Clip") {
                            if isLcars { LCARSSoundEngine.shared.play(.confirm) }
                            let target = candidate
                            prismStore.dismissClipboardCandidate()
                            prismStore.saveLinkClip(url: target, title: PrismSearchEngine.extractCleanDomain(from: target))
                            engine.showToast("Saved Clipboard Link")
                        }
                        .font(isLcars ? .lcars(size: 11.5, weight: .bold) : .system(size: 12, weight: .semibold))
                        .foregroundColor(isLcars ? p.textOnPill : .white)
                        .padding(.horizontal, 10)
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

                // Speed Dial
                VStack(alignment: .leading, spacing: 12) {
                    HStack {
                        Label(isLcars ? "PINNED SPEED DIAL" : "Pinned Speed Dial", systemImage: "pin.fill")
                            .font(isLcars ? .lcars(size: 14, weight: .bold) : .system(size: 14, weight: .bold, design: .rounded))
                            .foregroundColor(isLcars ? p.secondary : .white)
                        Spacer()
                        Button {
                            if isLcars { LCARSSoundEngine.shared.play(.tap) }
                            newPinTitle = ""
                            newPinUrl = ""
                            showingAddPinSheet = true
                        } label: {
                            Label(isLcars ? "ADD" : "Add", systemImage: "plus")
                                .font(isLcars ? .lcars(size: 11.5, weight: .bold) : .system(size: 12, weight: .semibold))
                                .foregroundColor(isLcars ? p.textOnPill : ThemeColors.accentCyan)
                                .padding(.horizontal, isLcars ? 10 : 0)
                                .padding(.vertical, isLcars ? 4 : 0)
                                .background {
                                    if isLcars {
                                        Capsule().fill(p.primary)
                                    }
                                }
                        }
                        .buttonStyle(.plain)
                    }

                    LazyVGrid(columns: [GridItem(.adaptive(minimum: 135), spacing: 10)], spacing: 10) {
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
                                            .font(.system(size: 13, weight: .semibold))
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

                if !prismStore.clips.isEmpty {
                    VStack(alignment: .leading, spacing: 10) {
                        HStack {
                            Label("Recent Vault Clippings", systemImage: "tray.full.fill")
                                .font(.system(size: 14, weight: .bold, design: .rounded))
                                .foregroundColor(.white)
                            Spacer()
                            Button("All Clips →") {
                                activeStudioTab = .vault
                                if isWideLayout {
                                    isWideSideStudioVisible = true
                                } else {
                                    showingStudioSheet = true
                                }
                            }
                            .font(.system(size: 12, weight: .semibold))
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

                                    VStack(alignment: .leading, spacing: 2) {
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
                                }
                                .padding(12)
                                .background(Color.white.opacity(0.05), in: RoundedRectangle(cornerRadius: 14))
                            }
                            .buttonStyle(.plain)
                        }
                    }
                }
            }
            .padding(.horizontal, 18)
            .padding(.top, 18)
            .padding(.bottom, isWideLayout ? 32 : 96)
        }
    }

    private func floatingSelectionPill(sel: PrismSelectionOverlayState, in size: CGSize, isWideLayout: Bool) -> some View {
        let clampedX = max(135, min(size.width - 135, sel.centerX))
        let targetY = sel.topY > 68 ? (sel.topY - 34) : min(size.height - 90, sel.bottomY + 34)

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
                Label("Quote", systemImage: "text.quote")
                    .font(.system(size: 11.5, weight: .bold))
                    .foregroundColor(.black)
                    .padding(.horizontal, 9)
                    .padding(.vertical, 6)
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
                engine.showToast("Sent to TagDoS (#prism)")
            } label: {
                Label("TagDoS", systemImage: "checklist")
                    .font(.system(size: 11.5, weight: .semibold))
                    .foregroundColor(Color(hex: "#FFB300"))
                    .padding(.horizontal, 8)
                    .padding(.vertical, 6)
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
                Label("Poesis", systemImage: "text.book.closed.fill")
                    .font(.system(size: 11.5, weight: .semibold))
                    .foregroundColor(Color(hex: "#C4B5FD"))
                    .padding(.horizontal, 8)
                    .padding(.vertical, 6)
                    .background(Color.white.opacity(0.10), in: Capsule())
            }
            .buttonStyle(.plain)

            Button {
                let text = sel.text
                engine.selectionState = nil
                activeStudioTab = .copilot
                if isWideLayout {
                    isWideSideStudioVisible = true
                } else {
                    showingStudioSheet = true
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
                }
            } label: {
                Label("Explain", systemImage: "sparkles")
                    .font(.system(size: 11.5, weight: .semibold))
                    .foregroundColor(Color(hex: "#A855F7"))
                    .padding(.horizontal, 8)
                    .padding(.vertical, 6)
                    .background(Color.white.opacity(0.10), in: Capsule())
            }
            .buttonStyle(.plain)
        }
        .padding(5)
        .background(ThemeColors.panelSurface.opacity(0.96), in: Capsule())
        .overlay(Capsule().strokeBorder(Color.white.opacity(0.22), lineWidth: 1))
        .shadow(color: Color.black.opacity(0.45), radius: 12, x: 0, y: 4)
        .position(x: clampedX, y: targetY)
    }

    private func quickImageSaveBanner(_ img: PrismImageCandidate) -> some View {
        HStack(spacing: 10) {
            Image(systemName: "photo.badge.plus")
                .foregroundColor(Color(hex: "#10B981"))
            Text("Save Image to Prism Vault?")
                .font(.system(size: 12.5, weight: .semibold))
                .foregroundColor(.white)
                .lineLimit(1)
            Button("Save") {
                let captured = img
                engine.imageCandidate = nil
                Task {
                    await engine.saveImageToVault(
                        srcUrl: captured.src,
                        alt: captured.alt.isEmpty ? engine.pageTitle : captured.alt
                    )
                }
            }
            .font(.system(size: 12, weight: .bold))
            .foregroundColor(.black)
            .padding(.horizontal, 11)
            .padding(.vertical, 6)
            .background(Color(hex: "#10B981"), in: Capsule())
            .buttonStyle(.plain)

            Button {
                engine.imageCandidate = nil
            } label: {
                Image(systemName: "xmark")
                    .font(.system(size: 11, weight: .bold))
                    .foregroundColor(.white.opacity(0.65))
            }
            .buttonStyle(.plain)
        }
        .padding(10)
        .background(ThemeColors.panelSurface.opacity(0.95), in: Capsule())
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
                            if cropDragStart == nil { cropDragStart = val.startLocation }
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
                Text("Drag region to capture")
                    .font(.system(size: 12.5, weight: .semibold))
                    .foregroundColor(.white)
                Button("Cancel") {
                    isRegionCropMode = false
                    cropDragStart = nil
                    cropDragCurrent = nil
                }
                .font(.system(size: 12, weight: .bold))
                .foregroundColor(ThemeColors.accentCyan)
                .buttonStyle(.plain)
            }
            .padding(.horizontal, 14)
            .padding(.vertical, 8)
            .background(Color.black.opacity(0.86), in: Capsule())
            .padding(.top, 12)
        }
    }

    private var addPinnedSiteSheet: some View {
        let skin = settingsService.settings.uiSkin
        let isLcars = skin.isLcars
        let p = LCARSPalette.forSkin(skin)
        return NavigationStack {
            VStack(alignment: .leading, spacing: 14) {
                if isLcars {
                    LCARSSegmentedRule(palette: p, height: 3, label: "SPEED DIAL // PIN", rightEndCap: true)
                }
                TextField("Title (e.g. Hacker News)", text: $newPinTitle)
                    .padding(12)
                    .background(isLcars ? p.surfaceElevated : Color.white.opacity(0.08), in: RoundedRectangle(cornerRadius: 12))
                    .foregroundColor(isLcars ? p.textPrimary : .white)

                TextField("URL (e.g. news.ycombinator.com)", text: $newPinUrl)
                    .autocorrectionDisabled()
                    .textInputAutocapitalization(.never)
                    .keyboardType(.URL)
                    .padding(12)
                    .background(isLcars ? p.surfaceElevated : Color.white.opacity(0.08), in: RoundedRectangle(cornerRadius: 12))
                    .foregroundColor(isLcars ? p.textPrimary : .white)

                Spacer()
            }
            .padding(20)
            .background((isLcars ? Color.black : ThemeColors.panelElevated).ignoresSafeArea())
            .navigationTitle(isLcars ? "PIN TO SPEED DIAL" : "Pin to Speed Dial")
            .navigationBarTitleDisplayMode(.inline)
            .toolbar {
                ToolbarItem(placement: .cancellationAction) {
                    Button(isLcars ? "CANCEL" : "Cancel") {
                        if isLcars { LCARSSoundEngine.shared.play(.back) }
                        showingAddPinSheet = false
                    }
                    .foregroundColor(isLcars ? p.tertiary : nil)
                }
                ToolbarItem(placement: .confirmationAction) {
                    Button(isLcars ? "PIN" : "Pin") {
                        if isLcars { LCARSSoundEngine.shared.play(.confirm) }
                        if let resolved = PrismSearchEngine.resolveOmniboxInput(newPinUrl) {
                            prismStore.togglePinSite(title: newPinTitle, url: resolved.absoluteString)
                        }
                        showingAddPinSheet = false
                    }
                    .bold()
                    .foregroundColor(isLcars ? p.primary : nil)
                    .disabled(newPinUrl.trimmingCharacters(in: .whitespaces).isEmpty)
                }
            }
        }
        .preferredColorScheme(isLcars ? .dark : nil)
        .presentationDetents([.medium])
    }

    private func toggleSaveCurrentUrlInVaultIOS() {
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

    private func omniboxSuggestionCard(_ suggestions: [PrismOmniboxSuggestion]) -> some View {
        VStack(alignment: .leading, spacing: 2) {
            ForEach(suggestions) { item in
                HStack(spacing: 6) {
                    Button {
                        isOmniboxFocused = false
                        omniboxText = item.url
                        engine.loadOmniboxInput(item.url)
                    } label: {
                        HStack(spacing: 8) {
                            Image(systemName: item.source.iconName)
                                .font(.system(size: 11.5, weight: .semibold))
                                .foregroundColor(item.source == .pinned ? Color(hex: "#FFD166") : (item.source == .vault ? ThemeColors.accentCyan : .white.opacity(0.65)))
                                .frame(width: 18)
                            VStack(alignment: .leading, spacing: 1) {
                                Text(item.title)
                                    .font(.system(size: 12.5, weight: .semibold))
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
                                .foregroundColor(.white.opacity(0.72))
                                .padding(.horizontal, 6)
                                .padding(.vertical, 2)
                                .background(Color.white.opacity(0.08), in: Capsule())
                        }
                        .padding(.horizontal, 10)
                        .padding(.vertical, 7)
                        .contentShape(Rectangle())
                    }
                    .buttonStyle(.plain)

                    Button {
                        prismStore.forgetAutocompleteSuggestion(item)
                        engine.showToast(item.source == .history ? "Removed from Local History" : "Hidden from Autocomplete")
                    } label: {
                        Image(systemName: "xmark")
                            .font(.system(size: 10.5, weight: .bold))
                            .foregroundColor(.white.opacity(0.55))
                            .frame(width: 24, height: 24)
                            .background(Color.white.opacity(0.06), in: Circle())
                    }
                    .buttonStyle(.plain)
                }
            }
        }
        .padding(6)
        .background(ThemeColors.panelSurface.opacity(0.97), in: RoundedRectangle(cornerRadius: 16, style: .continuous))
        .overlay(RoundedRectangle(cornerRadius: 16, style: .continuous).strokeBorder(Color.white.opacity(0.16), lineWidth: 1))
    }

    private var iosHistorySheet: some View {
        let skin = settingsService.settings.uiSkin
        let isLcars = skin.isLcars
        let p = LCARSPalette.forSkin(skin)
        let q = historySearchQuery.trimmingCharacters(in: .whitespacesAndNewlines).lowercased()
        let filteredHistory = prismStore.historyEntries.filter { entry in
            guard !q.isEmpty else { return true }
            return entry.title.lowercased().contains(q) || entry.domain.lowercased().contains(q) || entry.url.lowercased().contains(q)
        }
        return NavigationStack {
            VStack(spacing: 0) {
                if isLcars {
                    LCARSSegmentedRule(palette: p, height: 3, label: "ARCHIVE // BROWSING LOG", rightEndCap: true)
                        .padding(.horizontal, 16)
                        .padding(.top, 8)
                }
                HStack(spacing: 8) {
                    Image(systemName: "magnifyingglass")
                        .font(.system(size: 13))
                        .foregroundColor(isLcars ? p.secondary : ThemeColors.fgMutedDark)
                    TextField("Search local history...", text: $historySearchQuery)
                        .font(.system(size: 13.5))
                        .foregroundColor(isLcars ? p.textPrimary : .white)
                        .autocorrectionDisabled()
                        .textInputAutocapitalization(.never)
                }
                .padding(.horizontal, 12)
                .padding(.vertical, 9)
                .background(isLcars ? p.surfaceElevated : Color.white.opacity(0.07), in: RoundedRectangle(cornerRadius: 12))
                .padding(.horizontal, 16)
                .padding(.vertical, 10)

                Rectangle().fill(isLcars ? p.primary.opacity(0.35) : Color.white.opacity(0.10)).frame(height: 1)

                ScrollView(.vertical, showsIndicators: false) {
                    LazyVStack(alignment: .leading, spacing: 10) {
                        if !prismStore.recentlyClosedTabs.isEmpty && q.isEmpty {
                            HStack {
                                Text(isLcars ? "RECENTLY CLOSED TABS" : "Recently Closed Tabs")
                                    .font(isLcars ? .lcars(size: 11.5, weight: .bold) : .system(size: 11.5, weight: .bold))
                                    .foregroundColor(isLcars ? p.secondary : ThemeColors.accentCyan)
                                Spacer()
                                Button(isLcars ? "CLEAR" : "Clear") {
                                    if isLcars { LCARSSoundEngine.shared.play(.alert) }
                                    prismStore.clearRecentlyClosedTabs()
                                    engine.showToast("Cleared Recently Closed Tabs")
                                }
                                .font(isLcars ? .lcars(size: 11.5, weight: .bold) : .system(size: 11.5, weight: .semibold))
                                .foregroundColor((isLcars ? p.alert : .red).opacity(0.9))
                                .buttonStyle(.plain)
                            }

                            ScrollView(.horizontal, showsIndicators: false) {
                                HStack(spacing: 6) {
                                    ForEach(prismStore.recentlyClosedTabs) { closed in
                                        Button {
                                            if isLcars { LCARSSoundEngine.shared.play(.tap) }
                                            if let tab = prismStore.reopenClosedTab(closed.id) {
                                                omniboxText = tab.url
                                            }
                                            showHistorySheet = false
                                        } label: {
                                            HStack(spacing: 5) {
                                                Image(systemName: "arrow.uturn.backward.circle.fill")
                                                    .font(.system(size: 12))
                                                    .foregroundColor(isLcars ? p.primary : ThemeColors.accentCyan)
                                                Text(closed.title)
                                                    .font(.system(size: 12, weight: .medium))
                                                    .foregroundColor(isLcars ? p.textPrimary : .white)
                                                    .lineLimit(1)
                                            }
                                            .padding(.horizontal, 10)
                                            .padding(.vertical, 6)
                                            .background(isLcars ? p.surfaceElevated : Color.white.opacity(0.07), in: Capsule())
                                        }
                                        .buttonStyle(.plain)
                                    }
                                }
                            }
                            Rectangle().fill(isLcars ? p.secondary.opacity(0.28) : Color.white.opacity(0.08)).frame(height: 1).padding(.vertical, 4)
                        }

                        if filteredHistory.isEmpty {
                            VStack(spacing: 8) {
                                Image(systemName: "clock")
                                    .font(.system(size: 28))
                                    .foregroundColor(isLcars ? p.textMuted : ThemeColors.fgMutedDark)
                                Text(isLcars ? "NO LOCAL HISTORY ENTRIES" : "No local history entries")
                                    .font(isLcars ? .lcars(size: 14, weight: .bold) : .system(size: 14, weight: .semibold))
                                    .foregroundColor(isLcars ? p.textPrimary : .white)
                                Text("Visited non-private sites stay locally on this iPhone (0 Supabase egress).")
                                    .font(.system(size: 12))
                                    .foregroundColor(isLcars ? p.textMuted : ThemeColors.fgMutedDark)
                                    .multilineTextAlignment(.center)
                            }
                            .frame(maxWidth: .infinity)
                            .padding(28)
                        } else {
                            ForEach(filteredHistory) { entry in
                                HStack(spacing: 10) {
                                    Button {
                                        if isLcars { LCARSSoundEngine.shared.play(.tap) }
                                        _ = prismStore.openNewTab(url: entry.url, title: entry.title)
                                        omniboxText = entry.url
                                        showHistorySheet = false
                                    } label: {
                                        VStack(alignment: .leading, spacing: 2) {
                                            Text(entry.title)
                                                .font(isLcars ? .lcars(size: 13, weight: .bold) : .system(size: 13, weight: .semibold))
                                                .foregroundColor(isLcars ? p.textPrimary : .white)
                                                .lineLimit(1)
                                            HStack(spacing: 6) {
                                                Text(entry.domain)
                                                    .foregroundColor(isLcars ? p.accentInfo : ThemeColors.accentCyan)
                                                if entry.visitCount > 1 {
                                                    Text("· \(entry.visitCount)×")
                                                }
                                                Text("· \(entry.lastVisitedAt.formatted(date: .abbreviated, time: .shortened))")
                                            }
                                            .font(.system(size: 11))
                                            .foregroundColor(isLcars ? p.textMuted : ThemeColors.fgMutedDark)
                                            .lineLimit(1)
                                        }
                                        Spacer()
                                    }
                                    .buttonStyle(.plain)

                                    Button {
                                        if isLcars { LCARSSoundEngine.shared.play(.confirm) }
                                        _ = prismStore.saveLinkClip(url: entry.url, title: entry.title)
                                        engine.showToast("Saved Link to Vault")
                                    } label: {
                                        Image(systemName: "bookmark")
                                            .font(.system(size: 13))
                                            .foregroundColor(isLcars ? p.primary : ThemeColors.accentCyan)
                                    }
                                    .buttonStyle(.plain)

                                    Button {
                                        if isLcars { LCARSSoundEngine.shared.play(.alert) }
                                        prismStore.deleteHistoryEntry(entry.id)
                                    } label: {
                                        Image(systemName: "trash")
                                            .font(.system(size: 13))
                                            .foregroundColor((isLcars ? p.alert : .white).opacity(isLcars ? 0.85 : 0.45))
                                    }
                                    .buttonStyle(.plain)
                                }
                                .padding(10)
                                .padding(.leading, isLcars ? 4 : 0)
                                .background {
                                    if isLcars {
                                        UnevenRoundedRectangle(topLeadingRadius: 2, bottomLeadingRadius: 2, bottomTrailingRadius: 10, topTrailingRadius: 10, style: .continuous)
                                            .fill(p.surfaceElevated)
                                    } else {
                                        RoundedRectangle(cornerRadius: 12).fill(Color.white.opacity(0.05))
                                    }
                                }
                                .overlay(alignment: .leading) {
                                    if isLcars {
                                        Rectangle().fill(p.secondary).frame(width: 4)
                                    }
                                }
                            }
                        }
                    }
                    .padding(16)
                }
            }
            .background((isLcars ? Color.black : ThemeColors.panelSurface).ignoresSafeArea())
            .navigationTitle(isLcars ? "PRISM // HISTORY" : "Prism History")
            .navigationBarTitleDisplayMode(.inline)
            .toolbar {
                ToolbarItem(placement: .topBarLeading) {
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
                        Text(isLcars ? "CLEAR" : "Clear")
                            .font(isLcars ? .lcars(size: 11, weight: .bold) : nil)
                            .foregroundColor(isLcars ? p.alert : nil)
                    }
                    .disabled(prismStore.historyEntries.isEmpty && prismStore.recentlyClosedTabs.isEmpty)
                }
                ToolbarItem(placement: .confirmationAction) {
                    Button {
                        if isLcars { LCARSSoundEngine.shared.play(.back) }
                        showHistorySheet = false
                    } label: {
                        if isLcars {
                            Text("DONE")
                                .font(.lcars(size: 11, weight: .bold))
                                .foregroundColor(p.textOnPill)
                                .padding(.horizontal, 12)
                                .padding(.vertical, 5)
                                .background(p.primary, in: Capsule())
                        } else {
                            Text("Done")
                        }
                    }
                }
            }
        }
        .preferredColorScheme(isLcars ? .dark : nil)
        .presentationDetents([.large])
    }
}

private struct PrismTabDropDelegateIOS: DropDelegate {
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
