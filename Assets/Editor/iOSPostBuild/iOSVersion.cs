using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;

/// <summary>
/// PreBuildScript makes versions such as 2.0.3+7, which Unity refuses to build for iOS: only digits and dots are allowed there.
/// The build number has a setting of its own, so leave it out of the version.
/// </summary>
public class iOSVersion : IPreprocessBuildWithReport
{
    public int callbackOrder => 1; // after PreBuildScript

    public void OnPreprocessBuild(BuildReport report)
    {
        if (report.summary.platform == BuildTarget.iOS)
            PlayerSettings.bundleVersion = PlayerSettings.bundleVersion.Split('+')[0];
    }
}
