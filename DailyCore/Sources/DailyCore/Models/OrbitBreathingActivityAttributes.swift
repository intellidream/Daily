#if os(iOS) && canImport(ActivityKit)
import Foundation
import ActivityKit

@available(iOS 16.2, *)
public struct OrbitBreathingActivityAttributes: ActivityAttributes {
    public struct ContentState: Codable, Hashable, Sendable {
        public var phaseLabel: String
        public var endsAt: Date
        public var sourceDeviceName: String

        public init(phaseLabel: String, endsAt: Date, sourceDeviceName: String) {
            self.phaseLabel = phaseLabel
            self.endsAt = endsAt
            self.sourceDeviceName = sourceDeviceName
        }
    }

    public var sessionId: String
    public var title: String

    public init(sessionId: String, title: String) {
        self.sessionId = sessionId
        self.title = title
    }
}
#endif
