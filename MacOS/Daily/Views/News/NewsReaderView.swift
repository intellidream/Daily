import SwiftUI
import DailyCore

/// Full-screen distraction-free article reader featuring the WinUI Liquid Glass reading template, font controls, and smart recommendations.
public struct NewsReaderView: View {
    public let initialArticle: NewsArticle
    public let candidatePool: [NewsArticle]
    public let isInSeparateWindow: Bool
    public let onOpenInSeparateWindow: (() -> Void)?
    public let onDismiss: () -> Void
    
    @State private var currentArticle: NewsArticle
    @State private var isLoadingFullArticle = true
    @State private var fontSizeMultiplier: Double = 1.0
    @State private var recommendations: [NewsArticle] = []
    @State private var isRecommendationsExpanded: Bool = false
    @State private var isHoveringBubble: Bool = false
    @State private var showPerspectivesSplit: Bool = false
    @State private var showSourcePopover: Bool = false
    @State private var containerWidth: CGFloat = 600
    
    @ObservedObject private var newsService = NewsService.shared
    @ObservedObject private var savedService = SavedArticlesService.shared
    @ObservedObject private var settingsService = SettingsService.shared
    @Environment(\.colorScheme) private var systemColorScheme
    
    public init(
        article: NewsArticle,
        candidatePool: [NewsArticle] = [],
        isInSeparateWindow: Bool = false,
        onOpenInSeparateWindow: (() -> Void)? = nil,
        onDismiss: @escaping () -> Void
    ) {
        self.initialArticle = article
        self.candidatePool = candidatePool
        self.isInSeparateWindow = isInSeparateWindow
        self.onOpenInSeparateWindow = onOpenInSeparateWindow
        self.onDismiss = onDismiss
        self._currentArticle = State(initialValue: article)
    }
    
    private var isDark: Bool {
        switch settingsService.settings.theme {
        case .system: return systemColorScheme == .dark
        case .dark: return true
        case .light: return false
        }
    }
    
    private var isReadLater: Bool {
        savedService.isReadLater(url: currentArticle.link)
    }
    
    private var isFavorite: Bool {
        savedService.isFavorite(url: currentArticle.link)
    }
    
    private var currentOutletProfile: MediaOutletProfile {
        MediaIntelligenceRegistry.shared.resolve(for: currentArticle)
    }
    
    private var currentFraming: ArticleFramingTag {
        ArticleFramingAnalyzer.classify(
            title: currentArticle.title,
            description: currentArticle.description,
            link: currentArticle.link,
            profile: currentOutletProfile
        )
    }
    
    private var activeCluster: StoryCluster {
        newsService.cluster(for: currentArticle) ?? StoryClusterEngine.makeSeedCluster(for: currentArticle)
    }
    
    public var body: some View {
        let skin = settingsService.settings.uiSkin
        let isLcars = skin.isLcars
        ZStack {
            // Background Canvas matching active skin
            (isLcars ? Color.black : Color(hex: isDark ? "#1A1423" : "#EDE5D9"))
                .ignoresSafeArea()
            
            VStack(spacing: 0) {
                // Top Glass Toolbar
                readerToolbar
                
                // Main Content Area (100% Article OR 62% Article / 38% Orbit Lens Split on wide windows)
                GeometryReader { geo in
                    let isWideEnoughForSplit = geo.size.width >= 940
                    HStack(spacing: 0) {
                        // Left / Primary Distraction-Free Article Canvas
                        ZStack(alignment: .bottom) {
                            if isLoadingFullArticle {
                                VStack(spacing: 16) {
                                    ProgressView()
                                        .scaleEffect(1.2)
                                        .tint(ThemeColors.accentCyan)
                                    Text("Extracting Distraction-Free Article...")
                                        .font(.system(size: 13, weight: .medium))
                                        .foregroundColor(ThemeColors.fgMutedDark)
                                }
                                .frame(maxWidth: .infinity, maxHeight: .infinity)
                            } else {
                                ArticleWebView(
                                    article: currentArticle,
                                    isDark: isDark,
                                    fontSizeMultiplier: fontSizeMultiplier
                                )
                                .frame(maxWidth: .infinity, maxHeight: .infinity)
                            }
                            
                            // Floating Bottom Recommendations Bar / Sleek Docked Bubble
                            if !recommendations.isEmpty {
                                if isRecommendationsExpanded {
                                    expandedRecommendationsBar
                                        .transition(.asymmetric(
                                            insertion: .move(edge: .bottom).combined(with: .opacity),
                                            removal: .move(edge: .bottom).combined(with: .opacity)
                                        ))
                                } else {
                                    recommendationsBubble
                                        .transition(.asymmetric(
                                            insertion: .scale(scale: 0.85).combined(with: .opacity),
                                            removal: .scale(scale: 0.85).combined(with: .opacity)
                                        ))
                                }
                            }
                        }
                        .frame(width: (showPerspectivesSplit && isWideEnoughForSplit) ? (geo.size.width - max(360, geo.size.width * 0.38) - 1) : geo.size.width)
                        
                        // Right >= 360pt Orbit Lens Split Pane (ONLY shown inline on spacious separate/wide windows)
                        if showPerspectivesSplit && isWideEnoughForSplit {
                            Divider()
                                .background(Color.white.opacity(0.14))
                            
                            PerspectivesComparisonPane(
                                cluster: activeCluster,
                                activeArticleLink: currentArticle.link,
                                isSplitPane: true,
                                isInSeparateWindow: false,
                                onSelectArticle: { nextArticle in
                                    loadArticle(nextArticle)
                                },
                                onOpenInPrism: { targetArticle in
                                    openInPrism(url: targetArticle.link, title: targetArticle.title)
                                },
                                onPopOut: {
                                    withAnimation(.spring(response: 0.3, dampingFraction: 0.82)) {
                                        showPerspectivesSplit = false
                                    }
                                    openOrbitLensFloatingWindow()
                                },
                                onClose: {
                                    withAnimation(.spring(response: 0.32, dampingFraction: 0.82)) {
                                        showPerspectivesSplit = false
                                    }
                                }
                            )
                            .frame(width: max(360, geo.size.width * 0.38))
                            .frame(maxHeight: .infinity)
                            .transition(.move(edge: .trailing).combined(with: .opacity))
                        }
                    }
                    .onAppear { containerWidth = geo.size.width }
                    .onChange(of: geo.size.width) { _, newW in
                        containerWidth = newW
                        if newW < 940 && showPerspectivesSplit {
                            showPerspectivesSplit = false
                        }
                    }
                }
            }
        }
        .task {
            loadArticle(initialArticle)
        }
    }
    
    private var readerToolbar: some View {
        let skin = settingsService.settings.uiSkin
        let isLcars = skin.isLcars
        let p = LCARSPalette.forSkin(skin)
        return VStack(spacing: isLcars ? 4 : 0) {
        HStack(spacing: 10) {
            // Dismiss / Back Button or Traffic lights spacer
            if isInSeparateWindow {
                Spacer()
                    .frame(width: 68) // Clearance for macOS traffic light buttons
            } else {
                Button {
                    if isLcars { LCARSSoundEngine.shared.play(.back) }
                    onDismiss()
                } label: {
                    if isLcars {
                        HStack(spacing: 4) {
                            Image(systemName: "chevron.left").font(.system(size: 11, weight: .black))
                            Text("STORIES").font(.lcars(size: 11, weight: .bold))
                        }
                        .fixedSize(horizontal: true, vertical: false)
                        .foregroundColor(p.textOnPill)
                        .padding(.horizontal, 10)
                        .frame(height: 28)
                        .background(UnevenRoundedRectangle(topLeadingRadius: 14, bottomLeadingRadius: 14, bottomTrailingRadius: 3, topTrailingRadius: 3, style: .continuous).fill(p.primary))
                    } else {
                        HStack(spacing: 5) {
                            Image(systemName: "chevron.left")
                                .font(.system(size: 12.5, weight: .bold))
                            Text("Stories")
                                .font(.system(size: 13, weight: .semibold))
                                .lineLimit(1)
                        }
                        .fixedSize(horizontal: true, vertical: false)
                        .foregroundColor(.white.opacity(0.92))
                        .padding(.horizontal, 10)
                        .padding(.vertical, 6)
                        .background(
                            Capsule().fill(Color.white.opacity(0.08))
                                .overlay(Capsule().strokeBorder(Color.white.opacity(0.12), lineWidth: 1))
                        )
                    }
                }
                .buttonStyle(.plain)
                .layoutPriority(3)
                .keyboardShortcut(.escape, modifiers: [])
                .help("Back to Feed (Esc)")
            }
            
            // Publication Branding + Inline Bias & Factuality Badge (always visible on 1 crisp line)
            HStack(spacing: 6) {
                if let icon = currentArticle.publicationIconUrl, let url = URL(string: icon) {
                    AsyncImage(url: url) { phase in
                        switch phase {
                        case .success(let image):
                            image.resizable()
                                .scaledToFill()
                                .frame(width: 18, height: 18)
                                .clipShape(Circle())
                        default:
                            EmptyView()
                        }
                    }
                    .layoutPriority(2)
                }
                
                Button {
                    showSourcePopover = true
                } label: {
                    Text(currentArticle.publicationName ?? currentOutletProfile.name)
                        .font(.system(size: 13, weight: .bold, design: .rounded))
                        .foregroundColor(.white)
                        .lineLimit(1)
                        .truncationMode(.tail)
                }
                .buttonStyle(.plain)
                .layoutPriority(1)
                .popover(isPresented: $showSourcePopover) {
                    SourceTransparencyPopover(profile: currentOutletProfile) {
                        showSourcePopover = false
                    }
                }
                
                OutletMicroBadge(profile: currentOutletProfile, framing: currentFraming, compact: true) {
                    showSourcePopover = true
                }
                .layoutPriority(2)
                
                if containerWidth >= 540, let substackInfo = extractSubstackInfo(from: currentArticle) {
                    let isSubscribed = newsService.isSubscribedToSubstack(feedUrl: substackInfo.feedUrl)
                    Button {
                        if !isSubscribed {
                            withAnimation {
                                newsService.subscribeToSubstackPublication(
                                    name: substackInfo.name,
                                    feedUrl: substackInfo.feedUrl,
                                    iconUrl: currentArticle.publicationIconUrl ?? ""
                                )
                            }
                            triggerHaptic()
                        }
                    } label: {
                        HStack(spacing: 3) {
                            Image(systemName: isSubscribed ? "checkmark.circle.fill" : "plus.circle.fill")
                                .font(.system(size: 11))
                            Text(isSubscribed ? "Subscribed" : "Subscribe")
                                .font(.system(size: 11, weight: .bold))
                                .lineLimit(1)
                        }
                        .fixedSize(horizontal: true, vertical: false)
                        .foregroundColor(isSubscribed ? .white.opacity(0.65) : ThemeColors.accentCyan)
                        .padding(.horizontal, 8)
                        .padding(.vertical, 3)
                        .background(
                            Capsule().fill(isSubscribed ? Color.white.opacity(0.08) : ThemeColors.accentCyan.opacity(0.15))
                        )
                    }
                    .buttonStyle(.plain)
                }
            }
            .frame(minWidth: 0, maxWidth: .infinity, alignment: .leading)
            
            // Core Quick Actions + Expandable Menu (Orbit Lens & Open in Prism moved neatly into More menu)
            HStack(spacing: 8) {
                // Hidden keyboard shortcut bridge for ⇧⌘P
                Button("") {
                    toggleOrbitLens()
                }
                .keyboardShortcut("p", modifiers: [.command, .shift])
                .opacity(0)
                .frame(width: 0, height: 0)

                // Open in Separate Window Button (shown in main window)
                if !isInSeparateWindow, let onOpenInSeparateWindow = onOpenInSeparateWindow {
                    Button {
                        onOpenInSeparateWindow()
                    } label: {
                        Image(systemName: "macwindow.badge.plus")
                            .font(.system(size: 14, weight: .semibold))
                            .foregroundColor(.white.opacity(0.85))
                            .frame(width: 32, height: 32)
                            .background(
                                Circle().fill(Color.white.opacity(0.08))
                                    .overlay(Circle().strokeBorder(Color.white.opacity(0.12), lineWidth: 1))
                            )
                    }
                    .buttonStyle(.plain)
                    .keyboardShortcut("o", modifiers: [.command])
                    .help("Open in Separate Window (⌘O)")
                }
                
                // Read Later Bookmark Button
                Button {
                    withAnimation(.spring(response: 0.3, dampingFraction: 0.7)) {
                        savedService.toggleReadLater(for: currentArticle)
                    }
                    triggerHaptic()
                } label: {
                    Image(systemName: isReadLater ? "bookmark.fill" : "bookmark")
                        .font(.system(size: 15, weight: .semibold))
                        .foregroundColor(isReadLater ? ThemeColors.accentCyan : .white.opacity(0.8))
                        .frame(width: 32, height: 32)
                        .background(
                            Circle().fill(isReadLater ? ThemeColors.accentCyan.opacity(0.2) : Color.white.opacity(0.08))
                        )
                }
                .buttonStyle(.plain)
                .help("Save for Later")
                
                // Favorite Star Button
                Button {
                    withAnimation(.spring(response: 0.3, dampingFraction: 0.7)) {
                        savedService.toggleFavorite(for: currentArticle)
                    }
                    triggerHaptic()
                } label: {
                    Image(systemName: isFavorite ? "star.fill" : "star")
                        .font(.system(size: 15, weight: .semibold))
                        .foregroundColor(isFavorite ? Color(red: 1.0, green: 0.8, blue: 0.2) : .white.opacity(0.8))
                        .frame(width: 32, height: 32)
                        .background(
                            Circle().fill(isFavorite ? Color(red: 1.0, green: 0.8, blue: 0.2).opacity(0.2) : Color.white.opacity(0.08))
                        )
                }
                .buttonStyle(.plain)
                .help("Favorite")
                
                // Far-right Expandable Menu Button (Orbit Lens, Open in Prism, Source Transparency, Share, Safari, Text Size)
                moreOptionsMenu
                
                // Trailing Close Button when in separate window
                if isInSeparateWindow {
                    Button {
                        onDismiss()
                    } label: {
                        Image(systemName: "xmark.circle.fill")
                            .font(.system(size: 20))
                            .foregroundColor(.white.opacity(0.75))
                    }
                    .buttonStyle(.plain)
                    .keyboardShortcut(.escape, modifiers: [])
                    .help("Close Window (Esc)")
                }
            }
            .fixedSize(horizontal: true, vertical: false)
            .layoutPriority(3)
        }
        .padding(.horizontal, 16)
        .padding(.top, isInSeparateWindow ? 18 : 12)
        .padding(.bottom, isLcars ? 8 : 12)
        if isLcars {
            LCARSSegmentedRule(palette: p, height: 3, label: "SUBSPACE // READER", rightEndCap: true)
                .padding(.horizontal, 12)
                .padding(.bottom, 4)
        }
        }
        .background {
            if isLcars {
                Color.black
            } else {
                Color.black.opacity(0.4)
                    .background(.ultraThinMaterial)
            }
        }
        .overlay(alignment: .bottom) {
            Divider().background(Color.white.opacity(0.1))
        }
    }
    
    // MARK: - More Options Menu (Collapsed Actions)
    
    private var moreOptionsMenu: some View {
        Menu {
            // Orbit Lens (Compare Multi-Source Coverage)
            Button {
                toggleOrbitLens()
            } label: {
                let suffix = activeCluster.uniqueOutletCount >= 2 ? " (\(activeCluster.uniqueOutletCount) sources)" : ""
                Label("Orbit Lens\(suffix)", systemImage: "scale.3d")
            }

            // Open Live Article in Prism Studio
            Button {
                openInPrism(url: currentArticle.link, title: currentArticle.title)
            } label: {
                Label("Open in Prism Studio", systemImage: "safari.fill")
            }

            // Source Transparency
            Button {
                showSourcePopover = true
            } label: {
                Label("Source Transparency", systemImage: "info.circle")
            }

            Divider()

            // Share Article
            if let url = URL(string: currentArticle.link) {
                ShareLink(item: url, subject: Text(currentArticle.title), message: Text(currentArticle.title)) {
                    Label("Share Article", systemImage: "square.and.arrow.up")
                }
                
                // Open in Safari
                Link(destination: url) {
                    Label("Open in Safari", systemImage: "safari")
                }
            }
            
            Divider()
            
            // Text Size Submenu
            Menu {
                Button {
                    fontSizeMultiplier = 0.85
                } label: {
                    HStack {
                        Text("Small")
                        if abs(fontSizeMultiplier - 0.85) < 0.05 { Image(systemName: "checkmark") }
                    }
                }
                
                Button {
                    fontSizeMultiplier = 1.0
                } label: {
                    HStack {
                        Text("Default")
                        if abs(fontSizeMultiplier - 1.0) < 0.05 { Image(systemName: "checkmark") }
                    }
                }
                
                Button {
                    fontSizeMultiplier = 1.15
                } label: {
                    HStack {
                        Text("Large")
                        if abs(fontSizeMultiplier - 1.15) < 0.05 { Image(systemName: "checkmark") }
                    }
                }
                
                Button {
                    fontSizeMultiplier = 1.3
                } label: {
                    HStack {
                        Text("Extra Large")
                        if abs(fontSizeMultiplier - 1.3) < 0.05 { Image(systemName: "checkmark") }
                    }
                }
            } label: {
                Label("Text Size", systemImage: "textformat.size")
            }
            
            // Medium Author Follow if applicable
            if let mediumUser = extractMediumUsername(from: currentArticle) {
                let isSubscribed = NewsService.shared.isSubscribedToMediumAuthor(username: mediumUser)
                Divider()
                Button {
                    if !isSubscribed {
                        withAnimation {
                            NewsService.shared.subscribeToMediumAuthor(username: mediumUser, authorName: currentArticle.author)
                        }
                        triggerHaptic()
                    }
                } label: {
                    Label(
                        isSubscribed ? "Following @\(mediumUser)" : "Follow @\(mediumUser)",
                        systemImage: isSubscribed ? "checkmark.circle.fill" : "person.badge.plus"
                    )
                }
                .disabled(isSubscribed)
            }
            
            // Substack Publication Subscribe if applicable
            if let substackInfo = extractSubstackInfo(from: currentArticle) {
                let isSubscribed = NewsService.shared.isSubscribedToSubstack(feedUrl: substackInfo.feedUrl)
                Divider()
                Button {
                    if !isSubscribed {
                        withAnimation {
                            NewsService.shared.subscribeToSubstackPublication(name: substackInfo.name, feedUrl: substackInfo.feedUrl)
                        }
                        triggerHaptic()
                    }
                } label: {
                    Label(
                        isSubscribed ? "Subscribed to \(substackInfo.name)" : "Subscribe to \(substackInfo.name)",
                        systemImage: isSubscribed ? "checkmark.circle.fill" : "plus.circle"
                    )
                }
                .disabled(isSubscribed)
            }
        } label: {
            Image(systemName: "ellipsis.circle")
                .font(.system(size: 16, weight: .semibold))
                .foregroundColor(.white.opacity(0.85))
                .frame(width: 32, height: 32)
                .background(
                    Circle().fill(Color.white.opacity(0.08))
                        .overlay(Circle().strokeBorder(Color.white.opacity(0.12), lineWidth: 1))
                )
        }
        .buttonStyle(.plain)
    }
    
    // MARK: - Retracted Suggestions Bubble
    
    private var recommendationsBubble: some View {
        Button {
            withAnimation(.spring(response: 0.38, dampingFraction: 0.78)) {
                isRecommendationsExpanded = true
            }
            triggerHaptic()
        } label: {
            HStack(spacing: 6) {
                Image(systemName: "sparkles")
                    .font(.system(size: 13, weight: .bold))
                    .foregroundColor(ThemeColors.accentCyan)
                
                Text("\(recommendations.count)")
                    .font(.system(size: 12, weight: .bold, design: .rounded))
                    .foregroundColor(.white)
                
                if isHoveringBubble {
                    Text("Related")
                        .font(.system(size: 12, weight: .semibold, design: .rounded))
                        .foregroundColor(.white.opacity(0.9))
                        .transition(.opacity.combined(with: .move(edge: .leading)))
                }
            }
            .padding(.horizontal, isHoveringBubble ? 14 : 11)
            .padding(.vertical, 8)
            .background(
                Capsule()
                    .fill(Color.black.opacity(0.60))
                    .background(.ultraThinMaterial, in: Capsule())
                    .overlay(
                        Capsule()
                            .strokeBorder(ThemeColors.accentCyan.opacity(0.4), lineWidth: 1)
                    )
                    .shadow(color: Color.black.opacity(0.45), radius: 10, x: 0, y: 4)
            )
        }
        .buttonStyle(.plain)
        .onHover { isHovering in
            withAnimation(.easeInOut(duration: 0.2)) {
                isHoveringBubble = isHovering
            }
        }
        .help("Show Related Stories (\(recommendations.count))")
        .frame(maxWidth: .infinity, alignment: .bottomTrailing)
        .padding(.trailing, 20)
        .padding(.bottom, isInSeparateWindow ? 24 : 76)
    }
    
    // MARK: - Expanded Suggestions Carousel Bar
    
    private var expandedRecommendationsBar: some View {
        VStack(spacing: 8) {
            HStack {
                HStack(spacing: 6) {
                    Image(systemName: "sparkles")
                        .font(.system(size: 11, weight: .bold))
                        .foregroundColor(ThemeColors.accentCyan)
                    Text("Related Stories")
                        .font(.system(size: 12, weight: .bold, design: .rounded))
                        .foregroundColor(.white)
                    Text("\(recommendations.count)")
                        .font(.system(size: 10, weight: .bold))
                        .foregroundColor(ThemeColors.accentCyan)
                        .padding(.horizontal, 6)
                        .padding(.vertical, 2)
                        .background(Capsule().fill(ThemeColors.accentCyan.opacity(0.18)))
                }
                
                Spacer()
                
                // Retract Button
                Button {
                    withAnimation(.spring(response: 0.38, dampingFraction: 0.8)) {
                        isRecommendationsExpanded = false
                    }
                    triggerHaptic()
                } label: {
                    HStack(spacing: 4) {
                        Text("Retract")
                            .font(.system(size: 11, weight: .semibold))
                        Image(systemName: "chevron.down.circle.fill")
                            .font(.system(size: 13, weight: .semibold))
                    }
                    .foregroundColor(ThemeColors.fgMutedDark)
                    .padding(.horizontal, 8)
                    .padding(.vertical, 4)
                    .background(Capsule().fill(Color.white.opacity(0.08)))
                }
                .buttonStyle(.plain)
                .help("Retract to Bubble")
            }
            .padding(.horizontal, 16)
            
            ScrollView(.horizontal, showsIndicators: false) {
                HStack(spacing: 10) {
                    ForEach(recommendations) { item in
                        Button {
                            loadArticle(item)
                        } label: {
                            HStack(spacing: 8) {
                                if let icon = item.publicationIconUrl, let url = URL(string: icon) {
                                    AsyncImage(url: url) { phase in
                                        switch phase {
                                        case .success(let img):
                                            img.resizable()
                                                .scaledToFill()
                                                .frame(width: 14, height: 14)
                                                .clipShape(Circle())
                                        default:
                                            EmptyView()
                                        }
                                    }
                                }
                                
                                Text(item.title)
                                    .font(.system(size: 12, weight: .medium))
                                    .foregroundColor(.white)
                                    .lineLimit(1)
                                    .frame(maxWidth: 220, alignment: .leading)
                            }
                            .padding(.horizontal, 12)
                            .padding(.vertical, 8)
                            .background(
                                Capsule()
                                    .fill(Color.white.opacity(0.1))
                                    .overlay(Capsule().strokeBorder(Color.white.opacity(0.15), lineWidth: 1))
                            )
                        }
                        .buttonStyle(.plain)
                    }
                }
                .padding(.horizontal, 16)
            }
        }
        .padding(.vertical, 10)
        .background(
            RoundedRectangle(cornerRadius: 22)
                .fill(Color.black.opacity(0.60))
                .background(.ultraThinMaterial, in: RoundedRectangle(cornerRadius: 22))
                .overlay(
                    RoundedRectangle(cornerRadius: 22)
                        .strokeBorder(Color.white.opacity(0.12), lineWidth: 1)
                )
        )
        .padding(.horizontal, 16)
        .padding(.bottom, isInSeparateWindow ? 20 : 80)
        .shadow(color: Color.black.opacity(0.4), radius: 12, x: 0, y: 6)
    }
    
    private func toggleOrbitLens() {
        triggerHaptic()
        if containerWidth >= 940 {
            withAnimation(.spring(response: 0.34, dampingFraction: 0.82)) {
                showPerspectivesSplit.toggle()
            }
        } else {
            openOrbitLensFloatingWindow()
        }
    }

    private func openOrbitLensFloatingWindow() {
        OrbitLensWindowManager.shared.open(
            cluster: activeCluster,
            activeArticleLink: currentArticle.link,
            onSelectArticle: { nextArticle in
                loadArticle(nextArticle)
            },
            onOpenInPrism: { targetArticle in
                openInPrism(url: targetArticle.link, title: targetArticle.title)
            }
        )
    }

    private func openInPrism(url: String, title: String) {
        PrismStore.shared.requestOpenInPrism(url: url, title: title)
        if isInSeparateWindow {
            onDismiss()
            MacOSWindowManager.shared.activateMainWindow(selectingTab: .prism)
        } else {
            onDismiss()
            NotificationCenter.default.post(name: .dailySelectTab, object: NavigationTab.prism)
        }
    }

    private func loadArticle(_ article: NewsArticle) {
        currentArticle = article
        isLoadingFullArticle = true
        OrbitLensWindowManager.shared.updateActiveArticleLink(article.link)
        MediaDietStore.shared.recordArticleRead(article, cluster: newsService.cluster(for: article))
        
        // Compute smart recommendations
        let pool = candidatePool.isEmpty ? NewsService.shared.articles : candidatePool
        recommendations = SmartRecommendationEngine.shared.getRecommendations(
            for: article,
            candidatePool: pool,
            limit: 8
        )
        
        Task {
            let full = await NewsService.shared.fetchFullArticle(article: article)
            await MainActor.run {
                self.currentArticle = full
                self.isLoadingFullArticle = false
            }
        }
    }
    
    private func extractMediumUsername(from article: NewsArticle) -> String? {
        guard article.link.contains("medium.com") else { return nil }
        if let url = URL(string: article.link) {
            if url.path.hasPrefix("/@") {
                let parts = url.path.dropFirst(2).split(separator: "/")
                if let user = parts.first, !user.isEmpty {
                    return String(user)
                }
            }
            if let host = url.host, host.contains(".medium.com") {
                let sub = host.split(separator: ".").first
                if let s = sub, s != "www" && s != "api" {
                    return String(s)
                }
            }
        }
        if let author = article.author, author.hasPrefix("@") {
            return String(author.dropFirst())
        }
        return nil
    }
    
    private func triggerHaptic() {
        if settingsService.settings.hapticsEnabled {
            #if canImport(UIKit)
            UIImpactFeedbackGenerator(style: .light).impactOccurred()
            #else
            NSHapticFeedbackManager.defaultPerformer.perform(.generic, performanceTime: .now)
            #endif
        }
    }
}
