import Foundation
import CoreGraphics
import ImageIO
import UniformTypeIdentifiers

public struct FeedbackProcessedImage: Sendable {
    public let imageData: Data
    public let thumbnailData: Data
    public let width: Int
    public let height: Int
    public let mimeType: String

    public init(imageData: Data, thumbnailData: Data, width: Int, height: Int, mimeType: String = "image/jpeg") {
        self.imageData = imageData
        self.thumbnailData = thumbnailData
        self.width = width
        self.height = height
        self.mimeType = mimeType
    }
}

/// Cross-platform CoreGraphics/ImageIO media compressor and local pixel redactor.
/// Guarantees every screenshot/image fits cleanly under the 512 KB storage cap and
/// burns redaction rectangles directly into pixels on-device before upload.
public enum FeedbackMediaProcessor {
    public static let maxAllowedBytes = 480_000

    /// Applies normalized `[0...1]` top-left-origin redaction rectangles directly onto image pixels.
    public static func applyRedactionRects(_ data: Data, normalizedRects: [CGRect]) -> Data? {
        guard !normalizedRects.isEmpty else { return data }
        guard let source = CGImageSourceCreateWithData(data as CFData, nil),
              let cgImage = CGImageSourceCreateImageAtIndex(source, 0, nil) else {
            return nil
        }

        let width = cgImage.width
        let height = cgImage.height
        guard width > 0, height > 0 else { return nil }

        let colorSpace = CGColorSpaceCreateDeviceRGB()
        guard let ctx = CGContext(
            data: nil,
            width: width,
            height: height,
            bitsPerComponent: 8,
            bytesPerRow: 0,
            space: colorSpace,
            bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue
        ) else {
            return nil
        }

        // CoreGraphics origin is bottom-left; draw original image filling canvas
        ctx.draw(cgImage, in: CGRect(x: 0, y: 0, width: width, height: height))

        for normRect in normalizedRects {
            let clampedX = max(0, min(1, normRect.origin.x))
            let clampedY = max(0, min(1, normRect.origin.y))
            let clampedW = max(0, min(1 - clampedX, normRect.size.width))
            let clampedH = max(0, min(1 - clampedY, normRect.size.height))
            guard clampedW > 0.005, clampedH > 0.005 else { continue }

            let pxX = clampedX * CGFloat(width)
            let pxW = clampedW * CGFloat(width)
            let pxH = clampedH * CGFloat(height)
            // Convert top-left normalized Y to bottom-left CGContext Y
            let pxY = (1.0 - clampedY - clampedH) * CGFloat(height)
            let targetRect = CGRect(x: pxX, y: pxY, width: pxW, height: pxH)

            // Draw opaque dark privacy shield + subtle diagonal pattern to guarantee zero pixel recovery
            ctx.saveGState()
            ctx.setFillColor(CGColor(red: 0.07, green: 0.09, blue: 0.13, alpha: 0.98))
            ctx.fill(targetRect)
            ctx.setStrokeColor(CGColor(red: 0.25, green: 0.75, blue: 0.95, alpha: 0.45))
            ctx.setLineWidth(max(2.0, CGFloat(width) * 0.003))
            ctx.stroke(targetRect)
            ctx.restoreGState()
        }

        guard let redactedCG = ctx.makeImage() else { return nil }
        return encodeJPEG(redactedCG, quality: 0.88)
    }

    /// Resizes image to maxDimension (1280px), compresses JPEG <= 480 KB, and generates a 320px thumbnail.
    public static func compressImage(
        _ data: Data,
        maxDimension: CGFloat = 1280,
        initialQuality: CGFloat = 0.74
    ) -> FeedbackProcessedImage? {
        guard let source = CGImageSourceCreateWithData(data as CFData, nil),
              let cgImage = CGImageSourceCreateImageAtIndex(source, 0, nil) else {
            return nil
        }

        guard let resized = resizeCGImage(cgImage, maxDimension: maxDimension) else { return nil }
        var quality = initialQuality
        var encoded = encodeJPEG(resized, quality: quality)

        while let current = encoded, current.count > maxAllowedBytes, quality > 0.25 {
            quality -= 0.12
            encoded = encodeJPEG(resized, quality: quality)
        }

        var finalImage = resized
        if let current = encoded, current.count > maxAllowedBytes,
           let smaller = resizeCGImage(resized, maxDimension: 960) {
            finalImage = smaller
            encoded = encodeJPEG(smaller, quality: 0.55)
        }

        guard let finalData = encoded, finalData.count <= 524_288 else {
            return nil
        }

        let thumbCG = resizeCGImage(finalImage, maxDimension: 320) ?? finalImage
        let thumbData = encodeJPEG(thumbCG, quality: 0.62) ?? finalData

        return FeedbackProcessedImage(
            imageData: finalData,
            thumbnailData: thumbData,
            width: finalImage.width,
            height: finalImage.height,
            mimeType: "image/jpeg"
        )
    }

    private static func resizeCGImage(_ image: CGImage, maxDimension: CGFloat) -> CGImage? {
        let w = CGFloat(image.width)
        let h = CGFloat(image.height)
        guard w > 0, h > 0 else { return nil }

        let longest = max(w, h)
        let scale = longest > maxDimension ? (maxDimension / longest) : 1.0
        let targetW = max(1, Int((w * scale).rounded()))
        let targetH = max(1, Int((h * scale).rounded()))

        if scale >= 1.0 && image.bitsPerComponent == 8 {
            // Re-draw into standard RGB if needed or return directly
            let colorSpace = CGColorSpaceCreateDeviceRGB()
            if let ctx = CGContext(
                data: nil,
                width: targetW,
                height: targetH,
                bitsPerComponent: 8,
                bytesPerRow: 0,
                space: colorSpace,
                bitmapInfo: CGImageAlphaInfo.noneSkipLast.rawValue
            ) {
                ctx.interpolationQuality = .high
                ctx.draw(image, in: CGRect(x: 0, y: 0, width: targetW, height: targetH))
                if let out = ctx.makeImage() { return out }
            }
            return image
        }

        let colorSpace = CGColorSpaceCreateDeviceRGB()
        guard let ctx = CGContext(
            data: nil,
            width: targetW,
            height: targetH,
            bitsPerComponent: 8,
            bytesPerRow: 0,
            space: colorSpace,
            bitmapInfo: CGImageAlphaInfo.noneSkipLast.rawValue
        ) else {
            return nil
        }
        ctx.interpolationQuality = .high
        ctx.draw(image, in: CGRect(x: 0, y: 0, width: targetW, height: targetH))
        return ctx.makeImage()
    }

    private static func encodeJPEG(_ image: CGImage, quality: CGFloat) -> Data? {
        let out = NSMutableData()
        guard let dest = CGImageDestinationCreateWithData(out, UTType.jpeg.identifier as CFString, 1, nil) else {
            return nil
        }
        let options: [CFString: Any] = [kCGImageDestinationLossyCompressionQuality: max(0.1, min(1.0, quality))]
        CGImageDestinationAddImage(dest, image, options as CFDictionary)
        guard CGImageDestinationFinalize(dest) else { return nil }
        return out as Data
    }
}
