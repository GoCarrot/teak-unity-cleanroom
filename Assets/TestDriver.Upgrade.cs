using System;
using System.Collections.Generic;

#if (UNITY_IOS || UNITY_ANDROID) && !TEAK_NOT_AVAILABLE
// Upgrade mode (script/ios-suite --upgrade-from <old .app>, script/android-suite --upgrade-from
// <old APK>): the run starts on a build with an older Teak SDK, and this test has the runner install
// the new build over it. The new SDK has to report a new version, keep the old install's Teak device
// id, and get the push token to the server again.
// It's only in the list when the runner can upgrade, so an ordinary run doesn't skip it.
//
// It comes right after push permission, ahead of any test a build might not have, so it sits at the
// same place in both builds' lists, and the rest of the suite runs on the new build.
public partial class TestDriver {
    Test UpgradeTest() {
        return TestBuilder.Build("Upgrade Keeps Teak State", this)
            .ResumeAfter("upgrade")
            .Timeout(180)
            .WhenStarted((Action<Test.TestState> state) => {
                this.testContext["versionBefore"] = Teak.Version;
                this.testContext["deviceIdBefore"] = TeakDeviceId();
                UnityEngine.Debug.Log("[Test Driver] upgrading from Teak " + Teak.Version);
                state(Test.TestState.Passed);
            })
            .WhenResumed((Action<Test.TestState> state) => {
                string versionBefore = this.testContext.GetValueOrDefault("versionBefore") as string;
                string deviceIdBefore = this.testContext.GetValueOrDefault("deviceIdBefore") as string;
                string deviceId = TeakDeviceId();
                UnityEngine.Debug.Log("[Test Driver] upgraded Teak " + versionBefore + " -> " + Teak.Version +
                                      ", device id " + (deviceId != null && deviceId == deviceIdBefore ? "kept" : "changed"));
                if (versionBefore == null || versionBefore == Teak.Version || deviceId == null || deviceId != deviceIdBefore) {
                    state(Test.TestState.Failed);
                    return;
                }
                this.StartCoroutine(this.WaitForPushTokenAtServer(state));
            })
            .ExpectUserData((object obj, Action<Test.TestState> state) => {
                state(Test.TestState.Passed);
            });
    }

    static string TeakDeviceId() {
        Dictionary<string, object> configuration = Teak.Instance.GetDeviceConfiguration();
        return configuration == null ? null : configuration.GetValueOrDefault("deviceId") as string;
    }
}
#endif
