using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;

#if (UNITY_IOS || UNITY_ANDROID) && !UNITY_EDITOR && !TEAK_NOT_AVAILABLE
// The device-run rows (script/lib/device_rows.rb) that run as suite tests: a player property set
// around backgrounding has to reach the profile even when the app is killed 4s later, and a
// /me/profile send made offline has to retry on the server's ladder and land once the network is back.
// On Android, an opt-out made offline has to retry once on Teak's own ladder and then give up.
public partial class TestDriver {
    // Inside the 10s profile batch timer, so only a send made at backgrounding can land the value.
    const int KillAfterBackgroundSeconds = 4;

    // Carrot's settings give /me/profile this retry ladder. Teak moves each retry by up to its jitter,
    // 2.0s by default, and the app sees each send when Unity delivers the log event. That delivery runs
    // late after the app has been in the background (0.9s once on an iPad), so each rung allows the jitter
    // plus 1.5s for that. The first two are held to that either way. The last rung is the wait the
    // network comes back in, with the app in the background on iOS, so how late it lands measures Unity
    // more than Teak: it only has to come no earlier than the allowance below 30s, and before the
    // fallback restore. That still tells 2, 10 and 30 apart.
    static readonly double[] ProfileRetryLadder = { 2, 10, 30 };
    // Teak's own ladder, for an endpoint the server gives none.
    static readonly double[] DefaultRetryLadder = { 2 };
    const double RetryJitter = 2.0;
    const double RungTolerance = RetryJitter + 1.5;
    // The runner brings the network back when the app asks, once Teak has scheduled the last retry:
    // its 30s wait leaves room for the restore, which takes about 10s on an iPad and a moment on Android.
    // If the app never asks, the runner restores it after this long, and the test fails.
    const int OfflineFallbackSeconds = 120;
    const float WaitForOfflineSeconds = 120;

    IEnumerable<Test> SuiteRowTests() {
        yield return this.BackgroundPropertyTest("Property Set Before Backgrounding", "before");
        yield return this.BackgroundPropertyTest("Property Set On Pause", "on-pause");
#if UNITY_IOS
        yield return this.BackgroundPropertyTest("Property Set In Background", "in-background");
#endif
        yield return this.OfflineRetryTest();
#if UNITY_ANDROID
        yield return this.OfflineOptOutTest();
#endif
    }

    // before:        set, then background in the same frame
    // on-pause:      set from OnApplicationPause(true), just before Teak ends the session
    // in-background: set from the native did-enter-background notification, just after it
    Test BackgroundPropertyTest(string name, string when) {
        return TestBuilder.Build(name, this)
            .ResumeAfter("kill-relaunch " + KillAfterBackgroundSeconds)
            .Timeout(120)
            .WhenStarted((Action<Test.TestState> state) => {
                double value = UnityEngine.Random.Range(100000, 1000000);
                this.testContext["value"] = value;
                UnityEngine.Debug.Log("[Test Driver] property " + when + " " + DeviceRunAttribute + "=" + value);
                switch (when) {
                    case "before":
                        Teak.Instance.SetNumericAttribute(DeviceRunAttribute, value);
                        break;
                    case "on-pause":
                        this.deviceRunNumber = value;
                        this.deviceRunSetOnPause = true;
                        break;
#if UNITY_IOS
                    case "in-background":
                        TeakCleanroomSetOnBackground(DeviceRunAttribute, value);
                        break;
#endif
                }
                Utils.BackgroundApp();
                state(Test.TestState.Passed);
            })
            .WhenResumed((Action<Test.TestState> state) => {
                object value = this.testContext.GetValueOrDefault("value");
                this.StartCoroutine(this.ReadProfileNumber((object read) => {
                    UnityEngine.Debug.Log("[Test Driver] property " + when + " set " + DescribeNumber(value) + ", profile reads " + DescribeNumber(read));
                    state(value != null && IsNumberEqualTo(read, Convert.ToDouble(value, CultureInfo.InvariantCulture)) ?
                          Test.TestState.Passed : Test.TestState.Failed);
                }));
            })
            // Holds the test open until the relaunch's identify replies, so the next test doesn't act
            // while users.json is still in flight.
            .ExpectUserData((object userData, Action<Test.TestState> state) => {
                state(Test.TestState.Passed);
            });
    }

    // One request made offline, followed through its retries. Lands: the app asks for the network back
    // once the last retry is scheduled, and that try has to be accepted. Otherwise the retries have to
    // run out offline, and the app asks for the network back after.
    class OfflineRequest {
        public string Label;
        public double[] Ladder;
        public bool Lands;
        // Picks the request.send payload that carries the test's change.
        public Func<Dictionary<string, object>, bool> Carries;
        public Action Make;
        // Runs once the network is back, adding anything wrong.
        public Func<List<string>, IEnumerator> After;
    }

    // The runner cuts the network. Once the app sees it gone it sets a value; the /me/profile send then
    // has to retry 2, 10 and 30s apart. When the last retry is scheduled the app asks for the network
    // back, and that try lands it.
    Test OfflineRetryTest() {
        return this.OfflineTest("Offline Retry Ladder", () => {
            double value = UnityEngine.Random.Range(100000, 1000000);
            return new OfflineRequest {
                Label = "offline",
                Ladder = ProfileRetryLadder,
                Lands = true,
                Carries = (Dictionary<string, object> payload) => {
                    Dictionary<string, object> numbers = payload.GetValueOrDefault("number_attributes") as Dictionary<string, object>;
                    object sent = numbers == null ? null : numbers.GetValueOrDefault(DeviceRunAttribute);
                    return sent != null && IsNumberEqualTo(sent, value);
                },
                Make = () => {
                    UnityEngine.Debug.Log("[Test Driver] offline, setting " + DeviceRunAttribute + "=" + value);
                    Teak.Instance.SetNumericAttribute(DeviceRunAttribute, value);
                },
                After = (List<string> problems) => this.CheckProfileReads(value, problems),
            };
        }, "/me/profile");
    }

#if UNITY_ANDROID
    // The runner cuts the network, and the app opts out of push. The server gives /me/channel_state no
    // ladder, so Teak retries once on its own, 2s later, then gives up. Push is made available again
    // after, for the notification tests that follow.
    Test OfflineOptOutTest() {
        return this.OfflineTest("Offline Opt-Out Retry", () => new OfflineRequest {
            Label = "opt-out",
            Ladder = DefaultRetryLadder,
            Lands = false,
            Carries = (Dictionary<string, object> payload) => true,
            Make = () => {
                UnityEngine.Debug.Log("[Test Driver] opt-out, opting out of platform push");
                this.StartCoroutine(Teak.Instance.SetChannelState(Teak.Channel.Type.PlatformPush, Teak.Channel.State.OptOut, (reply) => {
                    UnityEngine.Debug.Log("[Test Driver] opt-out reply offline " + reply.State + " error=" + reply.Error);
                }));
            },
            After = this.RestorePush,
        }, "/me/channel_state", "/me/channel_state.json");
    }

    IEnumerator RestorePush(List<string> problems) {
        Teak.Channel.State restored = Teak.Channel.State.Unknown;
        yield return Teak.Instance.SetChannelState(Teak.Channel.Type.PlatformPush, Teak.Channel.State.Available, (reply) => {
            restored = reply.State;
        });
        UnityEngine.Debug.Log("[Test Driver] opt-out, platform push restored to " + restored);
        if (restored != Teak.Channel.State.OptIn && restored != Teak.Channel.State.Available) {
            problems.Add("platform push not restored, it's " + restored);
        }
    }
#endif

    IEnumerator CheckProfileReads(double value, List<string> problems) {
        object read = null;
        yield return this.ReadProfileNumber((object r) => { read = r; });
        if (!IsNumberEqualTo(read, value)) {
            problems.Add("profile reads " + DescribeNumber(read) + ", set " + value);
        }
    }

    Test OfflineTest(string name, Func<OfflineRequest> request, params string[] endpoints) {
        return TestBuilder.Build(name, this)
            .AskRunner("offline " + OfflineFallbackSeconds)
            .Timeout(300)
            .WhenStarted((Action<Test.TestState> state) => {
                this.StartCoroutine(this.OfflineRetry(state, request(), endpoints));
            });
    }

    IEnumerator OfflineRetry(Action<Test.TestState> state, OfflineRequest request, string[] endpoints) {
        float until = UnityEngine.Time.realtimeSinceStartup + WaitForOfflineSeconds;
        while (UnityEngine.Application.internetReachability != UnityEngine.NetworkReachability.NotReachable &&
               UnityEngine.Time.realtimeSinceStartup < until) {
            yield return null;
        }
        if (UnityEngine.Application.internetReachability != UnityEngine.NetworkReachability.NotReachable) {
            UnityEngine.Debug.LogError("[Test Driver] the network never went away in " + WaitForOfflineSeconds + "s");
            state(Test.TestState.Failed);
            yield break;
        }

        // Every event for the request that carries the change, with when the app saw it.
        string requestId = null;
        List<KeyValuePair<string, float>> events = new List<KeyValuePair<string, float>>();
        int retries = 0;
        bool askedOnline = false;
        Action askOnline = () => {
            askedOnline = true;
            UnityEngine.Debug.Log("[Test Driver] runner online");
        };
        Action<Dictionary<string, object>> onLogEvent = (Dictionary<string, object> json) => {
            TeakLogEvent logEvent = new TeakLogEvent(json);
            if (logEvent.EventType == null || !logEvent.EventType.StartsWith("request.") || logEvent.EventData == null) {
                return;
            }
            string id = logEvent.EventData.GetValueOrDefault("request_id") as string;
            if (requestId == null) {
                Dictionary<string, object> payload = RequestPayload(logEvent, endpoints);
                if (payload == null || !request.Carries(payload)) {
                    return;
                }
                requestId = id;
            }
            if (id == requestId) {
                events.Add(new KeyValuePair<string, float>(logEvent.EventType, UnityEngine.Time.realtimeSinceStartup));
                UnityEngine.Debug.Log("[Test Driver] " + request.Label + " " + logEvent.EventType + " " + id);
                // request.retry is logged when the retry is scheduled, before its wait.
                if (request.Lands && logEvent.EventType == "request.retry" && ++retries == request.Ladder.Length) {
                    askOnline();
                }
                if (!request.Lands && logEvent.EventType == "request.retry.exhausted") {
                    askOnline();
                }
            }
        };
        Teak.Instance.OnLogEvent += onLogEvent;
        request.Make();

        // A failed try logs a reply too, with its retry right behind it. A reply still last a few
        // seconds later is the one Teak accepted.
        float deadline = UnityEngine.Time.realtimeSinceStartup + 150;
        while (UnityEngine.Time.realtimeSinceStartup < deadline) {
            bool settled = events.Count > 0 && events[events.Count - 1].Key == "request.reply" &&
                           UnityEngine.Time.realtimeSinceStartup - events[events.Count - 1].Value > 5;
            if (settled || events.Exists(e => e.Key == "request.retry.exhausted")) {
                break;
            }
            yield return null;
        }
        Teak.Instance.OnLogEvent -= onLogEvent;

        // Without the ask the runner restores the network on its own later; wait for it, so the tests
        // after this one aren't run offline.
        float online = UnityEngine.Time.realtimeSinceStartup + OfflineFallbackSeconds + 60;
        while (UnityEngine.Application.internetReachability == UnityEngine.NetworkReachability.NotReachable &&
               UnityEngine.Time.realtimeSinceStartup < online) {
            yield return null;
        }

        List<string> problems = this.RetryLadderProblems(events, request);
        if (!askedOnline) {
            problems.Insert(0, request.Lands ?
                            "no online cue: the app never saw retry " + request.Ladder.Length + " scheduled" :
                            "no online cue: the app never saw the retries run out");
        }
        yield return request.After(problems);
        foreach (string problem in problems) {
            UnityEngine.Debug.LogError("[Test Driver] " + request.Label + ": " + problem);
        }
        state(problems.Count == 0 ? Test.TestState.Passed : Test.TestState.Failed);
    }

    // What's wrong with the request's sends and retries against the ladder.
    List<string> RetryLadderProblems(List<KeyValuePair<string, float>> events, OfflineRequest request) {
        double[] ladder = request.Ladder;
        List<string> problems = new List<string>();
        List<float> sends = events.FindAll(e => e.Key == "request.send").ConvertAll(e => e.Value);
        List<float> retries = events.FindAll(e => e.Key == "request.retry").ConvertAll(e => e.Value);
        if (sends.Count != retries.Count + 1) {
            problems.Add(sends.Count + " sends for " + retries.Count + " retries");
        }
        if (retries.Count != ladder.Length) {
            problems.Add(retries.Count + " retries, wanted " + ladder.Length);
        }
        for (int i = 0; i < retries.Count && i + 1 < sends.Count && i < ladder.Length; i++) {
            double delay = sends[i + 1] - retries[i];
            UnityEngine.Debug.Log("[Test Driver] " + request.Label + " rung " + (i + 1) + " " + delay.ToString("F2", CultureInfo.InvariantCulture) + "s, wanted " + ladder[i] + "s");
            // The rung the network comes back in only has to come no earlier than the allowance.
            bool restoreRung = request.Lands && i == ladder.Length - 1;
            bool inRange = restoreRung
                           ? delay >= ladder[i] - RungTolerance && delay <= OfflineFallbackSeconds
                           : Math.Abs(delay - ladder[i]) <= RungTolerance;
            if (!inRange) {
                problems.Add("rung " + (i + 1) + " was " + delay.ToString("F2", CultureInfo.InvariantCulture) + "s, wanted " + ladder[i] + "s");
            }
        }
        if (request.Lands && (events.Count == 0 || events[events.Count - 1].Key != "request.reply")) {
            problems.Add("no accepted reply after the network came back");
        }
        if (!request.Lands && !events.Exists(e => e.Key == "request.retry.exhausted")) {
            problems.Add("no request.retry.exhausted");
        }
        return problems;
    }

    IEnumerator ReadProfileNumber(Action<object> done) {
        yield return this.teakInterface.GetUserJson((Dictionary<string, object> json) => {
            Dictionary<string, object> profile = json.GetValueOrDefault("user_profile") as Dictionary<string, object>;
            Dictionary<string, object> numbers = profile == null ? null : profile.GetValueOrDefault("number_attributes") as Dictionary<string, object>;
            done(numbers == null ? null : numbers.GetValueOrDefault(DeviceRunAttribute));
        });
    }
}
#endif
