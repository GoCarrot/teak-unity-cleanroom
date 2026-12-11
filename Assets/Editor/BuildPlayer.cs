using System;
using System.IO;
using System.Collections.Generic;

using UnityEngine;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Callbacks;

using UnityEditor.iOS.Xcode;
using UnityEditor.iOS.Xcode.Extensions;

using UnityEditor.Build.Reporting;

public class BuildPlayer
{
    static string[] scenes = { "Assets/MainScene.unity" };

    public static void SetBundleId()
    {
        string appId = null;

        string[] args = System.Environment.GetCommandLineArgs();
        int argIdx = System.Array.IndexOf(args, "BuildPlayer.SetBundleId");
        if(argIdx > -1 && args.Length > argIdx)
        {
            appId = args[argIdx + 1];
        }

        Debug.Log("[teak-unity-cleanroom] Setting App Identifier to " + appId);

        PlayerSettings.SetApplicationIdentifier(BuildTargetGroup.iOS, appId);
        PlayerSettings.SetApplicationIdentifier(BuildTargetGroup.Android, appId);
    }

    static void CheckLicense()
    {
        bool hasPro = UnityEditorInternal.InternalEditorUtility.HasPro();
        if (!hasPro) {
            Debug.LogError("[teak-unity-cleanroom] Unity is not running in 'Pro' mode!");
            EditorApplication.Exit(1);
        }
    }

    static void SetAppleTeamId()
    {
        string appleTeamId = null;

        string[] args = System.Environment.GetCommandLineArgs();
        int argIdx = System.Array.IndexOf(args, "BuildPlayer.SetAppleTeamId");
        if(argIdx > -1 && args.Length > argIdx)
        {
            appleTeamId = args[argIdx + 1];
        }

        Debug.Log("[teak-unity-cleanroom] Setting Apple Team Id to " + appleTeamId);

        PlayerSettings.iOS.appleDeveloperTeamID = appleTeamId;
    }

    // Must be run *without* the -quit option
    static void ResolveDependencies()
    {
        string[] args = System.Environment.GetCommandLineArgs();
        if(System.Array.IndexOf(args, "-quit") > -1 ||
           System.Array.IndexOf(args, "-nographcis") > -1)
        {
            Debug.LogError("[teak-unity-cleanroom] ResolveDependencies must be run without the '-quit' or '-nographics' options.");
            EditorApplication.Exit(1);
        }

        Debug.Log("[teak-unity-cleanroom] Initializing Play Services Resolver");

        Google.VersionHandler.UpdateCompleteMethods = new [] {
            ":BuildPlayer:ReallyResolveDependencies"
        };

        Google.VersionHandler.UpdateNow();
    }

    public static void ReallyResolveDependencies()
    {
        EditorPrefs.SetString("AndroidSdkRoot", System.Environment.GetEnvironmentVariable("ANDROID_HOME"));
        EditorPrefs.SetString("AndroidNdkRoot", System.Environment.GetEnvironmentVariable("ANDROID_NDK_HOME"));

        Debug.Log("[teak-unity-cleanroom] Resolving dependencies with Play Services Resolver");
        Action<bool> resolutionCompleteWithResult = (success) => {
            if (!success) {
                Debug.Log("[teak-unity-cleanroom] FAILED to resolve dependencies");
                EditorApplication.Exit(1);
            } else {
                Debug.Log("[teak-unity-cleanroom] Resolved dependencies");
                EditorApplication.Exit(0);
            }
        };

        Google.VersionHandler.InvokeStaticMethod(
            Google.VersionHandler.FindClass("Google.JarResolver",
                                            "GooglePlayServices.PlayServicesResolver"),
            "Resolve", args: null,
            namedArgs: new System.Collections.Generic.Dictionary<string, object> {
                { "resolutionCompleteWithResult", resolutionCompleteWithResult },
                { "forceResolution", false }
        });
    }

    // Each setting a build overrides adds its undo here, so the tracked ProjectSettings.asset keeps
    // its values and later builds don't inherit them.
    static Action restoreAfterBuild = null;

    static void OverrideStrippingLevel(BuildTargetGroup group, Dictionary<string, object> args) {
        string level = GetStringArg(args, "stripping", null);
        if (level == null) return;

        ManagedStrippingLevel previous = PlayerSettings.GetManagedStrippingLevel(group);
        restoreAfterBuild += () => PlayerSettings.SetManagedStrippingLevel(group, previous);
        PlayerSettings.SetManagedStrippingLevel(group, (ManagedStrippingLevel)Enum.Parse(typeof(ManagedStrippingLevel), level, true));
        Debug.Log("[teak-unity-cleanroom] Managed stripping level " + PlayerSettings.GetManagedStrippingLevel(group));
    }

    static void DoBuildPlayer(BuildPlayerOptions buildPlayerOptions) {
        BuildReport report = BuildPipeline.BuildPlayer(buildPlayerOptions);
        restoreAfterBuild?.Invoke();
        restoreAfterBuild = null;
        if(report.summary.result == BuildResult.Succeeded) {
            // Preserve the merged AndroidManifest.xml
            if (buildPlayerOptions.target == BuildTarget.Android) {
                string mergedManifestPath = System.IO.Path.GetFullPath(Application.dataPath + "/../Temp/StagingArea/AndroidManifest.xml");
                string outputManifestPath = System.IO.Path.GetFullPath(Application.dataPath + "/../AndroidManifest.merged.xml");
                if (System.IO.File.Exists(mergedManifestPath)) {
                    System.IO.File.Copy(mergedManifestPath, outputManifestPath, true);
                }
            }
            EditorApplication.Exit(0);
        } else if(report.summary.result == BuildResult.Failed) {
            EditorApplication.Exit(1);
        }
    }

    static void WebGL()
    {
#if !TEAK_NOT_AVAILABLE
        TeakSettings.JustShutUpIKnowWhatImDoing = false;
#endif
        string buildPath = System.IO.Path.GetFullPath(Application.dataPath + "/../WebGLBuild");

        Dictionary<string, object> parsedArgs = GetArgsAfter("BuildPlayer.WebGL");

        // #defines
        if (parsedArgs.ContainsKey("define")) {
            string[] defines = parsedArgs["define"] as string[];
            if (defines == null) {
                defines = new string[] { parsedArgs["define"] as string };
            }
            PlayerSettings.SetScriptingDefineSymbolsForGroup(BuildTargetGroup.WebGL, string.Join(";", defines));
        } else {
            PlayerSettings.SetScriptingDefineSymbolsForGroup(BuildTargetGroup.WebGL, "");
        }

        // Debug build?
        bool isDevelopmentBuild = parsedArgs.ContainsKey("debug");

        BuildPlayerOptions buildPlayerOptions = new BuildPlayerOptions();
        buildPlayerOptions.scenes = BuildPlayer.scenes;
        buildPlayerOptions.locationPathName = buildPath;
        buildPlayerOptions.target = BuildTarget.WebGL;
        if (isDevelopmentBuild) {
            buildPlayerOptions.options = BuildOptions.Development;
            PlayerSettings.WebGL.exceptionSupport = WebGLExceptionSupport.FullWithStacktrace;
        } else {
            PlayerSettings.WebGL.exceptionSupport = WebGLExceptionSupport.None;
        }
        DoBuildPlayer(buildPlayerOptions);
    }

    static void Android()
    {
#if !TEAK_NOT_AVAILABLE
        TeakSettings.JustShutUpIKnowWhatImDoing = false;
#endif
        Dictionary<string, object> parsedArgs = GetArgsAfter("BuildPlayer.Android");

        // Google Play upload: --aab <file> builds an App Bundle, --version-code sets bundleVersionCode.
        string aabName = GetStringArg(parsedArgs, "aab", null);
        EditorUserBuildSettings.buildAppBundle = aabName != null;
        string buildPath = System.IO.Path.GetFullPath(Application.dataPath + "/../" + (aabName ?? "teak-unity-cleanroom.apk"));
        int versionCode;
        if (System.Int32.TryParse(GetStringArg(parsedArgs, "version-code", null), out versionCode)) {
            Debug.Log("[teak-unity-cleanroom] Setting bundleVersionCode to " + versionCode);
            int previousVersionCode = PlayerSettings.Android.bundleVersionCode;
            restoreAfterBuild += () => PlayerSettings.Android.bundleVersionCode = previousVersionCode;
            PlayerSettings.Android.bundleVersionCode = versionCode;
        }

        // Android package: Google Play and Amazon builds differ, so it's set per build.
        string androidId = GetStringArg(parsedArgs, "android-id", null);
        if (androidId != null) {
            Debug.Log("[teak-unity-cleanroom] Setting Android package to " + androidId);
            string previousId = PlayerSettings.GetApplicationIdentifier(BuildTargetGroup.Android);
            restoreAfterBuild += () => PlayerSettings.SetApplicationIdentifier(BuildTargetGroup.Android, previousId);
            PlayerSettings.SetApplicationIdentifier(BuildTargetGroup.Android, androidId);
        }

        // Target API Level
        int targetApiVersion = 0;
        if (parsedArgs.ContainsKey("api") && System.Int32.TryParse(parsedArgs["api"] as string, out targetApiVersion)) {
            Debug.Log("[teak-unity-cleanroom] Setting Target API Level to " + targetApiVersion);
            PlayerSettings.Android.targetSdkVersion = (AndroidSdkVersions)targetApiVersion;
        } else {
            PlayerSettings.Android.targetSdkVersion = AndroidSdkVersions.AndroidApiLevel30;
        }

        // Signing Key
        if (parsedArgs.ContainsKey("keystore")) {
            string keystore = parsedArgs["keystore"] as string;
            Debug.Log("[teak-unity-cleanroom] Signing with key " + keystore);
            // A keystore with a real password passes it in the environment, named by --keystore-pass-env.
            string password = "pointless";
            if (parsedArgs.ContainsKey("keystore-pass-env")) {
                password = System.Environment.GetEnvironmentVariable(parsedArgs["keystore-pass-env"] as string);
                if (string.IsNullOrEmpty(password)) {
                    throw new System.Exception("No keystore password in " + parsedArgs["keystore-pass-env"]);
                }
            }
            PlayerSettings.Android.keystoreName = keystore;
            PlayerSettings.Android.keystorePass = password;
            PlayerSettings.Android.keyaliasName = "alias_name";
            PlayerSettings.Android.keyaliasPass = password;
        }

        Debug.Log("[teak-unity-cleanroom] Setting AndroidSdkRoot to " + System.Environment.GetEnvironmentVariable("ANDROID_HOME"));
        EditorPrefs.SetString("AndroidSdkRoot", System.Environment.GetEnvironmentVariable("ANDROID_HOME"));
        Debug.Log("[teak-unity-cleanroom] Setting AndroidNdkRoot to " + System.Environment.GetEnvironmentVariable("ANDROID_NDK_HOME"));
        EditorPrefs.SetString("AndroidNdkRoot", System.Environment.GetEnvironmentVariable("ANDROID_NDK_HOME"));

        // #defines
        string[] defines = null;
        if (parsedArgs.ContainsKey("define")) {
            defines = parsedArgs["define"] as string[];
            if (defines == null) {
                defines = new string[] { parsedArgs["define"] as string };
            }
            PlayerSettings.SetScriptingDefineSymbolsForGroup(BuildTargetGroup.Android, string.Join(";", defines));
        } else {
            PlayerSettings.SetScriptingDefineSymbolsForGroup(BuildTargetGroup.Android, "");
        }

        // Debug build?
        bool isDevelopmentBuild = parsedArgs.ContainsKey("debug");

        // IL2CPP? Keep the target ABI in lockstep with the scripting backend: IL2CPP ships
        // arm64-v8a (64-bit, required by Android 14+), Mono only supports 32-bit armeabi-v7a.
        if (parsedArgs.ContainsKey("il2cpp")) {
            PlayerSettings.SetScriptingBackend(BuildTargetGroup.Android, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
        } else {
            PlayerSettings.SetScriptingBackend(BuildTargetGroup.Android, ScriptingImplementation.Mono2x);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARMv7;
        }

        // UnityIAP. This changes Assets/Resources/BillingMode.json
#if !UNITY_PURCHASING_V5
        if (defines != null && Array.Exists(defines, element => element == "AMAZON")) {
            UnityEditor.Purchasing.UnityPurchasingEditor.TargetAndroidStore(UnityEngine.Purchasing.AppStore.AmazonAppStore);
        } else {
            UnityEditor.Purchasing.UnityPurchasingEditor.TargetAndroidStore(UnityEngine.Purchasing.AppStore.GooglePlay);
        }
#endif

        PlayerSettings.Android.androidIsGame = true;
        bool previousMinify = PlayerSettings.Android.minifyRelease;
        restoreAfterBuild += () => PlayerSettings.Android.minifyRelease = previousMinify;
        PlayerSettings.Android.minifyRelease = parsedArgs.ContainsKey("minify");
        Debug.Log("[teak-unity-cleanroom] Minify release " + PlayerSettings.Android.minifyRelease);
        OverrideStrippingLevel(BuildTargetGroup.Android, parsedArgs);

        BuildPlayerOptions buildPlayerOptions = new BuildPlayerOptions();
        buildPlayerOptions.scenes = BuildPlayer.scenes;
        buildPlayerOptions.locationPathName = buildPath;
        buildPlayerOptions.target = BuildTarget.Android;
        if (isDevelopmentBuild) buildPlayerOptions.options = BuildOptions.Development;
        DoBuildPlayer(buildPlayerOptions);
    }

#if !TEAK_NOT_AVAILABLE && UNITY_IOS
    [PostProcessBuild(100)]
    public static void OnPostprocessBuild(BuildTarget target, string pathToBuiltProject) {
        if (target != BuildTarget.iOS) return;

        string plistPath = pathToBuiltProject + "/Info.plist";
        PlistDocument plist = new PlistDocument();
        plist.ReadFromString(File.ReadAllText(plistPath));

        // Skip App Store Connect export compliance questionnaire
        plist.root.SetBoolean("ITSAppUsesNonExemptEncryption", false);

        // Trace logging
        plist.root.SetBoolean("TeakLogTrace", true);

        // Add a non-Teak URL scheme
        AddURLSchemeToPlist(plist, "nonteak");

        // Lifecycle: scene keeps Unity's UIScene export, legacy strips it for an app-delegate build
        Dictionary<string, object> buildArgs = GetArgsAfter("BuildPlayer.iOS");
        string lifecycle = GetStringArg(buildArgs, "ios-lifecycle", "scene");
        string buildType = GetStringArg(buildArgs, "build-type", "dev");
        bool hasSceneManifest = plist.root.values.ContainsKey("UIApplicationSceneManifest");
        if (lifecycle == "legacy") {
            plist.root.values.Remove("UIApplicationSceneManifest");
        } else if (lifecycle == "scene") {
            if (!hasSceneManifest) {
                throw new BuildFailedException("[teak-unity-cleanroom] IOS_LIFECYCLE=scene but Unity did not emit UIApplicationSceneManifest");
            }
        } else {
            throw new BuildFailedException("[teak-unity-cleanroom] Unknown ios-lifecycle '" + lifecycle + "', expected scene or legacy");
        }

        // Short enough to survive home screen truncation
        plist.root.SetString("CFBundleDisplayName", char.ToUpper(lifecycle[0]) + lifecycle.Substring(1) + " " + char.ToUpper(buildType[0]) + buildType.Substring(1));

        File.WriteAllText(plistPath, plist.WriteToString());

        // Disable Bitcode
        string projectPath = pathToBuiltProject + "/Unity-iPhone.xcodeproj/project.pbxproj";

        PBXProject pbxProject = new PBXProject();
        pbxProject.ReadFromFile(projectPath);

        string targetGuid = pbxProject.GetUnityMainTargetGuid();
        pbxProject.SetBuildProperty(targetGuid, "ENABLE_BITCODE", "NO");

        targetGuid = pbxProject.TargetGuidByName(PBXProject.GetUnityTestTargetName());
        pbxProject.SetBuildProperty(targetGuid, "ENABLE_BITCODE", "NO");

        targetGuid = pbxProject.GetUnityFrameworkTargetGuid();
        pbxProject.SetBuildProperty(targetGuid, "ENABLE_BITCODE", "NO");

        pbxProject.WriteToFile(projectPath);
    }
#endif

    // Importer state persists in the .meta files, so a device export has to turn these back on.
    static void SetFirebaseEnabledOnIOS(bool enabled)
    {
        foreach (string folder in new[] { "Assets/Plugins/iOS/Firebase", "Assets/Firebase/Plugins/iOS" })
        {
            if (!Directory.Exists(folder)) continue;
            foreach (string guid in AssetDatabase.FindAssets("", new[] { folder }))
            {
                PluginImporter importer = AssetImporter.GetAtPath(AssetDatabase.GUIDToAssetPath(guid)) as PluginImporter;
                if (importer == null || importer.GetCompatibleWithPlatform(BuildTarget.iOS) == enabled) continue;
                importer.SetCompatibleWithPlatform(BuildTarget.iOS, enabled);
                importer.SaveAndReimport();
            }
        }
    }

    static void iOS()
    {
#if !TEAK_NOT_AVAILABLE
        TeakSettings.JustShutUpIKnowWhatImDoing = false;
#endif
        string buildPath = System.IO.Path.GetFullPath(Application.dataPath + "/../Unity-iPhone");
        Directory.CreateDirectory(buildPath);

        Dictionary<string, object> parsedArgs = GetArgsAfter("BuildPlayer.iOS");

        PlayerSettings.SetScriptingBackend(BuildTargetGroup.iOS, ScriptingImplementation.IL2CPP);

        bool simulator = GetStringArg(parsedArgs, "ios-sdk", "device") == "simulator";
        PlayerSettings.iOS.sdkVersion = simulator ? iOSSdkVersion.SimulatorSDK : iOSSdkVersion.DeviceSDK;
        // x86_64 simulator builds won't install on an arm64 host.
        if (simulator) PlayerSettings.iOS.simulatorSdkArchitecture = AppleMobileArchitectureSimulator.ARM64;
        // Firebase's static libs carry no arm64 simulator slice, so they can't link into a simulator build.
        SetFirebaseEnabledOnIOS(!simulator);

        // Debug build?
        bool isDevelopmentBuild = parsedArgs.ContainsKey("debug");

        OverrideStrippingLevel(BuildTargetGroup.iOS, parsedArgs);

        BuildPlayerOptions buildPlayerOptions = new BuildPlayerOptions();
        buildPlayerOptions.scenes = BuildPlayer.scenes;
        buildPlayerOptions.locationPathName = buildPath;
        buildPlayerOptions.target = BuildTarget.iOS;
        if (isDevelopmentBuild) buildPlayerOptions.options = BuildOptions.Development;
        DoBuildPlayer(buildPlayerOptions);
    }

    static Dictionary<string, object> GetArgsAfter(string arg) {
        string[] args = System.Environment.GetCommandLineArgs();
        int argIdx = System.Array.IndexOf(args, arg);
        Dictionary<string, object> parsedArgs = null;
        if (argIdx > -1 && args.Length > argIdx) {
            int len = args.Length - argIdx - 1;
            string[] buildArgs = new string[len];
            Array.Copy(args, argIdx + 1, buildArgs, 0, len);
            parsedArgs = ParseArgs(buildArgs);
        }
        return parsedArgs;
    }

    static string GetStringArg(Dictionary<string, object> args, string key, string fallback) {
        object value;
        if (args != null && args.TryGetValue(key, out value) && value is string) return (string)value;
        return fallback;
    }

    static Dictionary<string, object> ParseArgs(string[] args) {
        Dictionary<string, object> buildOptions = new Dictionary<string, object>();
        string lastKey = null;
        foreach (string arg in args) {
            if (arg.StartsWith("--")) {
                lastKey = arg.Substring(2).ToLower();
                if (!buildOptions.ContainsKey(lastKey)) {
                    buildOptions.Add(lastKey, null);
                }
            } else if (buildOptions.ContainsKey(lastKey)) {
                if (buildOptions[lastKey] != null) {
                    if (buildOptions[lastKey] is string) {
                        buildOptions[lastKey] = new string[] { buildOptions[lastKey] as string };
                    }

                    string[] current = buildOptions[lastKey] as string[];
                    string[] next = new string[current.Length + 1];
                    current.CopyTo(next, 0);
                    new string[]{ arg }.CopyTo(next, current.Length);
                } else {
                    buildOptions[lastKey] = arg;
                }
            }
        }
        return buildOptions;
    }

#if !TEAK_NOT_AVAILABLE && UNITY_IOS
    public static void AddURLSchemeToPlist(PlistDocument plist, string urlSchemeToAdd) {
        // Get/create array of URL types
        PlistElementArray urlTypesArray = null;
        if (!plist.root.values.ContainsKey("CFBundleURLTypes")) {
            urlTypesArray = plist.root.CreateArray("CFBundleURLTypes");
        } else {
            urlTypesArray = plist.root.values["CFBundleURLTypes"].AsArray();
        }
        if (urlTypesArray == null) {
            urlTypesArray = plist.root.CreateArray("CFBundleURLTypes");
        }

        // Get/create an entry in the array
        PlistElementDict urlTypesItems = null;
        if (urlTypesArray.values.Count == 0) {
            urlTypesItems = urlTypesArray.AddDict();
        } else {
            urlTypesItems = urlTypesArray.values[0].AsDict();

            if (urlTypesItems == null) {
                urlTypesItems = urlTypesArray.AddDict();
            }
        }

        // Get/create array of URL schemes
        PlistElementArray urlSchemesArray = null;
        if (!urlTypesItems.values.ContainsKey("CFBundleURLSchemes")) {
            urlSchemesArray = urlTypesItems.CreateArray("CFBundleURLSchemes");
        } else {
            urlSchemesArray = urlTypesItems.values["CFBundleURLSchemes"].AsArray();

            if (urlSchemesArray == null) {
                urlSchemesArray = urlTypesItems.CreateArray("CFBundleURLSchemes");
            }
        }

        // Add URL scheme
        if (!urlSchemesArray.ContainsElement(urlSchemeToAdd)) {
            urlSchemesArray.Add(urlSchemeToAdd);
        }
    }
#endif // #if !TEAK_NOT_AVAILABLE && UNITY_IOS
}
