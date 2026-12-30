#if UNITY_IOS
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.iOS.Xcode;
using UnityEngine;

/// <summary>
/// Puts Python into the app, for TazUO's scripts. Set the environment variable MOBILEUO_PYTHON to the folder that holds
/// Python.xcframework, from python.org's iOS download. Without it the app is built as before, and scripts say that Python
/// is missing.
/// </summary>
public class iOSPython : IPostprocessBuildWithReport
{
    private const string Script = "install-python.sh";

    public int callbackOrder => 10;

    public void OnPostprocessBuild(BuildReport report)
    {
        if (report.summary.platform != BuildTarget.iOS)
            return;

        string folder = System.Environment.GetEnvironmentVariable("MOBILEUO_PYTHON");

        if (string.IsNullOrEmpty(folder) || !Directory.Exists(Path.Combine(folder, "Python.xcframework")))
        {
            Debug.LogWarning("Python isn't in this build: MOBILEUO_PYTHON isn't set to a folder with Python.xcframework.");
            return;
        }

        string output = report.summary.outputPath;
        File.Copy(Path.Combine(Application.dataPath, "Editor/iOSPostBuild", Script), Path.Combine(output, Script), true);

        string path = PBXProject.GetPBXProjectPath(output);
        var project = new PBXProject();
        project.ReadFromFile(path);
        string app = project.GetUnityMainTargetGuid();
        project.SetBuildProperty(app, "ENABLE_USER_SCRIPT_SANDBOXING", "NO"); // the script writes into the app
        project.AddShellScriptBuildPhase(app, "Install Python", "/bin/bash", $"/bin/bash \"$PROJECT_DIR/{Script}\" \"{folder}\"");
        project.WriteToFile(path);
    }
}
#endif
