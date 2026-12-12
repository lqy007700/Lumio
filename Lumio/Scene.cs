using System;

namespace Lumio;

// The four slots store presets only. Changes made on the home panel never edit a preset.
internal sealed record Scene(string Name, int Icon, int Brightness, bool Eye, int Warmth, bool Awake, int Minutes)
{
    internal static Scene[] Defaults() =>
    [
        new("办公", 0, 54, true, 20, false, 30),
        new("游戏", 1, 72, false, 20, true, 30),
        new("影音", 2, 44, false, 20, true, 30),
        new("夜间", 3, 10, true, 60, false, 30)
    ];

    internal static bool ValidMinutes(int value) => value is 0 or 15 or 30 or 60 or 120;
    internal static bool ValidName(string? name) => name is { Length: > 0 and <= 4 } &&
        !string.IsNullOrWhiteSpace(name) && !Array.Exists(name.ToCharArray(), char.IsControl);

    internal static Scene[] Validate(Scene[]? saved)
    {
        var result = Defaults();
        if (saved == null) return result;
        for (int i = 0; i < Math.Min(saved.Length, result.Length); i++)
        {
            if (saved[i] is not { } s || !ValidName(s.Name)) continue;
            result[i] = s with
            {
                Name = s.Name.Trim(), Icon = s.Icon is >= 0 and < 4 ? s.Icon : i,
                Brightness = Math.Clamp(s.Brightness, 0, 100), Warmth = Math.Clamp(s.Warmth, 0, 100),
                Minutes = ValidMinutes(s.Minutes) ? s.Minutes : 30
            };
        }
        return result;
    }

    internal string Summary => $"亮度 {Brightness}%   ·   " + (Eye ? $"暖色 {Warmth}%" : "护眼关闭") +
        "   ·   " + (!Awake ? "常亮关闭" : Minutes == 0 ? "持续常亮" : $"常亮 {Minutes} 分钟");
}
