import Foundation
import DailyCore

@MainActor
public final class WidgetDarwinMutationListener {
    public static let shared = WidgetDarwinMutationListener()
    private var isListening = false
    
    private init() {}
    
    public func startListening() {
        guard !isListening else { return }
        isListening = true
        
        let center = CFNotificationCenterGetDarwinNotifyCenter()
        let name = CFNotificationName(WidgetDataCoordinator.darwinMutationNotificationName as CFString)
        
        CFNotificationCenterAddObserver(
            center,
            Unmanaged.passUnretained(self).toOpaque(),
            { _, _, _, _, _ in
                DispatchQueue.main.async {
                    Task { @MainActor in
                        WidgetDataCoordinator.shared.synchronizeDefaults()

                        let previousLedgerText = SmartLedgerStore.shared.rawText
                        SmartLedgerStore.shared.reloadFromStorage()
                        let ledgerChanged = SmartLedgerStore.shared.rawText != previousLedgerText

                        TagdosStore.shared.reloadFromWidgetMutation()

                        HabitsService.shared.reloadFromLocalStorage()
                        await HabitsService.shared.flushOfflineQueue()

                        if ledgerChanged {
                            await SmartLedgerStore.shared.syncWithSupabase()
                        }
                    }
                }
            },
            name.rawValue,
            nil,
            .deliverImmediately
        )
    }
}
