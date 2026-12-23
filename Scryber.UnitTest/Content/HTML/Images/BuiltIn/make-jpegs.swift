import Foundation
import CoreGraphics
import ImageIO
import UniformTypeIdentifiers
let out = CommandLine.arguments[1]
func image(_ cs: CGColorSpace, _ comps: Int, _ w: Int = 61, _ h: Int = 41) -> CGImage {
    let info: UInt32 = comps == 4 ? CGImageAlphaInfo.none.rawValue : (comps == 1 ? CGImageAlphaInfo.none.rawValue : CGImageAlphaInfo.noneSkipLast.rawValue)
    let bpr = w * (comps == 3 ? 4 : comps)
    let ctx = CGContext(data: nil, width: w, height: h, bitsPerComponent: 8, bytesPerRow: bpr, space: cs, bitmapInfo: info)!
    let p = ctx.data!.assumingMemoryBound(to: UInt8.self)
    for y in 0..<h { for x in 0..<w {
        let o = y * bpr + x * (comps == 3 ? 4 : comps)
        if comps == 1 { p[o] = UInt8((x * 255) / (w - 1)) }
        else if comps == 3 { p[o] = UInt8((x * 255) / (w - 1)); p[o+1] = UInt8((y * 255) / (h - 1)); p[o+2] = 128 }
        else { p[o] = UInt8((x * 255) / (w - 1)); p[o+1] = UInt8((y * 255) / (h - 1)); p[o+2] = 40; p[o+3] = 20 }
    }}
    return ctx.makeImage()!
}
func write(_ name: String, _ img: CGImage, _ props: [CFString: Any]) {
    let url = URL(fileURLWithPath: out + "/" + name + ".jpg")
    let dest = CGImageDestinationCreateWithURL(url as CFURL, UTType.jpeg.identifier as CFString, 1, nil)!
    CGImageDestinationAddImage(dest, img, props as CFDictionary)
    if !CGImageDestinationFinalize(dest) { print("failed", name) }
}
let rgb = CGColorSpace(name: CGColorSpace.sRGB)!, grey = CGColorSpace(name: CGColorSpace.linearGray)!, cmyk = CGColorSpace(name: CGColorSpace.genericCMYK)!
write("rgb-baseline", image(rgb, 3), [kCGImageDestinationLossyCompressionQuality: 0.9])
write("rgb-progressive", image(rgb, 3), [kCGImagePropertyJFIFDictionary: [kCGImagePropertyJFIFIsProgressive: true]])
write("grey", image(grey, 1), [:])
write("cmyk", image(cmyk, 4), [:])
write("rgb-300dpi", image(rgb, 3), [kCGImagePropertyDPIWidth: 300, kCGImagePropertyDPIHeight: 300])
write("rgb-exif", image(rgb, 3), [
    kCGImagePropertyOrientation: 6,
    kCGImagePropertyDPIWidth: 200, kCGImagePropertyDPIHeight: 200,
    kCGImagePropertyExifDictionary: [kCGImagePropertyExifDateTimeOriginal: "2024:03:15 10:20:30", kCGImagePropertyExifFNumber: 2.8, kCGImagePropertyExifISOSpeedRatings: [200], kCGImagePropertyExifUserComment: "hello"],
    kCGImagePropertyTIFFDictionary: [kCGImagePropertyTIFFMake: "Scryber", kCGImagePropertyTIFFModel: "Test Cam", kCGImagePropertyTIFFOrientation: 6],
    kCGImagePropertyGPSDictionary: [kCGImagePropertyGPSLatitude: 51.5, kCGImagePropertyGPSLatitudeRef: "N", kCGImagePropertyGPSLongitude: 0.1275, kCGImagePropertyGPSLongitudeRef: "W"]])
write("rgb-big", image(rgb, 3, 1200, 900), [:])
