import SwiftUI
import WatchKit

struct WatchPoesisView: View {
    @ObservedObject private var store = WatchPoesisStore.shared
    @ObservedObject private var theme = WatchThemeManager.shared

    @State private var draftText: String = ""
    @State private var dictatedChunk: String = ""
    @State private var selectedLanguage: String = Locale.preferredLanguages.first?.lowercased().hasPrefix("ro") == true ? "ro" : "en"
    @State private var selectedEntry: WatchPoesisEntry? = nil
    @State private var loadedBody: String? = nil
    @State private var isPeekingSelected: Bool = false

    var body: some View {
        ScrollView {
            VStack(spacing: 8) {
                if theme.isLCARS {
                    WatchLcarsHeaderBar(title: "PERSONAL LOG", accent: theme.palette.accent)
                } else {
                    HStack(spacing: 5) {
                        Image(systemName: "text.book.closed.fill")
                            .font(.system(size: 12, weight: .bold))
                            .foregroundColor(Color(hex: "#C4B5FD"))
                        Text("Poesis")
                            .font(.system(size: 14, weight: .bold, design: .serif))
                            .foregroundColor(.white)
                        Spacer()
                        Button {
                            selectedLanguage = selectedLanguage == "ro" ? "en" : "ro"
                        } label: {
                            Text(selectedLanguage.uppercased())
                                .font(.system(size: 9.5, weight: .bold, design: .monospaced))
                                .foregroundColor(.black)
                                .lineLimit(1)
                                .fixedSize()
                                .padding(.horizontal, 6)
                                .padding(.vertical, 2)
                                .background(Capsule().fill(Color(hex: "#C4B5FD")))
                        }
                        .buttonStyle(.plain)
                    }
                    .padding(.horizontal, 4)
                }

                // Voice dictation field (native watchOS RO/EN dictation + voice commands)
                TextField("Dictate verse…", text: $dictatedChunk)
                    .font(.system(size: 12))
                    .onSubmit {
                        let clean = WatchPoesisVoiceProcessor.process(dictatedChunk)
                        if !clean.isEmpty {
                            draftText = draftText.isEmpty ? clean : "\(draftText)\n\(clean)"
                        }
                        dictatedChunk = ""
                    }

                if !draftText.isEmpty {
                    VStack(alignment: .leading, spacing: 5) {
                        Text(draftText)
                            .font(.system(size: 11, design: .serif))
                            .foregroundColor(.white)
                            .lineLimit(4)
                        HStack(spacing: 5) {
                            Button {
                                store.saveVoiceDraft(text: draftText, kind: "poem", language: selectedLanguage)
                                WKInterfaceDevice.current().play(.success)
                                draftText = ""
                            } label: {
                                Text("Save")
                                    .font(.system(size: 10.5, weight: .bold))
                                    .foregroundColor(.black)
                                    .lineLimit(1)
                                    .fixedSize()
                                    .padding(.horizontal, 10)
                                    .padding(.vertical, 4)
                                    .background(Capsule().fill(theme.isLCARS ? theme.palette.primary : Color(hex: "#C4B5FD")))
                            }
                            .buttonStyle(.plain)

                            Button {
                                draftText.append("\n\n")
                            } label: {
                                Text("+ Stanza")
                                    .font(.system(size: 10, weight: .semibold))
                                    .foregroundColor(.white)
                                    .lineLimit(1)
                                    .fixedSize()
                                    .padding(.horizontal, 8)
                                    .padding(.vertical, 4)
                                    .background(Capsule().fill(Color.white.opacity(0.16)))
                            }
                            .buttonStyle(.plain)

                            Button {
                                draftText = ""
                            } label: {
                                Text("Clear")
                                    .font(.system(size: 10))
                                    .foregroundColor(.red.opacity(0.85))
                                    .lineLimit(1)
                                    .fixedSize()
                            }
                            .buttonStyle(.plain)
                        }
                    }
                    .padding(8)
                    .frame(maxWidth: .infinity, alignment: .leading)
                    .background(Color.white.opacity(0.08), in: RoundedRectangle(cornerRadius: 12))
                }

                // Recent Folios
                ForEach(store.entries.prefix(8)) { item in
                    Button {
                        isPeekingSelected = false
                        selectedEntry = item
                        loadedBody = item.body
                        Task {
                            loadedBody = await store.fetchFullBodyIfNeeded(for: item.id)
                        }
                    } label: {
                        VStack(alignment: .leading, spacing: 3) {
                            HStack {
                                Text(theme.isLCARS ? "SD \(item.stardate)" : item.kindLabel)
                                    .font(.system(size: 8.5, weight: .bold, design: .monospaced))
                                    .foregroundColor(theme.isLCARS ? theme.palette.primary : Color(hex: "#C4B5FD"))
                                if item.isVeiled {
                                    Image(systemName: "eye.slash.fill")
                                        .font(.system(size: 8))
                                        .foregroundColor(Color(hex: "#C4B5FD"))
                                }
                                Spacer()
                                if item.isDraft {
                                    Text("DRAFT").font(.system(size: 8, weight: .black)).foregroundColor(.orange)
                                }
                            }
                            Text(item.isVeiled ? "✦ ✦ ✦" : item.displayTitle)
                                .font(.system(size: 12, weight: .bold, design: .serif))
                                .foregroundColor(item.isVeiled ? .white.opacity(0.65) : .white)
                                .lineLimit(1)
                            if !item.isVeiled && !item.excerpt.isEmpty {
                                Text(item.excerpt)
                                    .font(.system(size: 10, design: .serif))
                                    .foregroundColor(.white.opacity(0.7))
                                    .lineLimit(2)
                            }
                        }
                        .padding(8)
                        .frame(maxWidth: .infinity, alignment: .leading)
                        .background(theme.isLCARS ? theme.palette.surface : Color.white.opacity(0.06), in: RoundedRectangle(cornerRadius: 12))
                    }
                    .buttonStyle(.plain)
                }
            }
            .padding(.horizontal, 4)
        }
        .sheet(item: $selectedEntry) { item in
            let masked = item.isVeiled && !isPeekingSelected
            ScrollView {
                VStack(alignment: .leading, spacing: 8) {
                    HStack {
                        Text("SD \(item.stardate)")
                            .font(.system(size: 9, weight: .bold, design: .monospaced))
                            .foregroundColor(Color(hex: "#C4B5FD"))
                        Spacer()
                        if item.isVeiled {
                            Button {
                                isPeekingSelected.toggle()
                            } label: {
                                Text(isPeekingSelected ? "Hide" : "Reveal")
                                    .font(.system(size: 9.5, weight: .bold))
                                    .foregroundColor(.black)
                                    .lineLimit(1)
                                    .fixedSize()
                                    .padding(.horizontal, 8)
                                    .padding(.vertical, 2)
                                    .background(Capsule().fill(Color(hex: "#C4B5FD")))
                            }
                            .buttonStyle(.plain)
                        }
                    }
                    Text(masked ? "✦ Loreen Veiled ✦" : item.displayTitle)
                        .font(.system(size: 14, weight: .bold, design: .serif))
                        .foregroundColor(.white)
                    Text(masked ? "Tap Reveal to view this private entry." : (loadedBody ?? item.excerpt))
                        .font(.system(size: 12, design: .serif))
                        .foregroundColor(.white.opacity(masked ? 0.65 : 0.9))
                        .lineSpacing(3)
                }
                .padding()
            }
        }
    }
}
