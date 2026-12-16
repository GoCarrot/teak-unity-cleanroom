import XCTest

/// What the driver's test classes share: the screenshots and log lines the host scripts collect.
extension XCTestCase {
    func attachScreenshot(_ name: String) {
        let shot = XCTAttachment(screenshot: XCUIScreen.main.screenshot())
        shot.name = name
        shot.lifetime = .keepAlways
        add(shot)
    }

    func log(_ message: String) {
        print("[driver] \(message)")
    }
}
