@README.md

## Local Android build (no aws-vault)

`rake package:copy package:import config:all build:android:local install:android`

Signs with `signing/debug.keystore`, committed and shared by every checkout — no KMS or aws-vault needed. Its password comes from `CLEANROOM_KEYSTORE_PASSWORD`, else `op read 'op://Teakie Claude/Cleanroom Debug Keystore/password'`. For the `op` path, export `OP_SERVICE_ACCOUNT_TOKEN` in the same command as the rake run. Swap `package:copy` for `package:download` to pull from CDN instead of `../teak-unity`.

## Google Play upload build

`PLAY_UPLOAD=true PLAY_VERSION_CODE=<n> aws-vault exec <profile> -- bundle exec rake package:download package:import build:android` → `teak-unity-cleanroom.aab` for `io.teak.sdk.unity.dev`, signed with the KMS upload keystore. `<n>` must be above the last Play upload. Under `build:android:local` the output is `teak-unity-cleanroom.debug-signed.aab`: a compile check only, never upload it (the first upload's key becomes the app's upload key).

## Start a test purchase from a launch link

The "Test Purchase" button lives in Unity's `SurfaceView`, so `uiautomator` can't see it. The `/purchase/:sku` route starts the same purchase (Unity IAP 4 and 5). If the product hasn't been fetched yet, the purchase starts as soon as it is.

Every dev Google Play build is `io.teak.sdk.unity.dev`, the Play app, which is the only package Play sells to. If `io.teak.app.unity.dev` (an older dev build) is still on the device, uninstall it first. The device's Google account must be a license tester: the Pixel's teak.devices@gmail.com is one. The list is in Play Console › Settings › License testing.

`adb shell am start -a android.intent.action.VIEW -d 'teak<appId>:///purchase/io.teak.app.sku.dollar' io.teak.sdk.unity.dev`

`<appId>` is `teak_app_id` for the build type in the `Rakefile` (`613659812345256` for `dev`). Cold start: `adb shell am force-stop io.teak.sdk.unity.dev` first. Already running: run it as is. Play's purchase sheet is native UI and shows in a `uiautomator` dump; logcat gets a `[TestDriver-UnityIAP] Purchase link:` line. If an earlier order on the test account was never consumed, Play shows "already owned" instead of the sheet.
