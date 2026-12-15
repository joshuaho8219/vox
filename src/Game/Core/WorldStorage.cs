using System;
using System.Collections.Generic;
using System.Text;
using System.Text.Json;
using Godot;

namespace PrimalFrontier.Game.Core;

/// <summary>Metadata for one saved world (user://worlds/&lt;folder&gt;/world.json).</summary>
public sealed class WorldInfo
{
    public int FormatVersion { get; set; } = 1;
    public string Name { get; set; } = "New World";
    public string SeedText { get; set; } = "";
    public long Seed { get; set; }
    public string GameMode { get; set; } = "Survival";
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
    public DateTime LastPlayedUtc { get; set; } = DateTime.UtcNow;
    public double PlayTimeSeconds { get; set; }
    public float TimeOfDay { get; set; } = 0.30f;
    public int DayNumber { get; set; }

    public bool HasPlayerPosition { get; set; }
    public float PlayerX { get; set; }
    public float PlayerY { get; set; }
    public float PlayerZ { get; set; }
    public float PlayerYaw { get; set; }
    public float PlayerPitch { get; set; }

    /// <summary>Folder name under user://worlds (not serialized).</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string Folder { get; set; } = "";
}

/// <summary>
/// World save management. Phase 1 persists world metadata, the player position and time of day.
/// Terrain modifications are persisted from Phase 2 (region files).
/// </summary>
public static class WorldStorage
{
    public const string Root = "user://worlds";
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    public static List<WorldInfo> ListWorlds()
    {
        var list = new List<WorldInfo>();
        DirAccess.MakeDirRecursiveAbsolute(Root);
        using var dir = DirAccess.Open(Root);
        if (dir == null) return list;
        foreach (string folder in dir.GetDirectories())
        {
            var info = Load(folder);
            if (info != null) list.Add(info);
        }
        list.Sort((a, b) => b.LastPlayedUtc.CompareTo(a.LastPlayedUtc));
        return list;
    }

    public static WorldInfo Load(string folder)
    {
        string path = $"{Root}/{folder}/world.json";
        if (!FileAccess.FileExists(path)) return null;
        try
        {
            var info = JsonSerializer.Deserialize<WorldInfo>(GameContent.ReadText(path), Options);
            if (info != null) info.Folder = folder;
            return info;
        }
        catch (Exception e)
        {
            GD.PushWarning($"[Worlds] Skipping unreadable world '{folder}': {e.Message}");
            return null;
        }
    }

    public static void Save(WorldInfo info)
    {
        if (string.IsNullOrEmpty(info.Folder)) info.Folder = UniqueFolder(info.Name);
        string dirPath = $"{Root}/{info.Folder}";
        DirAccess.MakeDirRecursiveAbsolute(dirPath);
        using var f = FileAccess.Open($"{dirPath}/world.json", FileAccess.ModeFlags.Write);
        if (f == null)
        {
            GD.PushError($"[Worlds] Cannot save world '{info.Name}': {FileAccess.GetOpenError()}");
            return;
        }
        f.StoreString(JsonSerializer.Serialize(info, Options));
    }

    public static bool Delete(WorldInfo info)
    {
        if (string.IsNullOrEmpty(info.Folder)) return false;
        string dirPath = ProjectSettings.GlobalizePath($"{Root}/{info.Folder}");
        try
        {
            System.IO.Directory.Delete(dirPath, recursive: true);
            return true;
        }
        catch (Exception e)
        {
            GD.PushWarning($"[Worlds] Could not delete '{info.Folder}': {e.Message}");
            return false;
        }
    }

    private static string UniqueFolder(string name)
    {
        var sb = new StringBuilder();
        foreach (char c in name.Trim())
        {
            if (char.IsLetterOrDigit(c)) sb.Append(char.ToLowerInvariant(c));
            else if ((c == ' ' || c == '-' || c == '_') && sb.Length > 0 && sb[^1] != '_') sb.Append('_');
            if (sb.Length >= 32) break;
        }
        string baseName = sb.Length == 0 ? "world" : sb.ToString().TrimEnd('_');
        string candidate = baseName;
        int n = 2;
        while (DirAccess.DirExistsAbsolute($"{Root}/{candidate}")) candidate = $"{baseName}_{n++}";
        return candidate;
    }
}
