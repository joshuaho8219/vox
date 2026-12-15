using System;
using System.Collections.Generic;
using System.Text;
using System.Text.Json;
using Godot;
using PrimalFrontier.Voxel.Items;

namespace PrimalFrontier.Game.Core;

/// <summary>Metadata for one saved world (user://worlds/&lt;folder&gt;/world.json).</summary>
public sealed class WorldInfo
{
    public const string Survival = "Survival";
    public const string Creative = "Creative";
    public const int CurrentFormat = 4;

    /// <summary>1 = Phase 1 (metadata only); 2 = hotbar + region files; 3 = 40-slot inventory and dropped items.</summary>
    public int FormatVersion { get; set; } = CurrentFormat;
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
    public bool PlayerFlying { get; set; }

    /// <summary>Inventory contents by item name (names keep saves valid when ids change).</summary>
    public List<SavedStack> Inventory { get; set; } = new();

    /// <summary>Format 2 hotbar (read for migration, never written).</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public List<SavedStack> Hotbar { get; set; }

    public List<SavedItemEntity> DroppedItems { get; set; } = new();
    /// <summary>Furnaces with items or a fire (format 4).</summary>
    public List<SavedFurnace> Furnaces { get; set; } = new();
    public int SelectedSlot { get; set; }

    [System.Text.Json.Serialization.JsonIgnore]
    public bool IsCreative => GameMode == Creative;

    /// <summary>Folder name under user://worlds (not serialized).</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string Folder { get; set; } = "";
}

public sealed class SavedFurnace
{
    public int X { get; set; }
    public int Y { get; set; }
    public int Z { get; set; }
    public List<SavedStack> Slots { get; set; } = new();
    public float BurnLeft { get; set; }
    public float BurnTotal { get; set; }
    public float Progress { get; set; }
}

public sealed class SavedItemEntity
{
    public string Item { get; set; } = "";
    public int Count { get; set; }
    public int Damage { get; set; }
    public float X { get; set; }
    public float Y { get; set; }
    public float Z { get; set; }
    public double Age { get; set; }
}

/// <summary>
/// World save management: world.json holds metadata, player state and hotbar; regions/ holds the
/// columns the player modified (see <see cref="PrimalFrontier.Voxel.Storage.RegionStore"/>).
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
            if (folder.StartsWith('_')) continue; // reserved for automated tests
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

    /// <summary>Absolute path of the world's region folder (null for an unsaved world).</summary>
    public static string RegionFolder(WorldInfo info) =>
        string.IsNullOrEmpty(info.Folder) ? null : ProjectSettings.GlobalizePath($"{Root}/{info.Folder}/regions");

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
