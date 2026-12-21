import AppKit
import SwiftUI
import DailyCore

/// Manages independent multi-monitor floating macOS windows for Prism Studio ("Pop-Out Window").
@MainActor
public final class PrismWindowManager: NSObject, ObservableObject, NSWindowDelegate {
    public static let shared = PrismWindowManager()

    @Published public private(set) var isPopOutWindowActive: Bool = false
    @Published public private(set) var isPhotoViewerWindowActive: Bool = false
    @Published public private(set) var isImageEditorWindowActive: Bool = false

    private var popoutController: NSWindowController?
    private var photoViewerController: NSWindowController?
    private var imageEditorController: NSWindowController?

    private override init() {
        super.init()
    }

    public func openPopOutWindow(initialUrl: String? = nil) {
        if let initialUrl = initialUrl, !initialUrl.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty {
            _ = PrismStore.shared.openNewTab(url: initialUrl, isPrivate: false, selectImmediately: true)
        }
        if let existing = popoutController?.window {
            existing.makeKeyAndOrderFront(nil)
            NSApp.activate(ignoringOtherApps: true)
            isPopOutWindowActive = true
            return
        }

        let window = NSWindow(
            contentRect: NSRect(x: 0, y: 0, width: 1180, height: 800),
            styleMask: [.titled, .closable, .miniaturizable, .resizable, .fullSizeContentView],
            backing: .buffered,
            defer: false
        )
        window.minSize = NSSize(width: 760, height: 560)
        window.center()
        window.title = "Prism — Assisted Web Studio"
        window.titlebarAppearsTransparent = true
        window.titleVisibility = .hidden
        window.titlebarSeparatorStyle = .none
        window.isMovableByWindowBackground = true
        window.isReleasedWhenClosed = false
        window.delegate = self

        window.backgroundColor = ActiveUISkinCache.current.isLcars ? .black : nil

        let root = DailyThemedWindowHost {
            LiquidGlassBackground {
                PrismMainView(
                    isInPopOutWindow: true,
                    defaultResearchSplit: true,
                    onNavigateBack: { [weak window] in
                        window?.close()
                    }
                )
            }
        }
        .ignoresSafeArea(.all)

        window.contentView = NSHostingView(rootView: root)

        let controller = NSWindowController(window: window)
        popoutController = controller
        isPopOutWindowActive = true
        controller.showWindow(nil)
        window.makeKeyAndOrderFront(nil)
        NSApp.activate(ignoringOtherApps: true)
    }

    public func focusPopOutWindow() {
        if let window = popoutController?.window {
            window.makeKeyAndOrderFront(nil)
            NSApp.activate(ignoringOtherApps: true)
        }
    }

    public func closePopOutWindow() {
        popoutController?.window?.close()
        popoutController = nil
        isPopOutWindowActive = false
    }

    public func openPhotoViewerWindow(
        initialSource: PrismPhotoSourceMode = .vault,
        initialFolderId: UUID? = nil
    ) {
        if let existing = photoViewerController?.window {
            existing.makeKeyAndOrderFront(nil)
            NSApp.activate(ignoringOtherApps: true)
            isPhotoViewerWindowActive = true
            return
        }

        let window = NSWindow(
            contentRect: NSRect(x: 0, y: 0, width: 1140, height: 780),
            styleMask: [.titled, .closable, .miniaturizable, .resizable, .fullSizeContentView],
            backing: .buffered,
            defer: false
        )
        window.minSize = NSSize(width: 740, height: 520)
        window.center()
        window.title = "Prism — Photo Viewer"
        window.titlebarAppearsTransparent = true
        window.titleVisibility = .hidden
        window.titlebarSeparatorStyle = .none
        window.isMovableByWindowBackground = true
        window.isReleasedWhenClosed = false
        window.delegate = self
        window.backgroundColor = ActiveUISkinCache.current.isLcars ? .black : nil

        let root = DailyThemedWindowHost {
            LiquidGlassBackground {
                PrismPhotoViewerView(
                    isStandaloneWindow: true,
                    initialSource: initialSource,
                    initialFolderId: initialFolderId
                )
            }
        }
        .ignoresSafeArea(.all)

        window.contentView = NSHostingView(rootView: root)

        let controller = NSWindowController(window: window)
        photoViewerController = controller
        isPhotoViewerWindowActive = true
        controller.showWindow(nil)
        window.makeKeyAndOrderFront(nil)
        NSApp.activate(ignoringOtherApps: true)
    }

    public func openImageEditorWindow(input: PrismEphemeralImageInput) {
        if let existing = imageEditorController?.window {
            existing.title = "Prism — \(input.title)"
            let root = DailyThemedWindowHost {
                LiquidGlassBackground {
                    PrismEphemeralImageInspectorSheet(
                        input: input,
                        isStandaloneWindow: true,
                        onClose: { [weak existing] in existing?.close() }
                    )
                }
            }
            .ignoresSafeArea(.all)
            existing.contentView = NSHostingView(rootView: root)
            existing.makeKeyAndOrderFront(nil)
            NSApp.activate(ignoringOtherApps: true)
            isImageEditorWindowActive = true
            return
        }

        let window = NSWindow(
            contentRect: NSRect(x: 0, y: 0, width: 1000, height: 740),
            styleMask: [.titled, .closable, .miniaturizable, .resizable, .fullSizeContentView],
            backing: .buffered,
            defer: false
        )
        window.minSize = NSSize(width: 680, height: 500)
        window.center()
        window.title = "Prism — \(input.title)"
        window.titlebarAppearsTransparent = true
        window.titleVisibility = .hidden
        window.titlebarSeparatorStyle = .none
        window.isMovableByWindowBackground = true
        window.isReleasedWhenClosed = false
        window.delegate = self
        window.backgroundColor = ActiveUISkinCache.current.isLcars ? .black : nil

        let root = DailyThemedWindowHost {
            LiquidGlassBackground {
                PrismEphemeralImageInspectorSheet(
                    input: input,
                    isStandaloneWindow: true,
                    onClose: { [weak window] in window?.close() }
                )
            }
        }
        .ignoresSafeArea(.all)

        window.contentView = NSHostingView(rootView: root)

        let controller = NSWindowController(window: window)
        imageEditorController = controller
        isImageEditorWindowActive = true
        controller.showWindow(nil)
        window.makeKeyAndOrderFront(nil)
        NSApp.activate(ignoringOtherApps: true)
    }

    public func windowWillClose(_ notification: Notification) {
        if let closing = notification.object as? NSWindow {
            if closing === popoutController?.window {
                popoutController = nil
                isPopOutWindowActive = false
            } else if closing === photoViewerController?.window {
                photoViewerController = nil
                isPhotoViewerWindowActive = false
            } else if closing === imageEditorController?.window {
                imageEditorController = nil
                isImageEditorWindowActive = false
            }
        }
    }
}
