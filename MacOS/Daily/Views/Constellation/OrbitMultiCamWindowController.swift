import AppKit
import SwiftUI
import DailyCore

@MainActor
public final class OrbitMultiCamWindowController: NSObject, NSWindowDelegate {
    public static let shared = OrbitMultiCamWindowController()

    private var window: NSWindow?

    private override init() {
        super.init()
    }

    public func openOrFocus() {
        if let existing = window {
            existing.makeKeyAndOrderFront(nil)
            NSApp.activate(ignoringOtherApps: true)
            return
        }

        let hosting = NSHostingController(rootView: DailyThemedWindowHost { OrbitMultiCamDirectorView() })
        let win = NSWindow(contentViewController: hosting)
        win.title = "Orbit Multi-Cam Director"
        win.styleMask = [.titled, .closable, .miniaturizable, .resizable, .fullSizeContentView]
        win.titlebarAppearsTransparent = true
        win.isMovableByWindowBackground = false
        win.backgroundColor = ActiveUISkinCache.current.isLcars ? .black : NSColor(red: 0.03, green: 0.05, blue: 0.10, alpha: 1.0)
        win.setContentSize(NSSize(width: 960, height: 600))
        win.minSize = NSSize(width: 640, height: 420)
        win.center()
        win.delegate = self
        win.isReleasedWhenClosed = false
        win.makeKeyAndOrderFront(nil)
        NSApp.activate(ignoringOtherApps: true)
        self.window = win
    }

    public func close() {
        window?.close()
    }

    public func windowWillClose(_ notification: Notification) {
        window = nil
        OrbitLocalObsMjpegServer.shared.stop()
        if OrbitConstellationService.shared.isMultiCamDirectorPresented ||
            !OrbitConstellationService.shared.activeIncomingCameras.isEmpty {
            Task { @MainActor in
                await OrbitConstellationService.shared.stopAllIncomingCameras()
            }
        }
    }
}
