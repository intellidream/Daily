#!/usr/bin/env swift
import Cocoa
import CoreGraphics
import CoreImage
import ImageIO
import UniformTypeIdentifiers

// MARK: - Paths & Flags
let fileManager = FileManager.default
let scriptURL = URL(fileURLWithPath: #file)
let projectRoot = scriptURL.deletingLastPathComponent().deletingLastPathComponent()
let useTngOrbit = CommandLine.arguments.contains("--tng")
let masterDir = projectRoot.appendingPathComponent("Resources/AppIcon")
let winAssetsDir = projectRoot.appendingPathComponent("WinUI/Daily.WinUI/Assets")
try fileManager.createDirectory(at: winAssetsDir, withIntermediateDirectories: true)

let orbitSourcePath = masterDir.appendingPathComponent(
    useTngOrbit ? "source_orbit_tng.jpg" : "source_orbit_original.jpg"
).path

// MARK: - CoreGraphics & Color Helpers
func rgb(_ hex: UInt32, _ alpha: CGFloat = 1.0) -> CGColor {
    CGColor(
        srgbRed: CGFloat((hex >> 16) & 0xFF) / 255.0,
        green: CGFloat((hex >> 8) & 0xFF) / 255.0,
        blue: CGFloat(hex & 0xFF) / 255.0,
        alpha: alpha
    )
}

func makeCtx(_ w: Int, _ h: Int) -> CGContext {
    let cs = CGColorSpace(name: CGColorSpace.sRGB)!
    guard let ctx = CGContext(
        data: nil,
        width: w,
        height: h,
        bitsPerComponent: 8,
        bytesPerRow: w * 4,
        space: cs,
        bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue
    ) else {
        fatalError("Failed to allocate \(w)x\(h) bitmap context")
    }
    ctx.interpolationQuality = .high
    ctx.setAllowsAntialiasing(true)
    ctx.setShouldAntialias(true)
    return ctx
}

func savePNG(_ image: CGImage, to url: URL) {
    try? fileManager.createDirectory(at: url.deletingLastPathComponent(), withIntermediateDirectories: true)
    guard let dest = CGImageDestinationCreateWithURL(url as CFURL, UTType.png.identifier as CFString, 1, nil) else {
        fatalError("Failed to create PNG destination: \(url.path)")
    }
    CGImageDestinationAddImage(dest, image, nil)
    guard CGImageDestinationFinalize(dest) else {
        fatalError("Failed to finalize PNG: \(url.path)")
    }
}

/// Progressive 2x halving downsample so fine ring edges stay crisp with zero ringing/aliasing.
func downsample(_ source: CGImage, to targetW: Int, _ targetH: Int) -> CGImage {
    var cur = source
    while cur.width / 2 >= targetW && cur.height / 2 >= targetH {
        let nw = cur.width / 2
        let nh = cur.height / 2
        let ctx = makeCtx(nw, nh)
        ctx.interpolationQuality = .high
        ctx.draw(cur, in: CGRect(x: 0, y: 0, width: nw, height: nh))
        cur = ctx.makeImage()!
    }
    if cur.width == targetW && cur.height == targetH {
        return cur
    }
    let ctx = makeCtx(targetW, targetH)
    ctx.interpolationQuality = .high
    ctx.draw(cur, in: CGRect(x: 0, y: 0, width: targetW, height: targetH))
    return ctx.makeImage()!
}

func downsampleSquare(_ source: CGImage, to size: Int) -> CGImage {
    downsample(source, to: size, size)
}

/// Gentle CoreImage luminance sharpening for small Luminous Orbit icons (<= 64px).
let ciContext = CIContext(options: [.workingColorSpace: CGColorSpace(name: CGColorSpace.sRGB)!])
func sharpenLuminance(_ image: CGImage, sharpness: Float = 0.35, radius: Float = 1.2) -> CGImage {
    let ci = CIImage(cgImage: image)
    guard let filter = CIFilter(name: "CISharpenLuminance") else { return image }
    filter.setValue(ci, forKey: kCIInputImageKey)
    filter.setValue(sharpness, forKey: kCIInputSharpnessKey)
    filter.setValue(radius, forKey: kCIInputRadiusKey)
    guard let out = filter.outputImage,
          let cg = ciContext.createCGImage(out, from: ci.extent) else { return image }
    return cg
}

/// Build an exact continuous-curvature superellipse-style rounded rect path (Windows 11 / WinUI compliant).
func roundedRectPath(_ rect: CGRect, radius: CGFloat) -> CGPath {
    NSBezierPath(roundedRect: rect, xRadius: radius, yRadius: radius).cgPath
}

/// Multi-resolution PNG-encoded ICO writer using individually optimized per-size frames.
func writeICO(entries: [(size: Int, image: CGImage)], to url: URL) {
    try? fileManager.createDirectory(at: url.deletingLastPathComponent(), withIntermediateDirectories: true)
    var pngs: [Data] = []
    for entry in entries {
        let data = NSMutableData()
        guard let dest = CGImageDestinationCreateWithData(data, UTType.png.identifier as CFString, 1, nil) else {
            fatalError("ICO PNG encode failed for size \(entry.size)")
        }
        CGImageDestinationAddImage(dest, entry.image, nil)
        CGImageDestinationFinalize(dest)
        pngs.append(data as Data)
    }

    var ico = Data()
    func appendLE<T: FixedWidthInteger>(_ v: T) {
        var le = v.littleEndian
        withUnsafeBytes(of: &le) { ico.append(contentsOf: $0) }
    }
    appendLE(UInt16(0)) // reserved
    appendLE(UInt16(1)) // ICO type
    appendLE(UInt16(pngs.count))

    var offset = UInt32(6 + 16 * pngs.count)
    for (idx, png) in pngs.enumerated() {
        let s = entries[idx].size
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

// MARK: - 1. Load & Prepare Orbit Master (Tight Crop, Pure #000000)
func buildOrbitSource(from path: String) -> (opaque: CGImage, transparent: CGImage, lightTransparent: CGImage) {
    guard let ns = NSImage(contentsOfFile: path),
          let srcCG = ns.cgImage(forProposedRect: nil, context: nil, hints: nil) else {
        fatalError("Failed to open Orbit source at \(path)")
    }

    // Clamp noise <= 8 to pure #000000 and measure bounding box of visible artwork
    let size = 1024
    let rawCtx = makeCtx(size, size)
    rawCtx.setFillColor(rgb(0x000000))
    rawCtx.fill(CGRect(x: 0, y: 0, width: size, height: size))
    rawCtx.draw(srcCG, in: CGRect(x: 0, y: 0, width: size, height: size))
    guard let rawPtr = rawCtx.data else { fatalError("rawCtx.data nil") }
    let rb = rawPtr.bindMemory(to: UInt8.self, capacity: size * size * 4)

    var minX = size, maxX = 0, minY = size, maxY = 0
    for y in 0..<size {
        for x in 0..<size {
            let i = (y * size + x) * 4
            let m = max(rb[i], max(rb[i + 1], rb[i + 2]))
            if m <= 8 {
                rb[i] = 0; rb[i + 1] = 0; rb[i + 2] = 0; rb[i + 3] = 255
            } else {
                rb[i + 3] = 255
                if m > 22 {
                    minX = min(minX, x); maxX = max(maxX, x)
                    minY = min(minY, y); maxY = max(maxY, y)
                }
            }
        }
    }
    let cleanRaw = rawCtx.makeImage()!

    // Scale tightly so the luminous ring bounding box fills ~92% of the 1024 canvas
    let span = CGFloat(max(maxX - minX, maxY - minY))
    let centerX = CGFloat(minX + maxX) * 0.5
    let centerY = CGFloat(minY + maxY) * 0.5
    let scale = (CGFloat(size) * 0.92) / max(span, 1.0)

    let fitCtx = makeCtx(size, size)
    fitCtx.setFillColor(rgb(0x000000))
    fitCtx.fill(CGRect(x: 0, y: 0, width: size, height: size))
    let drawW = CGFloat(size) * scale
    let drawH = CGFloat(size) * scale
    // Flip Y for CoreGraphics coordinate origin vs top-down pixel scan
    let dx = CGFloat(size) * 0.5 - centerX * scale
    let dy = CGFloat(size) * 0.5 - (CGFloat(size) - centerY) * scale
    fitCtx.draw(cleanRaw, in: CGRect(x: dx, y: dy, width: drawW, height: drawH))
    let opaque = fitCtx.makeImage()!

    // Transparent cutout (tight central orb solid + crisp ring luminance alpha)
    func makeTransparent(lightTaskbarBacking: Bool) -> CGImage {
        let tCtx = makeCtx(size, size)
        tCtx.draw(opaque, in: CGRect(x: 0, y: 0, width: size, height: size))
        guard let tPtr = tCtx.data else { fatalError("tCtx.data nil") }
        let tb = tPtr.bindMemory(to: UInt8.self, capacity: size * size * 4)

        let cx = Double(size) * 0.5
        let cy = Double(size) * 0.5
        let orbSolidR = 158.0 * Double(scale)
        let orbFeatherR = 166.0 * Double(scale)

        for y in 0..<size {
            for x in 0..<size {
                let i = (y * size + x) * 4
                let r = Double(tb[i])
                let g = Double(tb[i + 1])
                let b = Double(tb[i + 2])
                let lum = max(r, max(g, b))

                let dxp = Double(x) - cx
                let dyp = Double(y) - cy
                let dist = sqrt(dxp * dxp + dyp * dyp)

                let orbA: Double
                if dist <= orbSolidR { orbA = 1.0 }
                else if dist < orbFeatherR {
                    let t = (dist - orbSolidR) / (orbFeatherR - orbSolidR)
                    orbA = 1.0 - t * t * (3.0 - 2.0 * t)
                } else { orbA = 0.0 }

                let ringA: Double
                if lum <= 12.0 { ringA = 0.0 }
                else if lum < 92.0 {
                    let t = (lum - 12.0) / 80.0
                    ringA = pow(t, 1.15)
                } else { ringA = 1.0 }

                let a = max(orbA, ringA)
                if a <= 0.004 {
                    tb[i] = 0; tb[i + 1] = 0; tb[i + 2] = 0; tb[i + 3] = 0
                } else {
                    let outA = min(1.0, a)
                    // Un-premultiply mildly so glowing filaments stay vivid on transparent surfaces
                    let denom = max(outA, 0.38)
                    var nr = min(255.0, (r / denom) * 1.05)
                    var ng = min(255.0, (g / denom) * 1.05)
                    var nb = min(255.0, (b / denom) * 1.05)
                    if lightTaskbarBacking {
                        // Deepen & saturate slightly for crisp visibility on light grey/white taskbars
                        let avg = (nr + ng + nb) / 3.0
                        nr = min(255.0, max(0.0, avg + (nr - avg) * 1.35) * 0.86)
                        ng = min(255.0, max(0.0, avg + (ng - avg) * 1.35) * 0.86)
                        nb = min(255.0, max(0.0, avg + (nb - avg) * 1.35) * 0.86)
                    }
                    tb[i] = UInt8(nr * outA)
                    tb[i + 1] = UInt8(ng * outA)
                    tb[i + 2] = UInt8(nb * outA)
                    tb[i + 3] = UInt8(outA * 255.0)
                }
            }
        }
        let fg = tCtx.makeImage()!

        if !lightTaskbarBacking {
            return fg
        }

        // Composite a subtle tight #0A0E18 shadow-halo backing behind the transparent filaments
        // so light-theme Windows 11 taskbars always show crisp contrast around cyan/peach/lilac rings.
        let bCtx = makeCtx(size, size)
        bCtx.setShadow(offset: .zero, blur: 18, color: rgb(0x0A0E18, 0.90))
        bCtx.draw(fg, in: CGRect(x: 0, y: 0, width: size, height: size))
        bCtx.setShadow(offset: .zero, blur: 0, color: nil)
        bCtx.draw(fg, in: CGRect(x: 0, y: 0, width: size, height: size))
        return bCtx.makeImage()!
    }

    return (opaque, makeTransparent(lightTaskbarBacking: false), makeTransparent(lightTaskbarBacking: true))
}

// MARK: - 2. Optical Size-Adaptive LCARS Vector Okudagrams (4x Supersampled!)
enum LcarsVariant {
    case classicTNG
    case picard
}

func makeEllipseArc(cx: CGFloat, cy: CGFloat, rx: CGFloat, ry: CGFloat, tiltDeg: CGFloat, startDeg: CGFloat, endDeg: CGFloat, steps: Int = 96) -> CGMutablePath {
    let p = CGMutablePath()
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
        if i == 0 { p.move(to: CGPoint(x: px, y: py)) }
        else { p.addLine(to: CGPoint(x: px, y: py)) }
    }
    return p
}

/// Renders an LCARS Okudagram optically tuned for `targetSize` pixels using 4x supersampling (min 256px).
func renderOpticalLcars(_ variant: LcarsVariant, targetSize: Int, lightTaskbarBacking: Bool = false, forceMicroOptical: Bool = false) -> CGImage {
    let renderSize = max(256, targetSize * 4)
    let s = CGFloat(renderSize) / 1024.0
    let ctx = makeCtx(renderSize, renderSize)

    let cx = 512.0 * s
    let cy = 512.0 * s

    // Optical tiers tuned for Windows 11 Taskbar (48px @ 200%), Alt+Tab (40–48px), Titlebar/Tray/Settings (16–32px)
    let rx: CGFloat
    let ry: CGFloat
    let strokeW: CGFloat
    let gapDeg: CGFloat
    let punchPad: CGFloat
    let moatR: CGFloat
    let coreR: CGFloat
    let dotR: CGFloat
    let useDoubleRail: Bool
    let railW: CGFloat
    let railSep: CGFloat
    let showInnerTicks: Bool
    let reticleW: CGFloat
    let isMicro = forceMicroOptical || targetSize < 36

    if !isMicro && targetSize >= 64 {
        rx = 420 * s; ry = 254 * s; strokeW = 60 * s
        gapDeg = 3.4; punchPad = 24 * s
        moatR = 192 * s; coreR = 172 * s; dotR = 30 * s
        useDoubleRail = (variant == .picard)
        railW = 22 * s; railSep = 14 * s
        showInnerTicks = (variant == .picard)
        reticleW = 24 * s
    } else if !isMicro && targetSize >= 36 {
        // Bold mid-size (Windows 11 Taskbar 150%-200% DPI = 36-48px)
        // Single bold rail for maximum crispness on 36-56px taskbar slots (double-rail collapses below 1px gap).
        rx = 430 * s; ry = 262 * s; strokeW = 72 * s
        gapDeg = 3.6; punchPad = 26 * s
        moatR = 196 * s; coreR = 178 * s; dotR = 40 * s
        useDoubleRail = false
        railW = 0; railSep = 0
        showInnerTicks = false
        reticleW = 30 * s
    } else {
        // Ultra-legible micro-size (16, 20, 24, 32px: System Tray, Titlebar, Settings, Explorer list)
        // Picard merges double-rail into a bold single high-contrast rail so nothing drops below 1.5px.
        rx = 432 * s; ry = 268 * s; strokeW = forceMicroOptical ? 84 * s : 92 * s
        gapDeg = 4.2; punchPad = 28 * s
        moatR = 200 * s; coreR = 184 * s; dotR = forceMicroOptical ? 44 * s : 48 * s
        useDoubleRail = false
        railW = 0; railSep = 0
        showInnerTicks = false
        reticleW = forceMicroOptical ? 32 * s : 36 * s
    }

    let e1A: CGColor, e1B: CGColor, e2A: CGColor, e2B: CGColor
    let coreFill: CGColor, reticleColor: CGColor, innerReticleColor: CGColor, dotColor: CGColor
    switch variant {
    case .classicTNG:
        e1A = rgb(0xFF9900); e1B = rgb(0xFFCC99)
        e2A = rgb(0xCC99CC); e2B = rgb(0x9999FF)
        coreFill = rgb(0x0B0E16)
        reticleColor = rgb(0xFF9900)
        innerReticleColor = rgb(0xFF9900)
        dotColor = rgb(0xFF9900)
    case .picard:
        e1A = rgb(0xF5A623); e1B = rgb(0x4F8BFF)
        e2A = rgb(0x55CCFF); e2B = rgb(0x88E0FF)
        coreFill = rgb(0x080C14)
        reticleColor = rgb(0x55CCFF)
        innerReticleColor = rgb(0x88E0FF)
        dotColor = rgb(0x55CCFF)
    }

    struct Seg { let tilt: CGFloat; let s: CGFloat; let e: CGFloat; let color: CGColor; let over: Bool }
    let segments: [Seg] = [
        Seg(tilt: -45, s:   0 + gapDeg, e:  90 - gapDeg, color: e2A, over: true),
        Seg(tilt: -45, s:  90 + gapDeg, e: 180 - gapDeg, color: e2B, over: false),
        Seg(tilt: -45, s: 180 + gapDeg, e: 270 - gapDeg, color: e2A, over: true),
        Seg(tilt: -45, s: 270 + gapDeg, e: 360 - gapDeg, color: e2B, over: false),

        Seg(tilt:  45, s:   0 + gapDeg, e:  90 - gapDeg, color: e1A, over: true),
        Seg(tilt:  45, s:  90 + gapDeg, e: 180 - gapDeg, color: e1B, over: false),
        Seg(tilt:  45, s: 180 + gapDeg, e: 270 - gapDeg, color: e1A, over: true),
        Seg(tilt:  45, s: 270 + gapDeg, e: 360 - gapDeg, color: e1B, over: false)
    ]

    func drawSeg(_ seg: Seg, punch: Bool) {
        if punch {
            let cut = makeEllipseArc(cx: cx, cy: cy, rx: rx, ry: ry, tiltDeg: seg.tilt, startDeg: seg.s - 1.5, endDeg: seg.e + 1.5)
            ctx.saveGState()
            ctx.setBlendMode(.clear)
            ctx.addPath(cut)
            ctx.setLineWidth((useDoubleRail ? (railW * 2 + railSep) : strokeW) + punchPad)
            ctx.setLineCap(.butt)
            ctx.strokePath()
            ctx.restoreGState()
        }
        if useDoubleRail {
            let dR = (railW + railSep) * 0.5
            let outer = makeEllipseArc(cx: cx, cy: cy, rx: rx + dR, ry: ry + dR, tiltDeg: seg.tilt, startDeg: seg.s, endDeg: seg.e)
            let inner = makeEllipseArc(cx: cx, cy: cy, rx: rx - dR, ry: ry - dR, tiltDeg: seg.tilt, startDeg: seg.s, endDeg: seg.e)
            ctx.saveGState()
            ctx.setStrokeColor(seg.color)
            ctx.setLineWidth(railW)
            ctx.setLineCap(.butt)
            ctx.addPath(outer); ctx.strokePath()
            ctx.addPath(inner); ctx.strokePath()
            ctx.restoreGState()
        } else {
            let p = makeEllipseArc(cx: cx, cy: cy, rx: rx, ry: ry, tiltDeg: seg.tilt, startDeg: seg.s, endDeg: seg.e)
            ctx.saveGState()
            ctx.setStrokeColor(seg.color)
            ctx.setLineWidth(strokeW)
            ctx.setLineCap(.butt)
            ctx.addPath(p); ctx.strokePath()
            ctx.restoreGState()
        }
    }

    for seg in segments where !seg.over { drawSeg(seg, punch: false) }
    for seg in segments where seg.over  { drawSeg(seg, punch: true) }

    // Moat & central core disk
    ctx.saveGState()
    ctx.setBlendMode(.clear)
    ctx.fillEllipse(in: CGRect(x: cx - moatR, y: cy - moatR, width: moatR * 2, height: moatR * 2))
    ctx.restoreGState()

    ctx.saveGState()
    ctx.setFillColor(coreFill)
    ctx.fillEllipse(in: CGRect(x: cx - coreR, y: cy - coreR, width: coreR * 2, height: coreR * 2))
    ctx.restoreGState()

    // Reticle ring
    let r = 132 * s
    let segCount = (variant == .classicTNG || isMicro) ? 6 : 8
    let stepDeg = 360.0 / CGFloat(segCount)
    let retGap: CGFloat = isMicro ? 7.5 : 5.0
    ctx.saveGState()
    ctx.setStrokeColor(reticleColor)
    ctx.setLineWidth(reticleW)
    ctx.setLineCap(.butt)
    for i in 0..<segCount {
        let sa = (CGFloat(i) * stepDeg + retGap + 90) * .pi / 180.0
        let ea = (CGFloat(i + 1) * stepDeg - retGap + 90) * .pi / 180.0
        let ap = CGMutablePath()
        ap.addArc(center: CGPoint(x: cx, y: cy), radius: r, startAngle: sa, endAngle: ea, clockwise: false)
        ctx.addPath(ap); ctx.strokePath()
    }
    if showInnerTicks {
        let innerR = 94 * s
        ctx.setStrokeColor(innerReticleColor)
        ctx.setLineWidth(7 * s)
        ctx.strokeEllipse(in: CGRect(x: cx - innerR, y: cy - innerR, width: innerR * 2, height: innerR * 2))
        ctx.setStrokeColor(reticleColor)
        ctx.setLineWidth(7 * s)
        for i in 0..<8 {
            let theta = CGFloat(i) * (2.0 * .pi / 8.0)
            ctx.move(to: CGPoint(x: cx + cos(theta) * (innerR - 14 * s), y: cy + sin(theta) * (innerR - 14 * s)))
            ctx.addLine(to: CGPoint(x: cx + cos(theta) * (innerR + 12 * s), y: cy + sin(theta) * (innerR + 12 * s)))
            ctx.strokePath()
        }
    }
    ctx.restoreGState()

    // Core dot (subtle glow only >= 48px)
    if targetSize >= 48 {
        ctx.saveGState()
        let glowColors = [dotColor.copy(alpha: 0.55)!, dotColor.copy(alpha: 0.0)!] as CFArray
        if let grad = CGGradient(colorsSpace: CGColorSpace(name: CGColorSpace.sRGB)!, colors: glowColors, locations: [0, 1]) {
            ctx.drawRadialGradient(grad, startCenter: CGPoint(x: cx, y: cy), startRadius: dotR * 0.4, endCenter: CGPoint(x: cx, y: cy), endRadius: dotR * 2.4, options: [])
        }
        ctx.restoreGState()
    }
    ctx.saveGState()
    ctx.setFillColor(dotColor)
    ctx.fillEllipse(in: CGRect(x: cx - dotR, y: cy - dotR, width: dotR * 2, height: dotR * 2))
    ctx.restoreGState()

    var result = ctx.makeImage()!
    if lightTaskbarBacking {
        let bCtx = makeCtx(renderSize, renderSize)
        bCtx.setShadow(offset: .zero, blur: 16 * s, color: rgb(0x0A0E18, 0.85))
        bCtx.draw(result, in: CGRect(x: 0, y: 0, width: renderSize, height: renderSize))
        bCtx.setShadow(offset: .zero, blur: 0, color: nil)
        bCtx.draw(result, in: CGRect(x: 0, y: 0, width: renderSize, height: renderSize))
        result = bCtx.makeImage()!
    }
    return downsampleSquare(result, to: targetSize)
}

// MARK: - 3. Windows-11-Native Full-Bleed Rounded Plate (98% Fill, ZERO Shadow Margin!)
func renderPlatedIcon(
    artwork: CGImage,
    targetSize: Int,
    artworkScale: CGFloat,
    rimColors: [CGColor],
    centerTint: CGColor,
    applySharpen: Bool
) -> CGImage {
    let renderSize = max(256, targetSize * 4)
    let s = CGFloat(renderSize) / 1024.0
    let ctx = makeCtx(renderSize, renderSize)

    // 98% fill (1004/1024) continuous rounded square — zero macOS outer shadow margin!
    let plateSize = 1004.0 * s
    let inset = (CGFloat(renderSize) - plateSize) * 0.5
    let rect = CGRect(x: inset, y: inset, width: plateSize, height: plateSize)
    let radius = 220.0 * s
    let clipPath = roundedRectPath(rect, radius: radius)

    ctx.saveGState()
    ctx.addPath(clipPath)
    ctx.clip()

    // Pure #000000 base with ultra-subtle radial core tint
    ctx.setFillColor(rgb(0x000000))
    ctx.fill(rect)
    if let grad = CGGradient(
        colorsSpace: CGColorSpace(name: CGColorSpace.sRGB)!,
        colors: [centerTint, rgb(0x000000, 1.0)] as CFArray,
        locations: [0.0, 1.0]
    ) {
        ctx.drawRadialGradient(
            grad,
            startCenter: CGPoint(x: rect.midX, y: rect.midY), startRadius: 0,
            endCenter: CGPoint(x: rect.midX, y: rect.midY), endRadius: plateSize * 0.55,
            options: []
        )
    }

    // Centered artwork inside the plate
    let artDim = plateSize * artworkScale
    let artX = rect.midX - artDim * 0.5
    let artY = rect.midY - artDim * 0.5
    ctx.draw(artwork, in: CGRect(x: artX, y: artY, width: artDim, height: artDim))

    // Crisp hairline specular rim ONLY on sizes >= 48px (avoid thick chunky border on taskbar icons)
    if targetSize >= 48 {
        let finalRimPx: CGFloat = targetSize >= 128 ? 1.5 : 0.85
        let rimWidthPx: CGFloat = finalRimPx * (CGFloat(renderSize) / CGFloat(targetSize))
        ctx.addPath(clipPath)
        ctx.setLineWidth(rimWidthPx * 2.0) // half clipped inside rounded rect
        ctx.replacePathWithStrokedPath()
        ctx.clip()
        if let rimGrad = CGGradient(colorsSpace: CGColorSpace(name: CGColorSpace.sRGB)!, colors: rimColors as CFArray, locations: [0.0, 0.35, 0.70, 1.0]) {
            ctx.drawLinearGradient(
                rimGrad,
                start: CGPoint(x: rect.minX, y: rect.maxY),
                end: CGPoint(x: rect.maxX, y: rect.minY),
                options: []
            )
        }
    }

    ctx.restoreGState()

    var finalImg = downsampleSquare(ctx.makeImage()!, to: targetSize)
    if applySharpen && targetSize <= 64 {
        finalImg = sharpenLuminance(finalImg, sharpness: 0.35, radius: 1.2)
    }
    return finalImg
}

func renderUnplatedOrbit(_ transparent: CGImage, targetSize: Int, applySharpen: Bool = true) -> CGImage {
    // 96% fill inside the target canvas for bold unplated presence on Windows 11 taskbar/tray/titlebar
    let renderSize = max(256, targetSize * 4)
    let ctx = makeCtx(renderSize, renderSize)
    let dim = CGFloat(renderSize) * 0.96
    let off = (CGFloat(renderSize) - dim) * 0.5
    ctx.draw(transparent, in: CGRect(x: off, y: off, width: dim, height: dim))
    var out = downsampleSquare(ctx.makeImage()!, to: targetSize)
    if applySharpen && targetSize <= 64 {
        out = sharpenLuminance(out, sharpness: 0.35, radius: 1.2)
    }
    return out
}

func renderBanner(plate256: CGImage, width: Int, height: Int, iconRatio: CGFloat) -> CGImage {
    let ctx = makeCtx(width, height)
    ctx.setFillColor(rgb(0x000000))
    ctx.fill(CGRect(x: 0, y: 0, width: width, height: height))
    let iconDim = CGFloat(height) * iconRatio
    let x = (CGFloat(width) - iconDim) * 0.5
    let y = (CGFloat(height) - iconDim) * 0.5
    ctx.draw(plate256, in: CGRect(x: x, y: y, width: iconDim, height: iconDim))
    return ctx.makeImage()!
}

/// Renders a high-contrast circular LCARS Sensor Ring medallion (4x supersampled).
/// - `includeOuterBlackHalo: true` adds a pure-black outer cutout ring for Windows 11 Taskbar Overlay
///   (`ITaskbarList3.SetOverlayIcon`) so it cleanly separates from the Luminous Orbit rings beneath.
/// - `includeOuterBlackHalo: false` renders the full-bleed Varianta 1 obsidian medallion for standalone
///   micro-icon surfaces (`16–24px` System Tray, Titlebar, Sidebar, Glance Flyout, Settings `NavAbout`,
///   and `AppIconLcars*.ico` 16/20/24px layers), staying razor-sharp on both Dark and Light themes.
func renderLcarsSensorMedallion(_ variant: LcarsVariant, targetSize: Int, includeOuterBlackHalo: Bool) -> CGImage {
    let renderSize = max(128, targetSize * 4)
    let ctx = makeCtx(renderSize, renderSize)
    let f = CGFloat(renderSize)
    let cx = f * 0.5
    let cy = f * 0.5

    if includeOuterBlackHalo {
        // 1. Solid pure-black outer cutout halo so the badge separates cleanly from the Orbit rings beneath
        let haloR = f * 0.48
        ctx.setFillColor(rgb(0x000000, 1.0))
        ctx.fillEllipse(in: CGRect(x: cx - haloR, y: cy - haloR, width: haloR * 2, height: haloR * 2))
    }

    // 2. Dark obsidian badge core
    let coreR = includeOuterBlackHalo ? (f * 0.41) : (f * 0.475)
    ctx.setFillColor(variant == .classicTNG ? rgb(0x110B05, 1.0) : rgb(0x060D1A, 1.0))
    ctx.fillEllipse(in: CGRect(x: cx - coreR, y: cy - coreR, width: coreR * 2, height: coreR * 2))

    if !includeOuterBlackHalo {
        // Subtle outer dark edge ring so the medallion stays crisply bounded on light Windows 11 surfaces
        ctx.setStrokeColor(rgb(0x000000, 0.72))
        ctx.setLineWidth(max(1.5, f * 0.028))
        let edgeR = coreR - max(0.75, f * 0.014)
        ctx.strokeEllipse(in: CGRect(x: cx - edgeR, y: cy - edgeR, width: edgeR * 2, height: edgeR * 2))
    }

    // 3. Bold segmented LCARS outer ring (two vibrant opposite arcs with crisp cardinal breaks)
    let ringR = includeOuterBlackHalo ? (f * 0.345) : (f * 0.372)
    let ringStroke = includeOuterBlackHalo ? (f * 0.125) : (f * 0.135)
    ctx.setLineWidth(ringStroke)
    ctx.setLineCap(.butt)

    let primaryColor: CGColor = variant == .classicTNG ? rgb(0xFF9900) : rgb(0x55CCFF)
    let secondaryColor: CGColor = variant == .classicTNG ? rgb(0xCC99CC) : rgb(0xF5A623)
    let dotColor: CGColor = variant == .classicTNG ? rgb(0xFFDD88) : rgb(0xCCF4FF)

    let arcs: [(CGFloat, CGFloat, CGColor)] = [
        (14, 166, primaryColor),
        (194, 346, secondaryColor)
    ]
    for (startDeg, endDeg, color) in arcs {
        let path = CGMutablePath()
        path.addArc(center: CGPoint(x: cx, y: cy), radius: ringR,
                    startAngle: startDeg * .pi / 180.0,
                    endAngle: endDeg * .pi / 180.0,
                    clockwise: false)
        ctx.addPath(path)
        ctx.setStrokeColor(color)
        ctx.strokePath()
    }

    // 4. Glowing LCARS sensor center core
    let dotR = includeOuterBlackHalo ? (f * 0.145) : (f * 0.158)
    ctx.setFillColor(dotColor)
    ctx.fillEllipse(in: CGRect(x: cx - dotR, y: cy - dotR, width: dotR * 2, height: dotR * 2))

    return downsampleSquare(ctx.makeImage()!, to: targetSize)
}

// MARK: - Execution
print("🪟 Building Windows-11-first supersampled icon suite (\(useTngOrbit ? "TNG Orbit" : "Original Luminous Orbit"))...")

let orbit = buildOrbitSource(from: orbitSourcePath)

let orbitRim: [CGColor] = useTngOrbit
    ? [rgb(0xFFD9A6, 0.55), rgb(0xFF9900, 0.42), rgb(0xC794F5, 0.34), rgb(0xFFFFFF, 0.16)]
    : [rgb(0x00E5FF, 0.58), rgb(0x4A9EFF, 0.44), rgb(0xD85CFF, 0.38), rgb(0xFFFFFF, 0.16)]
let orbitTint = useTngOrbit ? rgb(0x140D08, 1.0) : rgb(0x050C1A, 1.0)

let classicRim: [CGColor] = [rgb(0xFFCC99, 0.58), rgb(0xFF9900, 0.46), rgb(0xCC99CC, 0.38), rgb(0x9999FF, 0.28)]
let classicTint = rgb(0x0E0A06, 1.0)

let picardRim: [CGColor] = [rgb(0x88E0FF, 0.60), rgb(0x55CCFF, 0.46), rgb(0x4F8BFF, 0.38), rgb(0xF5A623, 0.36)]
let picardTint = rgb(0x050C18, 1.0)

// 1. Multi-resolution App Icons (.ico) — individually rendered at optimal optical weight
let appIcoSizes = [16, 20, 24, 32, 40, 48, 64, 96, 128, 256]
func makeOrbitPlate(_ size: Int) -> CGImage {
    renderPlatedIcon(artwork: orbit.opaque, targetSize: size, artworkScale: 0.94, rimColors: orbitRim, centerTint: orbitTint, applySharpen: true)
}
func makeClassicPlate(_ size: Int) -> CGImage {
    if size <= 24 {
        return renderLcarsSensorMedallion(.classicTNG, targetSize: size, includeOuterBlackHalo: false)
    }
    let vec = renderOpticalLcars(.classicTNG, targetSize: max(size, 64))
    let optVec = renderOpticalLcars(.classicTNG, targetSize: size)
    return renderPlatedIcon(artwork: size < 64 ? optVec : vec, targetSize: size, artworkScale: 0.92, rimColors: classicRim, centerTint: classicTint, applySharpen: false)
}
func makePicardPlate(_ size: Int) -> CGImage {
    if size <= 24 {
        return renderLcarsSensorMedallion(.picard, targetSize: size, includeOuterBlackHalo: false)
    }
    let vec = renderOpticalLcars(.picard, targetSize: max(size, 64))
    let optVec = renderOpticalLcars(.picard, targetSize: size)
    return renderPlatedIcon(artwork: size < 64 ? optVec : vec, targetSize: size, artworkScale: 0.92, rimColors: picardRim, centerTint: picardTint, applySharpen: false)
}

writeICO(entries: appIcoSizes.map { ($0, makeOrbitPlate($0)) }, to: winAssetsDir.appendingPathComponent("AppIcon.ico"))
writeICO(entries: appIcoSizes.map { ($0, makeClassicPlate($0)) }, to: winAssetsDir.appendingPathComponent("AppIconLcarsClassic.ico"))
writeICO(entries: appIcoSizes.map { ($0, makePicardPlate($0)) }, to: winAssetsDir.appendingPathComponent("AppIconLcarsPicard.ico"))

// 2. Multi-resolution System Tray Icons (.ico)
// LCARS uses the crisp Varianta 1 Sensor Ring medallion so 16–32px tray icons stay ultra-legible on Dark & Light taskbars.
let traySizes = [16, 20, 24, 32, 40, 48, 64, 256]
writeICO(entries: traySizes.map { ($0, renderUnplatedOrbit(orbit.transparent, targetSize: $0)) }, to: winAssetsDir.appendingPathComponent("TrayIconDarkTheme.ico"))
writeICO(entries: traySizes.map { ($0, renderUnplatedOrbit(orbit.lightTransparent, targetSize: $0)) }, to: winAssetsDir.appendingPathComponent("TrayIconLightTheme.ico"))
writeICO(entries: traySizes.map { ($0, renderLcarsSensorMedallion(.classicTNG, targetSize: $0, includeOuterBlackHalo: false)) }, to: winAssetsDir.appendingPathComponent("TrayIconLcarsClassic.ico"))
writeICO(entries: traySizes.map { ($0, renderLcarsSensorMedallion(.picard, targetSize: $0, includeOuterBlackHalo: false)) }, to: winAssetsDir.appendingPathComponent("TrayIconLcarsPicard.ico"))

// 2b. Multi-resolution Taskbar Overlay Badges (.ico) for Windows 11 MSIX ITaskbarList3.SetOverlayIcon
let overlaySizes = [16, 20, 24, 32, 48]
writeICO(entries: overlaySizes.map { ($0, renderLcarsSensorMedallion(.classicTNG, targetSize: $0, includeOuterBlackHalo: true)) }, to: winAssetsDir.appendingPathComponent("TaskbarOverlayLcarsClassic.ico"))
writeICO(entries: overlaySizes.map { ($0, renderLcarsSensorMedallion(.picard, targetSize: $0, includeOuterBlackHalo: true)) }, to: winAssetsDir.appendingPathComponent("TaskbarOverlayLcarsPicard.ico"))

// 3. In-App Supersampled PNGs (Zero macOS shadow padding!)
savePNG(orbit.transparent, to: winAssetsDir.appendingPathComponent("OrbitIcon-Transparent.png"))
savePNG(makeOrbitPlate(256), to: winAssetsDir.appendingPathComponent("OrbitIcon-256.png"))
savePNG(makeOrbitPlate(512), to: winAssetsDir.appendingPathComponent("OrbitIcon-512.png"))
savePNG(makeClassicPlate(256), to: winAssetsDir.appendingPathComponent("OrbitIconLcarsClassic-256.png"))
savePNG(makePicardPlate(256), to: winAssetsDir.appendingPathComponent("OrbitIconLcarsPicard-256.png"))

savePNG(renderUnplatedOrbit(orbit.transparent, targetSize: 32), to: winAssetsDir.appendingPathComponent("OrbitIcon-Unplated-32.png"))
savePNG(renderUnplatedOrbit(orbit.transparent, targetSize: 64), to: winAssetsDir.appendingPathComponent("OrbitIcon-Unplated-64.png"))
savePNG(renderUnplatedOrbit(orbit.transparent, targetSize: 128, applySharpen: false), to: winAssetsDir.appendingPathComponent("OrbitIcon-Unplated-128.png"))

savePNG(renderOpticalLcars(.classicTNG, targetSize: 32), to: winAssetsDir.appendingPathComponent("OrbitIconLcarsClassic-Unplated-32.png"))
savePNG(renderOpticalLcars(.classicTNG, targetSize: 128), to: winAssetsDir.appendingPathComponent("OrbitIconLcarsClassic-Unplated-128.png"))

savePNG(renderOpticalLcars(.picard, targetSize: 32), to: winAssetsDir.appendingPathComponent("OrbitIconLcarsPicard-Unplated-32.png"))
savePNG(renderOpticalLcars(.picard, targetSize: 128), to: winAssetsDir.appendingPathComponent("OrbitIconLcarsPicard-Unplated-128.png"))

// Dedicated micro-optical 64px icons (16–22dip Titlebar, Sidebar, Glance Flyout & Settings NavAbout)
// Uses the Varianta 1 LCARS Sensor Ring medallion for 100% visual consistency with System Tray & Taskbar Overlay.
savePNG(renderUnplatedOrbit(orbit.transparent, targetSize: 64, applySharpen: true), to: winAssetsDir.appendingPathComponent("OrbitIcon-Micro-64.png"))
savePNG(renderLcarsSensorMedallion(.classicTNG, targetSize: 64, includeOuterBlackHalo: false), to: winAssetsDir.appendingPathComponent("OrbitIconLcarsClassic-Micro-64.png"))
savePNG(renderLcarsSensorMedallion(.picard, targetSize: 64, includeOuterBlackHalo: false), to: winAssetsDir.appendingPathComponent("OrbitIconLcarsPicard-Micro-64.png"))

// 4. Complete MSIX / Windows 11 Shell Assets
let storeScales: [(String, Int)] = [
    ("StoreLogo.png", 50),
    ("StoreLogo.scale-100.png", 50),
    ("StoreLogo.scale-125.png", 63),
    ("StoreLogo.scale-150.png", 75),
    ("StoreLogo.scale-200.png", 100),
    ("StoreLogo.scale-400.png", 200)
]
for (name, px) in storeScales {
    savePNG(makeOrbitPlate(px), to: winAssetsDir.appendingPathComponent(name))
}

let sq44Scales: [(String, Int)] = [
    ("Square44x44Logo.png", 44),
    ("Square44x44Logo.scale-100.png", 44),
    ("Square44x44Logo.scale-125.png", 55),
    ("Square44x44Logo.scale-150.png", 66),
    ("Square44x44Logo.scale-200.png", 88),
    ("Square44x44Logo.scale-400.png", 176)
]
for (name, px) in sq44Scales {
    savePNG(makeOrbitPlate(px), to: winAssetsDir.appendingPathComponent(name))
}

for s in [16, 20, 24, 30, 32, 36, 40, 48, 60, 64, 72, 80, 96, 256] {
    savePNG(renderUnplatedOrbit(orbit.transparent, targetSize: s),
            to: winAssetsDir.appendingPathComponent("Square44x44Logo.targetsize-\(s)_altform-unplated.png"))
}
for s in [16, 20, 24, 32, 48, 256] {
    savePNG(renderUnplatedOrbit(orbit.lightTransparent, targetSize: s),
            to: winAssetsDir.appendingPathComponent("Square44x44Logo.targetsize-\(s)_altform-lightunplated.png"))
}

let sq150Scales: [(String, Int)] = [
    ("Square150x150Logo.png", 150),
    ("Square150x150Logo.scale-100.png", 150),
    ("Square150x150Logo.scale-125.png", 188),
    ("Square150x150Logo.scale-150.png", 225),
    ("Square150x150Logo.scale-200.png", 300),
    ("Square150x150Logo.scale-400.png", 600)
]
for (name, px) in sq150Scales {
    savePNG(makeOrbitPlate(px), to: winAssetsDir.appendingPathComponent(name))
}

let plate512 = makeOrbitPlate(512)
savePNG(renderBanner(plate256: plate512, width: 310, height: 150, iconRatio: 0.72), to: winAssetsDir.appendingPathComponent("Wide310x150Logo.scale-100.png"))
savePNG(renderBanner(plate256: plate512, width: 620, height: 300, iconRatio: 0.72), to: winAssetsDir.appendingPathComponent("Wide310x150Logo.scale-200.png"))
savePNG(renderBanner(plate256: plate512, width: 620, height: 300, iconRatio: 0.56), to: winAssetsDir.appendingPathComponent("SplashScreen.scale-100.png"))
savePNG(renderBanner(plate256: plate512, width: 1240, height: 600, iconRatio: 0.56), to: winAssetsDir.appendingPathComponent("SplashScreen.scale-200.png"))

print("✅ Windows-11-first icon generation complete!")
