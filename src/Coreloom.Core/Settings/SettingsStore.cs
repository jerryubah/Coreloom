using System.Text.Json;
using System.Text.Json.Serialization;
using Coreloom.Core.Diagnostics;

namespace Coreloom.Core.Settings;

/// <summary>
/// Loads and saves <see cref="AppSettings"/> as JSON. Writes are atomic (temp file + replace) so a
/// crash or power loss can never leave a half-written settings file. A corrupt file is preserved as
/// <c>settings.json.bad</c> and defaults are used.
/// </summary>
public sealed class SettingsStore
{
    private const string LogCategory = "Settings";

    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly object _gate = new();

    public SettingsStore(string filePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        FilePath = filePath;
    }

    public string FilePath { get; }

    /// <summary>
    /// The running version (set by the apps): with it, settings kept before going back to an older version are put
    /// back when this version or a newer one starts again (see <see cref="KeptSettings"/>).
    /// </summary>
    public Updates.SemanticVersion? RunningVersion { get; init; }

    public AppSettings Load()
    {
        lock (_gate)
        {
            try
            {
                if (!File.Exists(FilePath))
                {
                    return new AppSettings().Normalize();
                }

                string json = KeptSettings.MergeBackFromFile(FilePath, File.ReadAllText(FilePath), RunningVersion);
                var settings = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions);
                return (settings ?? new AppSettings()).Normalize();
            }
            catch (Exception ex) when (ex is JsonException or NotSupportedException or InvalidOperationException)
            {
                Log.Warn(LogCategory, $"Settings file is invalid; using defaults. A copy was kept as {Path.GetFileName(FilePath)}.bad", ex);
                TryBackupCorrupt();
                return new AppSettings().Normalize();
            }
            catch (IOException ex)
            {
                Log.Warn(LogCategory, "Settings file could not be read; using defaults.", ex);
                return new AppSettings().Normalize();
            }
            catch (UnauthorizedAccessException ex)
            {
                Log.Warn(LogCategory, "Settings file is not accessible; using defaults.", ex);
                return new AppSettings().Normalize();
            }
        }
    }

    public void Save(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        string json = Serialize(settings);
        lock (_gate)
        {
            string? directory = Path.GetDirectoryName(FilePath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            // On disk before the swap: a PC that stops right after (an overclock being tested, a power cut) still finds
            // the old file or the new one, never one Windows renamed before writing its contents.
            string temp = FilePath + ".tmp";
            using (var stream = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
            {
                stream.Write(System.Text.Encoding.UTF8.GetBytes(json));
                stream.Flush(flushToDisk: true);
            }

            if (File.Exists(FilePath))
            {
                File.Replace(temp, FilePath, destinationBackupFileName: null, ignoreMetadataErrors: true);
            }
            else
            {
                File.Move(temp, FilePath);
            }
        }
    }

    public static string Serialize(AppSettings settings) => JsonSerializer.Serialize(settings, JsonOptions);

    public static AppSettings Deserialize(string json) =>
        (JsonSerializer.Deserialize<AppSettings>(json, JsonOptions) ?? new AppSettings()).Normalize();

    /// <summary>Deep copy via JSON round-trip.</summary>
    public static AppSettings Clone(AppSettings settings) => Deserialize(Serialize(settings));

    private void TryBackupCorrupt()
    {
        try
        {
            File.Copy(FilePath, FilePath + ".bad", overwrite: true);
        }
        catch
        {
            // best effort
        }
    }
}
