using ClassicUO.Utility;

namespace ClassicUO;

public static class HtmlCrashLogGen
{
  // MobileUO: plain text that the app's menu can copy and save. TazUO writes a page for the browser, which a phone can't open.
  public static void Generate(string stackTrace, string title = "TazUO Crash Report", string description = "Oh no! TazUO crashed.", string additional_notes = "")
  {
    string report = $"{title}\n{description}\n\n{stackTrace?.Trim()}";

    if (additional_notes.NotNullNotEmpty())
      report += $"\n\n{additional_notes}";

    CrashReports.Add(report);
  }
}
