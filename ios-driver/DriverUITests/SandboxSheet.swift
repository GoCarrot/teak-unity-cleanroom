import XCTest

/// The steps of a sandbox purchase that automation takes, one test each: screenshot the system
/// sheet, tap Purchase on it, dismiss the "all set" alert.
final class SandboxSheet: XCTestCase {
    /// Taps OK on the "You're all set" purchase-complete alert, so the phone isn't left with it up.
    /// Returns whether it found and dismissed one.
    @discardableResult
    private func dismissPurchaseComplete(waiting seconds: TimeInterval) -> Bool {
        let springboard = XCUIApplication(bundleIdentifier: "com.apple.springboard")
        let end = Date().addingTimeInterval(seconds)
        repeat {
            let up = springboard.staticTexts.allElementsBoundByIndex.contains { $0.label.contains("Your purchase was successful") }
            if up {
                let ok = springboard.buttons["OK"].exists ? springboard.buttons["OK"] : springboard.alerts.buttons.firstMatch
                if ok.exists {
                    NSLog("SANDBOXFLOW tap OK on purchase-complete alert")
                    ok.tap()
                    return true
                }
            }
            Thread.sleep(forTimeInterval: 1)
        } while Date() < end
        return false
    }

    /// Dismisses a purchase-complete alert left up by an earlier run.
    func testDismissPurchaseAlert() throws {
        continueAfterFailure = true
        attachScreenshot("dismiss-before")
        XCTAssertTrue(dismissPurchaseComplete(waiting: 10), "no purchase-complete alert found")
        Thread.sleep(forTimeInterval: 2)
        attachScreenshot("dismiss-after")
    }

    private func attachScreenshot(_ name: String) {
        let shot = XCTAttachment(screenshot: XCUIScreen.main.screenshot())
        shot.name = name
        shot.lifetime = .keepAlways
        add(shot)
    }

    /// Taps Purchase on a sheet that shows the "Sandbox" title and the
    /// no-charge text, once, then only watches for an authentication prompt (never answers one).
    func testConfirmSandboxSheet() throws {
        continueAfterFailure = true
        let springboard = XCUIApplication(bundleIdentifier: "com.apple.springboard")
        func labels() -> [String] { springboard.staticTexts.allElementsBoundByIndex.map(\.label) }
        let before = labels()
        let isSandbox = before.contains("Sandbox") && before.contains { $0.contains("You will not be charged") }
        attachScreenshot("confirm-before")
        NSLog("SANDBOXCONFIRM sandboxSheet=%@ labels=%@", isSandbox ? "yes" : "no", before.joined(separator: " | "))
        guard isSandbox else { return XCTFail("not a sandbox sheet, not tapping") }
        let button = springboard.buttons["Purchase"]
        guard button.exists else { return XCTFail("no Purchase button") }
        NSLog("SANDBOXCONFIRM tap Purchase")
        button.tap()
        for i in 1...12 {
            Thread.sleep(forTimeInterval: 3)
            attachScreenshot("confirm-after-\(i * 3)s")
            NSLog("SANDBOXCONFIRM +%ds labels=%@ alerts=%@", i * 3, labels().joined(separator: " | "),
                  springboard.alerts.allElementsBoundByIndex.map(\.label).joined(separator: " | "))
        }
    }

    /// script/ios-suite runs this when a suite test asks for "purchase-sheet": the app starts a purchase,
    /// and this waits for its sheet. It taps Purchase only on a sheet that shows the "Sandbox" title,
    /// "You will not be charged" and the sandbox account (CLEANROOM_SANDBOX_ACCOUNT), with a screenshot
    /// taken first; anything less fails without a tap. Then it dismisses the "all set" alert. The
    /// account never goes in the log: it's replaced wherever a label carries it.
    func testConfirmPurchaseSheet() throws {
        continueAfterFailure = true
        let env = ProcessInfo.processInfo.environment
        let account = env["CLEANROOM_SANDBOX_ACCOUNT"] ?? ""
        guard !account.isEmpty else { return XCTFail("no CLEANROOM_SANDBOX_ACCOUNT") }
        let seconds = TimeInterval(env["CLEANROOM_SHEET_SECONDS"] ?? "") ?? 120
        let springboard = XCUIApplication(bundleIdentifier: "com.apple.springboard")
        let app = XCUIApplication(bundleIdentifier: env["CLEANROOM_BUNDLE_ID"] ?? "io.teak.app.unity.dev")
        func labels() -> [String] {
            (springboard.staticTexts.allElementsBoundByIndex + app.staticTexts.allElementsBoundByIndex).map(\.label)
        }
        func redacted(_ shown: [String]) -> String {
            shown.map { $0.replacingOccurrences(of: account, with: "<sandbox account>", options: .caseInsensitive) }
                .joined(separator: " | ")
        }

        print("[driver] purchase sheet: waiting up to \(Int(seconds))s")
        let deadline = Date().addingTimeInterval(seconds)
        var shown: [String] = []
        var isSheet = false
        while Date() < deadline {
            shown = labels()
            isSheet = shown.contains("Sandbox") && shown.contains { $0.contains("You will not be charged") }
            if isSheet { break }
            Thread.sleep(forTimeInterval: 1)
        }
        attachScreenshot("purchase-sheet")
        let onAccount = shown.contains { $0.range(of: account, options: .caseInsensitive) != nil }
        print("[driver] purchase sheet: sandbox \(isSheet ? "yes" : "no"), account shown \(onAccount ? "yes" : "no")")
        guard isSheet, onAccount else {
            print("[driver] purchase sheet: not tapping, labels \(redacted(shown))")
            return XCTFail(isSheet ? "the sheet doesn't show the sandbox account" : "no sandbox purchase sheet in \(Int(seconds))s")
        }
        let button = springboard.buttons["Purchase"]
        guard button.exists else { return XCTFail("no Purchase button") }
        print("[driver] purchase sheet: tap Purchase")
        button.tap()
        let dismissed = dismissPurchaseComplete(waiting: 60)
        attachScreenshot("purchase-after")
        print("[driver] purchase sheet: all-set alert \(dismissed ? "dismissed" : "never shown")")
        XCTAssertTrue(dismissed, "no purchase-complete alert after Purchase")
    }

    /// Waits for the purchase sheet (the "Sandbox" title and the no-charge text) and attaches a
    /// screenshot and the accessibility hierarchy. Unless CLEANROOM_NO_TAP=1, it first allows
    /// notifications and taps the app's Test Purchase button.
    func testCaptureSheet() throws {
        // A lost connection to SpringBoard while it re-lays out must not end the watch.
        continueAfterFailure = true
        let env = ProcessInfo.processInfo.environment
        let bundleId = env["CLEANROOM_BUNDLE_ID"] ?? "io.teak.app.unity.dev"
        let seconds = TimeInterval(env["CLEANROOM_DRIVER_SECONDS"] ?? "") ?? 120
        let springboard = XCUIApplication(bundleIdentifier: "com.apple.springboard")
        let app = XCUIApplication(bundleIdentifier: bundleId)

        func labels() -> [String] {
            (springboard.staticTexts.allElementsBoundByIndex + app.staticTexts.allElementsBoundByIndex).map(\.label)
        }

        // Test Purchase is drawn by Unity, so the accessibility tree can't see it. It's the first
        // button under the status text; this is its position in a 1290x2796 screenshot.
        let testPurchase = app.coordinate(withNormalizedOffset: CGVector(dx: 0.5, dy: 0.1635))
        // CLEANROOM_NO_TAP=1 watches only: used when a purchase link or a person started the purchase.
        var tappedTestPurchase = env["CLEANROOM_NO_TAP"] == "1"
        var settledSince: Date?

        var found = false
        let deadline = Date().addingTimeInterval(seconds)
        var lastShot = Date.distantPast
        while Date() < deadline {
            if Date().timeIntervalSince(lastShot) > 20 {
                attachScreenshot("watch-\(Int(Date().timeIntervalSince1970))")
                lastShot = Date()
            }
            if !tappedTestPurchase {
                let alert = springboard.alerts.firstMatch
                if alert.exists, alert.buttons["Allow"].exists {
                    NSLog("SANDBOXSHEET tap Allow on \"%@\"", alert.label)
                    alert.buttons["Allow"].tap()
                    settledSince = nil
                } else if app.state == .runningForeground {
                    settledSince = settledSince ?? Date()
                    if Date().timeIntervalSince(settledSince!) > 12 {
                        attachScreenshot("before-test-purchase")
                        NSLog("SANDBOXSHEET tap Test Purchase")
                        testPurchase.tap()
                        tappedTestPurchase = true
                    }
                }
            }
            let seen = labels()
            if seen.contains("Sandbox") && seen.contains(where: { $0.contains("You will not be charged") }) {
                found = true
                break
            }
            Thread.sleep(forTimeInterval: 1)
        }

        attachScreenshot("sheet")
        for (name, text) in [("springboard", springboard.debugDescription), ("app", app.debugDescription)] {
            let a = XCTAttachment(string: text)
            a.name = "hierarchy-\(name)"
            a.lifetime = .keepAlways
            add(a)
        }
        NSLog("SANDBOXSHEET found=%@ labels=%@", found ? "yes" : "no", labels().joined(separator: " | "))
        XCTAssertTrue(found, "no sandbox purchase sheet found")
    }
}
