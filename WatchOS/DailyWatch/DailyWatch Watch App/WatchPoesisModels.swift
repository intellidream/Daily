import Foundation

struct WatchPoesisEntry: Codable, Identifiable, Equatable {
    let id: UUID
    var entryKind: String
    var title: String
    var excerpt: String
    var body: String?
    var language: String
    var isFavorite: Bool
    var isVeiled: Bool
    var isDraft: Bool
    var writtenAt: Date
    var updatedAt: Date

    var displayTitle: String {
        let t = title.trimmingCharacters(in: .whitespacesAndNewlines)
        if !t.isEmpty { return t }
        let first = excerpt.components(separatedBy: .newlines).first { !$0.trimmingCharacters(in: .whitespaces).isEmpty }
        return first ?? "Untitled"
    }

    var stardate: String {
        WatchPoesisStardate.format(from: writtenAt)
    }

    var kindLabel: String {
        switch entryKind {
        case "prose": return "PROSE"
        case "journal": return "LOG"
        default: return "VERSE"
        }
    }
}

enum WatchPoesisStardate {
    static func format(from date: Date) -> String {
        var cal = Calendar(identifier: .gregorian)
        cal.timeZone = TimeZone(secondsFromGMT: 0)!
        let year = cal.component(.year, from: date)
        guard let start = cal.date(from: DateComponents(timeZone: cal.timeZone, year: year, month: 1, day: 1)),
              let next = cal.date(from: DateComponents(timeZone: cal.timeZone, year: year + 1, month: 1, day: 1)) else {
            return String(format: "%.1f", Double(year - 1978) * 1000.0)
        }
        let span = next.timeIntervalSince(start)
        let frac = span > 0 ? max(0, min(1, date.timeIntervalSince(start) / span)) : 0
        return String(format: "%.1f", locale: Locale(identifier: "en_US_POSIX"), Double(year - 1978) * 1000.0 + frac * 1000.0)
    }
}

enum WatchPoesisVoiceProcessor {
    static func process(_ text: String) -> String {
        var out = text
        let stanzaPhrases = ["strofa noua", "paragraf nou", "new stanza", "new paragraph"]
        let linePhrases = ["vers nou", "linie noua", "rand nou", "new line", "next line"]
        for p in stanzaPhrases {
            out = out.replacingOccurrences(of: "(?i)[,;:.]?[ \\t]*\\b\(tolerant(p))\\b[,;:.]?[ \\t]*", with: "\n\n", options: .regularExpression)
        }
        for p in linePhrases {
            out = out.replacingOccurrences(of: "(?i)[,;:.]?[ \\t]*\\b\(tolerant(p))\\b[,;:.]?[ \\t]*", with: "\n", options: .regularExpression)
        }
        out = out.replacingOccurrences(of: "\\n{3,}", with: "\n\n", options: .regularExpression)
        return out.trimmingCharacters(in: CharacterSet(charactersIn: " \t"))
    }

    private static func tolerant(_ ascii: String) -> String {
        var r = ""
        for ch in ascii {
            switch ch {
            case " ": r += "\\s+"
            case "a": r += "[aăâ]"
            case "i": r += "[iî]"
            case "s": r += "[sșş]"
            case "t": r += "[tțţ]"
            default: r.append(ch)
            }
        }
        return r
    }
}
