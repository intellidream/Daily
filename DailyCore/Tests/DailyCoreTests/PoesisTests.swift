import XCTest
@testable import DailyCore

final class PoesisTests: XCTestCase {
    func testStardateFormula() {
        var cal = Calendar(identifier: .gregorian)
        cal.timeZone = TimeZone(secondsFromGMT: 0)!
        let jan1 = cal.date(from: DateComponents(timeZone: cal.timeZone, year: 2026, month: 1, day: 1))!
        XCTAssertEqual(PoesisStardate.format(from: jan1), "48000.0")

        let jul2 = cal.date(from: DateComponents(timeZone: cal.timeZone, year: 2026, month: 7, day: 2, hour: 12))!
        let val = PoesisStardate.compute(from: jul2)
        XCTAssertGreaterThan(val, 48499.0)
        XCTAssertLessThan(val, 48505.0)
    }

    func testVoiceCommandProcessingRomanianAndEnglish() {
        let roInput = "Sub cerul adânc vers nou Stelele tac strofă nouă Un gând rămâne linie noua Până dimineață"
        let roOut = PoesisFormattingEngine.processVoiceTranscript(roInput, commandsEnabled: true)
        XCTAssertEqual(roOut, "Sub cerul adânc\nStelele tac\n\nUn gând rămâne\nPână dimineață")

        let roAscii = "Prima linie rand nou a doua linie strofa noua strofa doi"
        XCTAssertEqual(
            PoesisFormattingEngine.processVoiceTranscript(roAscii, commandsEnabled: true),
            "Prima linie\na doua linie\n\nstrofa doi"
        )

        let enInput = "Silent harbour new line silver tide new stanza We drift away"
        XCTAssertEqual(
            PoesisFormattingEngine.processVoiceTranscript(enInput, commandsEnabled: true),
            "Silent harbour\nsilver tide\n\nWe drift away"
        )

        // When disabled, preserve literal phrase
        XCTAssertEqual(
            PoesisFormattingEngine.processVoiceTranscript("hello new line world", commandsEnabled: false),
            "hello new line world"
        )
    }

    func testExcerptAndStanzaMetrics() {
        let poem = "Line one\nLine two\nLine three\nLine four\n\nStanza two line one\nStanza two line two"
        let excerpt = PoesisFormattingEngine.computeExcerpt(body: poem, kind: .poem)
        XCTAssertEqual(excerpt, "Line one\nLine two\nLine three")

        let metrics = PoesisFormattingEngine.computeMetrics(body: poem, kind: .poem)
        XCTAssertEqual(metrics.stanzas, 2)
        XCTAssertEqual(metrics.words, 16)
        XCTAssertEqual(PoesisFormattingEngine.countVerses(body: poem), 6)
    }

    func testAppSettingsPoesisVeilRoundTrip() throws {
        var s = AppSettings()
        XCTAssertTrue(s.loreenVeilApplyToPoesis)
        s.loreenVeilUnlocked = true
        s.loreenVeilEnabled = true
        s.loreenVeilApplyToPoesis = true
        XCTAssertTrue(s.isLoreenVeilActiveForPoesis)

        let data = try JSONEncoder().encode(s)
        let decoded = try JSONDecoder().decode(AppSettings.self, from: data)
        XCTAssertTrue(decoded.loreenVeilApplyToPoesis)
        XCTAssertTrue(decoded.isLoreenVeilActiveForPoesis)

        // Missing key backward compatibility
        let legacyJson = "{}".data(using: .utf8)!
        let legacy = try JSONDecoder().decode(AppSettings.self, from: legacyJson)
        XCTAssertTrue(legacy.loreenVeilApplyToPoesis)
    }

    func testStyleAlignmentPersistenceAndCodable() throws {
        for align in PoesisAlignment.allCases {
            var style = PoesisStyle.defaultFor(kind: .poem)
            style.align = align
            let data = try JSONEncoder().encode(style)
            let decoded = try JSONDecoder().decode(PoesisStyle.self, from: data)
            XCTAssertEqual(decoded.align, align)
        }
    }

    @MainActor
    func testTrashLifecycle() {
        let store = PoesisStore.shared
        let created = store.createNewEntry(kind: .poem, includeContextStamp: false)
        XCTAssertTrue(store.entries.contains(where: { $0.id == created.id }))

        store.softDeleteEntry(created.id)
        XCTAssertFalse(store.entries.contains(where: { $0.id == created.id }))
        XCTAssertTrue(store.trashedEntries.contains(where: { $0.id == created.id }))

        store.restoreEntry(created.id)
        XCTAssertTrue(store.entries.contains(where: { $0.id == created.id }))
        XCTAssertFalse(store.trashedEntries.contains(where: { $0.id == created.id }))

        store.softDeleteEntry(created.id)
        store.permanentlyDeleteEntry(created.id)
        XCTAssertFalse(store.entries.contains(where: { $0.id == created.id }))
        XCTAssertFalse(store.trashedEntries.contains(where: { $0.id == created.id }))
    }

    @MainActor
    func testMakeUnsavedEntryDoesNotInsertIntoStore() {
        let store = PoesisStore.shared
        let before = store.entries.count
        let unsaved = store.makeUnsavedEntry(kind: .poem, includeContextStamp: false)
        XCTAssertEqual(store.entries.count, before)
        XCTAssertFalse(store.entries.contains(where: { $0.id == unsaved.id }))
    }

    @MainActor
    func testFractionalReorderPreservesOrder() {
        let store = PoesisStore.shared
        let e1 = store.upsertEntry(store.makeUnsavedEntry(kind: .poem, includeContextStamp: false))
        let e2 = store.upsertEntry(store.makeUnsavedEntry(kind: .prose, includeContextStamp: false))
        let e3 = store.upsertEntry(store.makeUnsavedEntry(kind: .journal, includeContextStamp: false))
        defer {
            store.permanentlyDeleteEntry(e1.id)
            store.permanentlyDeleteEntry(e2.id)
            store.permanentlyDeleteEntry(e3.id)
        }

        let visible = [e3.id, e2.id, e1.id]
        store.reorderEntry(visibleIds: visible, movedId: e1.id, toIndex: 0)
        let after = store.entries.map(\.id)
        let i1 = after.firstIndex(of: e1.id)!
        let i3 = after.firstIndex(of: e3.id)!
        XCTAssertLessThan(i1, i3)
    }
}
