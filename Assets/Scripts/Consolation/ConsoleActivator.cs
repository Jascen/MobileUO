using Consolation;
using UnityEngine;

public static class ConsoleActivator
{
    /// <summary>
    /// Returns the scene's console, or adds one. It only lists what is logged while it exists, so a scene without
    /// its own needs one from the start, or the error that opens it would be missing.
    /// </summary>
    public static Console GetOrCreate()
    {
        var console = Object.FindFirstObjectByType<Console>();

        if (!console)
        {
            var go = new GameObject("Console");
            console = go.AddComponent<Console>(); // defaults from inspector/fields
            console.scaleFactor = 2; // as in Scene.unity
        }

        return console;
    }

    public static void Show(bool openLastStackTrace = true) => GetOrCreate().Show(openLastStackTrace);
}
