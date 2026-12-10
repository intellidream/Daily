#if canImport(SwiftUI)
import SwiftUI

/// Soft-feathered directional gradient mask driven purely by SwiftUI's Metal compositor.
/// Zero blur filters, zero per-glyph Path construction, and zero layout changes.
@available(iOS 18.0, macOS 15.0, *)
private struct LoreenOpticalSweepMask: ViewModifier, Animatable {
    var progress: Double
    let isIncoming: Bool

    nonisolated var animatableData: Double {
        get { progress }
        set { progress = newValue }
    }

    func body(content: Content) -> some View {
        let feather = 0.24
        let lead = progress * (1.0 + feather)
        let trail = lead - feather

        content.mask(
            LinearGradient(
                colors: isIncoming ? [.white, .clear] : [.clear, .white],
                startPoint: UnitPoint(x: trail, y: 0.5),
                endPoint: UnitPoint(x: lead, y: 0.5)
            )
        )
    }
}

/// Glyph-masked luminous prism wavefront that glides over the active text strokes
/// during transitions without illuminating empty trailing background.
@available(iOS 18.0, macOS 15.0, *)
private struct LoreenOpticalSheenOverlay<S: View>: View, Animatable {
    var progress: Double
    let isVeiling: Bool
    let maskContent: S

    nonisolated var animatableData: Double {
        get { progress }
        set { progress = newValue }
    }

    var body: some View {
        let envelope = max(0.0, sin(progress * .pi))
        let feather = 0.24
        let lead = progress * (1.0 + feather)
        let trail = lead - feather
        let tint = isVeiling
            ? Color(red: 0.72, green: 0.52, blue: 1.0) // Soft Violet when veiling
            : Color(red: 0.22, green: 0.91, blue: 1.0) // Electric Cyan when revealing

        LinearGradient(
            colors: [
                .clear,
                tint.opacity(0.45 * envelope),
                Color.white.opacity(0.75 * envelope),
                tint.opacity(0.30 * envelope),
                .clear
            ],
            startPoint: UnitPoint(x: trail - 0.08, y: 0.5),
            endPoint: UnitPoint(x: lead + 0.08, y: 0.5)
        )
        .mask(maskContent)
        .blendMode(.plusLighter)
        .allowsHitTesting(false)
    }
}

@available(iOS 18.0, macOS 15.0, *)
@MainActor
public enum LoreenVeilTransitions {
    public static let cipherWave: AnyTransition = .opacity
}

/// Renders plain text in either Loreen Script or the system font with a locked-120Hz
/// GPU Optical Prism Sweep on transitions. At rest, renders a single bare `Text` view
/// with zero masks, overlays, blur passes, or extra compositor layers.
@available(iOS 18.0, macOS 15.0, *)
public struct LoreenVeilText: View {
    public let text: String
    public let isVeiled: Bool
    public let size: CGFloat
    public let weight: Font.Weight
    public let design: Font.Design
    public let strikethrough: Bool
    public let strikethroughColor: Color?

    @Environment(\.accessibilityReduceMotion) private var reduceMotion
    @ObservedObject private var scriptStore = LoreenCustomScriptStore.shared
    @State private var displayedVeiled: Bool
    @State private var outgoingVeiled: Bool?
    @State private var sweepProgress: Double = 1.0
    @State private var transitionGen: Int = 0

    public init(
        _ text: String,
        isVeiled: Bool,
        size: CGFloat,
        weight: Font.Weight = .regular,
        design: Font.Design = .default,
        strikethrough: Bool = false,
        strikethroughColor: Color? = nil
    ) {
        self.text = text
        self.isVeiled = isVeiled
        self.size = size
        self.weight = weight
        self.design = design
        self.strikethrough = strikethrough
        self.strikethroughColor = strikethroughColor
        _displayedVeiled = State(initialValue: isVeiled)
    }

    @ViewBuilder
    private func styledText(veiled: Bool) -> some View {
        Text(text)
            .font(veiled ? .custom(scriptStore.activePostScriptName, size: size) : .system(size: size, weight: weight, design: design))
            .strikethrough(strikethrough, color: strikethroughColor)
    }

    public var body: some View {
        let targetText = styledText(veiled: displayedVeiled)

        Group {
            if let outVeiled = outgoingVeiled {
                targetText
                    .modifier(LoreenOpticalSweepMask(progress: sweepProgress, isIncoming: true))
                    .overlay(alignment: .topLeading) {
                        styledText(veiled: outVeiled)
                            .modifier(LoreenOpticalSweepMask(progress: sweepProgress, isIncoming: false))
                            .allowsHitTesting(false)
                    }
                    .overlay(alignment: .topLeading) {
                        LoreenOpticalSheenOverlay(
                            progress: sweepProgress,
                            isVeiling: displayedVeiled,
                            maskContent: targetText
                        )
                    }
            } else {
                targetText
            }
        }
        .onChange(of: isVeiled) { oldVal, newVal in
            guard oldVal != newVal || displayedVeiled != newVal else { return }
            transitionGen &+= 1
            let gen = transitionGen

            if reduceMotion {
                withAnimation(.easeInOut(duration: 0.14)) {
                    displayedVeiled = newVal
                    outgoingVeiled = nil
                    sweepProgress = 1.0
                }
                return
            }

            var resetTx = Transaction()
            resetTx.disablesAnimations = true
            withTransaction(resetTx) {
                outgoingVeiled = oldVal
                displayedVeiled = newVal
                sweepProgress = 0.0
            }

            withAnimation(.timingCurve(0.22, 0.85, 0.32, 1.0, duration: 0.34)) {
                sweepProgress = 1.0
            }

            Task { @MainActor in
                try? await Task.sleep(nanoseconds: 370_000_000)
                guard transitionGen == gen else { return }
                var endTx = Transaction()
                endTx.disablesAnimations = true
                withTransaction(endTx) {
                    outgoingVeiled = nil
                }
            }
        }
    }
}

/// Renders Markdown text (`LocalizedStringKey`) in either Loreen Script or the system font
/// with the same zero-idle-overhead GPU Optical Prism Sweep.
@available(iOS 18.0, macOS 15.0, *)
public struct LoreenVeilMarkdownText: View {
    public let text: String
    public let isVeiled: Bool
    public let size: CGFloat
    public let weight: Font.Weight

    @Environment(\.accessibilityReduceMotion) private var reduceMotion
    @ObservedObject private var scriptStore = LoreenCustomScriptStore.shared
    @State private var displayedVeiled: Bool
    @State private var outgoingVeiled: Bool?
    @State private var sweepProgress: Double = 1.0
    @State private var transitionGen: Int = 0

    public init(
        _ text: String,
        isVeiled: Bool,
        size: CGFloat,
        weight: Font.Weight = .regular
    ) {
        self.text = text
        self.isVeiled = isVeiled
        self.size = size
        self.weight = weight
        _displayedVeiled = State(initialValue: isVeiled)
    }

    @ViewBuilder
    private func styledMarkdownText(veiled: Bool) -> some View {
        Text(LocalizedStringKey(text))
            .font(veiled ? .custom(scriptStore.activePostScriptName, size: size) : .system(size: size, weight: weight))
    }

    public var body: some View {
        let targetText = styledMarkdownText(veiled: displayedVeiled)

        Group {
            if let outVeiled = outgoingVeiled {
                targetText
                    .modifier(LoreenOpticalSweepMask(progress: sweepProgress, isIncoming: true))
                    .overlay(alignment: .topLeading) {
                        styledMarkdownText(veiled: outVeiled)
                            .modifier(LoreenOpticalSweepMask(progress: sweepProgress, isIncoming: false))
                            .allowsHitTesting(false)
                    }
                    .overlay(alignment: .topLeading) {
                        LoreenOpticalSheenOverlay(
                            progress: sweepProgress,
                            isVeiling: displayedVeiled,
                            maskContent: targetText
                        )
                    }
            } else {
                targetText
            }
        }
        .onChange(of: isVeiled) { oldVal, newVal in
            guard oldVal != newVal || displayedVeiled != newVal else { return }
            transitionGen &+= 1
            let gen = transitionGen

            if reduceMotion {
                withAnimation(.easeInOut(duration: 0.14)) {
                    displayedVeiled = newVal
                    outgoingVeiled = nil
                    sweepProgress = 1.0
                }
                return
            }

            var resetTx = Transaction()
            resetTx.disablesAnimations = true
            withTransaction(resetTx) {
                outgoingVeiled = oldVal
                displayedVeiled = newVal
                sweepProgress = 0.0
            }

            withAnimation(.timingCurve(0.22, 0.85, 0.32, 1.0, duration: 0.34)) {
                sweepProgress = 1.0
            }

            Task { @MainActor in
                try? await Task.sleep(nanoseconds: 370_000_000)
                guard transitionGen == gen else { return }
                var endTx = Transaction()
                endTx.disablesAnimations = true
                withTransaction(endTx) {
                    outgoingVeiled = nil
                }
            }
        }
    }
}
#endif
