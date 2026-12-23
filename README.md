# Quickly Building #

`rake package:download package:import config:all build:android install:android`

Will find the best version of Unity it can, download the latest Teak SDK, configure a development build, then build the Android app and install it on any connected device.

## Verifying the UPM path ##

`script/verify-upm`

One command for the UPM half of the pre-release gate. It installs gems if needed, then runs `rake verify:upm` (`package:upm firebase:import config:all build:android:local`) and prints which `io.teak.unity.sdk` version UPM resolved. UPM only serves published versions, so promote an rc first and check that the printed version matches it.

## Unity Version ##

The `UNITY_HOME` environment variable sets which Unity editor will be used for building, e.g. `UNITY_HOME=/Applications/Unity/Hub/Editor/2020.3.47f1`

## Unity and adb ##

Before each Unity run, rake turns off the editor's two adb-kill preferences, so a build doesn't end another run's `adb logcat`. They're per user, not per project: your interactive editor stops killing adb too. Other projects (such as teak-unity) are only covered once a cleanroom rake task has run Unity on the machine, and until someone turns a preference back on in the editor.

## AWS Credentials ##

If AWS credentials are managed by `aws-vault` then use `aws-vault exec <user> -- <rake command>`

## package ##

Package is one of:

* download
* copy
* build
* upm
* import

### download ###

Resets the cleanroom and downloads the Teak SDK from the CDN (using the Teak Fastlane Plugin). You can control the version which is downloaded using the `FL_TEAK_SDK_VERSION` environment variable.

By default it will download the latest Teak SDK.

### copy ###

Resets the cleanroom and copies the Teak SDK from a local directory (using the Teak Fastlane Plugin). You can control the path from which the SDK is copied using the `FL_TEAK_SDK_SOURCE` environment variable.

By default it will look in `../teak-unity`

### build ###

Resets the cleanroom and builds the Teak SDK locally. Without further arguments it will re-build both the Android and iOS native SDKs before building the Unity SDK. You can specify building a specific SDK with the following:

* `package:build:ios` builds the native iOS SDK, copies the existing Android SDK, builds the Unity SDK
* `package:build:android` builds the native Android SDK, copies the existing iOS SDK, builds the Unity SDK
* `package:build:unity` copies the native Android and iOS SDKs, builds the Unity SDK

This assumes that the iOS, Android and Unity repositories are located in `../teak-ios`, `../teak-android`, and `../teak-unity` respectively. Set them up first:

* teak-ios needs Xcode and a `bundle install` in its checkout. On Xcode 27 or later the build raises the iOS deployment target to 15.0 through `XCODE_XCCONFIG_FILE`; if you've set that variable yourself, your file is used instead.
* teak-android needs a JDK, and the Android SDK from `ANDROID_HOME` or its `local.properties`.

The native SDKs are Debug builds. `package:build:ios` and `package:build:android` reuse the other platform's last Debug build, so run `package:build` once before using either.

The iOS build also copies its output into `../teak-ios-framework`, overwriting what's in that checkout.

### upm ###

Resets the cleanroom and configures the build to install the Teak SDK from Teak's UPM git repository.

### import ###

Imports the Teak SDK located in the current directory, and then imports the Prime31 plugin or the UnityIAP plugin and additionally the Facebook SDK plugin.

By default it will import the UnityIAP plugin and the bundled FirebaseMessaging.unitypackage. The Facebook SDK plugin is imported only with `USE_FACEBOOK=true`.

You can control what is used with the following environment variables:

* `USE_UNITY_IAP` with 'true' or 'false' defaults to 'true'
* `USE_PRIME31` with 'true' or 'false' defaults to 'false'
* `FACEBOOK_SDK_VERSION` with a specific Facebook SDK for Unity version, in full (`19.0.0`, not `19.0`), defaults to '19.0.0'
* `USE_FACEBOOK` with 'true' or 'false' to control if Facebook is in the build, defaults to false

### config ###

Configures the build, there are subcommands to this, but you should just be using `config:all`.

By default it will configure a 'dev' build, you can specify the build type using `BUILD_TYPE` with one of:

* `dev` Development build and Teak credentials for Teak SDK - Dev
* `prod` Production build and credentials for Teak SDK - Prod

## build ##

Performs the build.

* `build:ios` Builds and exports an iOS IPA. Note that if you want to run the build via Xcode, instead use `ios:build` and then open `Unity-iPhone/Unity-iPhone.xcworkspace`
* `build:android` Builds an Android APK
* `build:amazon` Build an Android APK designed for the Amazon store
* `build:webgl` Builds the WebGL package

For Android the following environment variables are available:

* `USE_IL2CPP_ON_ANDROID` with 'true' or 'false' defaults to 'true' (IL2CPP + arm64-v8a; set 'false' for a Mono/armeabi-v7a build)
* `TARGET_API` to set the targetSdkLevel for Android, defaults to 36
* `ANDROID_MINIFY=true` builds a release APK minified by R8. It stays debuggable, so the runners can read Teak's log

A dev Google Play build is `io.teak.sdk.unity.dev`, the dev app on Google Play; iOS and Amazon builds stay `io.teak.app.unity.dev`. Play finds in-app products by the app's package, so only the dev Google Play build can buy, and only on a device signed in to a license tester account. It's still a debuggable, debug-signed APK: Play lets a license tester buy in a sideloaded build.

`MANAGED_STRIPPING=high` (or `low`, `medium`) overrides the managed code stripping level for one Android or iOS build.

For iOS, `IOS_LIFECYCLE` picks the app lifecycle:

* `scene` (default) Unity's UIScene export as-is. The build fails if Unity stops emitting `UIApplicationSceneManifest`. Use on iOS 27.
* `legacy` removes `UIApplicationSceneManifest` for an app-delegate build. Use as the iOS 26 and earlier control, on Unity 6.3 only. Built with Xcode 27, it traps at launch on iOS 27. On Unity 6.7 and 7 it builds but never gets past startup on iOS 26 or 27.

`IOS_SDK` is `device` (default) or `simulator`; use `simulator` to export a project that builds for the iOS Simulator. The simulator export is arm64-only and turns the Firebase iOS plugins off (their static libs have no arm64 simulator slice); a device export turns them back on.

`IOS_IAP=5` builds on Unity IAP 5 instead of 4 and reports each StoreKit 2 purchase to Teak. It needs Teak 4.3.18 or newer.

After the Unity export, `ios:build` appends a `post_install` to `Unity-iPhone/Podfile` that raises pods targeting below iOS 15.0 to 15.0 (Xcode 27 rejects anything lower). Pods already at 15.0 or higher are left alone.

The installed app is named `<Lifecycle> <BuildType>` (e.g. `Scene Dev`) so you can tell which build you're running.

### Every iOS variant in one go ###

`script/ios-builds --sdk 4.3.18.beta1` builds a device archive for each variant. By default that's `scene` on every editor installed under `/Applications/Unity/Hub/Editor` (`--editors-dir` points elsewhere), plus `legacy` on the editor `ProjectSettings/ProjectVersion.txt` pins, if it's installed. Legacy only starts on 6.3. It prints the variants before it starts, and `--help` lists them. `--variants 6000.7.0f1:scene,...` picks others. Leave out `--sdk` for the latest Teak SDK.

* It runs `package:download package:import config:all` once per editor, then `ios:build ios:device_app` per variant, so the device has to be in the team's profiles (see `test:ios` below).
* Commit first. It won't start with tracked changes, `package:download` wipes untracked files, and it puts back the project files each editor rewrites.
* Each variant lands in `build/ios-builds/<time>/<unity>-<lifecycle>/` with its `.xcarchive` and a `build-info.json`: cleanroom SHA, Unity, Teak SDK, Xcode, lifecycle, and whether the scene manifest is in `Info.plist`. `rake clean` leaves `build/ios-builds/` alone.
* It stops at the first variant that fails and prints the end of its log. At the end it prints a `script/ios-suite` line for each app.

### An APK per Unity editor ###

`script/android-builds --sdk 4.3.18.beta1` builds an APK with every editor installed under `/Applications/Unity/Hub/Editor` (`--editors-dir` points elsewhere). `--editors 6000.3.28f1,...` builds with only those editors, in place of every installed one. Leave out `--sdk` for the latest Teak SDK.

To check a newer build installs over an older one, build the older APK with `--sdk 4.3.17 --editors <one>`, install it, then `adb install -r` a newer APK over it. That keeps the app's data, as a Play update would.

* Per editor it runs `package:download package:import config:all build:android:local`, so it needs no AWS credentials.
* The build settings in its environment (`BUILD_TYPE`, `USE_IL2CPP_ON_ANDROID`, `MANAGED_STRIPPING`, ...) reach every build.
* Commit first, as for `ios-builds`.
* Every APK is signed with `signing/debug.keystore`, which is committed, so an APK from any checkout installs over another. Its password comes from `CLEANROOM_KEYSTORE_PASSWORD`, or `op` when that's unset: the "Cleanroom Debug Keystore" item in the Teakie Claude vault (the agents' vault). Without access to it, get the password from someone who has it and set `CLEANROOM_KEYSTORE_PASSWORD`.
* Each APK lands in `build/android-builds/<time>/<unity>/` with a `build-info.json`: cleanroom SHA, Unity, Teak SDK, build type, the package read from the APK, and the signing certificate's SHA-256. `rake clean` leaves `build/android-builds/` alone.
* It stops at the first editor that fails and prints the end of its log. At the end it prints a `script/android-suite` line for each APK, and a warning if they're signed with different keys.

## install ##

Installs the build.

* `install:ios` uses `ideviceinstaller` to install the exported IPA
* `install:android` installs the build with the installer ref set to Google Play (`com.android.vending`)
* `install:google_play` same as `install:android`
* `install:amazon` installs the build with the installer ref set to the Amazon store (`com.amazon.venezia`)
* `install:webgl` runs an http server on local port `8000` hosting the WebGL build

## Running the suite unattended on iOS ##

`rake test:ios` installs the last iOS build fresh, runs the whole TestDriver suite with nobody touching the device, and prints every test's result. A small XCUITest driver (`ios-driver/`) answers the system UI the suite can't: the notification permission prompt, "Open in…?" alerts, notification banners and Notification Center, and returning from Settings.

Only an iPhone run can pass: it takes the iPhone set up below, signed in to the sandbox account, with both sandbox variables set ([Sandbox purchases](#sandbox-purchases)). On a simulator the link and purchase tests are skipped, and on an iPad the purchase tests are Not run, so those runs fail; they still check the rest of the suite.

* Device: `IOS_DEVICE=<udid> rake ios:build ios:device_app test:ios`.
  * There's no default device. Use the hardware UDID from `xcrun xctrace list devices`, not the CoreDevice identifier from `devicectl list devices`; xcodebuild only takes the UDID.
  * One-time setup on the device: Developer Mode on, Settings › Developer › Enable UI Automation on, Auto-Lock set to Never. The first driver run raises a UI Automation prompt on the device that someone has to accept; until then the driver times out "enabling automation mode".
  * The device has to be in the team's development profiles. `ALLOW_PROVISIONING_UPDATES=1` lets Xcode register it and create profiles on the shared Apple team; that's off by default.
  * `ios:device_app` signs with Xcode-managed profiles. `ios:fastlane` signs with match's profiles, which only carry devices match knows about; use it for builds that go out, not for this.
  * For the purchase tests, the device also needs the sandbox account: see [Sandbox purchases](#sandbox-purchases).
* Simulator: `IOS_SDK=simulator rake ios:build ios:simulator_app test:ios`, with one simulator booted (or `IOS_SIMULATOR=<udid>`). The link and purchase tests are skipped there, so the run fails; use it for the rest of the suite.

### Sandbox purchases ###

On a device the suite makes two sandbox purchases. "SK1 Purchase Posts" buys through `SKPaymentQueue` directly, and Teak's own observer has to send it to `/me/purchase` and get a reply. "SK2 Purchase Reported" buys through Unity IAP 5 and hands the transaction to `ReportStoreKit2Transaction`; it's only in `IOS_IAP=5` builds.

Setup, once per device and per shell:

1. Set `CLEANROOM_SANDBOX_ACCOUNT` and `CLEANROOM_SANDBOX_PASSWORD` from the "Teakie/TeakDevices Sandbox Apple Account" vault item (`employee-handbook/src/Engineering/Observability.md`), in the environment, never on the command line. Without the account the purchase tests are skipped.
2. Sign the device in to that account: `script/ios-suite --sandbox-sign-in --device <udid>`, with both variables set. It goes through Settings › Developer › Sandbox Apple Account and stops; the suite never does this itself. If Apple asks for a two-factor code, the command times out; someone enters the code on the device, and running the command again then prints "already signed in".

For each purchase the runner runs the driver's `SandboxSheet/testConfirmPurchaseSheet`. It taps Purchase only on a sheet that shows "Sandbox", "You will not be charged" and the sandbox account, which is the sheet seen on an iPhone 14 Pro Max on iOS 18.7. On a sheet without all three, as on another iOS version that words it differently, it taps nothing and the test fails with the reason. The driver checks for the account on the sheet and never logs it.

The store asks for the sandbox account's password from time to time. The driver types it into a prompt that shows "[Environment: Sandbox]" and the account, once per purchase. Without the password, or on any other prompt, it closes the prompt and the test fails, with the reason in the results. A device that isn't signed in gets a plain "Sign in to Apple Account" prompt instead of the sheet, so its purchase tests fail; sign it in first (step 2 above).

A store alert whose only button is OK and that says "[Environment: Sandbox]" keeps the app inactive until it's dismissed, and the suite stalls until the run's time cap (2400s by default, `script/ios-suite --timeout`). The driver taps OK on one, unless it has a text field (a sign-in prompt). On an iPhone 14 Pro Max on iOS 18.7, that has been run against the "You're all set" alert left up after a purchase. A store error alert, "There's no information available for In-App Purchases", was seen once on iOS 26.3.1, reported with the same label and only OK; the driver hasn't been run against one.

On an iPad the runner doesn't offer purchases at all, and the purchase tests are Not run, with the note "not run: iPad purchase (Touch ID)". It checks the device type with `devicectl`. On the iPad mini (A17 Pro) on iPadOS 27.2.1 the sheet asks for Touch ID, which the driver can't give, and the runner treats every iPad the same. Not run still fails the run, as any test that didn't pass does.

The password has to leave no copy behind. xcodebuild stores the environment it was started with: a test run's in its result bundle, a build's in DerivedData's `XCBuildData`. So `rake` takes both variables out of its own environment as the Rakefile loads, and passes them only to `script/ios-suite`, which takes them out of its own before it starts anything and hands the password only to the purchase and sign-in steps. Typed text can also end up in those steps' result bundle and log, and in the driver's DerivedData.

After a run with a password the runner copies the purchase screenshots to `<test>-screenshots/` in the run's directory, then deletes those result bundles and logs and the driver's `Logs` and `XCBuildData`. Then it looks for the password, and for its first 12 characters, in every file changed during the run under the run's directory, `build/DriverDerivedData`, `build/DerivedData`, `~/Library/Logs`, `~/Library/Developer/Xcode` and the user temp and cache directories, reading inside zstd and gzip data. It reads files of any size, in chunks. If it finds either, it names the files and the run exits 2; `results.json` lists them as `password_files`. A run that stops early, and a `--sandbox-sign-in` run, are cleaned up and checked the same way.

### How a run works ###

A test that needs a link opened from outside the app logs `[Test Driver] external open <url>`; the runner opens it (`simctl openurl` on a simulator, `devicectl --payload-url` on a device) and the driver taps "Open in…?".

The runner reads the suite's results from `Documents/test-driver.log` in the app's container (`devicectl device copy from` on a device, the container directory on a simulator), which the app writes alongside its console. That way it still reads them after a test has the app killed and relaunched from outside.

A test that needs the runner to do something logs `[Test Driver] runner <action>` after saving its place, with the app's time on the line.

* `kill-relaunch`: the runner kills the app (SIGKILL) and launches it again; the app logs `[Test Driver] resumed <test>` and carries on in that test, without running the ones before it again. A delay after the action (`kill-relaunch 4`) counts from the app's time on the line, not from when the runner reads it; a kill that can't land within a second of it fails the test. An app that dies by itself before the kill isn't relaunched: the run stops there, as when the app dies at any other point.
* `kill`: the runner only kills the app, and the driver's tap on a notification the test scheduled launches it. If nothing has launched it within 120s, the runner launches it.

If the relaunched app can't resume (it logs `can't resume`) or starts the suite over with a new test list, the run stops and the test it was in is marked Failed, so the results from before the kill aren't lost.

The runner passes the actions it can do at launch (`TEAK_CLEANROOM_RUNNER`), and a test whose action isn't among them reports Skipped. When the app is run by hand there are none, so every test that needs the runner is Skipped. A Skipped test fails the run.

On a device the runner also serves `safari-links/suite.html` from this Mac (port 8405, `--port` and `--host` as in `script/safari-links`), and the link tests ask for `tap-link`: the runner stops the driver, kills the app first for a cold tap, opens the page in Safari, runs the driver's `testTapLink`, and starts the driver again. Both links on the page carry the reward of the "Rewarded Test Link" on Teak SDK - Dev, so the run's first claim is granted and the rest are already claimed.

Each of the driver's one-off tests (a link tap, a purchase step, the network cut) gets 600s. One that runs past that, as when the device stops answering, is stopped and counts as failed, so the run can't hang. On a device, each devicectl call the runner waits on gets 30s (20s for copying the run log). A kill keeps trying for about a minute, and one that still hasn't taken, or a link that didn't open, fails the test it was for, with the reason.

Upgrade mode starts the run on an older build and installs the new one over it, keeping the app's data, as an App Store update would. Build the older one first and copy its `.app` somewhere the next build won't overwrite, e.g. with `FL_TEAK_SDK_VERSION=4.3.17`. Build that one without `IOS_IAP=5`: 4.3.17 predates Unity IAP 5 support, which needs 4.3.18. Then build the new one and run `UPGRADE_FROM=<older .app> rake test:ios` (`script/ios-suite --upgrade-from`). The older build runs the suite up to "Upgrade Keeps Teak State", which asks for `upgrade`. The runner installs the new build over it, and the test checks that Teak's version changed, its device id didn't, and the push token reached the server again. The rest of the suite then runs on the new build. In an ordinary run that test isn't in the list.

Each run is a new player: the runner passes a run id (`TEAK_CLEANROOM_RUN_ID`), and the app adds it to its player id, so every reward in the run can be claimed.

If the app dies before the suite finishes, the run stops, the test it died in is marked Crashed, and the crash report path and faulting frames are printed. The rest are marked Not run. If no report can be found, it prints the signal the app died from instead (from the device console, or the simulator's log). With neither, the test is marked App exited. `CRASH_AT="<test name>"` makes a debug build crash just before that test, to check this works.

On a device, the runner only sees what the app asks for by copying its run log. Copies fail until the app has written the log, so the count starts at the first copy that works, and starts over when an upgrade installs the new build. After that, 5 failed copies in a row stop the run (`outcome` `device_unresponsive`) with a message that the device file service isn't answering. The test it was in is marked No device, the rest are marked Not run, and the run fails. Every copy that fails or takes over 5s is logged with how long it took.

A run also fails when the test names it read don't match the count the app logged (`outcome` `bad_test_list`): other output split or swallowed a line, and a test missing from the list can't fail. Run it again.

Logs, the driver's result bundle and `results.json` go to `build/ios-suite/<time>/`. `script/ios-suite --help` has the options.

## Tapping universal links in Safari ##

`script/safari-links --app <built .app> --device <udid>` (UDID as in `xcrun xctrace list devices`; build with `IOS_DEVICE=<udid> rake ios:build ios:device_app`, as for `test:ios`).

Installs the app fresh, then for each link on `safari-links/index.html` runs a cold tap (app killed) and a warm one (app running, Safari opened over it): Safari opens the page, the XCUITest driver taps the link, and the run reads the app's log (`idevicesyslog`). Each tap has to show all four, or the run says which is missing:

* a `[Test Driver] link delivery path=… type=NSUserActivityTypeBrowsingWeb url=<link>` line, which names the UIKit callback iOS used (`scene:willConnectToSession:options:` cold, `scene:continueUserActivity:` warm; a custom-scheme open shows `type=url-context`)
* `launch_link` = the link on Teak's users.json request
* `OnPostLaunchSummary` with that `LaunchLink`, and a `DeepLink` ending in the link's `data-deeplink`, if it has one
* `deep_link.request.send` for the link, which only the universal-link resolve sends

The native SDK needs teak-ios #251 for Teak to take a universal link in a Unity 6 scene build. To test an unreleased native SDK, compile `Teak.xcframework` in a teak-ios checkout (`./compile_xc_framework`) and, after `rake ios:build`, replace `Unity-iPhone/Frameworks/Teak/Plugins/iOS/Teak.xcframework` with it before archiving.

The page is served from this Mac (`ruby -run -e httpd`, which needs the `webrick` gem; port `--port`, default 8404) and has to stay on a different host than the links: iOS doesn't open a universal link tapped from a page on its own domain. The device must reach `http://<this Mac's LAN address>:8404/` (the run prints it; `--host` overrides). To tap by hand, run `ruby -run -e httpd safari-links -p 8404` and open that URL in Safari on the device.

To add a link, add an `<a>` with unique text to `safari-links/index.html`. Add `data-deeplink="<path>"` if the dashboard link has a DeepLink to check. The suite stays off for these runs: the script leaves `Documents/safari-link-mode` in the app's container, and `TestDriver` skips starting the suite while it's there. Logs and `results.json` go to `build/safari-links/<time>/`.

## Running the suite unattended on Android ##

`rake test:android` uninstalls the app (and its data) from the device, installs the last Android build, runs the whole TestDriver suite with nobody touching the device, and prints every test's result. It follows logcat and does what a player would: answers the notification permission prompt, taps each notification the app posts, and comes back from Settings.

* To build and run in one go: `rake package:download package:import config:all build:android:local test:android`, with one device attached or `ANDROID_SERIAL=<serial>`. That downloads the latest released SDK. Two tests need a newer one than 4.3.17: "Re-displayed Animated Notification Opens Game" (see below) fails on 4.3.17, and "Offline Opt-Out Retry" needs 4.3.18.beta1 or newer.
* Use a development build (the default `BUILD_TYPE`); the runner reads Teak's log lines from logcat, which a development build writes.
* It only taps notifications this app posts.
* Use a device without a lock screen PIN. The runner wakes the screen and dismisses the lock screen, but can't enter a PIN.
* In "Re-displayed Animated Notification Opens Game" the runner turns the screen off once the notification displays and waits up to 60s for Teak to re-post it (`notification.animation.redisplay`). Then it wakes the device and taps the notification. If nothing is re-posted in 60s, it taps anyway and the test fails.
  * An animating notification keeps `uiautomator` from ever dumping the shade, so the runner finds the re-posted notification's row there in SystemUI's own dump (`dumpsys activity service com.android.systemui/.SystemUIService NotificationStackScrollLayout`). That format has only been seen on Android 17 (Pixel 6a).
  * If logcat has `Removed too large RemoteViews` for that notification, the runner doesn't tap it and the test fails. [The animated test creative](#the-animated-test-creative) has the size limits.
  * The test needs a Teak SDK with the animated re-display change. 4.3.17 doesn't have it; teak-unity 4.3.18.beta1 pins Android 4.3.18.beta1, which does. Get one with `FL_TEAK_SDK_VERSION=4.3.18.beta1 rake package:download …`.
  * It needs the `test_animated_small` push on Teak SDK - Dev to arrive animated, which takes that app's `android_11_suppress_animated_notifications` feature turned off. With it on, the push isn't animated and there's nothing to re-display.
  * Below Android 12 (API 31), the test's own cutoff, it skips itself and reports Passed without testing anything.
* "Notification Reward (warm)" and "(cold)" schedule `test_incentivized_templated`, a rewarded push. Warm sends the app to the home screen; cold has the runner kill it, so the runner's tap on the notification launches it. Each checks that the claimed reward and the launch's attribution name the same reward.
* Rows 1, 3, 5 and 6 of [the device-run checks](#backgrounding-and-retry-checks-on-a-device) run as suite tests too, once each. The table there lists row 1 as iOS; on Android it runs here, in the suite.
  * "Property Set Before Backgrounding" (row 1) and "Property Set On Pause" (row 3) work as on iOS: the runner kills the app 4s after the request, relaunches it, and the test reads the profile.
  * "Offline Retry Ladder" (row 5) works as on iOS: the runner cuts the network, and the app asks for it back with `runner online` when Teak schedules the third retry, so the last try lands.
  * "Offline Opt-Out Retry" (row 6) opts out of push with the network cut, waits for Teak's one retry and `request.retry.exhausted`, then asks for the network back and opts push back in.
* "Play Purchase Reported" buys `io.teak.app.sku.dollar` through Google Play, so the device needs a license tester account (see [A Play test purchase](#a-play-test-purchase)). Only a dev Google Play build lists it.
* If Play Protect asks "Send app for a security check?" during the install, the runner is written to tap Don't send, but that's untested: it hasn't happened in a run. If the prompt stays up, the stuck install stops the run after 120s with "didn't finish in 120s", and `results.json`'s `outcome` is `adb_hung`.

### How an Android run works ###

The runner passes the actions it can do, `kill-relaunch`, `kill`, `purchase-sheet`, `offline` and `tap-link`, and a run id as intent extras on every launch it makes (`--es teak_cleanroom_runner kill-relaunch,kill,purchase-sheet,offline,tap-link --es teak_cleanroom_run_id <id>`). On Android the app reads these intent extras, not the `TEAK_CLEANROOM_RUNNER` and `TEAK_CLEANROOM_RUN_ID` environment variables iOS uses. The app logs what it read as `[Test Driver] capabilities [...]`, and the runner says so if that isn't what it passed. As on iOS, each run is a new player, and a test whose action the runner didn't pass reports Skipped.

The runner acts on `[Test Driver] runner kill-relaunch [delay]` and `runner kill` as `script/ios-suite` does (see [How a run works](#how-a-run-works)). It kills the app with SIGKILL (`run-as <package> kill -9`), which needs a debuggable build; a development build is one. It doesn't use `am force-stop`, which leaves the package stopped, so no push reaches it until someone launches it. A kill that hasn't taken within 10s fails the test. After a kill, the runner follows the first new process to log a `[Test Driver]` line, and expects `[Test Driver] resumed <test>` from it. After `kill-relaunch`, if no new process logs within 120s of the runner's launch, the run stops as `relaunch_failed`. After a bare `kill`, the runner watches the system's notification list (`dumpsys notification`) and taps the app's new notification as soon as it's posted: logcat only gets Teak's `notification.display` for it once the app is up. If nothing has launched the app within 120s, the runner launches it, fails the test, and the same 120s limit then applies.

On `runner tap-link <cold|warm> <label>` the runner opens `safari-links/suite.html` in Chrome and taps the link with that text, as `script/ios-suite` does in Safari. It serves the page from this Mac on port 8406 (`--port`; `script/ios-suite` uses 8405), bound to localhost, and maps the device's port to it with `adb reverse`, so the device reaches it over USB. Serving the page needs the `webrick` gem. Chrome keeps the page out of `uiautomator`'s dump, so the page writes where it drew each link into its title. The runner reads the title from Chrome's DevTools socket (`adb forward` to `chrome_devtools_remote`) and taps below Chrome's toolbar.

A cold tap kills the app first, and the link launches it. A warm tap is made over the running app. A tap fails its test when:

* this run's page server doesn't come up on this Mac (another server on the port, or no `webrick`): the run stops as `link_page_failed`.
* the link isn't found in Chrome within about 15s: the note is "is Chrome set up on the device?". Chrome has to be past its first-run screens, which the runner can't get through. It also taps below Chrome's toolbar, so it expects the address bar at the top (Chrome's default), not the bottom.
* cold, no new process logs within 30s: the runner launches the app.
* warm, the app isn't in front within 30s: the runner brings it back.

Chrome hands the shortlink to the app only when Android lets the app handle the link's domain. Without that, Chrome loads the shortlink itself, and Teak's link server sends it on to the custom scheme: the app still opens, but with an empty `LaunchLink`, and the shortlink tests fail on that. Local builds are signed with `signing/debug.keystore`, which the domain's `assetlinks.json` lists for `io.teak.sdk.unity.dev`, so Android verifies the domain on install. Android verifies after the install returns, so the runner waits up to 15s for it, then logs each domain's state from `pm get-app-links <package>`. A domain still unverified then is logged as `none (still pending after 15s)`, and may yet verify before the first link test. Any other state but `verified` means the shortlink tests fail as above.

`pm get-app-links` needs Android 12 (API 31) or newer. On an older device the runner logs "no link domains read from pm get-app-links". That's from the code; no device below Android 12 has run it.

Older dev builds and Amazon dev builds are `io.teak.app.unity.dev`, the same Teak app, so they handle the same custom scheme. With both installed, a custom-scheme link asks which app to open, so before installing, the runner uninstalls `io.teak.app.unity.dev` unless that's the package it's running.

On `runner offline <seconds>` the runner turns off whichever of Wi-Fi and mobile data are on (`svc wifi disable`, `svc data disable`), and turns them back on when the app logs `runner online`. If the app never asks, they come back after those seconds and the test fails. They also come back when the runner exits. If the runner itself is killed mid-window, check Wi-Fi and mobile data are back on.

Upgrade mode works as it does on iOS (see [How a run works](#how-a-run-works)). Build both APKs with `script/android-builds`, so both carry the upgrade test and are signed with `signing/debug.keystore`: the older one with `--sdk 4.3.17 --editors <one>`, the newer one with `--sdk 4.3.18.beta1` and the same editor. The newer APK's SDK has to be newer than the older one's; on the same version the upgrade test fails. Then run `script/android-suite --apk <newer> --package io.teak.sdk.unity.dev --upgrade-from <older>` (the package is in each APK's `build-info.json`), or `UPGRADE_FROM=<older APK> rake test:android`. The run starts on the older APK, and the runner passes `upgrade` to the app along with `kill-relaunch`, `kill`, `purchase-sheet`, `offline` and `tap-link`. When "Upgrade Keeps Teak State" asks for `upgrade`, the runner kills the app, installs `--apk` over it (`pm install -r`, which keeps the app's data), and launches it. That counts as a kill: the new build's process has 120s from the launch to log. If the install fails, the test fails with the installer's output, on the old build.

If the app's process ends, or comes back as a new one, any other way before the suite finishes, the run stops and the test it was in is marked Crashed (with the crash's logcat lines) or App exited. The rest are marked Not run. A relaunched app that can't resume, or starts the suite over, stops the run as `restarted`. Either way, and after `relaunch_failed`, the test the run was in is marked Failed. An adb call that hangs for 120s also stops the run. As on iOS, a finished run whose test list doesn't match the app's count fails as `bad_test_list`.

`rake test:android` fails whenever the run doesn't pass, whether a test failed or the run didn't finish. The printed table (or, when the run stopped before the suite started, its message) and `results.json`'s `outcome` say which. Logcat and `results.json` go to `build/android-suite/<time>/`. `script/android-suite --help` has the options; the comment at the top of the script lists its exit statuses.

### A Play test purchase ###

"Play Purchase Reported" starts a purchase of `io.teak.app.sku.dollar` through Unity IAP 5 and asks for `purchase-sheet`. Teak's own billing client sees the purchase and sends it to `/me/purchase`. The test passes on the reply to that send, which has to carry `purchase_token`, `product_id`, `price_amount_micros` and `price_currency_code`. Carrot's purchase handler (`MeController#purchase`) records an Android purchase only with all four, and replies 200 either way, so the test fails naming a missing one.

It needs the Google Play build (`io.teak.sdk.unity.dev`) and a license tester signed in on the device (teak.devices@gmail.com on the Pixel). Play charges a tester nothing.

For `purchase-sheet` the runner reads Play's screens with `uiautomator` (`script/lib/play_sheet.rb`) for up to 90s:

* It taps Buy only on a sheet that shows "This is a test order, you will not be charged." with "Test card, always approves" picked, and saves that sheet as `purchase-sheet.png` in the run's directory.
* The sheet can open on another test card, such as "Slow test card, approves after a few minutes". Then the runner picks "Test card, always approves" first.
* If Play offers Google Play Points after paying, the runner taps "Not now".
* On anything else (no test-order notice, a card that isn't a test card, "already owned", no sheet within 90s) it taps nothing, backs out, and fails the test with what it saw.

### The animated test creative ###

`test_animated_small` is an Android creative and a local schedule on Teak SDK - Dev, with the two videos in `test-creatives/test_animated_small/` as its banner and large media.

They're small so Android keeps the notification's views. Carrot samples a video at 15 frames a second, and each view holds one bitmap per frame at 4 bytes a pixel. By AOSP's defaults from Android 11 on, which a device can override, Android removes a view over 5,000,000 bytes and warns over 2,000,000; a Pixel 6a on Android 17 reports the same. These come to 829,440 (banner) and 1,638,400 (large). To remake them:

```sh
cd test-creatives/test_animated_small
ffmpeg -y -f lavfi -i color=c=red:s=360x72:r=15 -f lavfi -i color=c=white:s=45x72:r=15 \
  -filter_complex '[0]hue=h=n*45[bg];[bg][1]overlay=x=n*45:y=0' -frames:v 8 -c:v libx264 -pix_fmt yuv420p banner.mp4
ffmpeg -y -f lavfi -i color=c=red:s=320x160:r=15 -f lavfi -i color=c=white:s=40x160:r=15 \
  -filter_complex '[0]hue=h=n*45[bg];[bg][1]overlay=x=n*40:y=0' -frames:v 8 -c:v libx264 -pix_fmt yuv420p large.mp4
```

A run doesn't read these files. After remaking one, upload it as the banner or large media of `test_animated_small`, under Notifications on Teak SDK - Dev (app `613659812345256`).

## Share previews in social apps ##

`script/share-preview <url> --device <udid>` screenshots how a URL looks in an Instagram DM, a Messenger chat, the Facebook post composer and Messages. Messenger, Facebook and Messages are shot with nothing sent, with the link's preview card where the app draws one there. Instagram is shot on a sent message: the link goes to the account's own chat, and the test then unsends it. It posts nothing without `--post`.

* It needs an iPhone set up for UI tests (as for [`test:ios`](#running-the-suite-unattended-on-ios)), with Instagram, Messenger and Facebook signed in to a test account. The app UIs were read on an iPhone 14 Pro Max on iOS 18.7 on 2026-12-16 (Instagram 459.0.0, Messenger 590.0.0, Facebook 590.1.0), and they change often.
* Each app is driven by a UI test in `ios-driver/DriverUITests/SharePreview.swift`.
* The Instagram and Messenger chats are the account's chat with itself: `--instagram-user` (default `teakieclaude`) and `--messenger-name` (default `Teakie Claude`).
* Instagram draws the card only on a sent message, so `instagram.png` is the sent link. The test sends only if the logged-in account is `--instagram-user` and the open chat is with it.
* The new message in Messages has no recipient, so it can't be sent.
* `--post` first posts the URL to Facebook as Only me, then takes the four previews. It taps Post only when the post screen's rows read exactly "Post audience, Only me" and "Also share to...", and Only me doesn't become the account's default.
* The post runs before the previews, so none of them has handled the URL first. To see what a link's first share looks like, pass a URL nobody has shared or previewed.
* If the post fails, times out or passes without a screenshot, the previews don't run and the run exits 1. The link may already have been fetched, so a re-run needs a new URL.
* The URL has to be one http(s) URL with no spaces.
* `instagram.png`, `messenger.png`, `facebook.png`, `imessage.png` (and `facebook-post.png`, the post on the account's profile, with `--post`), each test's log and result bundle go to `build/share-preview/<time>/`. The output says whether each app showed a card. A failed app leaves `<app>-failed.png`, its screen is dumped in its log, and the run exits 1.
* Each test takes the URL back out of the app's compose field, after a failure too. If one says the text is still in the composer, clear it on the device.
* Two things can stay behind. Each `--post` run leaves one Only-me post on the signed-in Facebook account (Teakie's, on that iPhone); nothing deletes it. And if Instagram's unsend fails, the run still passes and says so: unsend the link by hand in the account's own chat.
* Don't leave the screenshots only on the machine that ran it. Attach them to the Linear issue, or upload them with `script/pr_screenshot_attach.sh <image>...` from the main teak-hq checkout. Anyone with an uploaded image's URL can see it, so upload only previews of dev links.

### In a desktop browser ###

`script/share-preview <url> --desktop [--post]` does the same on the sites themselves, in a headless browser driven by `web-driver/` (Node and Playwright; `--desktop` installs both Playwright and its Chromium when they're missing). It covers the Instagram DM, the Facebook post composer and `--post`. Without `--post` it still sends one real message, the link in the Instagram DM to the account's own chat, and unsends it.

* Sign in once per laptop, and again when a run says it's signed out or checked: `script/share-preview --desktop --sign-in` opens a window with a tab each for Instagram and Facebook. Both use the "Teakie Facebook" login in the Teakie Claude vault. A person has to do it. Close the window afterwards; it prints whether each site is signed in.
* The session is kept in `~/Library/Application Support/teak-share-preview/`, outside the checkout, so `git clean` leaves it. It's a signed-in browser profile: anyone who can read it can use the account.
* A run fails, typing nothing, unless the signed-in Facebook name is `--messenger-name` (default `Teakie Claude`, despite the flag's name) and the signed-in Instagram username is `--instagram-user` (default `teakieclaude`).
* As on the iPhone, `instagram.png` is the sent link. The run sends only when the open chat lists no other member, isn't a group, and has the account's own id. If the unsend fails, the run prints `instagram: unsend failed` and the link stays in the chat: unsend it by hand. A step stopped at its 300-second limit gets no clean-up and prints nothing about it, so look in the chat after a timeout.
* `--post` sets Only me for that post itself and leaves the account's default audience alone. It posts only when the composer then reads Only me and nothing else is shared to, and reads Only me back from the post. Each run leaves that post behind.
* If the post step fails, times out or passes without a screenshot, the other steps don't run and the run exits 1. The link may already have been fetched, so a re-run needs a new URL.
* If it says the new post "may still have gone up", look at the profile before running again. If the post is there, check that it reads Only me, and delete it if it doesn't. Running again posts again either way, and needs a new URL to show a first share.
* `instagram.png`, `facebook.png` and `facebook-post.png` land in `build/share-preview/<time>/` and show only the message, the composer or the post.
* `<app>-failed.png`, in the same place, is the whole page, which can show other people's names and photos. Don't attach, upload or send it anywhere.
* Meta changes these pages often. The controls were read on 2026-12-16.
* Two steps for the Facebook-comment DM prototype run on their own, not through `script/share-preview`: `node web-driver/share-preview.mjs facebook-comment <out dir>` comments on one post of the test Page (set `CLEANROOM_COMMENT_URL`, `CLEANROOM_COMMENT_PAGE_NAME` and `CLEANROOM_COMMENT_TEXT`), and `messenger-read` opens the Page's Messenger thread (set `CLEANROOM_MESSENGER_THREAD`), from the chat list or message requests (Spam too) without accepting it, and logs its folder and buttons: a link's title and href as Messenger gives it, or where a template button titled `CLEANROOM_MESSENGER_BUTTON` (default `Claim reward`) opens, without loading it. It stops, reading nothing, if Messenger asks for a PIN or a restore.
* Tests, against local stand-ins for the sites: `cd web-driver && npm ci && npx playwright install chromium && npm test`. The first two commands are only needed once.

## Backgrounding and retry checks on a device ##

Numbered rows check that player properties survive backgrounding, that requests retry, and (row 8) the Settings link. They're modes on the two runners, so the suite stays off:

* iOS (rows 1, 2, 4, 7, 8): `script/safari-links --app <built .app> --device <udid> --rows 1,2,4,7,8`
* Android (rows 3, 5, 6): `script/android-suite --apk <apk> --package io.teak.sdk.unity.dev --rows 3,5,6`

| Row | Platform | What happens | Passes when |
| --- | --- | --- | --- |
| 1 | iOS | set a number, leave the app at once | the profile has it after the app is killed 4s later |
| 2 | iOS | set a number from `OnApplicationPause(true)`, and in other trials from did-enter-background | same |
| 3 | Android | set a number from `OnApplicationPause(true)` | same |
| 4, 5 | iOS, Android | cut the network, then set a number | retries come 2, 10 and 30s apart; the number lands once the network is back |
| 6 | Android | cut the network, then opt out of push | Teak retries once, about 2s later, then gives up |
| 7 | iOS | row 1 with a busy thread per core | same as row 1 |
| 8 | iOS | call `OpenSettingsAppToThisAppsSettings` | Settings comes up on the app's page |

On iOS each of rows 1, 2 and 7 also reports whether Teak held its `io.teak.sdk.profileFlush` background task from the send to the reply.

`rake test:ios` on a device runs rows 1, 2 and 4 as suite tests too, once each rather than `--trials` times. Row 1 is "Property Set Before Backgrounding". Row 2 is "Property Set On Pause" (from `OnApplicationPause(true)`) and "Property Set In Background" (from did-enter-background). In those three the runner kills the app 4s after the request, relaunches it, and the test reads the profile. Each also stays open until the relaunched app gets the reply to its identify request (`session.state` going to `UserIdentified` in the app's log). Run on Android only; iOS not run. Row 4 is "Offline Retry Ladder". The runner cuts the network, and the app sets the number once it sees the network gone. When Teak schedules the third retry, the app asks for the network back with `runner online`, then checks the 2, 10 and 30s rungs from Teak's own log events, and the profile. If the app never asks, the runner restores the network after 120s and the test fails.

A pass on its own doesn't show a fix is there. Run a known-older SDK (`FL_TEAK_SDK_VERSION=4.3.17 rake package:download …`) to see what a row does without it.

A trial where the app never became active is reported as not run: a system alert on the device does that.

Rows 1-3 run `--trials` times per way of setting (default 5). Rows 4 and 5 run twice: once with the network coming back before the ladder runs out (on Android about 5s after the first retry, on iOS when the driver's fixed window ends), once until `request.retry.exhausted`. Their 2, 10 and 30s come from the server's settings for `/me/profile`. The server gives the opt-out none, so row 6 sees Teak's own single retry and only runs until `request.retry.exhausted`; it needs 4.3.18.beta1 or newer. They read `request.retry` lines, so the native SDK has to log them.

On iOS the XCUITest driver cuts the network: airplane mode from Control Center on an iPhone, airplane mode and Wi-Fi off from Settings on an iPad. If a run dies mid-window, check airplane mode is off and, on an iPad, Wi-Fi is on.

The app takes one action per launch (`Assets/TestDriver.DeviceRun.cs`). Logs and `results.json` go to the runner's usual `build/` directory.

## deploy ##

Deploys the build.

* `deploy:webgl` uploads the WebGL build to Facebook hosting.
