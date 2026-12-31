// Nur für den Test: "hintergrund" legt ein buntes Fenster unter die Island (Glas prüfen), "klick x y" klickt mit der echten Maus.
import Cocoa
let a = CommandLine.arguments
if a[1] == "klick" {
    let p = CGPoint(x: Double(a[2])!, y: Double(a[3])!), q = CGEventSource(stateID: .hidSystemState)
    func ev(_ t: CGEventType, _ o: CGPoint) { CGEvent(mouseEventSource: q, mouseType: t, mouseCursorPosition: o, mouseButton: .left)?.post(tap: .cghidEventTap) }
    ev(.mouseMoved, CGPoint(x: p.x + 3, y: p.y)); usleep(400_000); ev(.mouseMoved, p); usleep(400_000)
    ev(.leftMouseDown, p); usleep(60_000); ev(.leftMouseUp, p); usleep(300_000)
    ev(.mouseMoved, CGPoint(x: 20, y: 500)); usleep(100_000)
} else if a[1] == "auftrag" {
    // Kürzel ⌃⌥I drücken, Text tippen, Enter
    let q = CGEventSource(stateID: .hidSystemState)
    func taste(_ c: CGKeyCode, _ f: CGEventFlags = [], _ t: String? = nil) { for an in [true, false] { let e = CGEvent(keyboardEventSource: q, virtualKey: c, keyDown: an)!; e.flags = f; if let t = t { let u = Array(t.utf16); e.keyboardSetUnicodeString(stringLength: u.count, unicodeString: u) }; e.post(tap: .cghidEventTap); usleep(30_000) } }
    if !a[2].isEmpty { taste(34, [.maskControl, .maskAlternate]); usleep(1_500_000) }; for z in a[2] { taste(0, [], String(z)) }
    usleep(500_000); if a.count > 3 { taste(36) }
} else if a[1] == "farben" {
    // farben <bild> <y> <x0> <x1>: wie stark ändert sich die Farbe entlang einer Linie (Punkte, bezogen auf 1024er Breite)? 0 = einfarbig
    let b = NSBitmapImageRep(data: try! Data(contentsOf: URL(fileURLWithPath: a[2])))!, f = Double(b.pixelsWide) / Double(NSScreen.main!.frame.width)
    var lo = [1.0, 1, 1], hi = [0.0, 0, 0]
    for x in stride(from: Double(a[4])!, to: Double(a[5])!, by: 6) { let c = b.colorAt(x: Int(x * f), y: Int(Double(a[3])! * f))!; for (i, v) in [c.redComponent, c.greenComponent, c.blueComponent].enumerated() { lo[i] = min(lo[i], v); hi[i] = max(hi[i], v) } }
    print(Int(zip(hi, lo).map { $0 - $1 }.max()! * 255))
} else if a[1] == "transparenz" {
    print(NSWorkspace.shared.accessibilityDisplayShouldReduceTransparency ? "reduziert" : "normal")
} else {
    class Bunt: NSView { override func draw(_ r: NSRect) {
        let f: [NSColor] = [.systemRed, .systemYellow, .systemGreen, .white, .systemBlue, .systemPurple]
        for i in 0..<60 { f[i % 6].setFill(); NSRect(x: CGFloat(i) * 40, y: 0, width: 40, height: bounds.height).fill() }
    } }
    let app = NSApplication.shared; app.setActivationPolicy(.accessory)
    let w = NSWindow(contentRect: NSScreen.main!.frame, styleMask: .borderless, backing: .buffered, defer: false)
    w.contentView = Bunt(); w.orderFrontRegardless()
    // Vergleich: reines Apple-Glas in einem eigenen Fenster, ohne Island-Code
    let g = NSWindow(contentRect: NSRect(x: 100, y: 150, width: 600, height: 60), styleMask: .borderless, backing: .buffered, defer: false)
    g.isOpaque = false; g.backgroundColor = .clear; g.level = .floating
    let v = NSVisualEffectView(); v.material = .hudWindow; v.blendingMode = .behindWindow; v.state = .active; v.appearance = NSAppearance(named: .vibrantDark); g.contentView = v
    g.orderFrontRegardless(); app.run()
}
