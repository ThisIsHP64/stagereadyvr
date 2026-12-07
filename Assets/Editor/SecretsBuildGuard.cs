#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;

/// <summary>
/// Stops a build when a Resources folder holds something that looks like a key.
/// Everything under Resources is packed into the apk, where anyone with the file
/// can read it, so keys belong in the on-device settings file instead.
/// </summary>
public sealed class SecretsBuildGuard : IPreprocessBuildWithReport
{
    public int callbackOrder => 0;

    public void OnPreprocessBuild(BuildReport report)
    {
        bool development = (report.summary.options & BuildOptions.Development) != 0;
        string[] offenders = FindOffenders(development);
        if (offenders.Length > 0)
            throw new BuildFailedException("Secrets found in Resources, remove them before building: " + string.Join(", ", offenders));
    }

    /// <summary>Asset paths under any Resources folder whose names look like secrets.</summary>
    public static string[] FindOffenders(bool developmentBuild)
    {
        return AssetDatabase.GetAllAssetPaths()
            .Where(p => p.StartsWith("Assets/", StringComparison.Ordinal))
            .Where(p => p.Split('/').Contains("Resources"))
            .Where(p => LooksSecret(Path.GetFileName(p), developmentBuild))
            .ToArray();
    }

    public static bool LooksSecret(string fileName, bool developmentBuild)
    {
        string name = fileName.ToLowerInvariant();
        // the relay file carries a device token; only development builds may use the relay
        if (name.StartsWith("live_relay_config", StringComparison.Ordinal)) return !developmentBuild;
        return name.Contains("_key") || name.Contains("apikey") || name.Contains("secret") || name.Contains("token");
    }
}
#endif
