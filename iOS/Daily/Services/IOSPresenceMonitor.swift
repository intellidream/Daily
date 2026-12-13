import Foundation
import UIKit
import SwiftUI
import DailyCore

/// Monitors iOS Presence telemetry (foreground/background, battery level & charging state)
/// and manages battery-safe Realtime lifecycle on scene transitions.
@MainActor
public final class IOSPresenceMonitor {
    public static let shared = IOSPresenceMonitor()

    private var isConfigured = false
    private var observers: [NSObjectProtocol] = []

    private init() {}

    public func configureIfNeeded(isFoldable: Bool = false) {
        guard !isConfigured else { return }
        isConfigured = true

        UIDevice.current.isBatteryMonitoringEnabled = true
        let name = UIDevice.current.name.trimmingCharacters(in: .whitespacesAndNewlines)
        let displayName = name.isEmpty ? "iPhone" : name
        let formFactor: OrbitDeviceFormFactor = isFoldable ? .foldable : .phone

        OrbitConstellationService.shared.configure(
            platform: .ios,
            formFactor: formFactor,
            displayName: displayName,
            capabilities: OrbitDeviceCapabilities(
                canBeam: true,
                canClipboard: true,
                canScreenDirector: true,
                canLoreenVeil: true,
                canVolume: false,
                canLock: false,
                canFindRing: true
            )
        )

        let center = NotificationCenter.default
        observers.append(
            center.addObserver(forName: UIDevice.batteryLevelDidChangeNotification, object: nil, queue: .main) { [weak self] _ in
                Task { @MainActor in self?.refreshTelemetry(interaction: false) }
            }
        )
        observers.append(
            center.addObserver(forName: UIDevice.batteryStateDidChangeNotification, object: nil, queue: .main) { [weak self] _ in
                Task { @MainActor in self?.refreshTelemetry(interaction: false) }
            }
        )
    }

    public func handleScenePhase(_ phase: ScenePhase) {
        configureIfNeeded()
        switch phase {
        case .active:
            Task {
                await OrbitConstellationService.shared.start()
                refreshTelemetry(interaction: true)
            }
        case .inactive:
            refreshTelemetry(interaction: false)
        case .background:
            OrbitConstellationService.shared.updateLocalState(state: .background, interactionOccurred: false)
            Task {
                await OrbitConstellationService.shared.stop()
            }
        @unknown default:
            break
        }
    }

    public func refreshTelemetry(interaction: Bool = false, activeModule: String? = nil) {
        let level = UIDevice.current.batteryLevel
        let pct: Int? = level >= 0 ? Int((level * 100.0).rounded()) : nil

        let batState: OrbitBatteryState = switch UIDevice.current.batteryState {
        case .charging: .charging
        case .full: .full
        case .unplugged: .unplugged
        default: .unknown
        }

        let activeTab = PrismStore.shared.activeTab
        let handoff: OrbitHandoffContext? = {
            if let tab = activeTab, !tab.isPrivate, !tab.url.isEmpty, tab.url != "about:blank" {
                return OrbitHandoffContext(type: "prism_tab", title: tab.title.isEmpty ? tab.domain : tab.title, url: tab.url)
            }
            return nil
        }()

        OrbitConstellationService.shared.updateLocalState(
            state: .active,
            batteryPct: pct,
            batteryState: batState,
            activeModule: activeModule,
            handoff: .some(handoff),
            interactionOccurred: interaction
        )
    }
}
