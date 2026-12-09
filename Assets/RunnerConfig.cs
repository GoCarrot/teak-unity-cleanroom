using System;
using System.Collections.Generic;
using UnityEngine;

// What the host runner (script/ios-suite) can do during this run, and the run's id. The runner sets
// them at launch:
//
//   TEAK_CLEANROOM_RUNNER=<capability>,...   e.g. "kill"
//   TEAK_CLEANROOM_RUN_ID=<id>              added to the player id, so each run is a new player
//
// A launch the runner didn't make (a tap after a kill) has no environment, so a launch that resumes a
// test reads them back from PlayerPrefs. Any other launch takes only its own environment: an app run
// by hand after a runner run gets no capabilities, and its tests that need one skip.
static class RunnerConfig {
    const string CapabilitiesVariable = "TEAK_CLEANROOM_RUNNER";
    const string RunIdVariable = "TEAK_CLEANROOM_RUN_ID";
    const string CapabilitiesKey = "RunnerCapabilities";
    const string RunIdKey = "RunnerRunId";

    // The test a handoff left off in, saved just before the runner is asked to act.
    public const string ResumeNameKey = "ResumeTestName";
    public const string ResumeIndexKey = "ResumeTestIndex";
    public const string ResumeContextKey = "ResumeTestContext";

    static bool loaded;
    static readonly HashSet<string> capabilities = new HashSet<string>();
    static string runId;

    public static bool Resuming {
        get { return PlayerPrefs.HasKey(ResumeNameKey); }
    }

    public static bool Can(string capability) {
        Load();
        return capabilities.Contains(capability);
    }

    /// <summary>The run's id, or null when the runner didn't give one.</summary>
    public static string RunId {
        get {
            Load();
            return runId;
        }
    }

    static void Load() {
        if (loaded) {
            return;
        }
        loaded = true;

        string caps = Environment.GetEnvironmentVariable(CapabilitiesVariable);
        string id = Environment.GetEnvironmentVariable(RunIdVariable);
        if (caps == null && id == null && Resuming) {
            caps = PlayerPrefs.GetString(CapabilitiesKey, "");
            id = PlayerPrefs.GetString(RunIdKey, "");
        } else {
            PlayerPrefs.SetString(CapabilitiesKey, caps ?? "");
            PlayerPrefs.SetString(RunIdKey, id ?? "");
            PlayerPrefs.Save();
        }

        foreach (string capability in (caps ?? "").Split(',')) {
            if (capability.Trim().Length > 0) {
                capabilities.Add(capability.Trim());
            }
        }
        runId = string.IsNullOrEmpty(id) ? null : id;
        Debug.LogFormat(LogType.Log, LogOption.NoStacktrace, null, "[Test Driver] capabilities [{0}] run {1}",
                        string.Join(",", capabilities), runId ?? "(none)");
    }
}
