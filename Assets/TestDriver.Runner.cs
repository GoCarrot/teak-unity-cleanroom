using UnityEngine;

using System;
using System.Collections.Generic;
using System.IO;

#if !TEAK_NOT_AVAILABLE
using MiniJSON.Teak;
#endif

// What passes between the suite and its host runner (script/ios-suite, script/android-suite).
//
// script/ios-suite reads the app's "[Test Driver]" lines from Documents/test-driver.log, not the
// console: after a kill the app comes back from a tap, with no console attached. The file starts over
// each launch unless the launch resumes a test. script/android-suite reads them from logcat, which
// every process of the app writes to.
//
// A test that needs the runner to act logs
//
//   [Test Driver] runner <action> <args>
//
// after saving the suite's place. When the action kills the app, the next launch logs
//
//   [Test Driver] resumed <test name>
//
// in place of the test list, and the test carries on from there.
public partial class TestDriver {
    private const string RunLogFileName = "test-driver.log";
    private static readonly object runLogLock = new object();
    private string runLogPath;

    private void OpenRunLog() {
        this.runLogPath = Path.Combine(Application.persistentDataPath, RunLogFileName);
        if (!RunnerConfig.Resuming) {
            File.WriteAllText(this.runLogPath, "");
        }
        Application.logMessageReceivedThreaded += this.WriteRunLog;
    }

    void OnDestroy() {
        Application.logMessageReceivedThreaded -= this.WriteRunLog;
    }

    private void WriteRunLog(string message, string stackTrace, LogType type) {
        int at = message == null ? -1 : message.IndexOf("[Test Driver]", StringComparison.Ordinal);
        if (at < 0) {
            return;
        }
        string line = message.Substring(at).Replace('\n', ' ').Replace('\r', ' ') + "\n";
        lock (runLogLock) {
            File.AppendAllText(this.runLogPath, line);
        }
    }

    // Asks the runner to act. For an action that kills the app, saves where the suite is first: the
    // runner may kill it as soon as it reads the line.
    private void HandOff(Test test) {
#if !TEAK_NOT_AVAILABLE
        if (test.Relaunches) {
            RunnerConfig.Write(RunnerConfig.ResumeIndexKey, this.currentTestIndex.ToString());
            RunnerConfig.Write(RunnerConfig.ResumeContextKey, Json.Serialize(this.testContext));
            // Last, since its presence is what marks a resume.
            RunnerConfig.Write(RunnerConfig.ResumeNameKey, test.Name);
        }
#endif
        // The time goes with it, so a runner that reads the line late can still count a delay from here.
        Debug.LogFormat(LogType.Log, LogOption.NoStacktrace, null, "[Test Driver] runner {0} at={1}", test.RunnerAction,
                        DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
    }

    /// <summary>
    /// Picks up the test a handoff left off in, without beginning any test before it. False when no
    /// handoff was saved, or the saved place doesn't match this build's test list.
    /// </summary>
    private bool ResumeSavedTest() {
        if (!RunnerConfig.Resuming) {
            return false;
        }
        string name = RunnerConfig.Read(RunnerConfig.ResumeNameKey);
        int index;
        if (!int.TryParse(RunnerConfig.Read(RunnerConfig.ResumeIndexKey), out index)) {
            index = -1;
        }
        string context = RunnerConfig.Read(RunnerConfig.ResumeContextKey) ?? "{}";
        // Cleared now, so a crash in the resumed test can't resume it again.
        RunnerConfig.Delete(RunnerConfig.ResumeNameKey);
        RunnerConfig.Delete(RunnerConfig.ResumeIndexKey);
        RunnerConfig.Delete(RunnerConfig.ResumeContextKey);

        this.testList = this.MasterTestList.FindAll(e => !e.ExcludedPlatforms.Contains(Application.platform));
        if (index < 0 || index >= this.testList.Count || this.testList[index].Name != name) {
            Debug.LogError("[Test Driver] can't resume \"" + name + "\" at " + index + ", it isn't in this build's test list there");
            return false;
        }

        // An upgraded build's list can have tests the first build's didn't, so the runner reads it again.
        this.LogTestList("tests after resume");
        this.testEnumerator = this.testList.GetEnumerator();
        for (int i = 0; i <= index; i++) {
            this.testEnumerator.MoveNext();
        }
        this.currentTestIndex = index;
#if !TEAK_NOT_AVAILABLE
        this.testContext = Json.Deserialize(context) as Dictionary<string, object> ?? new Dictionary<string, object>();
#endif
        return true;
    }

    // Starts the resumed test once Teak's callbacks are attached, then identifies the user: Teak
    // reports the launch only after identify.
    private void StartResumedTest() {
        Test current = this.testEnumerator.Current;
        current.OnHandoff = this.HandOff;
        this.testTimeoutCoroutine = this.StartCoroutine(this.TestWatchdog(current));
        current.Resume();
#if TEAK_4_2_OR_NEWER && !TEAK_NOT_AVAILABLE
        Teak.Instance.IdentifyUser(this.teakInterface.TeakUserId, new Teak.UserConfiguration {});
#endif
        this.SetupUI();
    }
}
