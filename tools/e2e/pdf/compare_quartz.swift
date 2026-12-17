// Optional macOS reference renderer. Draw each page in the same color space at the same scale.
import CoreGraphics
import Foundation

func render(_ page: CGPDFPage, _ scale: CGFloat) -> (Int, Int, Data) {
    var size = page.getBoxRect(.cropBox).standardized.size
    if page.rotationAngle % 180 != 0 { size = CGSize(width: size.height, height: size.width) }
    let w = Int(ceil(scale * size.width)), h = Int(ceil(scale * size.height))
    precondition(w > 0 && h > 0 && w <= 8192 && h <= 8192 && w*h <= 16777216)
    let rect = CGRect(x: 0, y: 0, width: w, height: h)
    var pixels = Data(count: w*h*4)
    pixels.withUnsafeMutableBytes { raw in
        let ctx = CGContext(data: raw.baseAddress, width: w, height: h, bitsPerComponent: 8,
                            bytesPerRow: w*4, space: CGColorSpaceCreateDeviceRGB(),
                            bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue)!
        ctx.setFillColor(gray: 1, alpha: 1)
        ctx.fill(rect)
        ctx.concatenate(page.getDrawingTransform(.cropBox, rect: rect, rotate: 0, preserveAspectRatio: true))
        ctx.drawPDFPage(page)
    }
    return (w,h,pixels)
}

let args = CommandLine.arguments
let original = CGPDFDocument(URL(fileURLWithPath: args[1]) as CFURL)!
let output = CGPDFDocument(URL(fileURLWithPath: args[2]) as CFURL)!
precondition(original.numberOfPages > 0 && original.numberOfPages == output.numberOfPages)
for i in 1...original.numberOfPages {
    for scale: CGFloat in [1,2] {
        let (w,h,a) = render(original.page(at:i)!, scale)
        let (x,y,b) = render(output.page(at:i)!, scale)
        precondition(w == x && h == y)
        print(i, Int(scale), a == b ? 0 : zip(a,b).reduce(0) { $0 + ($1.0 == $1.1 ? 0 : 1) })
    }
}
