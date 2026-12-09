using System;
using System.Collections.Generic;

#if UNITY_IOS && !TEAK_NOT_AVAILABLE
// Links tapped in Safari, from safari-links/suite.html, which script/ios-suite serves. A cold tap
// has the app killed first, so the link launches it; a warm one taps while it runs.
//
// Both links carry one reward from the "Rewarded Test Link" on Teak SDK - Dev. Each run is a new
// player (see RunnerConfig), so the run's first claim is granted and every later one is already
// claimed.
public partial class TestDriver {
    // On Teak SDK - Dev. The custom-scheme URL is the link's iOS path, from
    //   curl -H 'X-Teak-DeviceType: API' https://teak-dev.freechips.link/c204968324
    const string RewardedShortlink = "https://teak-dev.freechips.link/c204968324";
    const string RewardedLinkQuery = "?teak_rewardlink_id=668279&teak_rewardlink_name=Rewarded+Test+Link&teak_channel_name=generic_link&teak_reward_id=2130742621130457088";
    const string RewardedLinkId = "668279";
    const string RewardedLinkRewardId = "2130742621130457088";
    const string RewardedLinkChannel = "generic_link";
    // In PlayerPrefs, not the test context: a cold tap is a new process.
    const string LinkRewardGrantedKey = "LinkRewardGranted";

    static string RewardedSchemeLink {
        get { return "teak" + Teak.AppId + ":///" + RewardedLinkQuery; }
    }

    IEnumerable<Test> LinkTests() {
        // Labels match the link text on safari-links/suite.html.
        yield return this.LinkTest("Rewarded Shortlink (cold)", "Rewarded Shortlink", RewardedShortlink, true);
        yield return this.LinkTest("Rewarded Shortlink (warm)", "Rewarded Shortlink", RewardedShortlink, false);
        yield return this.LinkTest("Rewarded Custom Scheme (cold)", "Rewarded Custom Scheme", RewardedSchemeLink, true);
        yield return this.LinkTest("Rewarded Custom Scheme (warm)", "Rewarded Custom Scheme", RewardedSchemeLink, false);
    }

    Test LinkTest(string name, string label, string url, bool cold) {
        string action = "tap-link " + (cold ? "cold " : "warm ") + label;
        TestBuilder builder = TestBuilder.Build(name, this);
        builder = cold ? builder.ResumeAfter(action) : builder.AskRunner(action);
        return builder
            // A cold tap restarts the driver around a kill and a relaunch.
            .Timeout(240)
            .WhenStarted((Action<Test.TestState> state) => {
                state(Test.TestState.Passed);
            })
            .ExpectReward((TeakReward reward, Action<Test.TestState> state) => {
                bool grantedBefore = UnityEngine.PlayerPrefs.HasKey(LinkRewardGrantedKey) &&
                                     UnityEngine.PlayerPrefs.GetString(LinkRewardGrantedKey) == (RunnerConfig.RunId ?? "");
                TeakReward.RewardStatus expected = grantedBefore ? TeakReward.RewardStatus.AlreadyClicked : TeakReward.RewardStatus.GrantReward;
                UnityEngine.Debug.Log("[Test Driver] link reward " + reward.RewardId + " " + reward.Status + ", expected " + RewardedLinkRewardId + " " + expected);
                if (reward.Status == TeakReward.RewardStatus.GrantReward) {
                    UnityEngine.PlayerPrefs.SetString(LinkRewardGrantedKey, RunnerConfig.RunId ?? "");
                    UnityEngine.PlayerPrefs.Save();
                }
                state(RewardedLinkRewardId.Equals(reward.RewardId) && reward.Status == expected ?
                      Test.TestState.Passed : Test.TestState.Failed);
            })
            .ExpectPostLaunchSummary((object obj, Action<Test.TestState> state) => {
                TeakPostLaunchSummary summary = obj as TeakPostLaunchSummary;
                UnityEngine.Debug.Log("[Test Driver] link summary " + summary);
                state(url.Equals(summary.LaunchLink) && RewardedLinkRewardId.Equals(summary.RewardId) &&
                      RewardedLinkId.Equals(summary.CreativeId) && RewardedLinkChannel.Equals(summary.ChannelName) ?
                      Test.TestState.Passed : Test.TestState.Failed);
            });
    }
}
#endif
