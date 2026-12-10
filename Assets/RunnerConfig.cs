using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

// What the host runner (script/ios-suite) can do during this run, and the run's id. The runner sets
// them at launch:
//
//   TEAK_CLEANROOM_RUNNER=<capability>,...   e.g. "kill"
//   TEAK_CLEANROOM_RUN_ID=<id>              added to the player id, so each run is a new player
//
// A launch the runner didn't make (a tap after a kill) has no environment, so a launch that resumes a
// test reads them back from files in Documents/runner-state. Any other launch takes only its own
// environment: an app run by hand after a runner run gets no capabilities, and its tests that need one
// skip.
//
// Files, because upgrade mode kills the app and installs a new build over it at once: kept in
// PlayerPrefs, the new build found nothing saved on two of the three installs one run made. A file is
// written before the handoff line goes out.
static class RunnerConfig {
    const string CapabilitiesVariable = "TEAK_CLEANROOM_RUNNER";
    const string RunIdVariable = "TEAK_CLEANROOM_RUN_ID";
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
