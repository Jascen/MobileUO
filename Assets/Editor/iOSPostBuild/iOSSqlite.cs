#if UNITY_IOS
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.iOS.Xcode;

/// <summary>
/// Uses the SQLite built into iOS, so no extra library has to be bundled. The flag makes IL2CPP call
/// "e_sqlite3" functions directly instead of looking for a library of that name. It applies to every
/// platform while set, so it is removed again after the build.
/// </summary>
public class iOSSqlite : IPreprocessBuildWithReport, IPostprocessBuildWithReport
{
    private const string Flag = "--compiler-flags=-DFORCE_PINVOKE_e_sqlite3_INTERNAL=1";

    public int callbackOrder => 0;

    public void OnPreprocessBuild(BuildReport report)
    {
        string args = Without(PlayerSettings.GetAdditionalIl2CppArgs());

        if (report.summary.platform == BuildTarget.iOS)
            args = (args + " " + Flag).Trim();

        PlayerSettings.SetAdditionalIl2CppArgs(args);
    }

    public void OnPostprocessBuild(BuildReport report)
    {
        if (report.summary.platform != BuildTarget.iOS)
            return;

        PlayerSettings.SetAdditionalIl2CppArgs(Without(PlayerSettings.GetAdditionalIl2CppArgs()));

        string path = PBXProject.GetPBXProjectPath(report.summary.outputPath);
        var project = new PBXProject();
        project.ReadFromFile(path);
        project.AddBuildProperty(project.GetUnityFrameworkTargetGuid(), "OTHER_LDFLAGS", "-lsqlite3");
        project.WriteToFile(path);
    }

    private static string Without(string args) => (args ?? "").Replace(Flag, "").Trim();
}
#endif
