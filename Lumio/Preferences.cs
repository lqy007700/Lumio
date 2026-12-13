using Microsoft.Win32;
using System;
using System.IO;
using System.Text.Json;

namespace Lumio;

internal sealed class Preferences
{
    public Scene[] Scenes { get; set; } = Scene.Defaults();
    public bool Eye { get; set; }
    public int Warmth { get; set; } = 40;
    public int Minutes { get; set; } = 30;
    public int Delay { get; set; } = 3;
    public bool BroadcastOff { get; set; }
    public int Theme { get; set; } = 2;
    public bool Wheel { get; set; } = true;
    public string? LastDisplay { get; set; }
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private static readonly string FileName = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Lumio", "settings.json");

    public static Preferences Load(string? path = null)
    {
        try
        {
            var p = JsonSerializer.Deserialize<Preferences>(File.ReadAllText(path ?? FileName)) ?? new();
            p.Warmth = Math.Clamp(p.Warmth, 0, 100);
            p.Scenes = Scene.Validate(p.Scenes);
            if (!Scene.ValidMinutes(p.Minutes)) p.Minutes = 30;
            if (p.Delay is not (3 or 5 or 10)) p.Delay = 3;
            if (p.Theme is < 0 or > 2) p.Theme = 2;
            return p;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { return new(); }
    }

    public bool Save(string? path = null)
    {
        path ??= FileName;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path + ".tmp", JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
            File.Move(path + ".tmp", path, true);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    public bool IsDark()
    {
        if (Theme != 2) return Theme == 1;
        try { return Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1) is 0; }
        catch (System.Security.SecurityException) { return false; }
    }

    private static string StartupCommand => $"\"{Environment.ProcessPath}\" --background";
    public static bool AutoStart()
    {
        try { return Registry.GetValue(@"HKEY_CURRENT_USER\" + RunKey, "Lumio", null) as string == StartupCommand; }
        catch (System.Security.SecurityException) { return false; }
    }
    public static bool SetAutoStart(bool value)
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKey);
            if (value) key.SetValue("Lumio", StartupCommand);
            else key.DeleteValue("Lumio", false);
            return AutoStart() == value;
        }
        catch (Exception e) when (e is UnauthorizedAccessException or System.Security.SecurityException or IOException) { return false; }
    }
}
