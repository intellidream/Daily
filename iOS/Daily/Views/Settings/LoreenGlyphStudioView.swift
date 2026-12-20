import SwiftUI
import DailyCore
import UIKit

/// Interactive Loreen Glyph Studio for drawing custom A–Z glyphs, choosing stroke weight,
/// previewing compiled TTF output live, and toggling Default ↔ Custom with zero restart.
public struct LoreenGlyphStudioView: View {
    @Environment(\.dismiss) private var dismiss
    @ObservedObject private var store = LoreenCustomScriptStore.shared

    private let alphabet: [Character] = Array("ABCDEFGHIJKLMNOPQRSTUVWXYZ")

    @State private var selectedLetter: Character = "A"
    @State private var draftStrokes: [[LoreenPoint]] = []
    @State private var activeStroke: [LoreenPoint] = []
    @State private var showGhostDefault: Bool = true
    @State private var previewSampleText: String = "Loreen — Secretele tale ĂÂÎȘȚ"
    @State private var savedToastLetter: Character? = nil
    @State private var showResetAllAlert: Bool = false

    public init() {}

    private var selectedKey: String { String(selectedLetter) }
    private var isSelectedCustomized: Bool { store.config.overrides[selectedKey] != nil }

    public var body: some View {
        NavigationStack {
            ScrollView {
                VStack(spacing: 16) {
                    modeAndWeightCard
                    livePreviewCard
                    glyphEditorCard
                    alphabetGridCard
                }
                .padding(.horizontal, 16)
                .padding(.vertical, 12)
            }
            .background(ThemeColors.panelCanvas.ignoresSafeArea())
            .navigationTitle("Loreen Glyph Studio")
            .navigationBarTitleDisplayMode(.inline)
            .toolbar {
                ToolbarItem(placement: .topBarLeading) {
                    Button {
                        Task { await store.syncIfNeeded(force: true) }
                    } label: {
                        if store.isSyncing {
                            ProgressView().tint(ThemeColors.accentCyan)
                        } else {
                            Image(systemName: "arrow.triangle.2.circlepath")
                                .foregroundColor(ThemeColors.accentCyan)
                        }
                    }
                    .accessibilityLabel("Sync Custom Script")
                }
                ToolbarItem(placement: .confirmationAction) {
                    Button("Done") { dismiss() }
                        .foregroundColor(ThemeColors.accentCyan)
                }
            }
        }
        .preferredColorScheme(.dark)
        .onAppear {
            loadDraft(for: selectedLetter)
        }
        .alert("Reset All Custom Glyphs?", isPresented: $showResetAllAlert) {
            Button("Reset All", role: .destructive) {
                Task {
                    await store.resetAllToDefaults()
                    draftStrokes = []
                    activeStroke = []
                }
            }
            Button("Cancel", role: .cancel) {}
        } message: {
            Text("All custom A–Z drawings will be removed and Loreen Veil will revert immediately to the official Loreen Script.")
        }
    }

    // MARK: - Mode Toggle & Stroke Weight

    private var modeAndWeightCard: some View {
        VStack(alignment: .leading, spacing: 12) {
            HStack {
                VStack(alignment: .leading, spacing: 2) {
                    Text(store.config.scriptName)
                        .font(.system(size: 14, weight: .bold, design: .rounded))
                        .foregroundColor(.white)
                    Text("\(store.config.overrides.count)/26 letters customized · v\(store.config.version)")
                        .font(.system(size: 11.5))
                        .foregroundColor(Color.white.opacity(0.6))
                }
                Spacer()
                if store.config.hasCustomGlyphs {
                    Button {
                        showResetAllAlert = true
                    } label: {
                        Text("Reset All")
                            .font(.system(size: 11.5, weight: .semibold, design: .rounded))
                            .foregroundColor(Color.red.opacity(0.9))
                            .padding(.horizontal, 10)
                            .padding(.vertical, 5)
                            .background(Color.red.opacity(0.14))
                            .clipShape(Capsule())
                    }
                    .buttonStyle(.plain)
                }
            }

            Picker("Active Script Mode", selection: Binding(
                get: { store.config.isActive && store.config.hasCustomGlyphs },
                set: { wantCustom in
                    Task { await store.setCustomActive(wantCustom) }
                }
            )) {
                Text("Default Loreen").tag(false)
                Text("My Custom Script").tag(true)
            }
            .pickerStyle(.segmented)
            .disabled(!store.config.hasCustomGlyphs)

            if !store.config.hasCustomGlyphs {
                Text("Draw and save at least one letter below to compile your custom TTF and activate it.")
                    .font(.system(size: 11))
                    .foregroundColor(ThemeColors.accentCyan.opacity(0.85))
            }

            HStack(spacing: 10) {
                Text("Stroke Weight")
                    .font(.system(size: 12, weight: .semibold))
                    .foregroundColor(Color.white.opacity(0.75))
                Spacer()
                Picker("Stroke Weight", selection: Binding(
                    get: { store.config.effectiveWeight },
                    set: { newWeight in
                        Task { await store.setStrokeWeight(newWeight) }
                    }
                )) {
                    ForEach(LoreenStrokeWeight.allCases) { w in
                        Text(w.displayName).tag(w)
                    }
                }
                .pickerStyle(.segmented)
                .frame(maxWidth: 210)
            }
        }
        .padding(14)
        .background(cardBackground)
    }

    // MARK: - Live Font Preview

    private var livePreviewCard: some View {
        VStack(alignment: .leading, spacing: 10) {
            HStack {
                Text("LIVE FONT PREVIEW")
                    .font(.system(size: 10.5, weight: .bold, design: .rounded))
                    .foregroundColor(ThemeColors.accentCyan)
                Spacer()
                Text(store.activePostScriptName)
                    .font(.system(size: 10, design: .monospaced))
                    .foregroundColor(Color.white.opacity(0.45))
            }

            TextField("Type text to preview...", text: $previewSampleText)
                .textFieldStyle(.plain)
                .font(.system(size: 12.5))
                .foregroundColor(Color.white.opacity(0.75))
                .padding(.horizontal, 10)
                .padding(.vertical, 7)
                .background(Color.white.opacity(0.06))
                .clipShape(RoundedRectangle(cornerRadius: 9, style: .continuous))

            Text(previewSampleText.isEmpty ? "Loreen Veil" : previewSampleText)
                .font(.custom(store.activePostScriptName, size: 22))
                .foregroundColor(.white)
                .frame(maxWidth: .infinity, alignment: .leading)
                .padding(.vertical, 6)
        }
        .padding(14)
        .background(cardBackground)
    }

    // MARK: - Interactive Glyph Drawing Pad

    private var glyphEditorCard: some View {
        VStack(spacing: 12) {
            HStack {
                HStack(spacing: 8) {
                    Text(selectedKey)
                        .font(.system(size: 20, weight: .bold, design: .rounded))
                        .foregroundColor(.white)
                        .frame(width: 34, height: 34)
                        .background(ThemeColors.accentPurple.opacity(0.24))
                        .clipShape(RoundedRectangle(cornerRadius: 9, style: .continuous))

                    VStack(alignment: .leading, spacing: 1) {
                        Text(isSelectedCustomized ? "Custom Glyph Active" : "Using Default Loreen")
                            .font(.system(size: 13, weight: .semibold))
                            .foregroundColor(isSelectedCustomized ? ThemeColors.accentCyan : Color.white.opacity(0.8))
                        Text("Lowercase & diacritics map automatically")
                            .font(.system(size: 10.5))
                            .foregroundColor(Color.white.opacity(0.5))
                    }
                }

                Spacer()

                if savedToastLetter == selectedLetter {
                    Label("Saved", systemImage: "checkmark.circle.fill")
                        .font(.system(size: 12, weight: .bold, design: .rounded))
                        .foregroundColor(ThemeColors.accentGreen)
                        .transition(.opacity)
                }
            }

            studioCanvas
                .frame(width: 248, height: 248)

            HStack(spacing: 8) {
                Button {
                    if !draftStrokes.isEmpty {
                        draftStrokes.removeLast()
                    }
                } label: {
                    Label("Undo", systemImage: "arrow.uturn.backward")
                        .font(.system(size: 12, weight: .semibold))
                }
                .buttonStyle(.bordered)
                .tint(Color.white.opacity(0.7))
                .disabled(draftStrokes.isEmpty)

                Button {
                    draftStrokes = []
                    activeStroke = []
                } label: {
                    Label("Clear", systemImage: "trash")
                        .font(.system(size: 12, weight: .semibold))
                }
                .buttonStyle(.bordered)
                .tint(Color.white.opacity(0.7))
                .disabled(draftStrokes.isEmpty && activeStroke.isEmpty)

                Spacer()

                Button {
                    showGhostDefault.toggle()
                } label: {
                    Label("Ghost", systemImage: showGhostDefault ? "eye.fill" : "eye.slash")
                        .font(.system(size: 12, weight: .semibold))
                }
                .buttonStyle(.bordered)
                .tint(showGhostDefault ? ThemeColors.accentPurple : Color.white.opacity(0.55))
            }

            HStack(spacing: 10) {
                if isSelectedCustomized {
                    Button {
                        Task {
                            await store.resetGlyph(selectedLetter)
                            draftStrokes = []
                            activeStroke = []
                        }
                    } label: {
                        Text("Reset '\(selectedKey)'")
                            .font(.system(size: 13, weight: .semibold, design: .rounded))
                            .foregroundColor(Color.orange)
                            .frame(maxWidth: .infinity)
                            .padding(.vertical, 11)
                            .background(Color.orange.opacity(0.14))
                            .clipShape(RoundedRectangle(cornerRadius: 12, style: .continuous))
                    }
                    .buttonStyle(.plain)
                }

                Button {
                    let strokesToSave = draftStrokes
                    let letter = selectedLetter
                    triggerHaptic()
                    Task {
                        await store.saveGlyph(letter, rawStrokes: strokesToSave)
                        await MainActor.run {
                            savedToastLetter = letter
                        }
                        try? await Task.sleep(nanoseconds: 1_500_000_000)
                        await MainActor.run {
                            if savedToastLetter == letter {
                                savedToastLetter = nil
                            }
                        }
                    }
                } label: {
                    HStack(spacing: 6) {
                        if store.isCompiling {
                            ProgressView().tint(.black)
                        } else {
                            Image(systemName: "checkmark.seal.fill")
                        }
                        Text("Save Letter \(selectedKey)")
                            .font(.system(size: 13.5, weight: .bold, design: .rounded))
                    }
                    .foregroundColor(.black)
                    .frame(maxWidth: .infinity)
                    .padding(.vertical, 11)
                    .background(draftStrokes.isEmpty ? Color.white.opacity(0.2) : ThemeColors.accentCyan)
                    .clipShape(RoundedRectangle(cornerRadius: 12, style: .continuous))
                }
                .buttonStyle(.plain)
                .disabled(draftStrokes.isEmpty || store.isCompiling)
            }
        }
        .padding(14)
        .background(cardBackground)
    }

    private var studioCanvas: some View {
        GeometryReader { geo in
            let size = min(geo.size.width, geo.size.height)
            let lineWidth = max(4.0, CGFloat(store.config.effectiveWeight.rawValue) * size / 430.0)

            ZStack {
                RoundedRectangle(cornerRadius: 20, style: .continuous)
                    .fill(Color.white.opacity(0.05))
                    .overlay(
                        RoundedRectangle(cornerRadius: 20, style: .continuous)
                            .strokeBorder(ThemeColors.accentCyan.opacity(0.35), lineWidth: 1.4)
                    )

                // Typographic alignment guides (capTop=0.183, mid=0.50, baseline=0.817)
                Path { path in
                    let capY = size * 0.183
                    let midY = size * 0.50
                    let baseY = size * 0.817
                    let midX = size * 0.50
                    path.move(to: CGPoint(x: 16, y: capY))
                    path.addLine(to: CGPoint(x: size - 16, y: capY))
                    path.move(to: CGPoint(x: 16, y: midY))
                    path.addLine(to: CGPoint(x: size - 16, y: midY))
                    path.move(to: CGPoint(x: 16, y: baseY))
                    path.addLine(to: CGPoint(x: size - 16, y: baseY))
                    path.move(to: CGPoint(x: midX, y: 16))
                    path.addLine(to: CGPoint(x: midX, y: size - 16))
                }
                .stroke(Color.white.opacity(0.11), style: StrokeStyle(lineWidth: 1, dash: [4, 4]))

                if showGhostDefault {
                    Text(selectedKey)
                        .font(.loreenDefault(size: size * 0.72))
                        .foregroundColor(Color.white.opacity(0.14))
                        .allowsHitTesting(false)
                }

                Canvas { ctx, canvasSize in
                    let strokeStyle = StrokeStyle(lineWidth: lineWidth, lineCap: .round, lineJoin: .round)
                    for stroke in draftStrokes + (activeStroke.isEmpty ? [] : [activeStroke]) {
                        guard let first = stroke.first else { continue }
                        if stroke.count == 1 {
                            let r = lineWidth * 0.55
                            let rect = CGRect(
                                x: first.x * canvasSize.width - r,
                                y: first.y * canvasSize.height - r,
                                width: r * 2,
                                height: r * 2
                            )
                            ctx.fill(Path(ellipseIn: rect), with: .color(ThemeColors.accentCyan))
                            continue
                        }
                        var path = Path()
                        path.move(to: CGPoint(x: first.x * canvasSize.width, y: first.y * canvasSize.height))
                        for p in stroke.dropFirst() {
                            path.addLine(to: CGPoint(x: p.x * canvasSize.width, y: p.y * canvasSize.height))
                        }
                        ctx.stroke(path, with: .color(ThemeColors.accentCyan), style: strokeStyle)
                    }
                }
            }
            .contentShape(Rectangle())
            .highPriorityGesture(
                DragGesture(minimumDistance: 0, coordinateSpace: .local)
                    .onChanged { value in
                        let nx = min(0.98, max(0.02, value.location.x / max(1, size)))
                        let ny = min(0.98, max(0.02, value.location.y / max(1, size)))
                        activeStroke.append(LoreenPoint(x: nx, y: ny))
                    }
                    .onEnded { _ in
                        if !activeStroke.isEmpty {
                            draftStrokes.append(activeStroke)
                            activeStroke = []
                        }
                    }
            )
        }
    }

    // MARK: - A–Z Alphabet Selector

    private var alphabetGridCard: some View {
        VStack(alignment: .leading, spacing: 10) {
            Text("SELECT LETTER (A–Z)")
                .font(.system(size: 10.5, weight: .bold, design: .rounded))
                .foregroundColor(Color.white.opacity(0.55))

            LazyVGrid(
                columns: [GridItem(.adaptive(minimum: 50, maximum: 64), spacing: 8)],
                spacing: 8
            ) {
                ForEach(alphabet, id: \.self) { ch in
                    let key = String(ch)
                    let isSelected = (ch == selectedLetter)
                    let isCustom = (store.config.overrides[key] != nil)

                    Button {
                        selectedLetter = ch
                        loadDraft(for: ch)
                    } label: {
                        VStack(spacing: 3) {
                            ZStack(alignment: .topTrailing) {
                                Text(key)
                                    .font(.custom(store.activePostScriptName, size: 22))
                                    .foregroundColor(.white)
                                    .frame(maxWidth: .infinity, minHeight: 28)
                                if isCustom {
                                    Circle()
                                        .fill(ThemeColors.accentCyan)
                                        .frame(width: 6, height: 6)
                                }
                            }
                            Text(key)
                                .font(.system(size: 10, weight: .bold, design: .rounded))
                                .foregroundColor(isSelected ? ThemeColors.accentCyan : Color.white.opacity(0.55))
                        }
                        .padding(6)
                        .background(
                            RoundedRectangle(cornerRadius: 11, style: .continuous)
                                .fill(isSelected ? ThemeColors.accentCyan.opacity(0.18) : Color.white.opacity(0.05))
                                .overlay(
                                    RoundedRectangle(cornerRadius: 11, style: .continuous)
                                        .strokeBorder(
                                            isSelected ? ThemeColors.accentCyan : (isCustom ? ThemeColors.accentPurple.opacity(0.45) : Color.white.opacity(0.08)),
                                            lineWidth: isSelected ? 1.5 : 1
                                        )
                                )
                        )
                    }
                    .buttonStyle(.plain)
                }
            }
        }
        .padding(14)
        .background(cardBackground)
    }

    private var cardBackground: some View {
        RoundedRectangle(cornerRadius: 16, style: .continuous)
            .fill(Color.white.opacity(0.05))
            .overlay(
                RoundedRectangle(cornerRadius: 16, style: .continuous)
                    .strokeBorder(Color.white.opacity(0.1), lineWidth: 1)
            )
    }

    private func loadDraft(for letter: Character) {
        draftStrokes = store.config.overrides[String(letter)] ?? []
        activeStroke = []
    }

    private func triggerHaptic() {
        let gen = UIImpactFeedbackGenerator(style: .medium)
        gen.impactOccurred()
    }
}
