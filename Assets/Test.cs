#if !TEAK_NOT_AVAILABLE
using MiniJSON.Teak;
#endif

using System;
using System.Linq;
using System.Collections;
using System.Collections.Generic;

class Test {
    public enum TestState {
        Pending,
        Passed,
        Failed,
        Running,
        Skipped
    }

    public string Name { get; set; }
    public TestState Status { get; set; }
    public HashSet<UnityEngine.RuntimePlatform> ExcludedPlatforms { get; set; }
    public int OnRewardCalls { get; set; }

    /// <summary>
    /// What this test asks the runner (script/ios-suite) to do once it has begun, or null.
    /// </summary>
    public string RunnerAction { get; set; }

    /// <summary>The runner action kills the app; the test carries on in Resume() after the relaunch.</summary>
    public bool Relaunches { get; set; }

    /// <summary>The runner capability the test needs, or null. Without it the test is skipped.</summary>
    public string RequiredCapability { get; set; }

    /// <summary>Seconds before the watchdog fails the test, or 0 for the suite's default.</summary>
    public float TimeoutSeconds { get; set; }

    /// <summary>Set by TestDriver: asks the runner for this test's action, saving the suite's place first when it relaunches.</summary>
    public Action<Test> OnHandoff { get; set; }

    // State, this could probably be done better
    private TestState began, resumed, background, reward, deepLink, launchedFromNotification, foregroundNotification,
        logEvent, postLaunchSummary, userData;

    // Guards OnResult against double-firing (e.g. the watchdog's ForceTimeout racing a late real
    // callback) and backs the IsComplete check the per-test watchdog relies on.
    private bool resultReported = false;

    /// <summary>True once this test has reported a result (passed, failed, or timed out).</summary>
    public bool IsComplete {
        get { return this.resultReported; }
    }

    /// <summary>
    /// Every sub-state, named, so a timeout can report which ones were still pending.
    /// </summary>
    private KeyValuePair<string, TestState>[] NamedStates {
        get {
            return new KeyValuePair<string, TestState>[] {
                new KeyValuePair<string, TestState>("began", this.began),
                new KeyValuePair<string, TestState>("resumed", this.resumed),
                new KeyValuePair<string, TestState>("background", this.background),
                new KeyValuePair<string, TestState>("reward", this.reward),
                new KeyValuePair<string, TestState>("deepLink", this.deepLink),
                new KeyValuePair<string, TestState>("launchedFromNotification", this.launchedFromNotification),
                new KeyValuePair<string, TestState>("foregroundNotification", this.foregroundNotification),
                new KeyValuePair<string, TestState>("logEvent", this.logEvent),
                new KeyValuePair<string, TestState>("postLaunchSummary", this.postLaunchSummary),
                new KeyValuePair<string, TestState>("userData", this.userData)
            };
        }
    }

    private IEnumerable<TestState> AllStates {
        get { return this.NamedStates.Select(pair => pair.Value); }
    }

    // Teak Events
#if !TEAK_NOT_AVAILABLE
    public Action<TeakReward, Action<TestState>> OnReward { get; set; }
    public Action<Dictionary<string, object>, Action<TestState>> OnDeepLink { get; set; }
    public Action<TeakNotification, Action<TestState>> OnLaunchedFromNotification { get; set; }
    public Action<TeakNotification, Action<TestState>> OnForegroundNotification { get; set; }
    public Action<TeakLogEvent, Action<TestState>> OnLogEvent { get; set; }
#if TEAK_4_1_OR_NEWER
    public Action<TeakPostLaunchSummary, Action<TestState>> OnPostLaunchSummary { get; set; }
#endif // TEAK_4_1_OR_NEWER
#if TEAK_4_2_OR_NEWER
    public Action<Teak.UserData, Action<TestState>> OnUserData {get; set; }
#endif // TEAK_4_2_OR_NEWER
#endif

    // Test Lifecycle
    public Action<Action<TestState>> OnBegin { get; set; }
    public Action<Action<TestState>> OnResumed { get; set; }
    public Action<Action<TestState>> OnComplete { get; set; }
    public Action<Action<TestState>> OnBackground { get; set; }
    public Action OnResult { get; set; }

    /////
    // Test lifecycle
    private void ResetTest() {
        this.Status = TestState.Pending;
        this.resultReported = false;

        this.began = TestState.Pending;
        // Pending until the relaunch, so the test can't finish before the runner has acted.
        this.resumed = this.Relaunches ? TestState.Pending : TestState.Passed;
        this.background = this.OnBackground == null ? TestState.Passed : TestState.Pending;
#if !TEAK_NOT_AVAILABLE
        this.reward = (this.OnReward == null ? TestState.Passed : TestState.Pending);
        this.deepLink = (this.OnDeepLink == null ? TestState.Passed : TestState.Pending);
        this.launchedFromNotification = (this.OnLaunchedFromNotification == null ? TestState.Passed : TestState.Pending);
#if TEAK_4_1_OR_NEWER
        this.postLaunchSummary = (this.OnPostLaunchSummary == null ? TestState.Passed : TestState.Pending);
#else
        this.postLaunchSummary = TestState.Passed;
#endif // TEAK_4_1_OR_NEWER

#if TEAK_4_2_OR_NEWER
        this.userData = (this.OnUserData == null ? TestState.Passed : TestState.Pending);
#else
        this.userData = TestState.Passed;
#endif // TEAK_4_2_OR_NEWER

#if UNITY_WEBGL
        this.foregroundNotification = TestState.Passed;
        this.logEvent = TestState.Passed;
#else
        this.foregroundNotification = (this.OnForegroundNotification == null ? TestState.Passed : TestState.Pending);
        this.logEvent = (this.OnLogEvent == null ? TestState.Passed : TestState.Pending);
#endif // UNITY_WEBGL
#endif // !TEAK_NOT_AVAILABLE
    }

    public void Begin() {
        UnityEngine.Debug.LogFormat(UnityEngine.LogType.Log, UnityEngine.LogOption.NoStacktrace, null, "[Test Driver] begin {0}", this.Name);
        this.ResetTest();
        this.Status = TestState.Running;
        // An action that leaves the app running is asked for up front, so the test can wait on it;
        // one that kills it, once the test's first part has passed.
        if (this.RunnerAction != null && !this.Relaunches && this.OnHandoff != null) {
            this.OnHandoff(this);
        }
        this.EvaluatePredicate(this.OnBegin, (TestState state) => {
            this.began = state;
            if (state == TestState.Passed && this.RunnerAction != null && this.Relaunches && this.OnHandoff != null) {
                this.OnHandoff(this);
            }
        });
    }

    /// <summary>
    /// Carries on after the relaunch a handoff asked for. Expectations start over, so only what this
    /// launch sees counts.
    /// </summary>
    public void Resume() {
        UnityEngine.Debug.LogFormat(UnityEngine.LogType.Log, UnityEngine.LogOption.NoStacktrace, null, "[Test Driver] resumed {0}", this.Name);
        this.ResetTest();
        this.Status = TestState.Running;
        this.began = TestState.Passed;
        this.EvaluatePredicate(this.OnResumed, (TestState state) => {
            this.resumed = state;
        });
    }

    /// <summary>Reports the test skipped, without running it.</summary>
    public void Skip(string reason) {
        UnityEngine.Debug.LogFormat(UnityEngine.LogType.Log, UnityEngine.LogOption.NoStacktrace, null, "[Test Driver] begin {0}", this.Name);
        this.Status = TestState.Skipped;
        this.resultReported = true;
        UnityEngine.Debug.Log("[Test Driver] result " + this.Name + ": Skipped (" + reason + ")");
        if (this.OnResult != null) {
            this.OnResult();
        }
    }

    public void Background() {
        this.EvaluatePredicate(this.OnBackground, (TestState state) => {
            this.background = state;
        });
    }

    /////
    // Helpers
    private void EvaluatePredicate(Action<Action<TestState>> predicate, Action<TestState> state) {
        if (predicate != null) {
            predicate((TestState newState) => {
                state(newState);
                this.ProcessState();
            });
        } else {
            state(TestState.Passed);
            this.ProcessState();
        }
    }

    private void EvaluatePredicate<T>(Action<T, Action<TestState>> predicate, T val, Action<TestState> state) {
        if (predicate != null) {
            predicate(val, (TestState newState) => {
                state(newState);
                this.ProcessState();
            });
        } else {
            state(TestState.Passed);
            this.ProcessState();
        }
    }

    private void ProcessState() {
        bool allRun = this.AllStates.All(state => state != TestState.Pending);
        if (allRun) {
            TestState onCompleteState = TestState.Passed;
            if (this.OnComplete != null) {
                this.OnComplete((TestState state) => {
                    onCompleteState = state;
                });
            }

            bool allPassed = this.AllStates.All(state => state == TestState.Passed) &&
                (onCompleteState == TestState.Passed);

            this.Status = allPassed ? TestState.Passed : TestState.Failed;

            this.ReportResult();
        }
    }

    /// <summary>
    /// Called by the TestDriver watchdog when a test exceeds its time budget. Fails the test so
    /// the suite can advance, unless it has already reported a result.
    /// </summary>
    public void ForceTimeout() {
        this.ForceFailure("still pending: " + string.Join(", ", this.PendingStateNames));
    }

    /// <summary>
    /// Fails the test now, unless it has already reported a result.
    /// </summary>
    public void ForceFailure(string reason) {
        if (this.resultReported) {
            return;
        }
        UnityEngine.Debug.LogError("[Test Driver] " + this.Name + " " + reason);
        this.Status = TestState.Failed;
        this.ReportResult();
    }

    private IEnumerable<string> PendingStateNames {
        get { return this.NamedStates.Where(pair => pair.Value == TestState.Pending).Select(pair => pair.Key); }
    }

    private void ReportResult() {
        if (this.resultReported) {
            return;
        }
        this.resultReported = true;
        UnityEngine.Debug.Log("[Test Driver] result " + this.Name + ": " + this.Status);
        if (this.OnResult != null) {
            this.OnResult();
        }
    }

    /////
    // Teak hooks
#if !TEAK_NOT_AVAILABLE
    public void DeepLink(Dictionary<string, object> parameters) {
        this.EvaluatePredicate(this.OnDeepLink, parameters, (TestState state) => {
            this.deepLink = state;
        });
    }

    public void Reward(TeakReward reward) {
        this.EvaluatePredicate(this.OnReward, reward, (TestState state) => {
            this.reward = state;
        });
    }

    public void LaunchedFromNotification(TeakNotification notification) {
        this.EvaluatePredicate(this.OnLaunchedFromNotification, notification, (TestState state) => {
            this.launchedFromNotification = state;
        });
    }

    public void ForegroundNotification(TeakNotification notification) {
        this.EvaluatePredicate(this.OnForegroundNotification, notification, (TestState state) => {
            this.foregroundNotification = state;
        });
    }

    public void LogEvent(TeakLogEvent logEvent) {
        this.EvaluatePredicate(this.OnLogEvent, logEvent, (TestState state) => {
            // Only assign when it changes from Pending to not pending
            this.logEvent = this.logEvent == TestState.Pending ? state : this.logEvent;
        });
    }

#if TEAK_4_1_OR_NEWER
    public void PostLaunchSummary(TeakPostLaunchSummary postLaunchSummary) {
        this.EvaluatePredicate(this.OnPostLaunchSummary, postLaunchSummary, (TestState state) => {
            this.postLaunchSummary = state;
        });
    }
#endif // TEAK_4_1_OR_NEWER

#if TEAK_4_2_OR_NEWER
    public void UserData(Teak.UserData userData) {
        this.EvaluatePredicate(this.OnUserData, userData, (TestState state) => {
            // Same first-decision-wins rule as LogEvent: a later reply can't overwrite a verdict.
            this.userData = this.userData == TestState.Pending ? state : this.userData;
        });
    }
#endif // TEAK_4_2_OR_NEWER

#endif
}
