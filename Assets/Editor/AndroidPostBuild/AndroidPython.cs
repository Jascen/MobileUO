using System;
using System.IO;
using UnityEditor.Android;
using UnityEditor.Build;
using UnityEngine;

/// <summary>
/// Puts Python into the Android app, for TazUO's scripts. Set the environment variable MOBILEUO_PYTHON to the folder that
/// "get-python.sh folder android" filled. Without it the app is built as before, and scripts say that Python is missing.
/// The builds on GitHub give the folder with -MOBILEUO_PYTHON instead, and fail if Python isn't there.
/// </summary>
public class AndroidPython : IPostGenerateGradleAndroidProject
{
    public int callbackOrder => 10;

    public void OnPostGenerateGradleAndroidProject(string path) // the unityLibrary folder
    {
        string[] arguments = Environment.GetCommandLineArgs();
        int given = Array.IndexOf(arguments, "-MOBILEUO_PYTHON");
        string folder = given >= 0 && given + 1 < arguments.Length
            ? arguments[given + 1]
            : Environment.GetEnvironmentVariable("MOBILEUO_PYTHON");

        string from = string.IsNullOrEmpty(folder) ? null : Path.Combine(folder, "Android");

        if (from == null || !File.Exists(Path.Combine(from, "python.zip")))
        {
            string problem = $"Python isn't in this build: there is no Android/python.zip in MOBILEUO_PYTHON ({folder ?? "not set"}).";

            if (given >= 0)
                throw new BuildFailedException(problem);

            Debug.LogWarning(problem);
            return;
        }

        string libraries = Path.Combine(path, "src/main/jniLibs/arm64-v8a"), assets = Path.Combine(path, "src/main/assets");
        Directory.CreateDirectory(libraries);
        Directory.CreateDirectory(assets);

        foreach (string library in Directory.GetFiles(Path.Combine(from, "lib"), "*.so"))
            File.Copy(library, Path.Combine(libraries, Path.GetFileName(library)), true);

        foreach (string file in new[] { "python.zip", "python.txt" })
            File.Copy(Path.Combine(from, file), Path.Combine(assets, file), true);

        Debug.Log($"Python {File.ReadAllText(Path.Combine(from, "python.txt"))} is in this build.");
    }
}
