using System.Text.Json;
using System.Text.Json.Nodes;
using Coreloom.Core.Diagnostics;
using Coreloom.Core.Updates;

namespace Coreloom.Core.Settings;

/// <summary>
/// Settings kept while an older version runs (since 1.9.9). An older Coreloom reads today's settings file but saves
/// only what it knows, so going back to it and forward again would lose every newer setting (the sidebar's look, the
/// background, newer Gaming switches…). Before Settings › Updates installs an older version, the settings are copied to
/// <c>settings-kept.json</c> next to <c>settings.json</c> with the version that wrote them; the next start of that
/// version or a newer one puts back whatever the older version dropped (<see cref="MergeBack"/>), keeping every change
/// made in the meantime, and deletes the copy.
/// </summary>
public static class KeptSettings
{
    public const string FileName = "settings-kept.json";

    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    public static string PathFor(string settingsFile) =>
        Path.Combine(Path.GetDirectoryName(Path.GetFullPath(settingsFile)) ?? ".", FileName);

    /// <summary>Keeps <paramref name="settingsJson"/> (as <paramref name="version"/> saved it) next to the settings file.</summary>
    public static void Keep(string settingsFile, string settingsJson, SemanticVersion version)
    {
        var root = new JsonObject
        {
            ["version"] = version.ToString(),
            ["kept"] = DateTimeOffset.UtcNow.ToString("O"),
            ["settings"] = JsonNode.Parse(settingsJson, documentOptions: new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true }),
        };
        string path = PathFor(settingsFile);
        string temp = path + ".tmp";
        File.WriteAllText(temp, root.ToJsonString(Indented));
        File.Move(temp, path, overwrite: true);
    }

    /// <summary>
    /// Puts back into <paramref name="settingsJson"/> every setting <paramref name="keptJson"/> has and it lacks: objects
    /// are merged member by member, and a list of names the older version only shortened gets its missing names back;
    /// values and other lists already there stay as they are (they may have been changed since). Returns null when the kept copy is for a newer version than <paramref name="running"/> (it waits for
    /// that version) or can't be read.
    /// </summary>
    public static string? MergeBack(string settingsJson, string keptJson, SemanticVersion running)
    {
        JsonNode? kept;
        try
        {
            kept = JsonNode.Parse(keptJson);
        }
        catch (JsonException)
        {
            return null;
        }

        if (kept?["version"]?.GetValue<string>() is not string version || !SemanticVersion.TryParse(version, out var keptBy)
            || running < keptBy || kept["settings"] is not JsonObject keptSettings)
        {
            return null;
        }

        var options = new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };
        if (JsonNode.Parse(settingsJson, documentOptions: options) is not JsonObject current)
        {
            return keptSettings.ToJsonString(Indented);
        }

        int added = AddMissing(current, keptSettings);
        Log.Info("Settings", $"Put back {added} settings an older version left out (kept by {keptBy}).");
        return current.ToJsonString(Indented);
    }

    /// <summary>
    /// Used when the settings are loaded: merges a kept copy into <paramref name="settingsJson"/> when there is one for
    /// <paramref name="running"/> or an older version, and deletes it. Returns the JSON to load.
    /// </summary>
    public static string MergeBackFromFile(string settingsFile, string settingsJson, SemanticVersion? running)
    {
        string path = PathFor(settingsFile);
        if (running is null || !File.Exists(path))
        {
            return settingsJson;
        }

        try
        {
            if (MergeBack(settingsJson, File.ReadAllText(path), running) is not string merged)
            {
                return settingsJson; // kept for a newer version: it stays for that one
            }

            File.Delete(path);
            return merged;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException)
        {
            Log.Warn("Settings", "The settings kept before going back to an older version couldn't be put back.", ex);
            return settingsJson;
        }
    }

    private static int AddMissing(JsonObject target, JsonObject source)
    {
        int added = 0;
        foreach (var (name, value) in source)
        {
            if (!target.TryGetPropertyValue(name, out var existing))
            {
                target[name] = value?.DeepClone();
                added++;
            }
            else if (existing is JsonObject into && value is JsonObject from)
            {
                added += AddMissing(into, from);
            }
            else if (existing is JsonArray now && value is JsonArray before && OnlyShortened(now, before))
            {
                // A list of names the older version only shortened (it drops what it doesn't know, such as an overlay
                // item added later): the missing names come back in their places.
                added += before.Count - now.Count;
                target[name] = before.DeepClone();
            }
        }

        return added;
    }

    /// <summary>True when <paramref name="now"/> is <paramref name="before"/> with some names left out, in the same order.</summary>
    private static bool OnlyShortened(JsonArray now, JsonArray before)
    {
        if (now.Count >= before.Count || before.Any(n => n is not JsonValue v || v.GetValueKind() != JsonValueKind.String))
        {
            return false;
        }

        int i = 0;
        foreach (var item in now)
        {
            while (i < before.Count && !JsonNode.DeepEquals(before[i], item))
            {
                i++;
            }

            if (i == before.Count)
            {
                return false;
            }

            i++;
        }

        return true;
    }
}
