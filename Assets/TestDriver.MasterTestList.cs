// using UnityEngine;

using System;
using System.Linq;
using System.Reflection;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

using TeakCleanroomExtensions;

public partial class TestDriver : UnityEngine.MonoBehaviour {
    public static bool ShouldBeAbleToOpenNotificationSettings {
        get {
            Regex rx = new Regex("(iOS|iPadOS||Android OS) (\\d+)\\.?(\\d+)?\\.?(\\d+)?",
                RegexOptions.Compiled | RegexOptions.IgnoreCase);
            Debug.Log("Reported OS Version: " + UnityEngine.SystemInfo.operatingSystem);
            MatchCollection matches = rx.Matches(UnityEngine.SystemInfo.operatingSystem);

            foreach (Match match in matches) {
                GroupCollection groups = match.Groups;
                string os = groups[1].Value;
                int major, minor = 0, patch = 0;
                Int32.TryParse(groups[2].Value, out major);
                Int32.TryParse(groups[3].Value, out minor);
                Int32.TryParse(groups[4].Value, out patch);

                Debug.Log("OS: {0}, version {1}.{2}.{3}", os, major, minor, patch);

                bool shouldOpen = false;
                if ((os == "iOS" || os == "iPadOS") && (major > 15 || (major == 15 && minor >= 4))) {
                    shouldOpen = true;
                } else if (os == "Android OS" && major >= 8) {
                    shouldOpen = true;
                }

                return shouldOpen;
            }

            return false;
        }
    }

    List<Test> MasterTestList {
        get {
            List<Test> tests = new List<Test> {
#if !TEAK_NOT_AVAILABLE

#   if TEAK_4_2_OR_NEWER
                TestBuilder.Build("Wait For PostLaunchSummary", this)
                    .WhenStarted((Action<Test.TestState> state) => {
                        Teak.Instance.IdentifyUser(this.teakInterface.TeakUserId, new Teak.UserConfiguration {});
                        state(Test.TestState.Passed);
                    })
                    .ExpectUserData((object obj, Action<Test.TestState> state) => {
                        state(Test.TestState.Passed);
                    }),
#   endif

//                 TestBuilder.Build("Reward Link", this)
//                     .ExpectDeepLink()
//                     .ExpectReward()
// #if !UNITY_WEBGL
//                     .ExpectLogEvent((TeakLogEvent logEvent, Action<Test.TestState> state) => {
//                         // Make sure it has app_version and app_version_name (Android only)
//                         if ("request.send".Equals(logEvent.EventType) &&
//                             "rewards.gocarrot.com".Equals(logEvent.EventData["hostname"] as string)) {
//                             Dictionary<string, object> payload = logEvent.EventData["payload"] as Dictionary<string, object>;
//                             if (payload.ContainsKey("app_version")
// #   if UNITY_ANDROID
//                                 && payload.ContainsKey("app_version_name")
// #   endif
//                                 ) {
//                                 state(Test.TestState.Passed);
//                             } else {
//                                 state(Test.TestState.Failed);
//                             }
//                         } else {
//                             state(Test.TestState.Pending);
//                         }
//                     })
// #endif // !UNITY_WEBGL
//                     .BeforeFinished((Action<Test.TestState> state) => {
//                         state(this.DeepLinkTestExceptionThrown ? Test.TestState.Passed : Test.TestState.Failed);
//                     }),

#if UNITY_IOS || UNITY_ANDROID
                TestBuilder.Build("Push Notification Permission", this)
                    .WhenStarted((Action<Test.TestState> state) => {
                        Teak.Instance.RegisterForProvisionalNotifications();
                        StartCoroutine(Teak.Instance.RegisterForNotifications(granted => {
                            state(granted ? Test.TestState.Passed : Test.TestState.Failed);
                        }));
                    }),
#endif

#if UNITY_IOS || UNITY_ANDROID
                // The runner kills the app and launches it again. The test has to carry on in the new
                // process with what it saved, and Teak has to identify the player again.
                TestBuilder.Build("Resume After Kill", this)
                    .ResumeAfter("kill-relaunch")
                    .WhenStarted((Action<Test.TestState> state) => {
                        this.testContext["resumeLaunch"] = LaunchId;
                        state(Test.TestState.Passed);
                    })
                    .WhenResumed((Action<Test.TestState> state) => {
                        string before = this.testContext.GetValueOrDefault("resumeLaunch") as string;
                        Debug.Log("[Test Driver] resume: saved launch " + (before ?? "(missing)") + ", this launch " + LaunchId);
                        state(before != null && before != LaunchId ? Test.TestState.Passed : Test.TestState.Failed);
                    })
                    .ExpectUserData((object obj, Action<Test.TestState> state) => {
                        state(Test.TestState.Passed);
                    }),
#endif

                // Re-identify the user, providing email. This was an NSNull crash
                // in the 4.1.x family
                TestBuilder.Build("Re-Identify User Providing Email", this)
                    .WhenStarted((Action<Test.TestState> state) => {
                        this.testContext["userEmail"] = "ops@teak.io";
                        Teak.Instance.IdentifyUser(this.teakInterface.TeakUserId, this.testContext["userEmail"] as string);
                        state(Test.TestState.Passed);
                    })
                    .ExpectLogEvent(this.ReIdentifyWithEmailLogPredicate)
                    .ExpectUserData(this.ReIdentifyWithEmailUserDataPredicate),

                TestBuilder.Build("Delete Email", this)
                    .WhenStarted((Action<Test.TestState> state) => {
                        Teak.Instance.DeleteEmail();
                        StartCoroutine(Coroutine.DoAfterSeconds(0.1f,() => {
                            state(Test.TestState.Passed);
                        }));
                    })
                    .ExpectLogEvent((TeakLogEvent logEvent, Action<Test.TestState> state) => {
                        if ("request.reply".Equals(logEvent.EventType) &&
                            ((logEvent.EventData["endpoint"] as string).EndsWith("/me/email.json") || (logEvent.EventData["endpoint"] as string).EndsWith("/me/email"))) {
                            Debug.Log(logEvent);
                            state(Test.TestState.Passed);
                         } else {
                            state(Test.TestState.Pending);
                        }
                    }),

                // Verify that we can set the same player email address after a deleteEmail call.
                TestBuilder.Build("Re-Identify User Providing Email Take 2", this)
                    .WhenStarted((Action<Test.TestState> state) => {
                        this.testContext["userEmail"] = "ops@teak.io";
                        Teak.Instance.IdentifyUser(this.teakInterface.TeakUserId, this.testContext["userEmail"] as string);
                        state(Test.TestState.Passed);
                    })
                    .ExpectLogEvent(this.ReIdentifyWithEmailLogPredicate)
                    .ExpectUserData(this.ReIdentifyWithEmailUserDataPredicate),

#if UNITY_ANDROID && !UNITY_EDITOR
                // For 2.1.1, test to make certain that io_teak_enable_caching is definitely
                // removed and disabled (even if the XML persists)
                TestBuilder.Build("Android io_teak_enable_caching is disabled", this)
                    .WhenStarted((Action<Test.TestState> state) => {
                        UnityEngine.AndroidJavaClass httpResponseCache = new UnityEngine.AndroidJavaClass("android.net.http.HttpResponseCache");
                        UnityEngine.AndroidJavaObject installedCache = httpResponseCache.CallStatic<UnityEngine.AndroidJavaObject>("getInstalled");
                        state(installedCache == null ? Test.TestState.Passed : Test.TestState.Failed);
                    }),
#endif

#if TEAK_4_2_OR_NEWER
                TestBuilder.Build("Handle Deep Link Path", this)
                    .WhenStarted((Action<Test.TestState> state) => {
                        state(Teak.Instance.HandleDeepLinkPath("/test/asdf") ?
                            Test.TestState.Passed : Test.TestState.Failed);
                    })
                    .ExpectDeepLink(),

#if UNITY_IOS
                // A link opened from outside the app, the way Safari or another app would. The host
                // runner (script/ios-suite) sees the marker and opens the URL.
                TestBuilder.Build("Open Teak link from outside the app", this)
                    .WhenStarted((Action<Test.TestState> state) => {
                        this.testContext["externalLinkToken"] = "external-" + Guid.NewGuid().ToString("N");
                        Debug.Log("[Test Driver] external open teak" + Teak.AppId + ":///test/" + this.testContext["externalLinkToken"]);
                        state(Test.TestState.Passed);
                    })
                    .ExpectDeepLink((Dictionary<string, object> parameters, Action<Test.TestState> state) => {
                        object data;
                        state(parameters.TryGetValue("data", out data) && this.testContext["externalLinkToken"].Equals(data) ?
                            Test.TestState.Passed : Test.TestState.Pending);
                    }),
#endif

                TestBuilder.Build("CanOpenNotificationSettings", this)
                    .WhenStarted((Action<Test.TestState> state) => {
                        state(Teak.Instance.CanOpenNotificationSettings == ShouldBeAbleToOpenNotificationSettings ?
                            Test.TestState.Passed : Test.TestState.Failed);
                    }),

                TestBuilder.Build("Set Channel (Email) to OptOut", this)
                    .WhenStarted((Action<Test.TestState> state) => {
                        StartCoroutine(Teak.Instance.SetChannelState(Teak.Channel.Type.Email, Teak.Channel.State.OptOut, (reply) => {
                            state(reply.State == Teak.Channel.State.OptOut ? Test.TestState.Passed : Test.TestState.Failed);
                        }));
                    }),

                TestBuilder.Build("Set Channel (Email) to OptIn", this)
                    .WhenStarted((Action<Test.TestState> state) => {
                        StartCoroutine(Teak.Instance.SetChannelState(Teak.Channel.Type.Email, Teak.Channel.State.Available, (reply) => {
                            state(reply.State == Teak.Channel.State.OptIn || reply.State == Teak.Channel.State.Available ?
                                      Test.TestState.Passed : Test.TestState.Failed);
                        }));
                    }),

#if TEAK_4_3_OR_NEWER
                TestBuilder.Build("Set Category State (Email) to OptOut", this)
                    .WhenStarted((Action<Test.TestState> state) => {
                        StartCoroutine(Teak.Instance.SetCategoryState(Teak.Channel.Type.Email, "teak", Teak.Channel.State.OptOut, (reply) => {
                            state(!reply.Error && reply.State == Teak.Channel.State.OptOut && reply.Channel == Teak.Channel.Type.Email && reply.Category == "teak" ?
                                Test.TestState.Passed : Test.TestState.Failed);
                        }));
                    }),

                TestBuilder.Build("Set Category State (Email) to OptIn", this)
                    .WhenStarted((Action<Test.TestState> state) => {
                        StartCoroutine(Teak.Instance.SetCategoryState(Teak.Channel.Type.Email, "teak", Teak.Channel.State.OptIn, (reply) => {
                            state(!reply.Error && reply.State == Teak.Channel.State.OptIn && reply.Channel == Teak.Channel.Type.Email && reply.Category == "teak" ?
                                Test.TestState.Passed : Test.TestState.Failed);
                        }));
                    }),

                TestBuilder.Build("Set Does Not Exist Category State (Email) to OptOut", this)
                    .WhenStarted((Action<Test.TestState> state) => {
                        StartCoroutine(Teak.Instance.SetCategoryState(Teak.Channel.Type.Email, "never never exist", Teak.Channel.State.OptOut, (reply) => {
                            if(reply.Error && reply.Errors["category"][0].Contains("Unknown category")) {
                                state(Test.TestState.Passed);
                            } else {
                                state(Test.TestState.Failed);
                            }
                        }));
                    }),
#endif // TEAK_4_3_OR_NEWER

                TestBuilder.Build("Set Channel (Platform Push) to OptOut", this)
                    .WhenStarted((Action<Test.TestState> state) => {
                        StartCoroutine(Teak.Instance.SetChannelState(Teak.Channel.Type.PlatformPush, Teak.Channel.State.OptOut, (reply) => {
                            state(reply.State == Teak.Channel.State.OptOut ? Test.TestState.Passed : Test.TestState.Failed);
                        }));
                    }),

                TestBuilder.Build("Set Channel (Platform Push) to OptIn", this)
                    .WhenStarted((Action<Test.TestState> state) => {
                        StartCoroutine(Teak.Instance.SetChannelState(Teak.Channel.Type.PlatformPush, Teak.Channel.State.Available, (reply) => {
                            state(reply.State == Teak.Channel.State.OptIn || reply.State == Teak.Channel.State.Available ?
                                      Test.TestState.Passed : Test.TestState.Failed);
                        }));
                    }),

                TestBuilder.Build("Delete Email", this)
                    .WhenStarted((Action<Test.TestState> state) => {
                        Teak.Instance.DeleteEmail();
                        StartCoroutine(Coroutine.DoAfterSeconds(0.1f,() => {
                            state(Test.TestState.Passed);
                        }));
                    })
                    .ExpectLogEvent((TeakLogEvent logEvent, Action<Test.TestState> state) => {
                        if ("request.reply".Equals(logEvent.EventType) &&
                            ((logEvent.EventData["endpoint"] as string).EndsWith("/me/email.json") || (logEvent.EventData["endpoint"] as string).EndsWith("/me/email"))) {
                            Debug.Log(logEvent);
                            state(Test.TestState.Passed);
                         } else {
                            state(Test.TestState.Pending);
                        }
                    }),

                TestBuilder.Build("Set Channel (Email) to OptOut No Email", this)
                    .WhenStarted((Action<Test.TestState> state) => {
                        StartCoroutine(Teak.Instance.SetChannelState(Teak.Channel.Type.Email, Teak.Channel.State.OptOut, (reply) => {
                            if(reply.Error && reply.Errors["email"][0].Contains("not reachable")) {
                                state(Test.TestState.Passed);
                            } else {
                                state(Test.TestState.Failed);
                            }
                        }));
                    }),

#if TEAK_4_3_OR_NEWER
                TestBuilder.Build("Set Category State (Email) to OptOut No Email", this)
                    .WhenStarted((Action<Test.TestState> state) => {
                        StartCoroutine(Teak.Instance.SetCategoryState(Teak.Channel.Type.Email, "teak", Teak.Channel.State.OptOut, (reply) => {
                            if(reply.Error && reply.Errors["email"][0].Contains("not reachable")) {
                                state(Test.TestState.Passed);
                            } else {
                                state(Test.TestState.Failed);
                            }
                        }));
                    }),
#endif // TEAK_4_3_OR_NEWER
#endif // TEAK_4_2_OR_NEWER

#if UNITY_IOS
                // The Emoji test schedules for "now". A schedule that lands before the server has this
                // device's push token is accepted and then never sent, so wait for the token first.
                TestBuilder.Build("Wait For Push Token", this)
                    .WhenStarted((Action<Test.TestState> state) => {
                        this.StartCoroutine(this.WaitForPushTokenAtServer(state));
                    }),
#endif

#if !UNITY_WEBGL
                TestBuilder.Build("Notification with Emoji", this)
                    .WhenStarted((Action<Test.TestState> state) => {

                        // Have to use "WhenStarted" because ScheduleNotification will wait for a received log event
                        this.StartCoroutine(TeakNotification.ScheduleNotification("test_emoji_log_exception", "test_emoji_log_exception", 0, (TeakNotification.Reply reply) => {
                            if (reply.Status == TeakNotification.Reply.ReplyStatus.Ok) {
                                state(Test.TestState.Passed);
                            } else {
                                state(Test.TestState.Failed);
                            }
                        }));
                    })
                    .ExpectLogEvent((TeakLogEvent logEvent, Action<Test.TestState> state) => {
#if UNITY_IOS
                        // On iOS there should be no errors
                        if ("notification.foreground".Equals(logEvent.EventType) || "notification.received".Equals(logEvent.EventType)) {
                            state(Test.TestState.Passed);
                            return;
                        }
#elif UNITY_ANDROID // UNITY_IOS
                        // Should be fine on API Level 22+
                        if (this.AndroidAPILevel > 21 && "notification.received".Equals(logEvent.EventType)) {
                            state(Test.TestState.Passed);
                            return;
                        } else if("error.loghandler".Equals(logEvent.EventType)) {
                            // On API < 22 it should report the parse error
                            state(Test.TestState.Passed);
                            return;
                        }
#endif
                        state(Test.TestState.Pending);
                    }).ExpectPostLaunchSummary((object obj, Action<Test.TestState> state) => {
#if TEAK_4_1_OR_NEWER
                        TeakPostLaunchSummary summary = obj as TeakPostLaunchSummary;
                        if(summary.ScheduleName.Contains("test_emoji_log_exception")) {
                            state(Test.TestState.Passed);
                        } else {
                            state(Test.TestState.Failed);
                        }
#endif
                    }).ExpectReward(),
#endif // !UNITY_WEBGL

                TestBuilder.Build("Cancel Notification", this)
                    .WhenStarted((Action<Test.TestState> state) => {
                        this.StartCoroutine(TeakNotification.ScheduleNotification("test_none", "test_none", 10, (TeakNotification.Reply reply) => {
                            if (reply.Status == TeakNotification.Reply.ReplyStatus.Ok) {
                                string scheduledId = reply.Notifications[0].ScheduleId;
                                this.StartCoroutine(TeakNotification.CancelScheduledNotification(scheduledId, (TeakNotification.Reply cancelReply) => {
                                    string canceledId = null;
                                    if (cancelReply.Notifications != null) {
                                        canceledId = cancelReply.Notifications[0].ScheduleId;
                                    }
                                    state(scheduledId.Equals(canceledId) ? Test.TestState.Passed : Test.TestState.Failed);
                                }));
                            } else {
                                state(Test.TestState.Failed);
                            }
                        }));
                    }),

                TestBuilder.Build("Cancel All Notifications", this)
                    .WhenStarted((Action<Test.TestState> state) => {
                        this.StartCoroutine(TeakNotification.ScheduleNotification("test_none", "test_none", 10, (TeakNotification.Reply reply) => {
                            if (reply.Status == TeakNotification.Reply.ReplyStatus.Ok) {
                                string scheduledId = reply.Notifications[0].ScheduleId;
                                this.StartCoroutine(TeakNotification.CancelAllScheduledNotifications((TeakNotification.Reply cancelReply) => {
                                    List<string> canceledIds = new List<string>();
                                    if (cancelReply.Notifications != null) {
                                        canceledIds = cancelReply.Notifications.Select(e => e.ScheduleId).ToList();
                                    }
                                    Debug.Log("Cancel All Notifications");
                                    Debug.Log(scheduledId);
                                    foreach(string id in canceledIds) {
                                        Debug.Log(id);
                                    }
                                    state(canceledIds.Contains(scheduledId) ? Test.TestState.Passed : Test.TestState.Failed);
                                }));
                            } else {
                                state(Test.TestState.Failed);
                            }
                        }));
                    }),

                TestBuilder.Build("Report errors for invalid scheduling", this)
                    .WhenStarted((Action<Test.TestState> state) => {
                        this.StartCoroutine(Teak.Notification.Schedule("test_never_ever_create_this_notification", 5, null, (Teak.Notification.Reply reply) => {
                            Debug.Log("Response for Report errors fro invalid scheduling received");
                            Debug.Log(reply);
                            if (!reply.Error || !reply.Errors["identifier"][0].Contains("dashboard")) {
                                state(Test.TestState.Failed);
                            } else {
                                state(Test.TestState.Passed);
                            }
                        }));
                    }),

                TestBuilder.Build("Numeric Attributes (15+ seconds)", this)
                    .WhenStarted((Action<Test.TestState> state) => {
                        double randomDouble = UnityEngine.Random.value;
                        StartCoroutine(this.TestNumericAttribute("automated_test_number", randomDouble, state));
                    }),

                TestBuilder.Build("String Attributes (15+ seconds)", this)
                    .WhenStarted((Action<Test.TestState> state) => {
                        string randomString = Utils.RandomNonConfusingCharacterString(20);
                        StartCoroutine(this.TestStringAttribute("automated_test_string", randomString, (str) => {
                            state(randomString.Equals(str) ? Test.TestState.Passed : Test.TestState.Failed);
                        }));
                    }),

#if !UNITY_EDITOR
                // Each /me/profile request carries profile_seq, one more than the last. See ProfileSeqIncrements.
                TestBuilder.Build("Profile Sequence Increments", this)
                    .ExcludeWebGL()
                    .WhenStarted((Action<Test.TestState> state) => {
                        this.StartCoroutine(this.ProfileSeqIncrements(state));
                    }),
#endif

#if !UNITY_EDITOR
                // A comma-decimal culture must not change what Teak reads or writes. The dashboard
                // notification's reward has a fractional quantity, and it carries decimal personalization
                // data: the push is tapped, its reward claimed and read back, and the local_notify request
                // checked for what was sent.
                TestBuilder.Build("Decimal Reward and Send in de-DE", this)
                    .ExcludeWebGL()
                    .WhenStarted((Action<Test.TestState> state) => {
                        this.testContext["originalCulture"] = CultureInfo.CurrentCulture;
                        try {
                            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
                        } catch (Exception e) {
                            this.FailCurrentTest("couldn't switch to de-DE: " + e.Message);
                            return;
                        }
                        string separator = CultureInfo.CurrentCulture.NumberFormat.NumberDecimalSeparator;
                        Debug.Log("[TestDriver] Culture " + CultureInfo.CurrentCulture.Name + ", decimal separator '" + separator + "'");
                        if (separator != ",") {
                            this.FailCurrentTest("de-DE didn't take, decimal separator is '" + separator + "'");
                            return;
                        }

                        this.StartCoroutine(Teak.Notification.Schedule(DecimalRewardSchedule, 5, this.DecimalPersonalizationData, (Teak.Notification.Reply reply) => {
                            if (reply.Error || reply.ScheduleIds == null || reply.ScheduleIds.Count == 0) {
                                this.FailCurrentTest("scheduling " + DecimalRewardSchedule + " failed: " + reply);
                                return;
                            }
                            Utils.BackgroundApp();
                            state(Test.TestState.Passed);
                        }));
                    })
                    .ExpectReward((TeakReward reward, Action<Test.TestState> state) => {
                        object small = null, large = null;
                        if (reward.Reward != null) {
                            reward.Reward.TryGetValue("coins", out small);
                            reward.Reward.TryGetValue("newcoins", out large);
                        }
                        Debug.Log("[TestDriver] Decimal reward read coins=" + DescribeNumber(small) + " newcoins=" + DescribeNumber(large));
                        state(IsNumberEqualTo(small, 0.1) && IsNumberEqualTo(large, 1000.0) ?
                              Test.TestState.Passed : Test.TestState.Failed);
                    })
                    .ExpectLogEvent((TeakLogEvent logEvent, Action<Test.TestState> state) => {
                        // iOS logs the endpoint without ".json", Android with it.
                        Dictionary<string, object> payload = RequestPayload(logEvent, "/me/local_notify", "/me/local_notify.json");
                        if (payload == null) {
                            state(Test.TestState.Pending);
                            return;
                        }
                        Dictionary<string, object> personalization = payload.GetValueOrDefault("personalization_data") as Dictionary<string, object>;
                        object sent = personalization == null ? null : personalization.GetValueOrDefault(DecimalPersonalizationKey);
                        Debug.Log("[TestDriver] local_notify sent " + DecimalPersonalizationKey + "=" + DescribeNumber(sent));
                        state(IsNumberEqualTo(sent, 0.1) ? Test.TestState.Passed : Test.TestState.Failed);
                    })
                    .WhenFinished(() => {
                        object original;
                        if (this.testContext.TryGetValue("originalCulture", out original)) {
                            CultureInfo.CurrentCulture = original as CultureInfo;
                        }
                    }),
#endif

                TestBuilder.Build("Notification with Non-Teak Deep Link (backgrounded)", this)
#if !TEAK_4_1_OR_NEWER
                    .OnlyIOS()
#else
                    .ExcludeWebGL()
#endif
                    .ScheduleBackgroundNotification("test_nonteak_deeplink")
#if UNITY_IOS
                    .ExpectLogEvent((TeakLogEvent logEvent, Action<Test.TestState> state) => {
                        if ("test.delegate".Equals(logEvent.EventType)) {
                            state(Test.TestState.Passed);
                        } else {
                            state(Test.TestState.Pending);
                        }
                    })
#endif
                    .ExpectPostLaunchSummary((object obj, Action<Test.TestState> state) => {
#if TEAK_4_1_OR_NEWER
                        TeakPostLaunchSummary summary = obj as TeakPostLaunchSummary;
                        if(summary.LaunchLink.StartsWith("nonteak://") && summary.ScheduleName.Contains("test_nonteak_deeplink")) {
                            state(Test.TestState.Passed);
                        } else {
                            state(Test.TestState.Failed);
                        }
#endif
                    }),

#if UNITY_ANDROID && !UNITY_EDITOR
                this.RedisplayedAnimatedNotificationTest(),
#endif

#if TEAK_4_3_OR_NEWER && !UNITY_WEBGL
                    TestBuilder.Build("Session Stop on Backgrounding", this)
                        .WhenStarted((Action<Test.TestState> state) => {
                            this.globalContext["templatedString"] = Utils.RandomNonConfusingCharacterString(20);
                            this.StartCoroutine(Teak.Notification.Schedule("test_incentivized_templated", 5, new Dictionary<string, object> { {"templatedString", this.globalContext["templatedString"] } }, (Teak.Notification.Reply reply) => {
                                if (!reply.Error) {
                                    Utils.BackgroundApp();
                                    state(Test.TestState.Passed);
                                } else {
                                    state(Test.TestState.Failed);
                                }
                            }));
                        })
                        .ExpectPostLaunchSummary((object obj, Action<Test.TestState> state) => {
#if TEAK_4_1_OR_NEWER
                            TeakPostLaunchSummary summary = obj as TeakPostLaunchSummary;
                            if((summary.DeepLink as string).EndsWith(this.globalContext["templatedString"] as string)) {
                                state(Test.TestState.Passed);
                            } else {
                                state(Test.TestState.Failed);
                            }
#endif
                        })
                        .ExpectReward()
                        .ExpectLogEvent((TeakLogEvent logEvent, Action<Test.TestState> state) => {
                            if ("request.send".Equals(logEvent.EventType) &&
                            (logEvent.EventData["endpoint"] as string).EndsWith("/session_stop")) {
                                state(Test.TestState.Passed);
                            } else {
                                state(Test.TestState.Pending);
                            }
                        }),

                    TestBuilder.Build("Notification Send on Backgrounding", this)
                        .WhenStarted((Action<Test.TestState> state) => {
                            Utils.BackgroundApp();
                            state(Test.TestState.Passed);
                        })
                        .WhenBackgrounded((Action<Test.TestState> state) => {
                            this.globalContext["templatedString"] = Utils.RandomNonConfusingCharacterString(20);
                            this.StartCoroutine(Teak.Notification.Schedule("test_incentivized_templated", 5, new Dictionary<string, object> { {"templatedString", this.globalContext["templatedString"] } }, (Teak.Notification.Reply reply) => {

                            }));
                            state(Test.TestState.Passed);
                        })
                        .ExpectPostLaunchSummary((object obj, Action<Test.TestState> state) => {
#if TEAK_4_1_OR_NEWER
                            TeakPostLaunchSummary summary = obj as TeakPostLaunchSummary;
                            if((summary.DeepLink as string).EndsWith(this.globalContext["templatedString"] as string)) {
                                state(Test.TestState.Passed);
                            } else {
                                state(Test.TestState.Failed);
                            }
#endif
                        })
                        .ExpectReward(),

                    TestBuilder.Build("Session Resume on Returning", this)
                        .WhenStarted((Action<Test.TestState> state) => {
                            if(Teak.Instance.CanOpenNotificationSettings) {
                                Teak.Instance.OpenNotificationSettings();
                            } else if (Teak.Instance.CanOpenSettingsAppToThisAppsSettings) {
                                Teak.Instance.OpenSettingsAppToThisAppsSettings();
                            } else {
                                Utils.BackgroundApp();
                            }
                            state(Test.TestState.Passed);
                        })
                        .ExpectLogEvent((TeakLogEvent logEvent, Action<Test.TestState> state) => {
                            if ("request.send".Equals(logEvent.EventType) &&
                            (logEvent.EventData["endpoint"] as string).EndsWith("/session_resume")) {
                                state(Test.TestState.Passed);
                            } else {
                                state(Test.TestState.Pending);
                            }
                        }),
#endif

                // Intentionally trigger an SDK-internal exception so the native SDK catches it
                // via its own handler and reports it to Sentry/Raven with the run's accumulated
                // breadcrumbs attached. Placed late so plenty of breadcrumbs exist by now, which
                // is what makes the resulting Sentry report a meaningful end-to-end check.
                //
                // Verifying the breadcrumbs actually land on the report is a manual Sentry-dashboard
                // step -- nothing in game code can read the outbound Raven payload.
                //
                // Both platforms log an "exception" event for the report, with the test exception's
                // message, "Version: <sdk version>", as its value. Match on that, not on the type:
                // R8 renames the exception class in a minified Android build.
                TestBuilder.Build("Trigger SDK Exception (Sentry breadcrumbs)", this)
                    .ExcludeWebGL()
                    .WhenStarted((Action<Test.TestState> state) => {
                        this.teakInterface.TestExceptionReporting();
                        state(Test.TestState.Passed);
                    })
                    .ExpectLogEvent((TeakLogEvent logEvent, Action<Test.TestState> state) => {
                        if ("exception".Equals(logEvent.EventType) &&
                            logEvent.EventData != null &&
                            logEvent.EventData.ContainsKey("value") &&
                            (logEvent.EventData["value"] as string)?.StartsWith("Version: ") == true) {
                            state(Test.TestState.Passed);
                        } else {
                            state(Test.TestState.Pending);
                        }
                    }),

                TestBuilder.Build("Store Current Deep Link Path", this)
                    .ExcludeWebGL()
                    .WhenStarted((Action<Test.TestState> state) => {
                        // We wait for a few seconds to allow the new attribution to kick in.
                        // This is really a hack, and in no way good.
                        StartCoroutine(Coroutine.DoAfterSeconds(5.0f,() => {
                            this.LaunchedFromDeepLinkPath = "fake_deep_link_path";
                            Debug.Log("Storing deep link: " + this.LaunchedFromDeepLinkPath);
                            this.globalContext["lastDeepLink"] = this.LaunchedFromDeepLinkPath;
                            state(Test.TestState.Passed);
                        }));
                    }),

                // This should be the last test in the list, just to keep it easy
                TestBuilder.Build("Re-Identify User with New User Id", this)
                    .ExcludeWebGL()
                    .WhenStarted((Action<Test.TestState> state) => {
                        this.testContext["updatedUserId"] = "re-identify-test-" + this.teakInterface.TeakUserId;
                        Teak.Instance.IdentifyUser(this.testContext["updatedUserId"] as string, null, null);
                        state(Test.TestState.Passed);
                    })
                    .ExpectLogEvent((TeakLogEvent logEvent, Action<Test.TestState> state) => {
                        // A users.json still in flight for the previous id can land here first, so only
                        // the request for the new id decides; a true miss falls to the watchdog.
                        Dictionary<string, object> payload = UsersJsonRequestPayload(logEvent);
                        if (payload != null && (this.testContext["updatedUserId"] as string).Equals(payload.GetValueOrDefault("api_key") as string)) {
                            Debug.Log(logEvent);
                            state(Test.TestState.Passed);
                        } else {
                            state(Test.TestState.Pending);
                        }
                    })
                    .WhenFinished(() => {
                        Teak.Instance.IdentifyUser(this.teakInterface.TeakUserId, null, null);
                    }),

                TestBuilder.Build("Ensure re-identifying the user didn't re-run deep links", this)
                    .ExcludeWebGL()
                    .WhenStarted((Action<Test.TestState> state) => {
                        StartCoroutine(Coroutine.DoAfterSeconds(5.0f, () => {
                            Debug.Log("Current deep link: " + this.LaunchedFromDeepLinkPath);
                            if (this.LaunchedFromDeepLinkPath.Equals(this.globalContext["lastDeepLink"] as string)) {
                                state(Test.TestState.Passed);
                            } else {
                                state(Test.TestState.Failed);
                            }
                        }));
                    }),

                TestBuilder.Build("Logout", this)
                    .ExcludeWebGL()
                    .WhenStarted((Action<Test.TestState> state) => {
                        Teak.Instance.Logout();
                        state(Test.TestState.Passed);
                    })
                    .ExpectLogEvent((TeakLogEvent logEvent, Action<Test.TestState> state) => {
                        if ("session.state".Equals(logEvent.EventType) &&
                            "Expired".Equals(logEvent.EventData["state"] as string)) {
                            state(Test.TestState.Passed);
                        } else {
                            state(Test.TestState.Pending);
                        }
                    })
#endif // !TEAK_NOT_AVAILABLE
            };
#if (UNITY_IOS || UNITY_ANDROID) && !TEAK_NOT_AVAILABLE
            if (RunnerConfig.Can("upgrade")) {
                tests.Insert(tests.FindIndex(t => t.Name == "Push Notification Permission") + 1, this.UpgradeTest());
            }
#endif
#if UNITY_IOS && !TEAK_NOT_AVAILABLE
            tests.InsertRange(tests.FindIndex(t => t.Name == "Resume After Kill") + 1, this.LinkTests());
#endif
#if (UNITY_IOS || UNITY_ANDROID) && !TEAK_NOT_AVAILABLE
            tests.InsertRange(tests.FindIndex(t => t.Name == "Notification with Emoji") + 1, this.NotificationRewardTests());
#endif
#if (UNITY_IOS || UNITY_ANDROID) && !UNITY_EDITOR && !TEAK_NOT_AVAILABLE
            // After the attribute tests, which read and write the same profile number.
            tests.InsertRange(tests.FindIndex(t => t.Name == "Profile Sequence Increments") + 1, this.SuiteRowTests());
#endif
#if UNITY_IOS && !UNITY_EDITOR && !TEAK_NOT_AVAILABLE
            tests.InsertRange(tests.FindIndex(t => t.Name == "Trigger SDK Exception (Sentry breadcrumbs)"), this.PurchaseTests());
#endif
#if UNITY_ANDROID && !UNITY_EDITOR && !TEAK_NOT_AVAILABLE && UNITY_PURCHASING_V5 && !AMAZON
            tests.InsertRange(tests.FindIndex(t => t.Name == "Trigger SDK Exception (Sentry breadcrumbs)"), this.PurchaseTests());
#endif
            return tests;
        }
    }

    // Different in every process, so a test can tell a relaunch from the same launch.
    static readonly string LaunchId = Guid.NewGuid().ToString("N");

#if !TEAK_NOT_AVAILABLE
    /// <summary>The payload of a users.json request.send log event, or null for any other event.</summary>
    static Dictionary<string, object> UsersJsonRequestPayload(TeakLogEvent logEvent) {
        return RequestPayload(logEvent, "/users.json");
    }

    /// <summary>The payload of a request.send log event for the given endpoint, or null for any other event.</summary>
    static Dictionary<string, object> RequestPayload(TeakLogEvent logEvent, params string[] endpoints) {
        if (!"request.send".Equals(logEvent.EventType) || logEvent.EventData == null) {
            return null;
        }
        string endpoint = logEvent.EventData.GetValueOrDefault("endpoint") as string;
        if (endpoint == null || !endpoints.Any(e => endpoint.EndsWith(e))) {
            return null;
        }
        return logEvent.EventData.GetValueOrDefault("payload") as Dictionary<string, object>;
    }

    // Whole quantities arrive as integers and fractional ones as doubles. A string fails: it means
    // something parsed or formatted the number with a culture.
    static bool IsNumberEqualTo(object value, double expected) {
        return (value is double || value is long || value is int) &&
               Convert.ToDouble(value, CultureInfo.InvariantCulture) == expected;
    }

    static string DescribeNumber(object value) {
        return value == null ? "(missing)" : Convert.ToString(value, CultureInfo.InvariantCulture) + " (" + value.GetType().Name + ")";
    }

    /// <summary>Fails the running test now with a reason, rather than at the watchdog.</summary>
    void FailCurrentTest(string reason) {
        if (this.testEnumerator != null) {
            this.testEnumerator.Current.ForceFailure(reason);
        }
    }

#if !UNITY_EDITOR
    // Must exist on the dashboard: Teak drops attributes it doesn't already know. The values are
    // whole numbers, so they read back exactly after native's JSON round trip.
    const string ProfileSeqAttribute = "automated_test_number";

    // Both sends have to fit in the test watchdog.
    const float ProfileSendTimeoutSeconds = 25.0f;

    // Watches Teak's request.send log events for /me/profile:
    //   1. Set automated_test_number to a random V and wait for the request carrying it; its
    //      profile_seq is S.
    //   2. Set V+1 only now, so it goes out in its own request, and wait for that one.
    //   3. Its profile_seq must be S+1. A missing profile_seq fails.
    // Requests carrying other values, and retries of one already seen, are ignored.
    IEnumerator ProfileSeqIncrements(Action<Test.TestState> state) {
        Dictionary<double, long?> sent = new Dictionary<double, long?>();
        Action<Dictionary<string, object>> onLogEvent = (Dictionary<string, object> json) => {
            Dictionary<string, object> payload = RequestPayload(new TeakLogEvent(json), "/me/profile");
            Dictionary<string, object> numbers = payload == null ? null : payload.GetValueOrDefault("number_attributes") as Dictionary<string, object>;
            object raw = numbers == null ? null : numbers.GetValueOrDefault(ProfileSeqAttribute);
            if (raw == null) {
                return;
            }
            double sentValue = Convert.ToDouble(raw, CultureInfo.InvariantCulture);
            object seqRaw = payload.GetValueOrDefault("profile_seq");
            Debug.Log("[TestDriver] /me/profile " + ProfileSeqAttribute + "=" + DescribeNumber(raw) + " profile_seq=" + DescribeNumber(seqRaw));
            if (!sent.ContainsKey(sentValue)) {
                sent[sentValue] = seqRaw == null ? (long?) null : Convert.ToInt64(seqRaw, CultureInfo.InvariantCulture);
            }
        };
        Teak.Instance.OnLogEvent += onLogEvent;
        long? first = null, seq = null;
        double value = UnityEngine.Random.Range(100000, 1000000);

        Teak.Instance.SetNumericAttribute(ProfileSeqAttribute, value);
        yield return this.WaitForProfileSend(sent, value);
        string failure = this.ProfileSendFailure(sent, value, out first);
        if (failure == null) {
            value += 1;
            Teak.Instance.SetNumericAttribute(ProfileSeqAttribute, value);
            yield return this.WaitForProfileSend(sent, value);
            failure = this.ProfileSendFailure(sent, value, out seq);
        }
        if (failure == null) {
            Debug.Log("[TestDriver] profile_seq " + seq + ", expected " + (first + 1));
            if (seq != first + 1) {
                failure = "profile_seq " + seq + ", expected " + (first + 1);
            }
        }

        Teak.Instance.OnLogEvent -= onLogEvent;
        if (failure != null) {
            UnityEngine.Debug.LogError("[TestDriver] " + failure);
        }
        // Reported through state rather than FailCurrentTest: if the watchdog has already moved on,
        // this must not fail whichever test is running now.
        state(failure == null ? Test.TestState.Passed : Test.TestState.Failed);
    }

    string ProfileSendFailure(Dictionary<double, long?> sent, double value, out long? seq) {
        if (!sent.TryGetValue(value, out seq)) {
            return "no /me/profile request carried " + ProfileSeqAttribute + "=" + value + " within " + ProfileSendTimeoutSeconds + "s";
        }
        return seq == null ? "/me/profile carried no profile_seq" : null;
    }

    IEnumerator WaitForProfileSend(Dictionary<double, long?> sent, double value) {
        float deadline = UnityEngine.Time.realtimeSinceStartup + ProfileSendTimeoutSeconds;
        while (!sent.ContainsKey(value) && UnityEngine.Time.realtimeSinceStartup < deadline) {
            yield return null;
        }
    }
#endif // !UNITY_EDITOR

#if UNITY_ANDROID && !UNITY_EDITOR
    // script/android-suite knows this test by name.
    const string RedisplayTestName = "Re-displayed Animated Notification Opens Game";

    // Teak re-posts an animated notification after the screen turns off, and a tap on the re-posted
    // one has to open the game. Below API 31 this test skips itself. test_animated_small is on the
    // dashboard, an Android creative with video media small enough for Android to show animated. During
    // this test the runner turns the screen off when the notification displays, waits for Teak to
    // re-post it, then wakes the device and taps it.
    Test RedisplayedAnimatedNotificationTest() {
        if (this.AndroidAPILevel < 31) {
            return TestBuilder.Build(RedisplayTestName, this)
                .WhenStarted((Action<Test.TestState> state) => {
                    Debug.Log("[Test Driver] skipped " + RedisplayTestName + ": Android API " + this.AndroidAPILevel + ", this test runs on 31+");
                    state(Test.TestState.Passed);
                });
        }

        return TestBuilder.Build(RedisplayTestName, this)
            .ScheduleBackgroundNotification("test_animated_small")
            .ExpectLogEvent((TeakLogEvent logEvent, Action<Test.TestState> state) => {
                // The first notification displayed in this test is the one scheduled.
                if ("notification.display".Equals(logEvent.EventType) && !this.testContext.ContainsKey("redisplayTeakNotifId") && TeakNotifId(logEvent.EventData) != null) {
                    this.testContext["redisplayTeakNotifId"] = TeakNotifId(logEvent.EventData);
                    state(Test.TestState.Pending);
                    return;
                }
                string expected = this.testContext.GetValueOrDefault("redisplayTeakNotifId") as string;
                if (expected != null && "notification.animation.redisplay".Equals(logEvent.EventType) && expected.Equals(TeakNotifId(logEvent.EventData))) {
                    Debug.Log("[Test Driver] re-displayed " + expected);
                    this.testContext["redisplaySeen"] = true;
                    state(Test.TestState.Passed);
                    return;
                }
                // Opened from the notification with no re-display first: nothing re-posted it.
                Dictionary<string, object> payload = UsersJsonRequestPayload(logEvent);
                object attributed = payload == null ? null : payload.GetValueOrDefault("teak_notif_id");
                if (expected != null && !this.testContext.ContainsKey("redisplaySeen") && attributed != null && expected.Equals(Convert.ToString(attributed, CultureInfo.InvariantCulture))) {
                    UnityEngine.Debug.LogError("[Test Driver] " + expected + " opened the game without being re-displayed");
                    state(Test.TestState.Failed);
                    return;
                }
                state(Test.TestState.Pending);
            });
    }

    static string TeakNotifId(Dictionary<string, object> eventData) {
        object id = eventData == null ? null : eventData.GetValueOrDefault("teakNotifId");
        return id == null ? null : Convert.ToString(id, CultureInfo.InvariantCulture);
    }
#endif // UNITY_ANDROID && !UNITY_EDITOR

    const string DecimalPersonalizationKey = "cleanroom_decimal";

    Dictionary<string, object> DecimalPersonalizationData {
        get { return new Dictionary<string, object> { { DecimalPersonalizationKey, 0.1 } }; }
    }

    // On the dashboard, with a reward bundle of 0.1 coins and 1000 newcoins. Fractional quantities need
    // the game's decimal rewards feature.
    const string DecimalRewardSchedule = "test_decimal_reward";

    // Identify requests that don't carry an email (e.g. the earlier push-token refresh) aren't the
    // one under test, so they stay Pending rather than throwing on a missing key.
    void ReIdentifyWithEmailLogPredicate(TeakLogEvent logEvent, Action<Test.TestState> state) {
        Dictionary<string, object> payload = UsersJsonRequestPayload(logEvent);
        if (payload == null || payload.GetValueOrDefault("email") == null) {
            state(Test.TestState.Pending);
            return;
        }

        Debug.Log(logEvent);
        object doNotTrack = payload.GetValueOrDefault("do_not_track_event");
        bool passed = this.teakInterface.TeakUserId.Equals(payload.GetValueOrDefault("api_key") as string) &&
                      (this.testContext["userEmail"] as string).Equals(payload["email"] as string) &&
                      doNotTrack is bool && (bool)doNotTrack;
        Debug.Log(passed ? "Re-Identify Passed" : "Re-Identify Failed");
        state(passed ? Test.TestState.Passed : Test.TestState.Failed);
    }

    // A user data reply from before the email was registered can arrive first, so wait for one that
    // shows the email channel before judging it.
    void ReIdentifyWithEmailUserDataPredicate(object obj, Action<Test.TestState> state) {
#if TEAK_4_2_OR_NEWER
        Teak.UserData userData = obj as Teak.UserData;
        Debug.Log(userData.EmailStatus.State);
        if (userData.EmailStatus.State != Teak.Channel.State.Available && userData.EmailStatus.State != Teak.Channel.State.OptIn) {
            state(Test.TestState.Pending);
            return;
        }

        bool passed = userData.PushStatus.State == Teak.Channel.State.OptIn
#if TEAK_4_3_OR_NEWER
                      && userData.EmailStatus["teak"] == Teak.Channel.State.OptIn
                      && userData.PushStatus["teak"] == Teak.Channel.State.OptIn
#endif // TEAK_4_3_OR_NEWER
                      ;
        state(passed ? Test.TestState.Passed : Test.TestState.Failed);
#endif // TEAK_4_2_OR_NEWER
    }
#endif // !TEAK_NOT_AVAILABLE
}
