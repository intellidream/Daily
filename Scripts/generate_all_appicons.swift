#!/usr/bin/env swift
import Cocoa
import CoreGraphics
import ImageIO
import SwiftUI
import UniformTypeIdentifiers

// MARK: - Paths
let fileManager = FileManager.default
let scriptURL = URL(fileURLWithPath: #file)
let projectRoot = scriptURL.deletingLastPathComponent().deletingLastPathComponent()

let defaultOrbitSourcePath = CommandLine.arguments.count > 1
    ? CommandLine.arguments[1]
    : "/Users/mihai/.gemini/antigravity/brain/ac8fba09-0593-44ea-bd2d-1075d28bcfb9/proposal_c_tng_1798220924476.jpg"

let masterDir = projectRoot.appendingPathComponent("Resources/AppIcon")
try fileManager.createDirectory(at: masterDir, withIntermediateDirectories: true)

// MARK: - Color Helpers
func rgb(_ hex: UInt32, _ alpha: CGFloat = 1.0) -> CGColor {
    CGColor(
        srgbRed: CGFloat((hex >> 16) & 0xFF) / 255.0,
        green: CGFloat((hex >> 8) & 0xFF) / 255.0,
        blue: CGFloat(hex & 0xFF) / 255.0,
        alpha: alpha
    )
}

func makeBitmapContext(width: Int, height: Int) -> CGContext {
    let cs = CGColorSpace(name: CGColorSpace.sRGB)!
    guard let ctx = CGContext(
        data: nil,
        width: width,
        height: height,
        bitsPerComponent: 8,
        bytesPerRow: width * 4,
        space: cs,
        bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue
    ) else {
        fatalError("Failed to allocate \(width)x\(height) bitmap context")
    }
    ctx.interpolationQuality = .high
    ctx.setAllowsAntialiasing(true)
    ctx.setShouldAntialias(true)
    return ctx
}

func savePNG(_ cgImage: CGImage, to url: URL) {
    try? fileManager.createDirectory(at: url.deletingLastPathComponent(), withIntermediateDirectories: true)
    guard let dest = CGImageDestinationCreateWithURL(url as CFURL, UTType.png.identifier as CFString, 1, nil) else {
        fatalError("Failed to create PNG destination for \(url.path)")
    }
    CGImageDestinationAddImage(dest, cgImage, nil)
    guard CGImageDestinationFinalize(dest) else {
        fatalError("Failed to finalize PNG at \(url.path)")
    }
}

func saveText(_ text: String, to url: URL) {
    try? fileManager.createDirectory(at: url.deletingLastPathComponent(), withIntermediateDirectories: true)
    try! text.write(to: url, atomically: true, encoding: .utf8)
}

func resize(_ image: CGImage, size: Int) -> CGImage {
    let ctx = makeBitmapContext(width: size, height: size)
    ctx.interpolationQuality = .high
    ctx.draw(image, in: CGRect(x: 0, y: 0, width: size, height: size))
    return ctx.makeImage()!
}

func renderCenteredOnCanvas(_ image: CGImage, canvasSize: Int, contentScale: CGFloat, backgroundColor: CGColor? = nil) -> CGImage {
    let ctx = makeBitmapContext(width: canvasSize, height: canvasSize)
    if let bg = backgroundColor {
        ctx.setFillColor(bg)
        ctx.fill(CGRect(x: 0, y: 0, width: canvasSize, height: canvasSize))
    }
    let dim = CGFloat(canvasSize) * contentScale
    let offset = (CGFloat(canvasSize) - dim) * 0.5
    ctx.draw(image, in: CGRect(x: offset, y: offset, width: dim, height: dim))
    return ctx.makeImage()!
}

func renderCircularIcon(_ image: CGImage, size: Int, backgroundColor: CGColor = rgb(0x000000)) -> CGImage {
    let ctx = makeBitmapContext(width: size, height: size)
    let rect = CGRect(x: 0, y: 0, width: size, height: size)
    ctx.addEllipse(in: rect)
    ctx.clip()
    ctx.setFillColor(backgroundColor)
    ctx.fill(rect)
    ctx.draw(image, in: rect)
    return ctx.makeImage()!
}

func compositeOverBlack(_ transparent: CGImage) -> CGImage {
    let ctx = makeBitmapContext(width: transparent.width, height: transparent.height)
    let rect = CGRect(x: 0, y: 0, width: transparent.width, height: transparent.height)
    ctx.setFillColor(rgb(0x000000))
    ctx.fill(rect)
    ctx.draw(transparent, in: rect)
    return ctx.makeImage()!
}

func createICO(from image: CGImage, sizes: [Int], to url: URL) {
    try? fileManager.createDirectory(at: url.deletingLastPathComponent(), withIntermediateDirectories: true)
    var pngs: [Data] = []
    for s in sizes {
        let resized = resize(image, size: s)
        let data = NSMutableData()
        guard let dest = CGImageDestinationCreateWithData(data, UTType.png.identifier as CFString, 1, nil) else {
            fatalError("ICO PNG encode failed for size \(s)")
        }
        CGImageDestinationAddImage(dest, resized, nil)
        CGImageDestinationFinalize(dest)
        pngs.append(data as Data)
    }

    var ico = Data()
    func appendLE<T: FixedWidthInteger>(_ value: T) {
        var le = value.littleEndian
        withUnsafeBytes(of: &le) { ico.append(contentsOf: $0) }
    }

    appendLE(UInt16(0)) // reserved
    appendLE(UInt16(1)) // icon type
    appendLE(UInt16(pngs.count))

    var offset = UInt32(6 + 16 * pngs.count)
    for (idx, png) in pngs.enumerated() {
        let s = sizes[idx]
        ico.append(s >= 256 ? 0 : UInt8(s))
        ico.append(s >= 256 ? 0 : UInt8(s))
        ico.append(0)
        ico.append(0)
        appendLE(UInt16(1))
        appendLE(UInt16(32))
        appendLE(UInt32(png.count))
        appendLE(offset)
        offset += UInt32(png.count)
    }
    for png in pngs { ico.append(png) }
    try! ico.write(to: url)
}

// MARK: - 1. Default C-TNG Orbit Master + Transparent Cutout
func buildOrbitMasters(from path: String) -> (opaque: CGImage, transparent: CGImage) {
    guard let srcNS = NSImage(contentsOfFile: path),
          let srcCG = srcNS.cgImage(forProposedRect: nil, context: nil, hints: nil) else {
        fatalError("Failed to open default Orbit C-TNG master at \(path)")
    }

    // Clamp near-black JPEG compression noise (max <= 8 -> pure #000000) and scale 1.12x so rings feel bold on small icons
    let size = 1024
    let rawCtx = makeBitmapContext(width: size, height: size)
    rawCtx.setFillColor(rgb(0x000000))
    rawCtx.fill(CGRect(x: 0, y: 0, width: size, height: size))

    let scale: CGFloat = 1.12
    let dim = CGFloat(size) * scale
    let offset = (CGFloat(size) - dim) * 0.5
    rawCtx.draw(srcCG, in: CGRect(x: offset, y: offset, width: dim, height: dim))

    guard let rawPtr = rawCtx.data else { fatalError("No bitmap buffer") }
    let bytes = rawPtr.bindMemory(to: UInt8.self, capacity: size * size * 4)

    for i in stride(from: 0, to: size * size * 4, by: 4) {
        let r = bytes[i]
        let g = bytes[i + 1]
        let b = bytes[i + 2]
        let m = max(r, max(g, b))
        if m <= 8 {
            bytes[i] = 0; bytes[i + 1] = 0; bytes[i + 2] = 0; bytes[i + 3] = 255
        } else {
            bytes[i + 3] = 255
        }
    }
    let opaque = rawCtx.makeImage()!

    // Transparent cutout: keep central obsidian orb 100% opaque (r <= 178px at 1.12x scale), feather 178..188px,
    // and smoothly extract outer glass-ring alpha from pixel luminance so unplated icons stay crisp on light & dark surfaces.
    let tCtx = makeBitmapContext(width: size, height: size)
    tCtx.draw(opaque, in: CGRect(x: 0, y: 0, width: size, height: size))
    guard let tPtr = tCtx.data else { fatalError("No transparent buffer") }
    let tb = tPtr.bindMemory(to: UInt8.self, capacity: size * size * 4)

    let cx = Double(size) * 0.5
    let cy = Double(size) * 0.5
    let orbSolidRadius = 160.0 * Double(scale)   // ~179px
    let orbFeatherEnd = 168.0 * Double(scale)    // ~188px

    for y in 0..<size {
        for x in 0..<size {
            let idx = (y * size + x) * 4
            let r = Double(tb[idx])
            let g = Double(tb[idx + 1])
            let b = Double(tb[idx + 2])
            let lum = max(r, max(g, b))

            let dx = Double(x) - cx
            let dy = Double(y) - cy
            let dist = sqrt(dx * dx + dy * dy)

            let orbAlpha: Double
            if dist <= orbSolidRadius {
                orbAlpha = 1.0
            } else if dist < orbFeatherEnd {
                let t = (dist - orbSolidRadius) / (orbFeatherEnd - orbSolidRadius)
                orbAlpha = 1.0 - (t * t * (3.0 - 2.0 * t))
            } else {
                orbAlpha = 0.0
            }

            let ringAlpha: Double
            if lum <= 8.0 {
                ringAlpha = 0.0
            } else if lum < 96.0 {
                let t = (lum - 8.0) / 88.0
                ringAlpha = t * t * (3.0 - 2.0 * t)
            } else {
                ringAlpha = 1.0
            }

            let a = max(orbAlpha, ringAlpha)
            if a <= 0.002 {
                tb[idx] = 0; tb[idx + 1] = 0; tb[idx + 2] = 0; tb[idx + 3] = 0
            } else {
                // Output is premultipliedLast: lift dark glow pixels gently while preserving rich hue
                let outA = min(1.0, a)
                let boost = max(outA, 0.35)
                let rr = min(255.0, (r / boost) * outA)
                let gg = min(255.0, (g / boost) * outA)
                let bb = min(255.0, (b / boost) * outA)
                tb[idx] = UInt8(rr)
                tb[idx + 1] = UInt8(gg)
                tb[idx + 2] = UInt8(bb)
                tb[idx + 3] = UInt8(outA * 255.0)
            }
        }
    }

    return (opaque, tCtx.makeImage()!)
}

// MARK: - 2. Pure Mathematical CoreGraphics LCARS Vector Okudagrams (Proposal A: TNG & Picard)
struct EllipticalArcSpec {
    let angleDeg: CGFloat      // +45 or -45 tilt
    let startDeg: CGFloat      // in ellipse local parametric angle
    let endDeg: CGFloat
    let color: CGColor
    let over: Bool             // true = drawn on top with punch-out gap border
}

func makeEllipseArcPath(cx: CGFloat, cy: CGFloat, rx: CGFloat, ry: CGFloat, tiltDeg: CGFloat, startDeg: CGFloat, endDeg: CGFloat, steps: Int = 96) -> CGMutablePath {
    let path = CGMutablePath()
    let tilt = tiltDeg * .pi / 180.0
    let cosT = cos(tilt)
    let sinT = sin(tilt)

    for i in 0...steps {
        let frac = CGFloat(i) / CGFloat(steps)
        let theta = (startDeg + (endDeg - startDeg) * frac) * .pi / 180.0
        let lx = rx * cos(theta)
        let ly = ry * sin(theta)
        let px = cx + lx * cosT - ly * sinT
        let py = cy + lx * sinT + ly * cosT
        if i == 0 {
            path.move(to: CGPoint(x: px, y: py))
        } else {
            path.addLine(to: CGPoint(x: px, y: py))
        }
    }
    return path
}

func strokeSegmentedArc(
    ctx: CGContext,
    cx: CGFloat, cy: CGFloat,
    rx: CGFloat, ry: CGFloat,
    tiltDeg: CGFloat,
    startDeg: CGFloat, endDeg: CGFloat,
    width: CGFloat,
    color: CGColor,
    doubleRail: Bool,
    punchOutClear: Bool
) {
    let gapPad: CGFloat = 24.0
    let totalW = width

    if punchOutClear {
        let outer = makeEllipseArcPath(cx: cx, cy: cy, rx: rx, ry: ry, tiltDeg: tiltDeg, startDeg: startDeg - 1.5, endDeg: endDeg + 1.5)
        ctx.saveGState()
        ctx.setBlendMode(.clear)
        ctx.addPath(outer)
        ctx.setLineWidth(totalW + gapPad)
        ctx.setLineCap(.butt)
        ctx.strokePath()
        ctx.restoreGState()
    }

    if doubleRail {
        let railW: CGFloat = 20.0
        let sep: CGFloat = 16.0
        let dR = (railW + sep) * 0.5
        let outerPath = makeEllipseArcPath(cx: cx, cy: cy, rx: rx + dR, ry: ry + dR, tiltDeg: tiltDeg, startDeg: startDeg, endDeg: endDeg)
        let innerPath = makeEllipseArcPath(cx: cx, cy: cy, rx: rx - dR, ry: ry - dR, tiltDeg: tiltDeg, startDeg: startDeg, endDeg: endDeg)
        ctx.saveGState()
        ctx.setStrokeColor(color)
        ctx.setLineWidth(railW)
        ctx.setLineCap(.butt)
        ctx.addPath(outerPath)
        ctx.strokePath()
        ctx.addPath(innerPath)
        ctx.strokePath()
        ctx.restoreGState()
    } else {
        let path = makeEllipseArcPath(cx: cx, cy: cy, rx: rx, ry: ry, tiltDeg: tiltDeg, startDeg: startDeg, endDeg: endDeg)
        ctx.saveGState()
        ctx.setStrokeColor(color)
        ctx.setLineWidth(totalW)
        ctx.setLineCap(.butt)
        ctx.addPath(path)
        ctx.strokePath()
        ctx.restoreGState()
    }
}

enum OkudagramVariant {
    case classicTNG
    case picard
    case monochromeWhite
}

func renderOkudagramTransparent(_ variant: OkudagramVariant) -> CGImage {
    let size = 1024
    let ctx = makeBitmapContext(width: size, height: size)
    let cx: CGFloat = 512
    let cy: CGFloat = 512
    let rx: CGFloat = 398
    let ry: CGFloat = 240
    let strokeW: CGFloat = 56
    let doubleRail = (variant == .picard)

    // Color assignments per variant
    let e1A: CGColor, e1B: CGColor, e2A: CGColor, e2B: CGColor
    let coreFill: CGColor, reticleColor: CGColor, innerReticleColor: CGColor, dotColor: CGColor
    switch variant {
    case .classicTNG:
        // Proposal A — TNG: Amber #FF9900, Peach #FFCC99, Lilac #CC99CC, Periwinkle #9999FF
        e1A = rgb(0xFF9900); e1B = rgb(0xFFCC99)
        e2A = rgb(0xCC99CC); e2B = rgb(0x9999FF)
        coreFill = rgb(0x0B0E16)
        reticleColor = rgb(0xFF9900)
        innerReticleColor = rgb(0xFF9900)
        dotColor = rgb(0xFF9900)
    case .picard:
        // Proposal A — Picard: Cyan #55CCFF, Ice #88E0FF, Cobalt #4F8BFF, Gold #F5A623
        e1A = rgb(0xF5A623); e1B = rgb(0x4F8BFF)
        e2A = rgb(0x55CCFF); e2B = rgb(0x88E0FF)
        coreFill = rgb(0x080C14)
        reticleColor = rgb(0x55CCFF)
        innerReticleColor = rgb(0x88E0FF)
        dotColor = rgb(0x55CCFF)
    case .monochromeWhite:
        let white = rgb(0xFFFFFF)
        e1A = white; e1B = white; e2A = white; e2B = white
        coreFill = rgb(0x000000, 0.0)
        reticleColor = white
        innerReticleColor = white
        dotColor = white
    }

    // 4 clean LCARS segments per ellipse split at exact parametric cardinal axes (0°, 90°, 180°, 270°).
    // Two ±45° ellipses cross at θ ≈ 59°, 121°, 239°, 301° — cleanly inside each 90° quadrant.
    // Drawing 0..90 & 180..270 OVER and 90..180 & 270..360 UNDER creates an exact symmetric figure-8 weave:
    //   TOP: E1(0..90) over E2(90..180), LEFT: E2(180..270) over E1(90..180),
    //   BOTTOM: E1(180..270) over E2(270..360), RIGHT: E2(0..90) over E1(270..360).
    struct Seg { let tilt: CGFloat; let s: CGFloat; let e: CGFloat; let color: CGColor; let over: Bool }
    let gap: CGFloat = 3.6 // half-gap => ~7.2° razor-sharp LCARS separation

    let segments: [Seg] = [
        // Ellipse 2 (-45°, top-left ↔ bottom-right)
        Seg(tilt: -45, s:   0 + gap, e:  90 - gap, color: e2A, over: true),
        Seg(tilt: -45, s:  90 + gap, e: 180 - gap, color: e2B, over: false),
        Seg(tilt: -45, s: 180 + gap, e: 270 - gap, color: e2A, over: true),
        Seg(tilt: -45, s: 270 + gap, e: 360 - gap, color: e2B, over: false),

        // Ellipse 1 (+45°, bottom-left ↔ top-right)
        Seg(tilt:  45, s:   0 + gap, e:  90 - gap, color: e1A, over: true),
        Seg(tilt:  45, s:  90 + gap, e: 180 - gap, color: e1B, over: false),
        Seg(tilt:  45, s: 180 + gap, e: 270 - gap, color: e1A, over: true),
        Seg(tilt:  45, s: 270 + gap, e: 360 - gap, color: e1B, over: false)
    ]

    // Draw background arcs first
    for seg in segments where !seg.over {
        strokeSegmentedArc(ctx: ctx, cx: cx, cy: cy, rx: rx, ry: ry, tiltDeg: seg.tilt,
                           startDeg: seg.s, endDeg: seg.e, width: strokeW, color: seg.color,
                           doubleRail: doubleRail, punchOutClear: false)
    }
    // Draw foreground woven arcs with clean punch-out borders
    for seg in segments where seg.over {
        strokeSegmentedArc(ctx: ctx, cx: cx, cy: cy, rx: rx, ry: ry, tiltDeg: seg.tilt,
                           startDeg: seg.s, endDeg: seg.e, width: strokeW, color: seg.color,
                           doubleRail: doubleRail, punchOutClear: true)
    }

    // Punch clean circular moat around central sensor core (ry=240 leaves clear separation)
    let moatR: CGFloat = 186
    ctx.saveGState()
    ctx.setBlendMode(.clear)
    ctx.fillEllipse(in: CGRect(x: cx - moatR, y: cy - moatR, width: moatR * 2, height: moatR * 2))
    ctx.restoreGState()

    // Core disk
    let coreR: CGFloat = 166
    if variant != .monochromeWhite {
        ctx.saveGState()
        ctx.setFillColor(coreFill)
        ctx.fillEllipse(in: CGRect(x: cx - coreR, y: cy - coreR, width: coreR * 2, height: coreR * 2))
        ctx.restoreGState()
    } else {
        // Subtle outer border ring so monochrome core reads clearly on dark & tinted launchers
        ctx.saveGState()
        ctx.setStrokeColor(reticleColor)
        ctx.setLineWidth(14)
        ctx.strokeEllipse(in: CGRect(x: cx - coreR + 7, y: cy - coreR + 7, width: (coreR - 7) * 2, height: (coreR - 7) * 2))
        ctx.restoreGState()
    }

    // Inner reticle geometry
    if variant == .classicTNG || variant == .monochromeWhite {
        // 6-segment Amber ring (r = 128, lineWidth = 24)
        let r: CGFloat = 128
        let segCount = 6
        let stepDeg: CGFloat = 360.0 / CGFloat(segCount)
        let retGap: CGFloat = 5.0
        ctx.saveGState()
        ctx.setStrokeColor(reticleColor)
        ctx.setLineWidth(variant == .monochromeWhite ? 22 : 24)
        ctx.setLineCap(.butt)
        for i in 0..<segCount {
            let s = (CGFloat(i) * stepDeg + retGap + 90) * .pi / 180.0
            let e = (CGFloat(i + 1) * stepDeg - retGap + 90) * .pi / 180.0
            let p = CGMutablePath()
            p.addArc(center: CGPoint(x: cx, y: cy), radius: r, startAngle: s, endAngle: e, clockwise: false)
            ctx.addPath(p)
            ctx.strokePath()
        }
        ctx.restoreGState()
    } else {
        // Picard: segmented outer reticle (r = 134, 8 arcs) + thin inner ring (r = 96) + 8 radial calibration ticks
        let outerR: CGFloat = 134
        let innerR: CGFloat = 96
        let segCount = 8
        let stepDeg: CGFloat = 360.0 / CGFloat(segCount)
        ctx.saveGState()
        ctx.setStrokeColor(reticleColor)
        ctx.setLineWidth(18)
        ctx.setLineCap(.butt)
        for i in 0..<segCount {
            let s = (CGFloat(i) * stepDeg + 4.5) * .pi / 180.0
            let e = (CGFloat(i + 1) * stepDeg - 4.5) * .pi / 180.0
            let p = CGMutablePath()
            p.addArc(center: CGPoint(x: cx, y: cy), radius: outerR, startAngle: s, endAngle: e, clockwise: false)
            ctx.addPath(p)
            ctx.strokePath()
        }
        ctx.setStrokeColor(innerReticleColor)
        ctx.setLineWidth(7)
        ctx.strokeEllipse(in: CGRect(x: cx - innerR, y: cy - innerR, width: innerR * 2, height: innerR * 2))
        // 8 radial ticks
        ctx.setStrokeColor(reticleColor)
        ctx.setLineWidth(7)
        for i in 0..<8 {
            let theta = CGFloat(i) * (2.0 * .pi / 8.0)
            let p0 = CGPoint(x: cx + cos(theta) * (innerR - 14), y: cy + sin(theta) * (innerR - 14))
            let p1 = CGPoint(x: cx + cos(theta) * (innerR + 12), y: cy + sin(theta) * (innerR + 12))
            ctx.move(to: p0)
            ctx.addLine(to: p1)
            ctx.strokePath()
        }
        ctx.restoreGState()
    }

    // Center dot with subtle bloom for colored variants
    let dotR: CGFloat = 28
    if variant != .monochromeWhite {
        ctx.saveGState()
        let glowColors = [
            dotColor.copy(alpha: 0.55)!,
            dotColor.copy(alpha: 0.0)!
        ] as CFArray
        if let grad = CGGradient(colorsSpace: CGColorSpace(name: CGColorSpace.sRGB)!, colors: glowColors, locations: [0, 1]) {
            ctx.drawRadialGradient(
                grad,
                startCenter: CGPoint(x: cx, y: cy), startRadius: dotR * 0.4,
                endCenter: CGPoint(x: cx, y: cy), endRadius: dotR * 2.5,
                options: []
            )
        }
        ctx.restoreGState()
    }
    ctx.saveGState()
    ctx.setFillColor(dotColor)
    ctx.fillEllipse(in: CGRect(x: cx - dotR, y: cy - dotR, width: dotR * 2, height: dotR * 2))
    ctx.restoreGState()

    return ctx.makeImage()!
}

// MARK: - 3. macOS Squircle Builder
func renderMacSquircle(source: CGImage, rimColors: [Color], bgColors: [Color], artworkScale: CGFloat) -> CGImage {
    let canvasSize: CGFloat = 1024
    let bodySize: CGFloat = 960
    let cornerRadius: CGFloat = 215
    let nsSource = NSImage(cgImage: source, size: NSSize(width: source.width, height: source.height))

    var output: CGImage?
    MainActor.assumeIsolated {
        let iconView = ZStack {
            Color.clear
            ZStack {
                RoundedRectangle(cornerRadius: cornerRadius, style: .continuous)
                    .fill(
                        RadialGradient(
                            colors: bgColors,
                            center: .center,
                            startRadius: 40,
                            endRadius: bodySize * 0.52
                        )
                    )
                Image(nsImage: nsSource)
                    .resizable()
                    .interpolation(.high)
                    .aspectRatio(contentMode: .fit)
                    .frame(width: bodySize * artworkScale, height: bodySize * artworkScale)
                RoundedRectangle(cornerRadius: cornerRadius, style: .continuous)
                    .strokeBorder(
                        LinearGradient(colors: rimColors, startPoint: .topLeading, endPoint: .bottomTrailing),
                        lineWidth: 3.5
                    )
            }
            .frame(width: bodySize, height: bodySize)
            .clipShape(RoundedRectangle(cornerRadius: cornerRadius, style: .continuous))
            .shadow(color: Color.black.opacity(0.35), radius: 12, x: 0, y: 6)
            .shadow(color: Color.black.opacity(0.25), radius: 4, x: 0, y: 2)
        }
        .frame(width: canvasSize, height: canvasSize)

        let renderer = ImageRenderer(content: iconView)
        renderer.scale = 1.0
        output = renderer.cgImage
    }
    return output!
}

// MARK: - 4. Helper Writers for Platform Sets
func writeIOSAppIconSet(name: String, anyImage: CGImage, darkImage: CGImage, tintedImage: CGImage) {
    let dir = projectRoot.appendingPathComponent("iOS/Daily/Resources/Assets.xcassets/\(name).appiconset")
    try? fileManager.createDirectory(at: dir, withIntermediateDirectories: true)

    savePNG(anyImage, to: dir.appendingPathComponent("AppIcon-1024.png"))
    savePNG(darkImage, to: dir.appendingPathComponent("AppIcon-1024-Dark.png"))
    savePNG(tintedImage, to: dir.appendingPathComponent("AppIcon-1024-Tinted.png"))

    let legacySpecs: [(String, Int)] = [
        ("AppIcon-20x20@2x.png", 40),
        ("AppIcon-20x20@3x.png", 60),
        ("AppIcon-29x29@2x.png", 58),
        ("AppIcon-29x29@3x.png", 87),
        ("AppIcon-40x40@2x.png", 80),
        ("AppIcon-40x40@3x.png", 120),
        ("AppIcon-60x60@2x.png", 120),
        ("AppIcon-60x60@3x.png", 180),
        ("AppIcon-76x76@1x.png", 76),
        ("AppIcon-76x76@2x.png", 152),
        ("AppIcon-83.5x83.5@2x.png", 167)
    ]
    for (filename, px) in legacySpecs {
        savePNG(resize(anyImage, size: px), to: dir.appendingPathComponent(filename))
    }

    let contents = """
    {
      "images" : [
        {
          "filename" : "AppIcon-1024.png",
          "idiom" : "universal",
          "platform" : "ios",
          "size" : "1024x1024"
        },
        {
          "appearances" : [
            {
              "appearance" : "luminosity",
              "value" : "dark"
            }
          ],
          "filename" : "AppIcon-1024-Dark.png",
          "idiom" : "universal",
          "platform" : "ios",
          "size" : "1024x1024"
        },
        {
          "appearances" : [
            {
              "appearance" : "luminosity",
              "value" : "tinted"
            }
          ],
          "filename" : "AppIcon-1024-Tinted.png",
          "idiom" : "universal",
          "platform" : "ios",
          "size" : "1024x1024"
        },
        {
          "filename" : "AppIcon-20x20@2x.png",
          "idiom" : "iphone",
          "scale" : "2x",
          "size" : "20x20"
        },
        {
          "filename" : "AppIcon-20x20@3x.png",
          "idiom" : "iphone",
          "scale" : "3x",
          "size" : "20x20"
        },
        {
          "filename" : "AppIcon-29x29@2x.png",
          "idiom" : "iphone",
          "scale" : "2x",
          "size" : "29x29"
        },
        {
          "filename" : "AppIcon-29x29@3x.png",
          "idiom" : "iphone",
          "scale" : "3x",
          "size" : "29x29"
        },
        {
          "filename" : "AppIcon-40x40@2x.png",
          "idiom" : "iphone",
          "scale" : "2x",
          "size" : "40x40"
        },
        {
          "filename" : "AppIcon-40x40@3x.png",
          "idiom" : "iphone",
          "scale" : "3x",
          "size" : "40x40"
        },
        {
          "filename" : "AppIcon-60x60@2x.png",
          "idiom" : "iphone",
          "scale" : "2x",
          "size" : "60x60"
        },
        {
          "filename" : "AppIcon-60x60@3x.png",
          "idiom" : "iphone",
          "scale" : "3x",
          "size" : "60x60"
        },
        {
          "filename" : "AppIcon-76x76@1x.png",
          "idiom" : "ipad",
          "scale" : "1x",
          "size" : "76x76"
        },
        {
          "filename" : "AppIcon-76x76@2x.png",
          "idiom" : "ipad",
          "scale" : "2x",
          "size" : "76x76"
        },
        {
          "filename" : "AppIcon-83.5x83.5@2x.png",
          "idiom" : "ipad",
          "scale" : "2x",
          "size" : "83.5x83.5"
        }
      ],
      "info" : {
        "author" : "xcode",
        "version" : 1
      }
    }
    """
    saveText(contents, to: dir.appendingPathComponent("Contents.json"))
}

func writeUniversalImageSet(assetsRoot: URL, setName: String, baseImage: CGImage, sizes: [(scale: String, px: Int)], isTemplate: Bool = false) {
    let dir = assetsRoot.appendingPathComponent("\(setName).imageset")
    try? fileManager.createDirectory(at: dir, withIntermediateDirectories: true)

    var imageEntries: [String] = []
    for entry in sizes {
        let filename = sizes.count == 1 ? "\(setName).png" : "\(setName)@\(entry.scale).png"
        savePNG(resize(baseImage, size: entry.px), to: dir.appendingPathComponent(filename))
        if sizes.count == 1 {
            imageEntries.append("""
                {
                  "filename" : "\(filename)",
                  "idiom" : "universal"
                }
            """)
        } else {
            imageEntries.append("""
                {
                  "filename" : "\(filename)",
                  "idiom" : "universal",
                  "scale" : "\(entry.scale)"
                }
            """)
        }
    }

    let propertiesBlock = isTemplate ? ",\n  \"properties\" : {\n    \"template-rendering-intent\" : \"template\"\n  }" : ""
    let contents = """
    {
      "images" : [
    \(imageEntries.joined(separator: ",\n"))
      ],
      "info" : {
        "author" : "xcode",
        "version" : 1
      }\(propertiesBlock)
    }
    """
    saveText(contents, to: dir.appendingPathComponent("Contents.json"))
}

func makeTemplateBlack(from whiteTransparent: CGImage) -> CGImage {
    let size = whiteTransparent.width
    let ctx = makeBitmapContext(width: size, height: size)
    ctx.draw(whiteTransparent, in: CGRect(x: 0, y: 0, width: size, height: size))
    guard let ptr = ctx.data else { fatalError("Template buffer nil") }
    let bytes = ptr.bindMemory(to: UInt8.self, capacity: size * size * 4)
    for i in stride(from: 0, to: size * size * 4, by: 4) {
        bytes[i] = 0; bytes[i + 1] = 0; bytes[i + 2] = 0 // keep alpha unchanged
    }
    return ctx.makeImage()!
}

func writeBannerImage(masterSquircle: CGImage, width: Int, height: Int, iconSize: CGFloat, to url: URL) {
    let ctx = makeBitmapContext(width: width, height: height)
    let cs = CGColorSpace(name: CGColorSpace.sRGB)!
    let colors = [rgb(0x09080C), rgb(0x000000)] as CFArray
    if let grad = CGGradient(colorsSpace: cs, colors: colors, locations: [0, 1]) {
        ctx.drawLinearGradient(grad, start: CGPoint(x: 0, y: height), end: CGPoint(x: 0, y: 0), options: [])
    }
    let ix = (CGFloat(width) - iconSize) * 0.5
    let iy = (CGFloat(height) - iconSize) * 0.5
    ctx.draw(masterSquircle, in: CGRect(x: ix, y: iy, width: iconSize, height: iconSize))
    savePNG(ctx.makeImage()!, to: url)
}

func writeAndroidAdaptiveXML(resDir: URL, name: String, backgroundRef: String, foregroundName: String) {
    let xml = """
    <?xml version="1.0" encoding="utf-8"?>
    <adaptive-icon xmlns:android="http://schemas.android.com/apk/res/android">
        <background android:drawable="\(backgroundRef)" />
        <foreground android:drawable="@mipmap/\(foregroundName)" />
        <monochrome android:drawable="@mipmap/ic_launcher_monochrome" />
    </adaptive-icon>
    """
    saveText(xml, to: resDir.appendingPathComponent("mipmap-anydpi-v26/\(name).xml"))
}

// MARK: - EXECUTION
print("🚀 Building Phase 5 master icons...")

let orbitMasters = buildOrbitMasters(from: defaultOrbitSourcePath)
let classicTransparent = renderOkudagramTransparent(.classicTNG)
let classicOpaque = compositeOverBlack(classicTransparent)
let picardTransparent = renderOkudagramTransparent(.picard)
let picardOpaque = compositeOverBlack(picardTransparent)
let monochromeTransparent = renderOkudagramTransparent(.monochromeWhite)
let tintedMaster = compositeOverBlack(monochromeTransparent)

// Save master 1024x1024 lossless PNGs
savePNG(orbitMasters.opaque, to: masterDir.appendingPathComponent("appicon_orbit_1024.png"))
savePNG(orbitMasters.transparent, to: masterDir.appendingPathComponent("appicon_orbit_transparent_1024.png"))
savePNG(classicOpaque, to: masterDir.appendingPathComponent("appicon_lcars_classic_1024.png"))
savePNG(classicTransparent, to: masterDir.appendingPathComponent("appicon_lcars_classic_transparent_1024.png"))
savePNG(picardOpaque, to: masterDir.appendingPathComponent("appicon_lcars_picard_1024.png"))
savePNG(picardTransparent, to: masterDir.appendingPathComponent("appicon_lcars_picard_transparent_1024.png"))
savePNG(monochromeTransparent, to: masterDir.appendingPathComponent("appicon_monochrome_1024.png"))
print("✅ Saved 7 master 1024x1024 PNGs to Resources/AppIcon/")

// MARK: iOS Assets
print("📱 Generating iOS icon sets & in-app logos...")
let iosAssets = projectRoot.appendingPathComponent("iOS/Daily/Resources/Assets.xcassets")
writeIOSAppIconSet(name: "AppIcon", anyImage: orbitMasters.opaque, darkImage: orbitMasters.opaque, tintedImage: tintedMaster)
writeIOSAppIconSet(name: "AppIconLcarsClassic", anyImage: classicOpaque, darkImage: classicOpaque, tintedImage: tintedMaster)
writeIOSAppIconSet(name: "AppIconLcarsPicard", anyImage: picardOpaque, darkImage: picardOpaque, tintedImage: tintedMaster)
writeUniversalImageSet(assetsRoot: iosAssets, setName: "AppLogo", baseImage: orbitMasters.opaque, sizes: [("1x", 120), ("2x", 240), ("3x", 360)])
writeUniversalImageSet(assetsRoot: iosAssets, setName: "AppLogoLcarsClassic", baseImage: classicOpaque, sizes: [("1x", 120), ("2x", 240), ("3x", 360)])
writeUniversalImageSet(assetsRoot: iosAssets, setName: "AppLogoLcarsPicard", baseImage: picardOpaque, sizes: [("1x", 120), ("2x", 240), ("3x", 360)])
writeUniversalImageSet(assetsRoot: iosAssets, setName: "LaunchLogo", baseImage: orbitMasters.transparent, sizes: [("1x", 120), ("2x", 240), ("3x", 360)])

// MARK: macOS Assets
print("💻 Generating macOS squircle AppIcon, Dock icons, logos & MenuBar template...")
let macAssets = projectRoot.appendingPathComponent("MacOS/Daily/Resources/Assets.xcassets")
let macOrbitSquircle = renderMacSquircle(
    source: orbitMasters.opaque,
    rimColors: [
        Color(red: 1.0, green: 0.85, blue: 0.65).opacity(0.60),
        Color(red: 1.0, green: 0.60, blue: 0.0).opacity(0.45),
        Color(red: 0.78, green: 0.58, blue: 0.96).opacity(0.40),
        Color.white.opacity(0.18)
    ],
    bgColors: [Color(red: 0.05, green: 0.03, blue: 0.02), Color.black],
    artworkScale: 1.03
)
let macClassicSquircle = renderMacSquircle(
    source: classicOpaque,
    rimColors: [
        Color(red: 1.0, green: 0.80, blue: 0.60).opacity(0.70),
        Color(red: 1.0, green: 0.60, blue: 0.0).opacity(0.55),
        Color(red: 0.80, green: 0.60, blue: 0.80).opacity(0.45),
        Color(red: 0.60, green: 0.60, blue: 1.0).opacity(0.35)
    ],
    bgColors: [Color(red: 0.03, green: 0.02, blue: 0.02), Color.black],
    artworkScale: 0.92
)
let macPicardSquircle = renderMacSquircle(
    source: picardOpaque,
    rimColors: [
        Color(red: 0.53, green: 0.88, blue: 1.0).opacity(0.72),
        Color(red: 0.33, green: 0.80, blue: 1.0).opacity(0.55),
        Color(red: 0.31, green: 0.55, blue: 1.0).opacity(0.48),
        Color(red: 0.96, green: 0.65, blue: 0.14).opacity(0.45)
    ],
    bgColors: [Color(red: 0.02, green: 0.03, blue: 0.05), Color.black],
    artworkScale: 0.92
)

let macIconDir = macAssets.appendingPathComponent("AppIcon.appiconset")
let macIconSpecs: [(String, Int)] = [
    ("icon_16x16.png", 16), ("icon_16x16@2x.png", 32),
    ("icon_32x32.png", 32), ("icon_32x32@2x.png", 64),
    ("icon_128x128.png", 128), ("icon_128x128@2x.png", 256),
    ("icon_256x256.png", 256), ("icon_256x256@2x.png", 512),
    ("icon_512x512.png", 512), ("icon_512x512@2x.png", 1024)
]
for (filename, px) in macIconSpecs {
    savePNG(resize(macOrbitSquircle, size: px), to: macIconDir.appendingPathComponent(filename))
}
writeUniversalImageSet(assetsRoot: macAssets, setName: "DockIconLcarsClassic", baseImage: macClassicSquircle, sizes: [("1x", 512), ("2x", 1024)])
writeUniversalImageSet(assetsRoot: macAssets, setName: "DockIconLcarsPicard", baseImage: macPicardSquircle, sizes: [("1x", 512), ("2x", 1024)])
writeUniversalImageSet(assetsRoot: macAssets, setName: "AppLogo", baseImage: orbitMasters.opaque, sizes: [("1x", 120), ("2x", 240), ("3x", 360)])
writeUniversalImageSet(assetsRoot: macAssets, setName: "AppLogoLcarsClassic", baseImage: classicOpaque, sizes: [("1x", 120), ("2x", 240), ("3x", 360)])
writeUniversalImageSet(assetsRoot: macAssets, setName: "AppLogoLcarsPicard", baseImage: picardOpaque, sizes: [("1x", 120), ("2x", 240), ("3x", 360)])
writeUniversalImageSet(assetsRoot: macAssets, setName: "LaunchLogo", baseImage: orbitMasters.transparent, sizes: [("1x", 120), ("2x", 240), ("3x", 360)])
let menuBarBlack = makeTemplateBlack(from: monochromeTransparent)
writeUniversalImageSet(assetsRoot: macAssets, setName: "MenuBarLcarsIcon", baseImage: menuBarBlack, sizes: [("1x", 18), ("2x", 36)], isTemplate: true)

// MARK: watchOS Assets
print("⌚ Generating watchOS AppIcon & OrbitLogo variants...")
let watchAssets = projectRoot.appendingPathComponent("WatchOS/DailyWatch/DailyWatch Watch App/Assets.xcassets")
savePNG(orbitMasters.opaque, to: watchAssets.appendingPathComponent("AppIcon.appiconset/appicon.png"))
writeUniversalImageSet(assetsRoot: watchAssets, setName: "OrbitLogo", baseImage: orbitMasters.transparent, sizes: [("1x", 248)])
writeUniversalImageSet(assetsRoot: watchAssets, setName: "OrbitLogoLcarsClassic", baseImage: classicTransparent, sizes: [("1x", 248)])
writeUniversalImageSet(assetsRoot: watchAssets, setName: "OrbitLogoLcarsPicard", baseImage: picardTransparent, sizes: [("1x", 248)])

// MARK: WinUI Assets
print("🪟 Generating WinUI 3 ICOs, MSIX tiles & LCARS dynamic icons...")
let winAssets = projectRoot.appendingPathComponent("WinUI/Daily.WinUI/Assets")
let icoSizes = [16, 20, 24, 32, 40, 48, 64, 96, 128, 256]
let traySizes = [16, 20, 24, 32, 48]

createICO(from: macOrbitSquircle, sizes: icoSizes, to: winAssets.appendingPathComponent("AppIcon.ico"))
createICO(from: orbitMasters.transparent, sizes: traySizes, to: winAssets.appendingPathComponent("TrayIconDarkTheme.ico"))
createICO(from: orbitMasters.transparent, sizes: traySizes, to: winAssets.appendingPathComponent("TrayIconLightTheme.ico"))

savePNG(resize(macOrbitSquircle, size: 150), to: winAssets.appendingPathComponent("Square150x150Logo.scale-100.png"))
savePNG(resize(macOrbitSquircle, size: 300), to: winAssets.appendingPathComponent("Square150x150Logo.scale-200.png"))
savePNG(resize(macOrbitSquircle, size: 44), to: winAssets.appendingPathComponent("Square44x44Logo.png"))
savePNG(resize(macOrbitSquircle, size: 44), to: winAssets.appendingPathComponent("Square44x44Logo.scale-100.png"))
savePNG(resize(macOrbitSquircle, size: 88), to: winAssets.appendingPathComponent("Square44x44Logo.scale-200.png"))

for s in [16, 20, 24, 32, 48, 256] {
    savePNG(resize(orbitMasters.transparent, size: s), to: winAssets.appendingPathComponent("Square44x44Logo.targetsize-\(s)_altform-unplated.png"))
}
savePNG(resize(orbitMasters.transparent, size: 48), to: winAssets.appendingPathComponent("Square44x44Logo.targetsize-48_altform-lightunplated.png"))
savePNG(resize(macOrbitSquircle, size: 50), to: winAssets.appendingPathComponent("StoreLogo.png"))
writeBannerImage(masterSquircle: macOrbitSquircle, width: 620, height: 300, iconSize: 210, to: winAssets.appendingPathComponent("Wide310x150Logo.scale-200.png"))
writeBannerImage(masterSquircle: macOrbitSquircle, width: 1240, height: 600, iconSize: 280, to: winAssets.appendingPathComponent("SplashScreen.scale-200.png"))

savePNG(orbitMasters.transparent, to: winAssets.appendingPathComponent("OrbitIcon-Transparent.png"))
savePNG(resize(orbitMasters.transparent, size: 32), to: winAssets.appendingPathComponent("OrbitIcon-Unplated-32.png"))
savePNG(resize(orbitMasters.transparent, size: 64), to: winAssets.appendingPathComponent("OrbitIcon-Unplated-64.png"))
savePNG(resize(macOrbitSquircle, size: 256), to: winAssets.appendingPathComponent("OrbitIcon-256.png"))
savePNG(resize(macOrbitSquircle, size: 512), to: winAssets.appendingPathComponent("OrbitIcon-512.png"))

// LCARS Classic & Picard WinUI runtime icon sets
createICO(from: macClassicSquircle, sizes: icoSizes, to: winAssets.appendingPathComponent("AppIconLcarsClassic.ico"))
createICO(from: classicTransparent, sizes: traySizes, to: winAssets.appendingPathComponent("TrayIconLcarsClassic.ico"))
savePNG(resize(macClassicSquircle, size: 256), to: winAssets.appendingPathComponent("OrbitIconLcarsClassic-256.png"))
savePNG(resize(classicTransparent, size: 32), to: winAssets.appendingPathComponent("OrbitIconLcarsClassic-Unplated-32.png"))

createICO(from: macPicardSquircle, sizes: icoSizes, to: winAssets.appendingPathComponent("AppIconLcarsPicard.ico"))
createICO(from: picardTransparent, sizes: traySizes, to: winAssets.appendingPathComponent("TrayIconLcarsPicard.ico"))
savePNG(resize(macPicardSquircle, size: 256), to: winAssets.appendingPathComponent("OrbitIconLcarsPicard-256.png"))
savePNG(resize(picardTransparent, size: 32), to: winAssets.appendingPathComponent("OrbitIconLcarsPicard-Unplated-32.png"))

// MARK: Android Assets
print("🤖 Generating Android adaptive mipmaps, monochrome & LCARS aliases...")
let androidRes = projectRoot.appendingPathComponent("Android/app/src/main/res")
let androidDensities: [(bucket: String, legacy: Int, fg: Int)] = [
    ("mipmap-mdpi", 48, 108),
    ("mipmap-hdpi", 72, 162),
    ("mipmap-xhdpi", 96, 216),
    ("mipmap-xxhdpi", 144, 324),
    ("mipmap-xxxhdpi", 192, 432)
]

for d in androidDensities {
    let dir = androidRes.appendingPathComponent(d.bucket)
    // Legacy full-square & round icons
    savePNG(resize(orbitMasters.opaque, size: d.legacy), to: dir.appendingPathComponent("ic_launcher.png"))
    savePNG(renderCircularIcon(orbitMasters.opaque, size: d.legacy), to: dir.appendingPathComponent("ic_launcher_round.png"))
    savePNG(resize(classicOpaque, size: d.legacy), to: dir.appendingPathComponent("ic_launcher_lcars_classic.png"))
    savePNG(renderCircularIcon(classicOpaque, size: d.legacy), to: dir.appendingPathComponent("ic_launcher_lcars_classic_round.png"))
    savePNG(resize(picardOpaque, size: d.legacy), to: dir.appendingPathComponent("ic_launcher_lcars_picard.png"))
    savePNG(renderCircularIcon(picardOpaque, size: d.legacy), to: dir.appendingPathComponent("ic_launcher_lcars_picard_round.png"))

    // Adaptive 108dp foregrounds (66% safe zone centered — crisp on circles, squircles & teardrops)
    savePNG(renderCenteredOnCanvas(orbitMasters.transparent, canvasSize: d.fg, contentScale: 0.66), to: dir.appendingPathComponent("ic_launcher_foreground.png"))
    savePNG(renderCenteredOnCanvas(classicTransparent, canvasSize: d.fg, contentScale: 0.64), to: dir.appendingPathComponent("ic_launcher_lcars_classic_foreground.png"))
    savePNG(renderCenteredOnCanvas(picardTransparent, canvasSize: d.fg, contentScale: 0.64), to: dir.appendingPathComponent("ic_launcher_lcars_picard_foreground.png"))
    savePNG(renderCenteredOnCanvas(monochromeTransparent, canvasSize: d.fg, contentScale: 0.62), to: dir.appendingPathComponent("ic_launcher_monochrome.png"))
}

writeAndroidAdaptiveXML(resDir: androidRes, name: "ic_launcher", backgroundRef: "@color/ic_launcher_background", foregroundName: "ic_launcher_foreground")
writeAndroidAdaptiveXML(resDir: androidRes, name: "ic_launcher_round", backgroundRef: "@color/ic_launcher_background", foregroundName: "ic_launcher_foreground")
writeAndroidAdaptiveXML(resDir: androidRes, name: "ic_launcher_lcars_classic", backgroundRef: "@color/ic_launcher_background", foregroundName: "ic_launcher_lcars_classic_foreground")
writeAndroidAdaptiveXML(resDir: androidRes, name: "ic_launcher_lcars_classic_round", backgroundRef: "@color/ic_launcher_background", foregroundName: "ic_launcher_lcars_classic_foreground")
writeAndroidAdaptiveXML(resDir: androidRes, name: "ic_launcher_lcars_picard", backgroundRef: "@color/ic_launcher_background", foregroundName: "ic_launcher_lcars_picard_foreground")
writeAndroidAdaptiveXML(resDir: androidRes, name: "ic_launcher_lcars_picard_round", backgroundRef: "@color/ic_launcher_background", foregroundName: "ic_launcher_lcars_picard_foreground")

// MARK: Wear OS Assets
print("⌚ Generating Wear OS C-TNG adaptive mipmaps & About logos...")
let wearRes = projectRoot.appendingPathComponent("WearOS/app/src/main/res")
for d in androidDensities {
    let dir = wearRes.appendingPathComponent(d.bucket)
    savePNG(resize(orbitMasters.opaque, size: d.legacy), to: dir.appendingPathComponent("ic_launcher.png"))
    savePNG(renderCircularIcon(orbitMasters.opaque, size: d.legacy), to: dir.appendingPathComponent("ic_launcher_round.png"))
    savePNG(renderCenteredOnCanvas(orbitMasters.transparent, canvasSize: d.fg, contentScale: 0.68), to: dir.appendingPathComponent("ic_launcher_foreground.png"))
    savePNG(renderCenteredOnCanvas(monochromeTransparent, canvasSize: d.fg, contentScale: 0.62), to: dir.appendingPathComponent("ic_launcher_monochrome.png"))
}
writeAndroidAdaptiveXML(resDir: wearRes, name: "ic_launcher", backgroundRef: "@color/ic_launcher_background", foregroundName: "ic_launcher_foreground")
writeAndroidAdaptiveXML(resDir: wearRes, name: "ic_launcher_round", backgroundRef: "@color/ic_launcher_background", foregroundName: "ic_launcher_foreground")
savePNG(resize(orbitMasters.transparent, size: 248), to: wearRes.appendingPathComponent("drawable/orbit_logo.png"))
savePNG(resize(classicTransparent, size: 248), to: wearRes.appendingPathComponent("drawable/orbit_logo_lcars_classic.png"))
savePNG(resize(picardTransparent, size: 248), to: wearRes.appendingPathComponent("drawable/orbit_logo_lcars_picard.png"))

print("🎉 Phase 5 icon generation complete across all 6 DayOne platforms!")
