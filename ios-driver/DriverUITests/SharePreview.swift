import XCTest

/// Puts CLEANROOM_SHARE_URL in each app's compose screen, screenshots what the app shows, and takes
/// the URL out again. script/share-preview runs one test per app. Every DM is the test account's chat
/// with itself. Only testInstagram sends, and unsends after; only testFacebookPost posts, to the
/// account alone.
final class SharePreview: XCTestCase {
    private struct Stuck: Error, CustomStringConvertible {
        let description: String
    }

    private var url = ""
    private var instagramUser = ""
    private var messengerName = ""
    private var settle: TimeInterval = 10

    /// The app under test and the screenshot's name, for the failure screenshot.
    private var current: (app: XCUIApplication, name: String)?
    /// Takes the URL back out of the app. Runs after a failure too, so no draft is left to send.
    private var cleanUp: (() throws -> Void)?

    override func setUpWithError() throws {
        continueAfterFailure = false
        let env = ProcessInfo.processInfo.environment
        url = env["CLEANROOM_SHARE_URL"] ?? ""
        instagramUser = env["CLEANROOM_SHARE_INSTAGRAM_USER"] ?? ""
        messengerName = env["CLEANROOM_SHARE_MESSENGER_NAME"] ?? ""
        settle = TimeInterval(env["CLEANROOM_SHARE_SETTLE"] ?? "") ?? 10
        log("config url=\(url) instagram_user=\(instagramUser) messenger_name=\(messengerName) settle=\(Int(settle))")
        guard URL(string: url)?.host != nil else { throw Stuck(description: "no CLEANROOM_SHARE_URL") }
        addUIInterruptionMonitor(withDescription: "permission prompts") { alert in
            let deny = alert.buttons.matching(NSPredicate(format: "label IN {'Don’t Allow', 'Not Now', 'Ask App Not to Track'}")).firstMatch
            guard deny.exists else { return false }
            deny.tap()
            return true
        }
    }

    override func tearDownWithError() throws {
        // Not hasSucceeded, which is false until the run stops.
        if (testRun?.totalFailureCount ?? 0) > 0, let current {
            attachScreenshot("\(current.name)-failed")
            log("\(current.name) failed on this screen:\n\(current.app.debugDescription)")
        }
        try cleanUp?()
    }

    // MARK: - Apps

    func testMessages() throws {
        let app = open("com.apple.MobileSMS", "imessage")
        if app.staticTexts["Shared with You"].waitForExistence(timeout: 3) {
            app.buttons["OK"].firstMatch.tap()  // the app's one-time introduction
        }
        try tap(app.buttons["composeButton"], "Compose button")
        cleanUp = { [unowned self] in
            // Cancel drops the new message without keeping a draft.
            try tap(app.buttons["Cancel"].firstMatch, "Cancel on the new message")
        }

        let field = app.textFields["messageBodyField"]
        try tap(field, "message field")
        app.typeText(url)
        // Typed text stays plain here, and pasted text gets the card, so cut and paste it.
        field.press(forDuration: 1.2)
        try tap(app.menuItems["Select All"], "Select All")
        try tap(app.menuItems["Cut"], "Cut")
        field.press(forDuration: 1.2)
        try tap(app.menuItems["Paste"], "Paste")

        // The card takes the URL's place as an attachment character.
        let card = poll(20) { (field.value as? String)?.contains("\u{FFFC}") == true }
        if !card { try expectURL(in: field) }
        // With no recipient, the message can't be sent.
        guard !app.buttons["sendButton"].isEnabled else {
            throw Stuck(description: "Send is enabled, so the new message has a recipient")
        }
        capture("imessage", card: card)
    }

    func testMessenger() throws {
        let app = open("com.facebook.Messenger", "messenger")
        dismissIfShown(app.buttons["Not Now"], within: 5)  // asks for a phone number
        dismissIfShown(app.buttons["navigation-titleview-back"], within: 1)
        try tap(app.buttons["tabbar-chats"], "Chats tab")
        try tap(app.buttons["navbar-compose-button"], "New message button")
        try wait(app.textViews["to-field"], "To field")
        app.typeText(messengerName)
        let contacts = app.buttons.matching(
            NSPredicate(format: "identifier BEGINSWITH 'contact-cell-' AND label == %@", messengerName))
        try wait(contacts.firstMatch, "contact named \(messengerName)")
        guard contacts.count == 1 else {
            throw Stuck(description: "\(contacts.count) contacts named \(messengerName), not opening any")
        }
        contacts.firstMatch.tap()
        let title = app.buttons["navigation-titleview-titlebutton"]
        try wait(title, "chat title")
        guard title.label == messengerName else { throw Stuck(description: "opened \(title.label)'s chat") }

        let field = app.textViews["composer-input-field"]
        // The card's last line is the link's domain. A link already in the chat shows it too, so the
        // card is one more of them than before the URL was typed.
        let domains = app.staticTexts.matching(NSPredicate(format: "label == %@", URL(string: url)!.host!))
        var before = 0
        // A tap in the middle of the empty field opens the attachment tray instead of the keyboard.
        try compose(app, in: field, tappingAt: CGVector(dx: 0.8, dy: 0.35)) { before = domains.count }
        let card = poll(20) { domains.count > before }
        capture("messenger", card: card)
    }

    /// Instagram draws no card until a link is sent, so this one sends it, to the account's own chat
    /// only, screenshots it there and unsends it.
    func testInstagram() throws {
        let app = open("com.burbn.instagram", "instagram")
        try requireOwnAccount(app)
        try tap(app.buttons["direct-inbox-tab"], "Direct messages tab")
        let search = app.searchFields["ig-text-field"]
        let newChat = app.buttons["direct-message-button"]
        try wait(newChat, "New chat button")
        // A tap on New chat while the inbox is still loading does nothing.
        for _ in 1...3 where !search.exists {
            newChat.coordinate(withNormalizedOffset: CGVector(dx: 0.5, dy: 0.5)).tap()
            _ = search.waitForExistence(timeout: 5)
        }
        try wait(search, "recipient search")
        app.typeText(instagramUser)
        // The label starts with the username, so a look-alike account doesn't match.
        let recipient = app.buttons.matching(NSPredicate(
            format: "identifier == 'direct_recipient_core_view' AND label BEGINSWITH %@",
            "\(instagramUser). Profile picture")).firstMatch
        try tap(recipient, "account \(instagramUser)")

        let field = app.textViews["direct-keyboard-text-view"]
        try compose(app, in: field)

        // The chat names who it's with: in its header, or above its first message.
        let chat = app.descendants(matching: .any).matching(NSPredicate(
            format: "identifier IN {'avatar-front-image-view', 'null-state-secondary-display-text'} "
                + "AND (label == %@ OR label BEGINSWITH %@)", instagramUser, "\(instagramUser) ")).firstMatch
        guard chat.waitForExistence(timeout: 10) else {
            throw Stuck(description: "the open chat isn't \(instagramUser)'s own, so nothing was sent")
        }
        // A sent link reads "You sent a link" when it has a card, and as itself when it doesn't.
        let sent = app.buttons.matching(
            NSPredicate(format: "label ENDSWITH 'You sent a link' OR label ENDSWITH %@", url))
        cleanUp = { [unowned self] in
            unsend(app, sent)
            try clear(field, in: app)
        }
        try tap(app.buttons["send button"], "Send")
        guard poll(20, { !((field.value as? String) ?? "").contains(url) && sent.count > 0 }) else {
            throw Stuck(description: "the link didn't show as sent")
        }
        let card = poll(20) { newest(sent)?.label.hasSuffix("You sent a link") == true }
        capture("instagram", card: card)
    }

    func testFacebook() throws {
        let app = open("com.facebook.Facebook", "facebook")
        let card = try composeFacebookPost(app)
        capture("facebook", card: card)
    }

    /// Posts the URL to Facebook where only the account can see it, and screenshots the post.
    /// Facebook fetches a link's page when it's first shared, so script/share-preview runs this before
    /// any preview of the same URL.
    func testFacebookPost() throws {
        let app = open("com.facebook.Facebook", "facebook-post")
        _ = try composeFacebookPost(app)
        try tap(app.buttons["Next"], "Next")
        try chooseOnlyMe(app)
        // Read back from the screen Post is on: anything but Only me, or a second place to share to,
        // and nothing is posted.
        guard app.buttons["Post audience, Only me"].exists, app.buttons["Also share to..."].exists else {
            throw Stuck(description: "the post isn't set to Only me alone, so it wasn't posted")
        }
        log("facebook-post: audience reads Only me, posting")
        cleanUp = nil  // there's no draft to discard once Post is tapped
        app.buttons["composer-post-button"].tap()

        // The feed shows the app's own copy of a post while it uploads, and can go on showing it
        // after. The profile shows what Facebook renders.
        let posting = app.staticTexts["Posting…"]
        _ = posting.waitForExistence(timeout: 5)
        _ = poll(30) { !posting.exists }
        let card = try showNewPost(app)
        capture("facebook-post", card: card)
    }

    // MARK: - Instagram

    /// Fails unless the logged-in account is the one named, the only one a message may go to.
    private func requireOwnAccount(_ app: XCUIApplication) throws {
        try tap(app.buttons["profile-tab"], "Profile tab")
        let title = app.buttons["user-switch-title-button"]
        try wait(title, "own profile")
        // The username sits under the profile's title. Anywhere else it could be someone else's.
        let name = app.staticTexts[instagramUser].firstMatch
        guard name.waitForExistence(timeout: 10), abs(name.frame.minX - title.frame.minX) < 5,
              name.frame.minY > title.frame.minY, name.frame.minY - title.frame.maxY < 30
        else {
            throw Stuck(description: "the logged-in account isn't \(instagramUser), so nothing was sent")
        }
    }

    private func newest(_ messages: XCUIElementQuery) -> XCUIElement? {
        messages.allElementsBoundByIndex.max { $0.frame.maxY < $1.frame.maxY }
    }

    /// Unsends the newest copy of the link. Failing to is logged, not thrown: only the account sees it.
    private func unsend(_ app: XCUIApplication, _ sent: XCUIElementQuery) {
        let count = sent.count
        guard let message = newest(sent) else { return }
        message.press(forDuration: 1.2)
        dismissIfShown(app.buttons["menu-item-Unsend"], within: 5)
        // Instagram sometimes asks to confirm, and sometimes says it's done.
        dismissIfShown(app.buttons["Unsend"].firstMatch, within: 3)
        dismissIfShown(app.buttons["OK"].firstMatch, within: 3)
        let gone = poll(10) { sent.count < count }
        log("instagram: \(gone ? "unsent" : "unsend failed, the link is still in the account's own chat")")
    }

    // MARK: - Facebook

    /// Scrolls the profile to the post just made. True when its link card shows.
    private func showNewPost(_ app: XCUIApplication) throws -> Bool {
        try tap(app.buttons["Profile"].firstMatch, "Profile tab")
        // An earlier run's post of the same URL has an older timestamp.
        let stamp = app.descendants(matching: .any).matching(NSPredicate(
            format: "identifier == 'cell-header-timestamp' AND label IN {'Just now, Only me', '1m, Only me', '2m, Only me'}"))
            .firstMatch
        let text = app.descendants(matching: .any)
            .matching(NSPredicate(format: "identifier == 'message-text' AND label == %@", url)).firstMatch
        let height = app.frame.height
        var placed = false
        for _ in 1...3 where !placed {
            for _ in 1...6 where !placed {
                Thread.sleep(forTimeInterval: 2)
                // Where the post's text is now, or a screen's scroll when it isn't loaded yet.
                let off = stamp.exists && text.exists ? text.frame.minY - height * 0.25 : height * 0.5
                if abs(off) < height * 0.1 {
                    placed = true
                } else {
                    scroll(app, by: max(-height * 0.5, min(off, height * 0.5)))
                }
            }
            // Not there yet: go back up and pull to refresh.
            if !placed {
                for _ in 1...8 { scroll(app, by: -height * 0.5) }
            }
        }
        guard placed else {
            throw Stuck(description: "the new post isn't on the profile; it may still have gone up")
        }
        let link = app.otherElements.matching(NSPredicate(format: "label ENDSWITH %@", URL(string: url)!.host!))
        return link.allElementsBoundByIndex.contains { abs($0.frame.minY - text.frame.maxY) < 40 }
    }

    /// Drags the screen's content up by distance points (down when negative), without a fling.
    private func scroll(_ app: XCUIApplication, by distance: CGFloat) {
        let origin = app.coordinate(withNormalizedOffset: .zero)
        let middle = CGVector(dx: app.frame.midX, dy: app.frame.midY + distance / 2)
        origin.withOffset(middle).press(
            forDuration: 0.05, thenDragTo: origin.withOffset(CGVector(dx: middle.dx, dy: middle.dy - distance)),
            withVelocity: .slow, thenHoldForDuration: 0.3)
    }

    // MARK: - Facebook composer

    /// Sets this post's audience to Only me without making it the account's default.
    private func chooseOnlyMe(_ app: XCUIApplication) throws {
        let audience = app.buttons.matching(NSPredicate(format: "label BEGINSWITH 'Post audience,'")).firstMatch
        try tap(audience, "Post audience")
        try tap(app.buttons["See all"].firstMatch, "See all audiences")
        try tap(app.otherElements["Only me"].firstMatch, "Only me")
        let keep = app.otherElements["Set as default audience."].firstMatch
        try wait(keep, "default audience checkbox")
        if !unchecked(keep) { keep.tap() }
        guard poll(5, { unchecked(keep) }) else {
            throw Stuck(description: "couldn't stop Only me becoming the default audience")
        }
        try tap(app.buttons["Done"].firstMatch, "Done on the audience")
    }

    private func unchecked(_ checkbox: XCUIElement) -> Bool {
        (checkbox.value as? String)?.contains("unchecked") == true
    }

    /// Opens a new post with the URL in it. True when the link's card shows.
    private func composeFacebookPost(_ app: XCUIApplication) throws -> Bool {
        dismissIfShown(app.buttons["Not now"].firstMatch, within: 5)  // offers to save the login
        declineTracking(app)
        // Facebook reopens on a draft that an earlier run couldn't discard.
        if app.textViews["composer-text-view"].waitForExistence(timeout: 2) { try discardPost(app) }
        try tap(app.buttons["inline-composer-create-post"], "What's on your mind?")
        cleanUp = { [unowned self] in try discardPost(app) }
        let field = app.textViews["composer-text-view"]
        try tap(field, "post text")
        app.typeText(url + " ")
        try expectURL(in: field)
        try tap(doneButton(app), "Done")
        return app.otherElements["link-share-preview"].waitForExistence(timeout: 20)
    }

    /// Leaves whichever composer screen is up and drops the post.
    private func discardPost(_ app: XCUIApplication) throws {
        dismissIfShown(app.buttons["back-button"], within: 1)  // from the audience list
        dismissIfShown(app.buttons["back-arrow-button"], within: 1)
        let cancel = app.buttons["composer-left-button"]
        if !cancel.waitForExistence(timeout: 1) {
            // The text screen has no Cancel. Empty it first, so nothing is left to post even without Done.
            let field = app.textViews["composer-text-view"]
            if field.exists { try clear(field, in: app) }
            dismissIfShown(doneButton(app), within: 1)
        }
        try tap(cancel, "Cancel on the post")
        dismissIfShown(app.buttons["Discard post"], within: 5)
        try wait(app.buttons["inline-composer-create-post"], "home feed after discarding the post")
    }

    /// Facebook can open on its pitch for iOS's tracking prompt, which follows Continue.
    private func declineTracking(_ app: XCUIApplication) {
        let heading = app.descendants(matching: .any)["You have a say in your experience"].firstMatch
        guard heading.waitForExistence(timeout: 3) else { return }
        app.buttons["Continue"].firstMatch.tap()
        let springboard = XCUIApplication(bundleIdentifier: "com.apple.springboard")
        dismissIfShown(springboard.buttons["Ask App Not to Track"], within: 5)
    }

    /// The text screen's right-hand button, only while it reads Done. Apps put Post in that slot, and
    /// a post made from here would go to the account's default audience.
    private func doneButton(_ app: XCUIApplication) -> XCUIElement {
        app.buttons.matching(NSPredicate(format: "identifier == 'composer-right-button' AND label == 'Done'"))
            .firstMatch
    }

    // MARK: - Helpers

    private func open(_ bundleId: String, _ name: String) -> XCUIApplication {
        let app = XCUIApplication(bundleIdentifier: bundleId)
        current = (app, name)
        app.terminate()  // start from the app's first screen
        app.activate()
        return app
    }

    /// Types the URL into a DM's empty text view, and leaves it empty again when the test ends.
    private func compose(
        _ app: XCUIApplication, in field: XCUIElement, tappingAt spot: CGVector = CGVector(dx: 0.5, dy: 0.5),
        beforeTyping: () -> Void = {}
    ) throws {
        try wait(field, "message field")
        field.coordinate(withNormalizedOffset: spot).tap()
        try clear(field, in: app)  // a draft left by hand or by a killed run
        beforeTyping()
        cleanUp = { [unowned self] in try clear(field, in: app) }
        app.typeText(url + " ")
        try expectURL(in: field)
    }

    private func clear(_ field: XCUIElement, in app: XCUIApplication) throws {
        // Facebook's empty text view gives its placeholder, which is also its label, as its value.
        func text() -> String {
            let value = field.value as? String ?? ""
            return value == field.label ? "" : value
        }
        guard !text().isEmpty else { return }
        field.press(forDuration: 1.2)
        try tap(app.menuItems["Select All"], "Select All")
        app.typeText(XCUIKeyboardKey.delete.rawValue)
        guard poll(5, { text().isEmpty }) else {
            throw Stuck(description: "text is still in the composer: clear it on the device")
        }
    }

    /// Autocorrect or a dropped key would preview some other link.
    private func expectURL(in field: XCUIElement) throws {
        let text = (field.value as? String ?? "").trimmingCharacters(in: .whitespacesAndNewlines)
        guard text == url else { throw Stuck(description: "the composer holds \"\(text)\", not the URL") }
    }

    /// A card's image can land after the card does, so wait before the screenshot.
    private func capture(_ name: String, card: Bool) {
        log("\(name): link card \(card ? "shown" : "not shown")")
        Thread.sleep(forTimeInterval: settle)
        attachScreenshot(name)
    }

    private func wait(_ element: XCUIElement, _ what: String) throws {
        guard element.waitForExistence(timeout: 20) else { throw Stuck(description: "no \(what)") }
    }

    private func tap(_ element: XCUIElement, _ what: String) throws {
        try wait(element, what)
        element.tap()
    }

    private func dismissIfShown(_ button: XCUIElement, within seconds: TimeInterval) {
        if button.waitForExistence(timeout: seconds) { button.tap() }
    }

    private func poll(_ seconds: TimeInterval, _ condition: () -> Bool) -> Bool {
        let end = Date().addingTimeInterval(seconds)
        repeat {
            if condition() { return true }
            Thread.sleep(forTimeInterval: 0.5)
        } while Date() < end
        return false
    }
}
