using UnityEngine;

using System;
using System.Collections;
using System.Runtime.InteropServices;

// One scripted action per launch, for checks a host script has to time from outside: the host picks
// the action at launch, then cuts the network or kills the app and reads the player's profile.
//
//   <action>:<number>:<seconds>
//
//   set             set automated_test_number to <number>, <seconds> after identify
//   set-background  same, then background the app in the same frame
//   set-on-pause    background the app, and set the number from OnApplicationPause(true)
//   set-in-background
//                   iOS only: background the app, and set the number from the native
//                   did-enter-background notification, after Teak has ended the session
//   set-busy        spin a thread per core, then set-background
//   open-settings   open Settings on this app's page, <seconds> after identify
//   opt-out         opt out of platform push, <seconds> after identify
//   opt-in          make platform push available again
//
// iOS: launch with TEAK_CLEANROOM_DEVICE_RUN=<spec>. Android: am start --es teak_device_run <spec>.
public partial class TestDriver {
    private const string DeviceRunEnvironmentVariable = "TEAK_CLEANROOM_DEVICE_RUN";
    private const string DeviceRunIntentExtra = "teak_device_run";
    private const string DeviceRunAttribute = "automated_test_number";

#if UNITY_IOS && !UNITY_EDITOR
    [DllImport("__Internal")]
    private static extern void TeakCleanroomSetOnBackground(string key, double value);
#endif

    private string deviceRunAction;
    private double deviceRunNumber;
    private float deviceRunDelay;
    private bool deviceRunStarted;
    private bool deviceRunSetOnPause;

    private static string DeviceRunSpec() {
#if UNITY_ANDROID && !UNITY_EDITOR
        using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
        using (var activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
        using (var intent = activity.Call<AndroidJavaObject>("getIntent")) {
            return intent.Call<string>("getStringExtra", DeviceRunIntentExtra);
        }
#else
        return Environment.GetEnvironmentVariable(DeviceRunEnvironmentVariable);
#endif
    }

    /// <summary>
    /// Reads the launch's action. False when none was asked for. One that can't be read is logged
    /// and not run, with the suite still off.
    /// </summary>
    private bool LoadDeviceRun() {
        string spec = DeviceRunSpec();
        if (string.IsNullOrEmpty(spec)) {
            return false;
        }
        string[] parts = spec.Split(':');
        var culture = System.Globalization.CultureInfo.InvariantCulture;
        if (parts.Length != 3 ||
            !double.TryParse(parts[1], System.Globalization.NumberStyles.Float, culture, out this.deviceRunNumber) ||
            !float.TryParse(parts[2], System.Globalization.NumberStyles.Float, culture, out this.deviceRunDelay)) {
            LogDeviceRun("bad action \"" + spec + "\", wanted <action>:<number>:<seconds>");
            return true;
        }
        this.deviceRunAction = parts[0];
        LogDeviceRun("action " + spec + " user " + this.teakInterface.TeakUserId);
        return true;
    }

    private static void LogDeviceRun(string message) {
        Debug.LogFormat(LogType.Log, LogOption.NoStacktrace, null, "[Device Run] {0}", message);
    }

    // Called once identify has replied, so the profile and its attributes exist.
    private void StartDeviceRun() {
        if (this.deviceRunAction == null || this.deviceRunStarted) {
            return;
        }
        this.deviceRunStarted = true;
        this.StartCoroutine(this.RunDeviceAction());
    }

    private IEnumerator RunDeviceAction() {
        LogDeviceRun("identified, acting in " + this.deviceRunDelay + "s");
        yield return new WaitForSeconds(this.deviceRunDelay);

#if !TEAK_NOT_AVAILABLE
        switch (this.deviceRunAction) {
            case "set":
                this.SetDeviceRunNumber();
                break;
            case "set-background":
                this.SetDeviceRunNumber();
                Utils.BackgroundApp();
                break;
            case "set-busy":
                StartBusyThreads();
                this.SetDeviceRunNumber();
                Utils.BackgroundApp();
                break;
            case "open-settings":
                LogDeviceRun("open settings can_open=" + Teak.Instance.CanOpenSettingsAppToThisAppsSettings);
                Teak.Instance.OpenSettingsAppToThisAppsSettings();
                break;
            case "set-on-pause":
                this.deviceRunSetOnPause = true;
                Utils.BackgroundApp();
                break;
#if UNITY_IOS && !UNITY_EDITOR
            case "set-in-background":
                TeakCleanroomSetOnBackground(DeviceRunAttribute, this.deviceRunNumber);
                Utils.BackgroundApp();
                break;
#endif
            case "opt-out":
                yield return this.SetDeviceRunPushState(Teak.Channel.State.OptOut);
                break;
            case "opt-in":
                yield return this.SetDeviceRunPushState(Teak.Channel.State.Available);
                break;
            default:
                LogDeviceRun("unknown action " + this.deviceRunAction);
                break;
        }
#endif
    }

#if !TEAK_NOT_AVAILABLE
    private void SetDeviceRunNumber() {
        LogDeviceRun("set " + DeviceRunAttribute + "=" + this.deviceRunNumber);
        Teak.Instance.SetNumericAttribute(DeviceRunAttribute, this.deviceRunNumber);
    }

    // CPU load that outlasts the backgrounding. It ends when the process does.
    private static void StartBusyThreads() {
        LogDeviceRun("busy threads " + Environment.ProcessorCount);
        for (int i = 0; i < Environment.ProcessorCount; i++) {
            new System.Threading.Thread(() => {
                while (true) {
                    System.Threading.Thread.SpinWait(1000);
                }
            }) { IsBackground = true }.Start();
        }
    }

    private IEnumerator SetDeviceRunPushState(Teak.Channel.State state) {
        LogDeviceRun("set platform push " + state);
        yield return Teak.Instance.SetChannelState(Teak.Channel.Type.PlatformPush, state, (reply) => {
            LogDeviceRun("platform push reply state=" + reply.State + " error=" + reply.Error);
        });
    }
#endif

    private void DeviceRunPaused() {
#if !TEAK_NOT_AVAILABLE
        if (this.deviceRunSetOnPause) {
            this.deviceRunSetOnPause = false;
            this.SetDeviceRunNumber();
        }
#endif
    }
}
