import XCTest
import CoreGraphics
import ImageIO
import UniformTypeIdentifiers
@testable import DailyCore

final class FeedbackHubTests: XCTestCase {

    func testDiagnosticsSanitizerStripsPiiAndSecrets() {
        let jwt = "eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCJ9.eyJzdWIiOiIxMjM0NTY3ODkwIn0.dozjgNryP4J3jVmNHl0w5N_XgL0n3I9PlFUP0THsR8U"
        let pat = ["sbp", "0123456789abcdef0123456789abcdef"].joined(separator: "_")
        let raw = "Auth failed for user@example.com from 192.168.1.42 phone +40 722 123 456 with Bearer \(jwt) and \(pat)"
        let clean = FeedbackDiagnosticsBuffer.sanitize(raw)

        XCTAssertFalse(clean.contains("user@example.com"))
        XCTAssertFalse(clean.contains("192.168.1.42"))
        XCTAssertFalse(clean.contains("722 123 456"))
        XCTAssertFalse(clean.contains("eyJhbGci"))
        XCTAssertFalse(clean.contains(pat))
        XCTAssertTrue(clean.contains("[EMAIL_REDACTED]"))
        XCTAssertTrue(clean.contains("[IP_REDACTED]"))
        XCTAssertTrue(clean.contains("[PHONE_REDACTED]"))
        XCTAssertTrue(clean.contains("Bearer [REDACTED]"))
        XCTAssertTrue(clean.contains("[PAT_REDACTED]"))
    }

    func testDiagnosticsBufferCapsCapacityAndPayloadSize() {
        let buffer = FeedbackDiagnosticsBuffer(maxCapacity: 80)
        for i in 0..<120 {
            buffer.record(category: "network", level: "warn", message: "Event \(i) " + String(repeating: "x", count: 200))
        }

        let events = buffer.recentEvents()
        XCTAssertEqual(events.count, 80)
        XCTAssertTrue(events.first?.message.contains("Event 40") ?? false)

        let payload = buffer.buildDiagnosticsPayload(module: .health, includeBasicContext: true, includeLogs: true)
        XCTAssertNotNil(payload)

        let data = try? JSONEncoder().encode(payload)
        XCTAssertNotNil(data)
        XCTAssertLessThanOrEqual(data?.count ?? Int.max, 16_384, "Diagnostics JSON must stay under Postgres 16 KB constraint")
    }

    func testMediaProcessorCompressesAndBurnsRedactions() throws {
        // Generate an in-memory 2400x1600 test bitmap
        let width = 2400
        let height = 1600
        let colorSpace = CGColorSpaceCreateDeviceRGB()
        guard let ctx = CGContext(
            data: nil,
            width: width,
            height: height,
            bitsPerComponent: 8,
            bytesPerRow: 0,
            space: colorSpace,
            bitmapInfo: CGImageAlphaInfo.noneSkipLast.rawValue
        ) else {
            XCTFail("Failed to allocate CGContext")
            return
        }
        ctx.setFillColor(CGColor(red: 0.15, green: 0.55, blue: 0.85, alpha: 1.0))
        ctx.fill(CGRect(x: 0, y: 0, width: width, height: height))
        ctx.setFillColor(CGColor(red: 0.95, green: 0.25, blue: 0.35, alpha: 1.0))
        ctx.fill(CGRect(x: 200, y: 200, width: 600, height: 400))

        guard let cgImage = ctx.makeImage() else {
            XCTFail("Failed to create CGImage")
            return
        }

        let rawData = NSMutableData()
        guard let dest = CGImageDestinationCreateWithData(rawData, UTType.png.identifier as CFString, 1, nil) else {
            XCTFail("Failed to create PNG destination")
            return
        }
        CGImageDestinationAddImage(dest, cgImage, nil)
        XCTAssertTrue(CGImageDestinationFinalize(dest))

        let redactedData = FeedbackMediaProcessor.applyRedactionRects(
            rawData as Data,
            normalizedRects: [CGRect(x: 0.1, y: 0.1, width: 0.4, height: 0.3)]
        )
        XCTAssertNotNil(redactedData)

        let compressed = FeedbackMediaProcessor.compressImage(redactedData!)
        XCTAssertNotNil(compressed)
        XCTAssertEqual(compressed?.width, 1280)
        XCTAssertEqual(compressed?.height, 853)
        XCTAssertLessThanOrEqual(compressed?.imageData.count ?? Int.max, 480_000)
        XCTAssertLessThan(compressed?.thumbnailData.count ?? Int.max, compressed?.imageData.count ?? 0)
    }

    func testCodablePayloadsDecodeCorrectly() throws {
        let ingestJson = """
        {
          "ok": true,
          "feedback_id": "11111111-1111-1111-1111-111111111111",
          "status": "new",
          "title": "Sleep chart clipping",
          "ai_engine": "deterministic",
          "gemini_configured": false,
          "ai_summary": "Hypnogram clips on right edge",
          "ai_tags": ["health", "ui-polish"],
          "ai_sentiment": "neutral",
          "ai_suggested_severity": "medium",
          "upload_urls": []
        }
        """.data(using: .utf8)!

        let ingest = try JSONDecoder().decode(FeedbackIngestResponse.self, from: ingestJson)
        XCTAssertTrue(ingest.ok)
        XCTAssertEqual(ingest.aiEngine, "deterministic")
        XCTAssertFalse(ingest.geminiConfigured)

        let digestJson = """
        {
          "ai_engine": "deterministic",
          "gemini_configured": false,
          "generated_at": "2026-12-15T10:00:00Z",
          "executive_summary": "Analyzed 2 open items.",
          "themes": [
            {
              "cluster_title": "HEALTH · BUG (2)",
              "count": 2,
              "severity": "high",
              "module": "health",
              "feedback_ids": ["11111111-1111-1111-1111-111111111111"],
              "recommendation": "Inspect Sleep chart layout"
            }
          ],
          "top_actions": ["[HIGH] Inspect Sleep chart layout"],
          "markdown_report": "# Digest"
        }
        """.data(using: .utf8)!

        let digest = try JSONDecoder().decode(AdminFeedbackDigest.self, from: digestJson)
        XCTAssertEqual(digest.themes.count, 1)
        XCTAssertEqual(digest.themes.first?.module, "health")
    }
}
