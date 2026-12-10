using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

// What the host runner (script/ios-suite, script/android-suite) can do during this run, and the run's
// id. The runner passes them at launch, in the environment on iOS and as intent extras on Android:
//
//   TEAK_CLEANROOM_RUNNER / teak_cleanroom_runner = <capability>,...   e.g. "kill"
//   TEAK_CLEANROOM_RUN_ID / teak_cleanroom_run_id = <id>   added to the player id, so each run is a new player
//
// A launch the runner didn't make (a tap after a kill) passes neither, so a launch that resumes a test
// reads them back from files in runner-state under the app's data directory. Any other launch takes
// only what it was passed: an app run by hand after a runner run gets no capabilities, and its tests
// that need one skip.
//
// Files, because upgrade mode kills the app and installs a new build over it at once: kept in
// PlayerPrefs, the new build found nothing saved on two of the three installs one run made. A file is
// written before the handoff line goes out.
static class RunnerConfig {
    const string CapabilitiesVariable = "TEAK_CLEANROOM_RUNNER";
    const string CapabilitiesExtra = "teak_cleanroom_runner";
    const string RunIdVariable = "TEAK_CLEANROOM_RUN_ID";
    const string RunIdExtra = "teak_cleanroom_run_id";
    const string CapabilitiesKey = "capabilities";
    const string RunIdKey = "run-id";

    // The test a handoff left off in, saved just before the runner is asked to act.
    public const string ResumeNameKey = "resume-name";
    public const string ResumeIndexKey = "resume-index";
    public const string ResumeContextKey = "resume-context";

    static bool loaded;
    static readonly HashSet<string> capabilities = new HashSet<string>();
    static string runId;

    public static bool Resuming {
        get { return Read(ResumeNameKey) != null; }
    }

    static string StatePath(string key) {
        return Path.Combine(Application.persistentDataPath, "runner-state", key);
    }

    /// <summary>Saves value under key, replacing the whole file in one move.</summary>
    public static void Write(string key, string value) {
        string path = StatePath(key);
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        File.WriteAllText(path + ".tmp", value);
        File.Delete(path);
        File.Move(path + ".tmp", path);
    }

    /// <summary>The value saved under key, or null.</summary>
    public static string Read(string key) {
        string path = StatePath(key);
        return File.Exists(path) ? File.ReadAllText(path) : null;
    }

    public static void Delete(string key) {
        File.Delete(StatePath(key));
    }

    /// <summary>
    /// A value the launch passed: the environment variable on iOS, the intent extra on Android. Null
    /// when the launch didn't pass it.
    /// </summary>
    public static string LaunchValue(string environmentVariable, string intentExtra) {
#if UNITY_ANDROID && !UNITY_EDITOR
        using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
        using (var activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
        using (var intent = activity.Call<AndroidJavaObject>("getIntent")) {
            return intent.Call<string>("getStringExtra", intentExtra);
        }
#else
        return Environment.GetEnvironmentVariable(environmentVariable);
#endif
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

        string caps = LaunchValue(CapabilitiesVariable, CapabilitiesExtra);
        string id = LaunchValue(RunIdVariable, RunIdExtra);
        if (caps == null && id == null && Resuming) {
            caps = Read(CapabilitiesKey) ?? "";
            id = Read(RunIdKey) ?? "";
        } else {
            Write(CapabilitiesKey, caps ?? "");
            Write(RunIdKey, id ?? "");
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
