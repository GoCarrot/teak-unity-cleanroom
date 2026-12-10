using System;
using System.Collections.Generic;

#if (UNITY_IOS || UNITY_ANDROID) && !TEAK_NOT_AVAILABLE
// A rewarded notification, opened from its banner with the app in the background (warm) and with it
// killed (cold), so the tap launches it. The runner taps it either way: the XCUITest driver on iOS,
// android-suite on Android. Each checks the claim
// reply and the launch's attribution, and that both name the same reward.
public partial class TestDriver {
    // On Teak SDK - Dev: carries a reward and a deep link ending in its templatedString.
    const string RewardedNotificationCreative = "test_incentivized_templated";
#if UNITY_IOS
    const string PushChannelName = "ios_push";
#else
    const string PushChannelName = "android_push";
#endif

    IEnumerable<Test> NotificationRewardTests() {
        yield return this.NotificationRewardTest("Notification Reward (warm)", false);
        yield return this.NotificationRewardTest("Notification Reward (cold)", true);
    }

    Test NotificationRewardTest(string name, bool cold) {
        TestBuilder builder = TestBuilder.Build(name, this);
        if (cold) {
            builder = builder.ResumeAfter("kill");
        }
        return builder
            .Timeout(cold ? 180 : 120)
            .WhenStarted((Action<Test.TestState> state) => {
                string templated = Utils.RandomNonConfusingCharacterString(20);
                this.testContext["templatedString"] = templated;
                this.StartCoroutine(Teak.Notification.Schedule(RewardedNotificationCreative, 5, new Dictionary<string, object> { { "templatedString", templated } }, (Teak.Notification.Reply reply) => {
                    if (reply.Error) {
                        this.FailCurrentTest("scheduling " + RewardedNotificationCreative + " failed: " + reply);
                        return;
                    }
                    // Cold: the runner kills the app once this passes.
                    if (!cold) {
                        Utils.BackgroundApp();
                    }
                    state(Test.TestState.Passed);
                }));
            })
            .ExpectReward((TeakReward reward, Action<Test.TestState> state) => {
                UnityEngine.Debug.Log("[Test Driver] notification reward " + reward.RewardId + " " + reward.Status);
                this.testContext["claimedRewardId"] = reward.RewardId;
                state(reward.Status == TeakReward.RewardStatus.GrantReward && !string.IsNullOrEmpty(reward.RewardId) ?
                      Test.TestState.Passed : Test.TestState.Failed);
            })
            .ExpectPostLaunchSummary((object obj, Action<Test.TestState> state) => {
                TeakPostLaunchSummary summary = obj as TeakPostLaunchSummary;
                UnityEngine.Debug.Log("[Test Driver] notification summary " + summary);
                this.testContext["summaryRewardId"] = summary.RewardId;
                string templated = this.testContext.GetValueOrDefault("templatedString") as string;
                state(PushChannelName.Equals(summary.ChannelName) && RewardedNotificationCreative.Equals(summary.CreativeName) &&
                      !string.IsNullOrEmpty(summary.ScheduleId) && templated != null &&
                      summary.DeepLink != null && summary.DeepLink.EndsWith(templated) ?
                      Test.TestState.Passed : Test.TestState.Failed);
            })
            .BeforeFinished((Action<Test.TestState> state) => {
                object claimed = this.testContext.GetValueOrDefault("claimedRewardId");
                object attributed = this.testContext.GetValueOrDefault("summaryRewardId");
                UnityEngine.Debug.Log("[Test Driver] claimed reward " + claimed + ", launch attributed to " + attributed);
                state(claimed != null && claimed.Equals(attributed) ? Test.TestState.Passed : Test.TestState.Failed);
            });
    }
}
#endif
