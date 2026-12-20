import SwiftUI
import DailyCore

/// Liquid Glass article card for feed lists featuring high-contrast typography, thumbnails, and quick actions.
public struct NewsArticleCard: View {
    public let article: NewsArticle
    public let onTap: () -> Void
    public let onOpenPerspectives: ((NewsArticle, StoryCluster) -> Void)?
    
    @ObservedObject private var newsService = NewsService.shared
    @ObservedObject private var savedService = SavedArticlesService.shared
    @ObservedObject private var settingsService = SettingsService.shared
    @State private var showSourceTransparency = false
    
    public init(
        article: NewsArticle,
        onOpenPerspectives: ((NewsArticle, StoryCluster) -> Void)? = nil,
        onTap: @escaping () -> Void
    ) {
        self.article = article
        self.onOpenPerspectives = onOpenPerspectives
        self.onTap = onTap
    }
    
    private var outletProfile: MediaOutletProfile {
        MediaIntelligenceRegistry.shared.resolve(for: article)
    }
    
    private var articleFraming: ArticleFramingTag {
        ArticleFramingAnalyzer.classify(
            title: article.title,
            description: article.description,
            link: article.link,
            profile: outletProfile
        )
    }
    
    private var storyCluster: StoryCluster? {
        newsService.cluster(for: article)
    }
    
    private var isReadLater: Bool {
        savedService.isReadLater(url: article.link)
    }
    
    private var isFavorite: Bool {
        savedService.isFavorite(url: article.link)
    }
    
    public var body: some View {
        let skin = settingsService.settings.uiSkin
        let isLcars = skin.isLcars
        let lcarsP = LCARSPalette.forSkin(skin)
        Group {
            if isLcars {
                cardContent(isLcars: true, lcarsP: lcarsP)
                    .padding(14)
                    .padding(.leading, 4)
                    .frame(maxWidth: .infinity, alignment: .leading)
                    .background(
                        UnevenRoundedRectangle(topLeadingRadius: 2, bottomLeadingRadius: 2, bottomTrailingRadius: 12, topTrailingRadius: 12, style: .continuous)
                            .fill(lcarsP.surfaceElevated)
                    )
                    .overlay(alignment: .leading) {
                        UnevenRoundedRectangle(topLeadingRadius: 2, bottomLeadingRadius: 2, bottomTrailingRadius: 0, topTrailingRadius: 0, style: .continuous)
                            .fill(isFavorite ? lcarsP.secondary : (isReadLater ? lcarsP.accentInfo : lcarsP.primary))
                            .frame(width: 4)
                    }
            } else {
                GlassCard(cornerRadius: 20, padding: 16) {
                    cardContent(isLcars: false, lcarsP: lcarsP)
                }
            }
        }
    }

    @ViewBuilder
    private func cardContent(isLcars: Bool, lcarsP: LCARSPalette) -> some View {
            VStack(alignment: .leading, spacing: 14) {
                    // Header: Publication, Source Badge, Category Pill & Timestamp
                    HStack(alignment: .center, spacing: 6) {
                        // Publication Favicon
                        if let iconUrl = article.publicationIconUrl, let url = URL(string: iconUrl) {
                            AsyncImage(url: url) { phase in
                                switch phase {
                                case .success(let image):
                                    image.resizable()
                                        .scaledToFill()
                                        .frame(width: 18, height: 18)
                                        .clipShape(Circle())
                                default:
                                    Image(systemName: "newspaper.fill")
                                        .font(.system(size: 11))
                                        .foregroundColor(isLcars ? lcarsP.primary : ThemeColors.accentCyan)
                                }
                            }
                            .layoutPriority(2)
                        }
                        
                        Button {
                            if isLcars { LCARSSoundEngine.shared.play(.tap) }
                            showSourceTransparency = true
                        } label: {
                            Text(isLcars ? (article.publicationName ?? outletProfile.name).uppercased() : (article.publicationName ?? outletProfile.name))
                                .font(isLcars ? .lcars(size: 11.5, weight: .bold) : .system(size: 12, weight: .bold, design: .rounded))
                                .foregroundColor(isLcars ? lcarsP.primary : ThemeColors.accentCyan)
                                .lineLimit(1)
                                .truncationMode(.tail)
                        }
                        .buttonStyle(.plain)
                        .popover(isPresented: $showSourceTransparency) {
                            SourceTransparencyPopover(profile: outletProfile) {
                                showSourceTransparency = false
                            }
                        }
                        
                        OutletMicroBadge(profile: outletProfile, framing: articleFraming, compact: true) {
                            showSourceTransparency = true
                        }
                        .layoutPriority(2)
                        
                        if let category = article.category {
                            Text(isLcars ? category.displayName.uppercased() : category.displayName)
                                .font(isLcars ? .lcars(size: 9.5, weight: .bold) : .system(size: 10, weight: .semibold))
                                .foregroundColor(isLcars ? lcarsP.textOnPill : .white.opacity(0.8))
                                .lineLimit(1)
                                .fixedSize(horizontal: true, vertical: false)
                                .padding(.horizontal, 6)
                                .padding(.vertical, 2)
                                .background {
                                    if isLcars {
                                        RoundedRectangle(cornerRadius: 4, style: .continuous).fill(lcarsP.secondary)
                                    } else {
                                        Capsule()
                                            .fill(Color.white.opacity(0.08))
                                            .overlay(Capsule().strokeBorder(Color.white.opacity(0.12), lineWidth: 1))
                                    }
                                }
                        }
                        
                        Spacer(minLength: 4)
                        
                        Text(isLcars ? article.relativeTimeFormatted.uppercased() : article.relativeTimeFormatted)
                            .font(isLcars ? .lcarsNumeric(size: 10.5, weight: .semibold) : .system(size: 11, weight: .medium))
                            .foregroundColor(isLcars ? lcarsP.textMuted : ThemeColors.fgMutedDark)
                            .lineLimit(1)
                            .fixedSize(horizontal: true, vertical: false)
                            .layoutPriority(2)
                    }
                    
                    // Body: Title, Description & Thumbnail (Clickable Button)
                    Button {
                        if isLcars { LCARSSoundEngine.shared.play(.tap) }
                        onTap()
                    } label: {
                        HStack(alignment: .top, spacing: 14) {
                            VStack(alignment: .leading, spacing: 6) {
                                Text(article.title)
                                    .font(isLcars ? .system(size: 15.5, weight: .bold) : .system(size: 16, weight: .bold, design: .rounded))
                                    .foregroundColor(isLcars ? lcarsP.textPrimary : .white)
                                    .lineLimit(3)
                                    .multilineTextAlignment(.leading)
                                
                                if let desc = article.description, !desc.isEmpty {
                                    Text(desc)
                                        .font(.system(size: 13, weight: .regular))
                                        .foregroundColor(isLcars ? lcarsP.textMuted : ThemeColors.fgMutedDark)
                                        .lineLimit(2)
                                        .multilineTextAlignment(.leading)
                                }
                            }
                            
                            Spacer(minLength: 0)
                            
                            if let imgStr = article.imageUrl, let url = URL(string: imgStr) {
                                AsyncImage(url: url) { phase in
                                    switch phase {
                                    case .success(let image):
                                        image.resizable()
                                            .scaledToFill()
                                            .frame(width: 88, height: 88)
                                            .clipShape(RoundedRectangle(cornerRadius: isLcars ? 6 : 14))
                                            .overlay(
                                                RoundedRectangle(cornerRadius: isLcars ? 6 : 14)
                                                    .strokeBorder(isLcars ? lcarsP.primary.opacity(0.35) : Color.white.opacity(0.15), lineWidth: 1)
                                            )
                                            .shadow(color: isLcars ? .clear : Color.black.opacity(0.3), radius: 6, x: 0, y: 3)
                                    default:
                                        EmptyView()
                                    }
                                }
                            }
                        }
                        .contentShape(Rectangle())
                    }
                    .buttonStyle(.plain)
                    
                    // Variant A: Multi-Source Bias Spectrum Bar (rendered ONLY when >= 2 outlets cover the story)
                    if let cluster = storyCluster, cluster.hasMultipleSources {
                        BiasSpectrumBar(cluster: cluster, showActionPill: true) {
                            if let onOpenPerspectives = onOpenPerspectives {
                                onOpenPerspectives(article, cluster)
                            } else {
                                onTap()
                            }
                        }
                    }
                    
                    // Actions Footer: Read Later, Favorite, Share
                    HStack(spacing: 16) {
                        HStack(spacing: 6) {
                            if let author = article.author, !author.isEmpty {
                                HStack(spacing: 4) {
                                    Image(systemName: "person.fill")
                                        .font(.system(size: 10))
                                    Text(author)
                                        .font(.system(size: 11, weight: .medium))
                                }
                                .foregroundColor(ThemeColors.fgMutedDark)
                                .lineLimit(1)
                            }
                            
                            if let mediumUser = extractMediumUsername(from: article) {
                                let isSubscribed = newsService.isSubscribedToMediumAuthor(username: mediumUser)
                                Button {
                                    if !isSubscribed {
                                        withAnimation {
                                            newsService.subscribeToMediumAuthor(username: mediumUser, authorName: article.author)
                                        }
                                        triggerHaptic()
                                    }
                                } label: {
                                    HStack(spacing: 3) {
                                        Image(systemName: isSubscribed ? "checkmark.circle.fill" : "plus.circle.fill")
                                            .font(.system(size: 10))
                                        Text(isSubscribed ? "Following" : "Follow")
                                            .font(.system(size: 10, weight: .bold))
                                    }
                                    .foregroundColor(isSubscribed ? .white.opacity(0.6) : ThemeColors.accentCyan)
                                    .padding(.horizontal, 6)
                                    .padding(.vertical, 2)
                                    .background(
                                        Capsule().fill(isSubscribed ? Color.white.opacity(0.06) : ThemeColors.accentCyan.opacity(0.12))
                                    )
                                }
                                .buttonStyle(.plain)
                            } else if let substackInfo = extractSubstackInfo(from: article) {
                                let isSubscribed = newsService.isSubscribedToSubstack(feedUrl: substackInfo.feedUrl)
                                Button {
                                    if !isSubscribed {
                                        withAnimation {
                                            newsService.subscribeToSubstackPublication(
                                                name: substackInfo.name,
                                                feedUrl: substackInfo.feedUrl,
                                                iconUrl: article.publicationIconUrl ?? ""
                                            )
                                        }
                                        triggerHaptic()
                                    }
                                } label: {
                                    HStack(spacing: 3) {
                                        Image(systemName: isSubscribed ? "checkmark.circle.fill" : "plus.circle.fill")
                                            .font(.system(size: 10))
                                        Text(isSubscribed ? "Subscribed" : "Subscribe")
                                            .font(.system(size: 10, weight: .bold))
                                    }
                                    .foregroundColor(isSubscribed ? .white.opacity(0.6) : ThemeColors.accentCyan)
                                    .padding(.horizontal, 6)
                                    .padding(.vertical, 2)
                                    .background(
                                        Capsule().fill(isSubscribed ? Color.white.opacity(0.06) : ThemeColors.accentCyan.opacity(0.12))
                                    )
                                }
                                .buttonStyle(.plain)
                            }
                        }
                        
                        Spacer()
                        
                        // Read Later Toggle
                        Button {
                            withAnimation(.spring(response: 0.3, dampingFraction: 0.7)) {
                                savedService.toggleReadLater(for: article)
                            }
                            triggerHaptic()
                        } label: {
                            Image(systemName: isReadLater ? "bookmark.fill" : "bookmark")
                                .font(.system(size: 14, weight: .semibold))
                                .foregroundColor(isReadLater ? ThemeColors.accentCyan : ThemeColors.fgMutedDark)
                                .frame(width: 32, height: 32)
                                .background(
                                    Circle()
                                        .fill(isReadLater ? ThemeColors.accentCyan.opacity(0.15) : Color.white.opacity(0.06))
                                )
                        }
                        .buttonStyle(.plain)
                        
                        // Favorite Toggle
                        Button {
                            withAnimation(.spring(response: 0.3, dampingFraction: 0.7)) {
                                savedService.toggleFavorite(for: article)
                            }
                            triggerHaptic()
                        } label: {
                            Image(systemName: isFavorite ? "star.fill" : "star")
                                .font(.system(size: 14, weight: .semibold))
                                .foregroundColor(isFavorite ? Color(red: 1.0, green: 0.8, blue: 0.2) : ThemeColors.fgMutedDark)
                                .frame(width: 32, height: 32)
                                .background(
                                    Circle()
                                        .fill(isFavorite ? Color(red: 1.0, green: 0.8, blue: 0.2).opacity(0.15) : Color.white.opacity(0.06))
                                )
                        }
                        .buttonStyle(.plain)
                        
                        // Native Share Sheet
                        if let shareUrl = URL(string: article.link) {
                            ShareLink(item: shareUrl, subject: Text(article.title)) {
                                Image(systemName: "square.and.arrow.up")
                                    .font(.system(size: 13, weight: .semibold))
                                    .foregroundColor(ThemeColors.fgMutedDark)
                                    .frame(width: 32, height: 32)
                                    .background(
                                        Circle().fill(Color.white.opacity(0.06))
                                    )
                            }
                            .buttonStyle(.plain)
                        }
                    }
                }
            .contentShape(Rectangle())
            .onTapGesture {
                onTap()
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
            #endif
        }
    }
}
