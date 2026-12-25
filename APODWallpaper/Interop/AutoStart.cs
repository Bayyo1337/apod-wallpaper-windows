using Microsoft.Win32;

namespace APODWallpaper;

internal static class AutoStart
{
   private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
   private const string ValueName = "APODWallpaper";

   internal static bool IsEnabled()
   {
      using var key = Registry.CurrentUser.OpenSubKey(RunKey);

      return key?.GetValue(ValueName) is string value && !string.IsNullOrWhiteSpace(value);
   }

   internal static void SetEnabled(bool enabled)
   {
      using var key = Registry.CurrentUser.CreateSubKey(RunKey)
         ?? throw new InvalidOperationException("Could not open the Windows startup registry key.");

      if (enabled)
      {
         key.SetValue(ValueName, $"\"{Application.ExecutablePath}\"", RegistryValueKind.String);
      }
      else
      {
         key.DeleteValue(ValueName, throwOnMissingValue: false);
      }
   }
}
