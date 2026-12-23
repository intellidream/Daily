import Foundation
#if canImport(SwiftUI)
import SwiftUI
#endif

// MARK: - Core Literary Enums

public enum PoesisEntryKind: String, Codable, CaseIterable, Identifiable, Sendable {
    case poem = "poem"
    case prose = "prose"
    case journal = "journal"

    public var id: String { rawValue }

    public var displayName: String {
        switch self {
        case .poem: return "Poem"
        case .prose: return "Prose"
        case .journal: return "Journal"
        }
    }

    public var lcarsLabel: String {
        switch self {
        case .poem: return "VERSE"
        case .prose: return "PROSE"
        case .journal: return "LOG"
        }
    }

    public var iconName: String {
        switch self {
        case .poem: return "quote.opening"
        case .prose: return "text.book.closed.fill"
        case .journal: return "book.pages.fill"
        }
    }
}

public enum PoesisLanguage: String, Codable, CaseIterable, Identifiable, Sendable {
    case ro = "ro"
    case en = "en"
    case mixed = "mixed"

    public var id: String { rawValue }

    public var shortLabel: String {
        switch self {
        case .ro: return "RO"
        case .en: return "EN"
        case .mixed: return "RO/EN"
        }
    }

    public var speechLocaleIdentifier: String {
        switch self {
        case .en: return "en-US"
        case .ro, .mixed: return "ro-RO"
        }
    }
}

public enum PoesisMood: String, Codable, CaseIterable, Identifiable, Sendable {
    case serene = "serene"
    case melancholic = "melancholic"
    case inspired = "inspired"
    case reflective = "reflective"
    case joyful = "joyful"
    case nocturnal = "nocturnal"
    case stormy = "stormy"
    case grateful = "grateful"

    public var id: String { rawValue }

    public var displayName: String {
        rawValue.capitalized
    }

    public var symbol: String {
        switch self {
        case .serene: return "leaf.fill"
        case .melancholic: return "cloud.rain.fill"
        case .inspired: return "sparkles"
        case .reflective: return "moon.stars.fill"
        case .joyful: return "sun.max.fill"
        case .nocturnal: return "moon.fill"
        case .stormy: return "cloud.bolt.fill"
        case .grateful: return "heart.fill"
        }
    }

    public var accentHex: String {
        switch self {
        case .serene: return "#34D399"
        case .melancholic: return "#60A5FA"
        case .inspired: return "#FBBF24"
        case .reflective: return "#A78BFA"
        case .joyful: return "#F59E0B"
        case .nocturnal: return "#818CF8"
        case .stormy: return "#94A3B8"
        case .grateful: return "#FB7185"
        }
    }
}

// MARK: - Style & Paper Theme Contracts (`style_json`)

public enum PoesisFontFamily: String, Codable, CaseIterable, Identifiable, Sendable {
    case serif = "serif"
    case sans = "sans"
    case mono = "mono"
    case italic = "italic"

    public var id: String { rawValue }

    public var displayName: String {
        switch self {
        case .serif: return "Serif"
        case .sans: return "Sans"
        case .mono: return "Type"
        case .italic: return "Italic"
        }
    }
}

public enum PoesisAlignment: String, Codable, CaseIterable, Identifiable, Sendable {
    case leading = "leading"
    case center = "center"
    case trailing = "trailing"

    public var id: String { rawValue }

    public var iconName: String {
        switch self {
        case .leading: return "text.alignleft"
        case .center: return "text.aligncenter"
        case .trailing: return "text.alignright"
        }
    }

    #if canImport(SwiftUI)
    public var textAlignment: TextAlignment {
        switch self {
        case .leading: return .leading
        case .center: return .center
        case .trailing: return .trailing
        }
    }

    public var horizontalAlignment: HorizontalAlignment {
        switch self {
        case .leading: return .leading
        case .center: return .center
        case .trailing: return .trailing
        }
    }

    public var frameAlignment: Alignment {
        switch self {
        case .leading: return .leading
        case .center: return .center
        case .trailing: return .trailing
        }
    }
    #endif
}

public enum PoesisPaperTheme: String, Codable, CaseIterable, Identifiable, Sendable {
    case midnightInk = "midnight_ink"
    case warmParchment = "warm_parchment"
    case obsidianGold = "obsidian_gold"
    case auroraGlass = "aurora_glass"
    case roseVelvet = "rose_velvet"

    public var id: String { rawValue }

    public var displayName: String {
        switch self {
        case .midnightInk: return "Midnight"
        case .warmParchment: return "Parchment"
        case .obsidianGold: return "Obsidian"
        case .auroraGlass: return "Aurora"
        case .roseVelvet: return "Velvet"
        }
    }

    public var backgroundHex: String {
        switch self {
        case .midnightInk: return "#0B1020"
        case .warmParchment: return "#F5EFE1"
        case .obsidianGold: return "#0D0B09"
        case .auroraGlass: return "#0F172A"
        case .roseVelvet: return "#1E1218"
        }
    }

    public var secondaryBackgroundHex: String {
        switch self {
        case .midnightInk: return "#131C33"
        case .warmParchment: return "#EAE0CB"
        case .obsidianGold: return "#191510"
        case .auroraGlass: return "#18243D"
        case .roseVelvet: return "#2D1924"
        }
    }

    public var inkHex: String {
        switch self {
        case .midnightInk: return "#E8EDF7"
        case .warmParchment: return "#2C2318"
        case .obsidianGold: return "#F4EFE6"
        case .auroraGlass: return "#EEF6FF"
        case .roseVelvet: return "#F7E9EF"
        }
    }

    public var mutedInkHex: String {
        switch self {
        case .midnightInk: return "#92A3C4"
        case .warmParchment: return "#73634E"
        case .obsidianGold: return "#B7A684"
        case .auroraGlass: return "#8FB2D9"
        case .roseVelvet: return "#C29BAE"
        }
    }

    public var accentHex: String {
        switch self {
        case .midnightInk: return "#7DD3FC"
        case .warmParchment: return "#92400E"
        case .obsidianGold: return "#D4AF37"
        case .auroraGlass: return "#38BDF8"
        case .roseVelvet: return "#E5A0B8"
        }
    }

    public var isLightPaper: Bool {
        self == .warmParchment
    }
}

public enum PoesisFontSize: String, Codable, CaseIterable, Identifiable, Sendable {
    case small = "small"
    case medium = "medium"
    case large = "large"

    public var id: String { rawValue }

    public var displayName: String {
        switch self {
        case .small: return "S"
        case .medium: return "M"
        case .large: return "L"
        }
    }

    public var bodyPointSize: Double {
        switch self {
        case .small: return 15.5
        case .medium: return 18.0
        case .large: return 21.5
        }
    }

    public var lineSpacing: Double {
        switch self {
        case .small: return 5.5
        case .medium: return 7.5
        case .large: return 9.5
        }
    }
}

public struct PoesisStyle: Codable, Equatable, Sendable {
    public var font: PoesisFontFamily
    public var align: PoesisAlignment
    public var paper: PoesisPaperTheme
    public var fontSize: PoesisFontSize
    public var dropCap: Bool
    public var stanzaDivider: Bool

    public init(
        font: PoesisFontFamily = .serif,
        align: PoesisAlignment = .leading,
        paper: PoesisPaperTheme = .midnightInk,
        fontSize: PoesisFontSize = .medium,
        dropCap: Bool = false,
        stanzaDivider: Bool = true
    ) {
        self.font = font
        self.align = align
        self.paper = paper
        self.fontSize = fontSize
        self.dropCap = dropCap
        self.stanzaDivider = stanzaDivider
    }

    public static func defaultFor(kind: PoesisEntryKind) -> PoesisStyle {
        switch kind {
        case .poem:
            return PoesisStyle(font: .serif, align: .center, paper: .midnightInk, fontSize: .medium, dropCap: false, stanzaDivider: true)
        case .prose:
            return PoesisStyle(font: .serif, align: .leading, paper: .warmParchment, fontSize: .medium, dropCap: true, stanzaDivider: false)
        case .journal:
            return PoesisStyle(font: .serif, align: .leading, paper: .obsidianGold, fontSize: .medium, dropCap: false, stanzaDivider: false)
        }
    }

    enum CodingKeys: String, CodingKey {
        case font, align, paper, fontSize, dropCap, stanzaDivider
    }

    public init(from decoder: Decoder) throws {
        let c = try decoder.container(keyedBy: CodingKeys.self)
        self.font = try c.decodeIfPresent(PoesisFontFamily.self, forKey: .font) ?? .serif
        self.align = try c.decodeIfPresent(PoesisAlignment.self, forKey: .align) ?? .leading
        self.paper = try c.decodeIfPresent(PoesisPaperTheme.self, forKey: .paper) ?? .midnightInk
        self.fontSize = try c.decodeIfPresent(PoesisFontSize.self, forKey: .fontSize) ?? .medium
        self.dropCap = try c.decodeIfPresent(Bool.self, forKey: .dropCap) ?? false
        self.stanzaDivider = try c.decodeIfPresent(Bool.self, forKey: .stanzaDivider) ?? true
    }

    #if canImport(SwiftUI)
    public func swiftUIFont(sizeOverride: CGFloat? = nil, isVeiled: Bool = false) -> Font {
        let size = sizeOverride ?? CGFloat(fontSize.bodyPointSize)
        if isVeiled {
            return .loreen(size: size)
        }
        switch font {
        case .serif:
            return .system(size: size, weight: .regular, design: .serif)
        case .sans:
            return .system(size: size, weight: .regular, design: .default)
        case .mono:
            return .system(size: size - 1.5, weight: .regular, design: .monospaced)
        case .italic:
            return .system(size: size, weight: .regular, design: .serif).italic()
        }
    }
    #endif
}

// MARK: - Local Context Stamp (`context_meta`, zero network requests)

public struct PoesisContextMeta: Codable, Equatable, Sendable {
    public var location: String?
    public var weather: String?
    public var temperatureC: Double?
    public var moonPhase: String?
    public var stressLabel: String?
    public var stardate: String?

    public init(
        location: String? = nil,
        weather: String? = nil,
        temperatureC: Double? = nil,
        moonPhase: String? = nil,
        stressLabel: String? = nil,
        stardate: String? = nil
    ) {
        self.location = location
        self.weather = weather
        self.temperatureC = temperatureC
        self.moonPhase = moonPhase
        self.stressLabel = stressLabel
        self.stardate = stardate
    }

    public var summaryParts: [String] {
        var parts: [String] = []
        if let loc = location, !loc.isEmpty { parts.append(loc) }
        if let temp = temperatureC {
            parts.append("\(Int(temp.rounded()))°C")
        } else if let w = weather, !w.isEmpty {
            parts.append(w)
        }
        if let moon = moonPhase, !moon.isEmpty { parts.append(moon) }
        if let stress = stressLabel, !stress.isEmpty { parts.append(stress) }
        return parts
    }

    public var isEmpty: Bool {
        summaryParts.isEmpty && (stardate?.isEmpty ?? true)
    }
}

// MARK: - Collection & Entry Entities

public struct PoesisCollection: Codable, Identifiable, Equatable, Sendable {
    public var id: UUID
    public var userId: UUID?
    public var title: String
    public var description: String
    public var icon: String
    public var colorHex: String
    public var sortOrder: Int
    public var isDeleted: Bool
    public var createdAt: Date
    public var updatedAt: Date

    public init(
        id: UUID = UUID(),
        userId: UUID? = nil,
        title: String,
        description: String = "",
        icon: String = "book.closed",
        colorHex: String = "#A78BFA",
        sortOrder: Int = 0,
        isDeleted: Bool = false,
        createdAt: Date = Date(),
        updatedAt: Date = Date()
    ) {
        self.id = id
        self.userId = userId
        self.title = title
        self.description = description
        self.icon = icon
        self.colorHex = colorHex
        self.sortOrder = sortOrder
        self.isDeleted = isDeleted
        self.createdAt = createdAt
        self.updatedAt = updatedAt
    }

    enum CodingKeys: String, CodingKey {
        case id
        case userId = "user_id"
        case title
        case description
        case icon
        case colorHex = "color_hex"
        case sortOrder = "sort_order"
        case isDeleted = "is_deleted"
        case createdAt = "created_at"
        case updatedAt = "updated_at"
    }
}

public struct PoesisEntry: Codable, Identifiable, Equatable, Sendable {
    public var id: UUID
    public var userId: UUID?
    public var collectionId: UUID?
    public var entryKind: PoesisEntryKind
    public var title: String
    public var subtitle: String
    public var body: String
    public var excerpt: String
    public var language: PoesisLanguage
    public var mood: PoesisMood?
    public var tags: [String]
    public var style: PoesisStyle
    public var contextMeta: PoesisContextMeta?
    public var sourceTagdosNoteId: UUID?
    public var sourcePrismClipId: UUID?
    public var wordCount: Int
    public var stanzaCount: Int
    public var isPinned: Bool
    public var isFavorite: Bool
    public var isVeiled: Bool
    public var isDraft: Bool
    public var isDeleted: Bool
    public var sortOrder: Double?
    public var writtenAt: Date
    public var createdAt: Date
    public var updatedAt: Date

    public init(
        id: UUID = UUID(),
        userId: UUID? = nil,
        collectionId: UUID? = nil,
        entryKind: PoesisEntryKind = .poem,
        title: String = "",
        subtitle: String = "",
        body: String = "",
        excerpt: String? = nil,
        language: PoesisLanguage = .ro,
        mood: PoesisMood? = nil,
        tags: [String] = [],
        style: PoesisStyle? = nil,
        contextMeta: PoesisContextMeta? = nil,
        sourceTagdosNoteId: UUID? = nil,
        sourcePrismClipId: UUID? = nil,
        wordCount: Int? = nil,
        stanzaCount: Int? = nil,
        isPinned: Bool = false,
        isFavorite: Bool = false,
        isVeiled: Bool = false,
        isDraft: Bool = false,
        isDeleted: Bool = false,
        sortOrder: Double? = nil,
        writtenAt: Date = Date(),
        createdAt: Date = Date(),
        updatedAt: Date = Date()
    ) {
        self.id = id
        self.userId = userId
        self.collectionId = collectionId
        self.entryKind = entryKind
        self.title = title
        self.subtitle = subtitle
        self.body = body
        self.excerpt = excerpt ?? PoesisFormattingEngine.computeExcerpt(body: body, kind: entryKind)
        self.language = language
        self.mood = mood
        self.tags = tags
        self.style = style ?? PoesisStyle.defaultFor(kind: entryKind)
        self.contextMeta = contextMeta
        self.sourceTagdosNoteId = sourceTagdosNoteId
        self.sourcePrismClipId = sourcePrismClipId
        let metrics = PoesisFormattingEngine.computeMetrics(body: body, kind: entryKind)
        self.wordCount = wordCount ?? metrics.words
        self.stanzaCount = stanzaCount ?? metrics.stanzas
        self.isPinned = isPinned
        self.isFavorite = isFavorite
        self.isVeiled = isVeiled
        self.isDraft = isDraft
        self.isDeleted = isDeleted
        self.sortOrder = sortOrder
        self.writtenAt = writtenAt
        self.createdAt = createdAt
        self.updatedAt = updatedAt
    }

    public var displayTitle: String {
        let trimmed = title.trimmingCharacters(in: .whitespacesAndNewlines)
        if !trimmed.isEmpty { return trimmed }
        let firstLine = body
            .components(separatedBy: .newlines)
            .map { $0.trimmingCharacters(in: .whitespacesAndNewlines) }
            .first { !$0.isEmpty }
        if let firstLine {
            return firstLine.count > 44 ? String(firstLine.prefix(44)) + "…" : firstLine
        }
        return "Untitled \(entryKind.displayName)"
    }

    public var stardate: String {
        PoesisStardate.format(from: writtenAt)
    }

    public mutating func recomputeDerivedFields() {
        self.excerpt = PoesisFormattingEngine.computeExcerpt(body: body, kind: entryKind)
        let metrics = PoesisFormattingEngine.computeMetrics(body: body, kind: entryKind)
        self.wordCount = metrics.words
        self.stanzaCount = metrics.stanzas
    }

    enum CodingKeys: String, CodingKey {
        case id
        case userId = "user_id"
        case collectionId = "collection_id"
        case entryKind = "entry_kind"
        case title
        case subtitle
        case body
        case excerpt
        case language
        case mood
        case tags
        case style = "style_json"
        case contextMeta = "context_meta"
        case sourceTagdosNoteId = "source_tagdos_note_id"
        case sourcePrismClipId = "source_prism_clip_id"
        case wordCount = "word_count"
        case stanzaCount = "stanza_count"
        case isPinned = "is_pinned"
        case isFavorite = "is_favorite"
        case isVeiled = "is_veiled"
        case isDraft = "is_draft"
        case isDeleted = "is_deleted"
        case sortOrder = "sort_order"
        case writtenAt = "written_at"
        case createdAt = "created_at"
        case updatedAt = "updated_at"
    }

    public init(from decoder: Decoder) throws {
        let c = try decoder.container(keyedBy: CodingKeys.self)
        self.id = try c.decode(UUID.self, forKey: .id)
        self.userId = try c.decodeIfPresent(UUID.self, forKey: .userId)
        self.collectionId = try c.decodeIfPresent(UUID.self, forKey: .collectionId)
        let kind = try c.decodeIfPresent(PoesisEntryKind.self, forKey: .entryKind) ?? .poem
        self.entryKind = kind
        self.title = try c.decodeIfPresent(String.self, forKey: .title) ?? ""
        self.subtitle = try c.decodeIfPresent(String.self, forKey: .subtitle) ?? ""
        let bodyText = try c.decodeIfPresent(String.self, forKey: .body) ?? ""
        self.body = bodyText
        self.excerpt = try c.decodeIfPresent(String.self, forKey: .excerpt)
            ?? PoesisFormattingEngine.computeExcerpt(body: bodyText, kind: kind)
        self.language = try c.decodeIfPresent(PoesisLanguage.self, forKey: .language) ?? .ro
        self.mood = try c.decodeIfPresent(PoesisMood.self, forKey: .mood)
        self.tags = try c.decodeIfPresent([String].self, forKey: .tags) ?? []
        self.style = try c.decodeIfPresent(PoesisStyle.self, forKey: .style) ?? PoesisStyle.defaultFor(kind: kind)
        self.contextMeta = try c.decodeIfPresent(PoesisContextMeta.self, forKey: .contextMeta)
        self.sourceTagdosNoteId = try c.decodeIfPresent(UUID.self, forKey: .sourceTagdosNoteId)
        self.sourcePrismClipId = try c.decodeIfPresent(UUID.self, forKey: .sourcePrismClipId)
        let metrics = PoesisFormattingEngine.computeMetrics(body: bodyText, kind: kind)
        self.wordCount = try c.decodeIfPresent(Int.self, forKey: .wordCount) ?? metrics.words
        self.stanzaCount = try c.decodeIfPresent(Int.self, forKey: .stanzaCount) ?? metrics.stanzas
        self.isPinned = try c.decodeIfPresent(Bool.self, forKey: .isPinned) ?? false
        self.isFavorite = try c.decodeIfPresent(Bool.self, forKey: .isFavorite) ?? false
        self.isVeiled = try c.decodeIfPresent(Bool.self, forKey: .isVeiled) ?? false
        self.isDraft = try c.decodeIfPresent(Bool.self, forKey: .isDraft) ?? false
        self.isDeleted = try c.decodeIfPresent(Bool.self, forKey: .isDeleted) ?? false
        self.sortOrder = try c.decodeIfPresent(Double.self, forKey: .sortOrder)
        let now = Date()
        self.writtenAt = try c.decodeIfPresent(Date.self, forKey: .writtenAt) ?? now
        self.createdAt = try c.decodeIfPresent(Date.self, forKey: .createdAt) ?? now
        self.updatedAt = try c.decodeIfPresent(Date.self, forKey: .updatedAt) ?? now
    }
}

// MARK: - Lightweight Widget Snapshot (<3 KB stored in GroupDefaults)

public struct PoesisWidgetEntryPreview: Codable, Identifiable, Equatable, Sendable {
    public var id: UUID
    public var title: String
    public var excerpt: String
    public var entryKind: PoesisEntryKind
    public var isFavorite: Bool
    public var isVeiled: Bool
    public var isDraft: Bool
    public var writtenAt: Date
    public var stardate: String
    public var moodHex: String?
    public var paperHex: String

    public init(from entry: PoesisEntry) {
        self.id = entry.id
        self.title = entry.displayTitle
        self.excerpt = String(entry.excerpt.prefix(160))
        self.entryKind = entry.entryKind
        self.isFavorite = entry.isFavorite
        self.isVeiled = entry.isVeiled
        self.isDraft = entry.isDraft
        self.writtenAt = entry.writtenAt
        self.stardate = entry.stardate
        self.moodHex = entry.mood?.accentHex
        self.paperHex = entry.style.paper.backgroundHex
    }
}

public struct PoesisWidgetSnapshot: Codable, Equatable, Sendable {
    public static let storageKey = "poesis_widget_snapshot_v1"

    public var totalEntries: Int
    public var draftCount: Int
    public var latestEntries: [PoesisWidgetEntryPreview]
    public var updatedAt: Date

    public init(
        totalEntries: Int = 0,
        draftCount: Int = 0,
        latestEntries: [PoesisWidgetEntryPreview] = [],
        updatedAt: Date = Date()
    ) {
        self.totalEntries = totalEntries
        self.draftCount = draftCount
        self.latestEntries = Array(latestEntries.prefix(4))
        self.updatedAt = updatedAt
    }

    public static func load() -> PoesisWidgetSnapshot {
        guard let data = GroupDefaults.shared.userDefaults.data(forKey: storageKey),
              let snap = try? JSONDecoder().decode(PoesisWidgetSnapshot.self, from: data) else {
            return PoesisWidgetSnapshot()
        }
        return snap
    }

    public func save() {
        if let data = try? JSONEncoder().encode(self) {
            GroupDefaults.shared.userDefaults.set(data, forKey: Self.storageKey)
        }
    }
}

// MARK: - Deterministic Stardate Engine (Zero Egress)

public enum PoesisStardate {
    /// Canonical formula: `(UTC_year - 1978) * 1000.0 + yearFraction * 1000.0`, formatted to 1 decimal.
    public static func compute(from date: Date) -> Double {
        var cal = Calendar(identifier: .gregorian)
        cal.timeZone = TimeZone(secondsFromGMT: 0)!
        let year = cal.component(.year, from: date)
        guard let startOfYear = cal.date(from: DateComponents(timeZone: cal.timeZone, year: year, month: 1, day: 1)),
              let startOfNextYear = cal.date(from: DateComponents(timeZone: cal.timeZone, year: year + 1, month: 1, day: 1)) else {
            return Double(year - 1978) * 1000.0
        }
        let span = startOfNextYear.timeIntervalSince(startOfYear)
        let elapsed = date.timeIntervalSince(startOfYear)
        let fraction = span > 0 ? max(0, min(1, elapsed / span)) : 0
        return Double(year - 1978) * 1000.0 + fraction * 1000.0
    }

    public static func format(from date: Date) -> String {
        String(format: "%.1f", locale: Locale(identifier: "en_US_POSIX"), compute(from: date))
    }

    public static func displayString(from date: Date) -> String {
        "STARDATE \(format(from: date))"
    }
}

// MARK: - Deterministic Formatting & Voice Command Engine

public enum PoesisFormattingEngine {
    /// Precomputes compact excerpt (~180 chars / up to 3 non-empty lines) for smartwatch & card previews.
    public static func computeExcerpt(body: String, kind: PoesisEntryKind, maxChars: Int = 180) -> String {
        let trimmed = body.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !trimmed.isEmpty else { return "" }

        let result: String
        if kind == .poem {
            let lines = trimmed
                .components(separatedBy: .newlines)
                .map { $0.trimmingCharacters(in: .whitespaces) }
                .filter { !$0.isEmpty }
                .prefix(3)
            result = lines.joined(separator: "\n")
        } else {
            result = trimmed
                .replacingOccurrences(of: "\\s+", with: " ", options: .regularExpression)
        }

        if result.count <= maxChars { return result }
        let idx = result.index(result.startIndex, offsetBy: maxChars - 1)
        return String(result[..<idx]).trimmingCharacters(in: .whitespacesAndNewlines) + "…"
    }

    /// Computes word count and stanza (or verse-group / paragraph) count deterministically.
    public static func computeMetrics(body: String, kind: PoesisEntryKind) -> (words: Int, stanzas: Int) {
        let trimmed = body.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !trimmed.isEmpty else { return (0, 0) }

        let words = trimmed.split { $0.isWhitespace || $0.isNewline }.count
        let blocks = trimmed
            .components(separatedBy: "\n\n")
            .map { $0.trimmingCharacters(in: .whitespacesAndNewlines) }
            .filter { !$0.isEmpty }
        return (words, max(1, blocks.count))
    }

    public static func countVerses(body: String) -> Int {
        body.components(separatedBy: .newlines)
            .map { $0.trimmingCharacters(in: .whitespaces) }
            .filter { !$0.isEmpty }
            .count
    }

    /// Splits a poem body into stanzas while keeping exact hard line breaks inside each stanza.
    public static func splitStanzas(_ body: String) -> [[String]] {
        let normalized = body
            .replacingOccurrences(of: "\r\n", with: "\n")
            .replacingOccurrences(of: "\r", with: "\n")
        var stanzas: [[String]] = []
        var current: [String] = []

        for rawLine in normalized.components(separatedBy: "\n") {
            if rawLine.trimmingCharacters(in: .whitespaces).isEmpty {
                if !current.isEmpty {
                    stanzas.append(current)
                    current = []
                }
            } else {
                current.append(rawLine)
            }
        }
        if !current.isEmpty {
            stanzas.append(current)
        }
        return stanzas
    }

    /// Optional RO/EN voice command processor for hands-free poetry & journaling dictation.
    /// Case-insensitive and diacritic-tolerant.
    public static func processVoiceTranscript(_ text: String, commandsEnabled: Bool = true) -> String {
        guard commandsEnabled, !text.isEmpty else { return text }

        let stanzaPatterns = [
            "strofa noua",
            "paragraf nou",
            "new stanza",
            "new paragraph"
        ]
        let linePatterns = [
            "vers nou",
            "linie noua",
            "rand nou",
            "new line",
            "next line"
        ]

        // Build diacritic-tolerant regex pattern for each phrase without touching regex escapes
        var output = text
        for pattern in stanzaPatterns {
            let rx = diacriticTolerantPattern(pattern)
            output = output.replacingOccurrences(
                of: "(?i)[,;:.]?[ \\t]*\\b\(rx)\\b[,;:.]?[ \\t]*",
                with: "\n\n",
                options: .regularExpression
            )
        }
        for pattern in linePatterns {
            let rx = diacriticTolerantPattern(pattern)
            output = output.replacingOccurrences(
                of: "(?i)[,;:.]?[ \\t]*\\b\(rx)\\b[,;:.]?[ \\t]*",
                with: "\n",
                options: .regularExpression
            )
        }

        // Clean extra spaces around newlines and clamp 3+ newlines to \n\n
        output = output.replacingOccurrences(of: "[ \\t]+\\n", with: "\n", options: .regularExpression)
        output = output.replacingOccurrences(of: "\\n[ \\t]+", with: "\n", options: .regularExpression)
        output = output.replacingOccurrences(of: "\\n{3,}", with: "\n\n", options: .regularExpression)
        return output.trimmingCharacters(in: CharacterSet(charactersIn: " \t"))
    }

    private static func diacriticTolerantPattern(_ ascii: String) -> String {
        var res = ""
        for ch in ascii {
            switch ch {
            case " ": res += "\\s+"
            case "a": res += "[aăâ]"
            case "i": res += "[iî]"
            case "s": res += "[sșş]"
            case "t": res += "[tțţ]"
            default: res.append(ch)
            }
        }
        return res
    }

    /// Lightweight inline Markdown-lite (`**bold**`, `*italic*`) to `AttributedString`, preserving original casing.
    public static func inlineAttributed(_ text: String) -> AttributedString {
        if let parsed = try? AttributedString(
            markdown: text,
            options: AttributedString.MarkdownParsingOptions(
                interpretedSyntax: .inlineOnlyPreservingWhitespace,
                failurePolicy: .returnPartiallyParsedIfPossible
            )
        ) {
            return parsed
        }
        return AttributedString(text)
    }
}
