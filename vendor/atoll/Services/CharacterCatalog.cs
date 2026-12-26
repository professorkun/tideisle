namespace DynamicIsland.Services;

/// <summary>Pure character ids shared by settings validation, the gallery and the character renderer.</summary>
internal static class CharacterCatalog
{
    public static readonly string[] BaseIds = ["eyes", "robot", "dafeiyu", "clawd"];

    public static readonly string[] PresetIds =
    [
        "eyes", "cat", "ghost", "robot", "dafeiyu", "fish", "planet", "slime", "pulse", "bunny", "owl", "dino", "star",
        "cloud", "claude", "clawd",
        "dog", "fox", "panda", "bear", "frog", "penguin", "chick", "pig", "koala", "mouse", "bee", "octopus",
        "mushroom", "cactus", "alien", "bat", "moon", "sun", "flame", "drop", "heart", "pumpkin",
        "santa", "reindeer", "elf", "none",
    ];

    private static readonly HashSet<string> Presets = new(PresetIds, StringComparer.OrdinalIgnoreCase);
    private static readonly HashSet<string> Base = new(BaseIds, StringComparer.OrdinalIgnoreCase);

    public static bool IsPreset(string? id) => !string.IsNullOrWhiteSpace(id) && Presets.Contains(id);
    public static bool IsBase(string? id) => !string.IsNullOrWhiteSpace(id) && Base.Contains(id);
    public static bool IsExtraPreset(string? id) => IsPreset(id) && !IsBase(id);

    /// <summary>Built-in cards still offered on the inline Add character page.</summary>
    public static IEnumerable<string> AvailablePresets(IEnumerable<string> added)
    {
        var taken = new HashSet<string>(added, StringComparer.OrdinalIgnoreCase);
        return PresetIds.Where(id => !IsBase(id) && !taken.Contains(id));
    }
}
