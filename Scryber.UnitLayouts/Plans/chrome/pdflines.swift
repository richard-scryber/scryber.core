import PDFKit
// usage: pdflines <file.pdf>  -> JSON: [{"page":n,"height":h,"lines":[{"t":text,"x":x,"y":top-from-top,"h":height}]}]
let doc = PDFDocument(url: URL(fileURLWithPath: CommandLine.arguments[1]))!
var out: [[String: Any]] = []
for i in 0..<doc.pageCount {
    let p = doc.page(at: i)!
    let box = p.bounds(for: .mediaBox)
    var lines: [[String: Any]] = []
    if let sel = p.selection(for: box) {
        for l in sel.selectionsByLine() {
            let s = (l.string ?? "").trimmingCharacters(in: .whitespacesAndNewlines)
            if s.isEmpty { continue }
            let b = l.bounds(for: p)
            lines.append(["t": s, "x": (b.minX * 10).rounded() / 10, "y": ((box.height - b.maxY) * 10).rounded() / 10, "h": (b.height * 10).rounded() / 10])
        }
    }
    out.append(["page": i + 1, "height": box.height, "lines": lines])
}
let d = try! JSONSerialization.data(withJSONObject: out, options: [.sortedKeys])
print(String(data: d, encoding: .utf8)!)
