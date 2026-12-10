import XCTest

/// The steps of a sandbox purchase that automation takes, one test each: screenshot the system
/// sheet, tap Purchase on it, dismiss the "all set" alert.
final class SandboxSheet: XCTestCase {
    /// The labels of every static text in apps, read from one snapshot each. Listing the elements one by
    /// one fails the test when the screen changes partway, as it does after Purchase; a snapshot that
    /// can't be taken just reads as nothing, and the caller looks again.
    private func texts(_ apps: XCUIApplication...) -> [String] {
        apps.flatMap { app -> [String] in
            guard let root = try? app.snapshot() else { return [] }
            var found: [String] = []
            var pending = [root]
            while let node = pending.popLast() {
                if node.elementType == .staticText { found.append(node.label) }
                pending.append(contentsOf: node.children)
            }
            return found
        }
    }

    /// Taps OK on the "You're all set" purchase-complete alert, so the phone isn't left with it up.
    /// Returns whether it found and dismissed one.
    @discardableResult
    private func dismissPurchaseComplete(waiting seconds: TimeInterval) -> Bool {
        let springboard = XCUIApplication(bundleIdentifier: "com.apple.springboard")
        let end = Date().addingTimeInterval(seconds)
        repeat {
            let up = texts(springboard).contains { $0.contains("Your purchase was successful") }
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

    private enum SignIn {
        case none, answered
        /// Closed without signing in, which cancels the purchase; the reason goes in the results.
        case closed(String)
    }

    /// The store asks for the sandbox account's password when the device isn't signed in to it, and
    /// from time to time after Purchase. When the prompt says [Environment: Sandbox] and names the
    /// account, this types the password and signs in, once. Otherwise, or when the prompt comes back,
    /// it closes the prompt and says why.
    private func answerSignInPrompt(_ springboard: XCUIApplication, account: String, password: String,
                                    answered: inout Bool) -> SignIn {
        let shown = texts(springboard)
        let field = springboard.secureTextFields.firstMatch
        guard field.exists || shown.contains(where: { $0.contains("Sign in to Apple Account") }) else { return .none }
        attachScreenshot("purchase-sign-in")
        let sandbox = shown.contains { $0.contains("[Environment: Sandbox]") }
            || labelled(springboard, containing: "[Environment: Sandbox]")
        let named = shown.contains { $0.range(of: account, options: .caseInsensitive) != nil }
            || labelled(springboard, containing: account)
            || springboard.textFields.matching(NSPredicate(format: "value CONTAINS[c] %@", account)).firstMatch.exists
        let reason: String?
        if password.isEmpty {
            reason = "sandbox sign-in required: no sandbox password from the runner"
        } else if answered {
            // Says why: a wrong password, or a locked account, reads differently here.
            let text = shown.map { $0.replacingOccurrences(of: account, with: "<sandbox account>", options: .caseInsensitive) }
            print("[driver] purchase sheet: prompt after the password says \(text.joined(separator: " | "))")
            reason = "sandbox sign-in failed: the prompt came back after the password"
        } else if !sandbox || !named || !field.exists {
            reason = "sandbox sign-in prompt not answered: sandbox \(sandbox ? "yes" : "no"), account shown " +
                "\(named ? "yes" : "no"), password field \(field.exists ? "yes" : "no")"
        } else {
            reason = nil
        }
        if let reason { return close(springboard, reason) }
        answered = true
        // Typed text can land in this test's result bundle, in an activity title. ios-suite deletes the
        // bundle after the run and then checks no copy of the password is left.
        field.tap()
        field.typeText(password)
        let signIn = springboard.buttons.matching(signInButton).firstMatch
        guard signIn.exists else {
            print("[driver] purchase sheet: no Sign In on the prompt, buttons \(springboard.buttons.allElementsBoundByIndex.map(\.label))")
            return close(springboard, "sandbox sign-in failed: no Sign In button")
        }
        print("[driver] purchase sheet: typed the sandbox password, tap \(signIn.label)")
        signIn.tap()
        // Until it's gone, the prompt would read as asking again.
        _ = field.waitForNonExistence(timeout: 15)
        return .answered
    }

    /// Whether any element's label contains text. iOS 26 draws the sign-in prompt as a sheet whose texts
    /// a snapshot of the springboard doesn't reach, though a query does.
    private func labelled(_ app: XCUIApplication, containing text: String) -> Bool {
        app.descendants(matching: .any).matching(NSPredicate(format: "label CONTAINS[c] %@", text)).firstMatch.exists
    }

    // The iOS 26 prompt's button is "Confirm"; older prompts say "Sign In", "OK" or "Continue".
    private let signInButton = NSPredicate(
        format: "label ==[c] 'sign in' OR label ==[c] 'ok' OR label ==[c] 'continue' OR label ==[c] 'confirm'")

    // "label IN[c] {close,cancel}" didn't match the iPad prompt's "Cancel"; spelled out, it does.
    private let closeOrCancel = NSPredicate(format: "label ==[c] 'close' OR label ==[c] 'cancel'")

    private func close(_ springboard: XCUIApplication, _ reason: String) -> SignIn {
        print("[driver] purchase sheet: note \(reason)")
        // The sign-in sheet's close button is "close", in lower case; the iPad's prompt has "Cancel".
        let close = springboard.buttons.matching(closeOrCancel).firstMatch
        if close.exists {
            close.tap()
        } else {
            print("[driver] purchase sheet: no Close on the sign-in prompt, buttons \(springboard.buttons.allElementsBoundByIndex.map(\.label))")
        }
        return .closed(reason)
    }

    /// script/ios-suite runs this when a purchase step fails. A sheet, prompt or alert left on screen
    /// keeps the app inactive, and Unity on iOS doesn't run while inactive, so the app's own timeout
    /// never fires. This clears them for up to 15s: OK on "all set", close on a sign-in prompt, Cancel
    /// on the purchase sheet (which cancels the purchase).
    func testClearPurchaseScreens() throws {
        continueAfterFailure = true
        let springboard = XCUIApplication(bundleIdentifier: "com.apple.springboard")
        let end = Date().addingTimeInterval(15)
        var cleared: [String] = []
        repeat {
            if dismissPurchaseComplete(waiting: 1) {
                cleared.append("all-set alert")
            } else if springboard.secureTextFields.firstMatch.exists ||
                        texts(springboard).contains(where: { $0.contains("Sign in to Apple Account") }) {
                if case .closed = close(springboard, "sandbox sign-in prompt left after a failed purchase step") {
                    cleared.append("sign-in prompt")
                }
            } else if texts(springboard).contains("Sandbox") {
                let cancel = springboard.buttons.matching(closeOrCancel).firstMatch
                guard cancel.exists else { break }
                cancel.tap()
                cleared.append("purchase sheet")
            } else if !cleared.isEmpty {
                break
            }
            Thread.sleep(forTimeInterval: 1)
        } while Date() < end
        print("[driver] purchase screens cleared: \(cleared.isEmpty ? "none" : cleared.joined(separator: ", "))")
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
        let password = env["CLEANROOM_SANDBOX_PASSWORD"] ?? ""
        var answered = false
        let seconds = TimeInterval(env["CLEANROOM_SHEET_SECONDS"] ?? "") ?? 120
        let springboard = XCUIApplication(bundleIdentifier: "com.apple.springboard")
        let app = XCUIApplication(bundleIdentifier: env["CLEANROOM_BUNDLE_ID"] ?? "io.teak.app.unity.dev")
        func labels() -> [String] { texts(springboard, app) }
        func redacted(_ shown: [String]) -> String {
            shown.map { $0.replacingOccurrences(of: account, with: "<sandbox account>", options: .caseInsensitive) }
                .joined(separator: " | ")
        }

        print("[driver] purchase sheet: waiting up to \(Int(seconds))s")
        let deadline = Date().addingTimeInterval(seconds)
        var shown: [String] = []
        var isSheet = false
        while Date() < deadline {
            // A device that isn't signed in to the sandbox account asks before showing any sheet.
            if case .closed(let reason) = answerSignInPrompt(springboard, account: account, password: password,
                                                             answered: &answered) { return XCTFail(reason) }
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
        // Either the "all set" alert or, when the sandbox account's sign-in has lapsed, a password prompt.
        let end = Date().addingTimeInterval(90)
        var dismissed = false
        repeat {
            if case .closed(let reason) = answerSignInPrompt(springboard, account: account, password: password,
                                                             answered: &answered) { return XCTFail(reason) }
            dismissed = dismissPurchaseComplete(waiting: 1)
        } while !dismissed && Date() < end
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

    /// One-time device setup, not part of a suite run: signs the device in to the sandbox Apple
    /// Account through Settings › Developer, so purchases get a sandbox sheet instead of a sign-in
    /// prompt. script/ios-suite --sandbox-sign-in runs it. Passes when the Developer page shows the
    /// account, including when it already did.
    func testSignInSandboxAccount() throws {
        let env = ProcessInfo.processInfo.environment
        let account = env["CLEANROOM_SANDBOX_ACCOUNT"] ?? ""
        let password = env["CLEANROOM_SANDBOX_PASSWORD"] ?? ""
        guard !account.isEmpty, !password.isEmpty else {
            XCTFail("sandbox sign-in needs the account and password from the runner")
            return
        }
        // Printed labels never carry the account or the password.
        func shown(_ labels: [String]) -> String {
            labels.map { $0.replacingOccurrences(of: account, with: "<account>")
                .replacingOccurrences(of: password, with: "<password>") }.joined(separator: " | ")
        }
        func attach(_ name: String) {
            let shot = XCTAttachment(screenshot: XCUIScreen.main.screenshot())
            shot.name = name
            shot.lifetime = .keepAlways
            add(shot)
        }
        let settings = XCUIApplication(bundleIdentifier: "com.apple.Preferences")
        let springboard = XCUIApplication(bundleIdentifier: "com.apple.springboard")
        // A store sign-in prompt left up by an earlier purchase isn't the sandbox one; close it first, so
        // nothing is typed into it.
        if springboard.secureTextFields.firstMatch.exists {
            _ = close(springboard, "closing a sign-in prompt left up before the sandbox sign-in")
        }
        settings.terminate()
        settings.activate()

        let developer = settings.staticTexts["Developer"]
        for _ in 0..<15 where !(developer.exists && developer.isHittable) {
            let list = settings.collectionViews.firstMatch.exists ? settings.collectionViews.firstMatch : settings.tables.firstMatch
            list.swipeUp()
        }
        guard developer.exists else {
            attach("sandbox-sign-in-no-developer")
            XCTFail("no Developer row in Settings: \(shown(texts(settings)))")
            return
        }
        developer.tap()

        let heading = settings.staticTexts.matching(NSPredicate(format: "label CONTAINS[c] 'sandbox'")).firstMatch
        for _ in 0..<15 where !(heading.exists && heading.isHittable) {
            settings.swipeUp()
        }
        guard heading.waitForExistence(timeout: 10) else {
            attach("sandbox-sign-in-no-section")
            XCTFail("no sandbox account section on the Developer page: \(shown(texts(settings)))")
            return
        }
        // Signed in, the section's row is a button labelled "Apple Account: <account>".
        let signedIn = settings.descendants(matching: .any).matching(NSPredicate(format: "label CONTAINS %@", account)).firstMatch
        if signedIn.exists {
            print("[driver] sandbox sign-in: already signed in")
            return
        }

        let signIn = settings.descendants(matching: .any)
            .matching(NSPredicate(format: "label ==[c] 'sign in' OR label ==[c] 'sign in to sandbox apple account'")).firstMatch
        guard signIn.exists else {
            attach("sandbox-sign-in-no-button")
            XCTFail("no Sign In on the Developer page: \(shown(texts(settings)))")
            return
        }
        signIn.tap()

        // The prompt can ask for the account and password together, or the account first.
        var typedAccount = false
        var typedPassword = false
        let submit = NSPredicate(format: "label ==[c] 'sign in' OR label ==[c] 'ok' OR label ==[c] 'continue' OR label ==[c] 'next'")
        let end = Date().addingTimeInterval(90)
        while Date() < end {
            if signedIn.exists && !settings.secureTextFields.firstMatch.exists
                && !springboard.secureTextFields.firstMatch.exists {
                attach("sandbox-sign-in-done")
                print("[driver] sandbox sign-in: signed in")
                return
            }
            let app = springboard.textFields.firstMatch.exists || springboard.secureTextFields.firstMatch.exists ? springboard : settings
            let field = app.textFields.firstMatch
            let secure = app.secureTextFields.firstMatch
            if !typedAccount && field.exists {
                attach("sandbox-sign-in-prompt")
                print("[driver] sandbox sign-in: prompt \(shown(texts(app)))")
                field.tap()
                field.typeText(account)
                typedAccount = true
                if !secure.exists, app.buttons.matching(submit).firstMatch.exists {
                    app.buttons.matching(submit).firstMatch.tap()
                }
                continue
            }
            if typedAccount && !typedPassword && secure.exists {
                secure.tap()
                secure.typeText(password)
                typedPassword = true
                let button = app.buttons.matching(submit).firstMatch
                if button.exists { button.tap() } else { secure.typeText("\n") }
                continue
            }
            if typedPassword && secure.exists && texts(app).contains(where: { $0.localizedCaseInsensitiveContains("incorrect") }) {
                attach("sandbox-sign-in-refused")
                XCTFail("sandbox sign-in refused: \(shown(texts(app)))")
                return
            }
            Thread.sleep(forTimeInterval: 1)
        }
        attach("sandbox-sign-in-timeout")
        XCTFail("sandbox sign-in didn't finish in 90s: \(shown(texts(settings, springboard)))")
    }
}
