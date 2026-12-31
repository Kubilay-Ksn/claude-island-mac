// Nur für den Test: "hintergrund" legt ein buntes Fenster unter die Island (Glas prüfen), "klick x y" klickt mit der echten Maus.
import Cocoa
let a = CommandLine.arguments
if a[1] == "klick" {
    let p = CGPoint(x: Double(a[2])!, y: Double(a[3])!), q = CGEventSource(stateID: .hidSystemState)
    func ev(_ t: CGEventType, _ o: CGPoint) { CGEvent(mouseEventSource: q, mouseType: t, mouseCursorPosition: o, mouseButton: .left)?.post(tap: .cghidEventTap) }
    ev(.mouseMoved, CGPoint(x: p.x + 3, y: p.y)); usleep(400_000); ev(.mouseMoved, p); usleep(400_000)
    ev(.leftMouseDown, p); usleep(60_000); ev(.leftMouseUp, p); usleep(300_000)
    ev(.mouseMoved, CGPoint(x: 20, y: 500)); usleep(100_000)
} else {
    class Bunt: NSView { override func draw(_ r: NSRect) {
        let f: [NSColor] = [.systemRed, .systemYellow, .systemGreen, .white, .systemBlue, .systemPurple]
        for i in 0..<60 { f[i % 6].setFill(); NSRect(x: CGFloat(i) * 40, y: 0, width: 40, height: bounds.height).fill() }
    } }
    let app = NSApplication.shared; app.setActivationPolicy(.accessory)
    let w = NSWindow(contentRect: NSScreen.main!.frame, styleMask: .borderless, backing: .buffered, defer: false)
    w.contentView = Bunt(); w.orderFrontRegardless(); app.run()
}
