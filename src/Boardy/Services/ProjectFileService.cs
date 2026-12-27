using System.IO;
using System.IO.Compression;
using System.Text.Json;
using Boardy.Models;

namespace Boardy.Services;

/// <summary>
/// Manages native .boardy project files (ZIP archives containing project.json + embedded assets/)
/// with atomic crash-resistant writes and autosave recovery.
/// </summary>
public sealed class ProjectFileService
{
    public const string FileExtension = ".boardy";
    public static string AutoSaveFolder { get; } = Path.Combine(SettingsService.AppDataFolder, "AutoSave");

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull
    };

    /// <summary>
    /// In-memory cache of embedded asset bytes (assetId -> raw bytes).
    /// </summary>
    public Dictionary<string, (byte[] Data, string Extension)> AssetStore { get; } = new();

    public string RegisterAsset(byte[] data, string extension, string? preferredId = null)
    {
        string id = string.IsNullOrWhiteSpace(preferredId) ? Guid.NewGuid().ToString("N") : preferredId;
        string ext = extension.StartsWith('.') ? extension.ToLowerInvariant() : "." + extension.ToLowerInvariant();
        AssetStore[id] = (data, ext);
        return id;
    }

    public string? RegisterAssetFromFile(string filePath)
    {
        try
        {
            if (!File.Exists(filePath)) return null;
            var fi = new FileInfo(filePath);
            // Embed media up to 25 MB; larger videos keep external reference path for instant playback & low memory
            if (fi.Length > 25 * 1024 * 1024) return null;
            return RegisterAsset(File.ReadAllBytes(filePath), fi.Extension);
        }
        catch
        {
            return null;
        }
    }

    public byte[]? GetAssetBytes(string? assetId)
    {
        if (string.IsNullOrEmpty(assetId)) return null;
        return AssetStore.TryGetValue(assetId, out var v) ? v.Data : null;
    }

    public string? MaterializeAssetToTempFile(string? assetId)
    {
        if (string.IsNullOrEmpty(assetId) || !AssetStore.TryGetValue(assetId, out var v)) return null;
        string tempDir = Path.Combine(Path.GetTempPath(), "BoardyMediaCache");
        Directory.CreateDirectory(tempDir);
        string path = Path.Combine(tempDir, assetId + v.Extension);
        if (!File.Exists(path))
            File.WriteAllBytes(path, v.Data);
        return path;
    }

    public async Task SaveAsync(BoardDocument document, string filePath)
    {
        document.ModifiedUtc = DateTime.UtcNow;
        document.AssetEntries.Clear();

        var referencedIds = CollectReferencedAssetIds(document);
        var tmpPath = filePath + ".tmp";

        await Task.Run(() =>
        {
            var dir = Path.GetDirectoryName(filePath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

            using (var fs = File.Create(tmpPath))
            using (var zip = new ZipArchive(fs, ZipArchiveMode.Create))
            {
                foreach (var id in referencedIds)
                {
                    if (!AssetStore.TryGetValue(id, out var asset)) continue;
                    string entryName = $"assets/{id}{asset.Extension}";
                    document.AssetEntries[id] = entryName;
                    var entry = zip.CreateEntry(entryName, CompressionLevel.Fastest);
                    using var es = entry.Open();
                    es.Write(asset.Data, 0, asset.Data.Length);
                }

                var jsonEntry = zip.CreateEntry("project.json", CompressionLevel.Optimal);
                using var js = jsonEntry.Open();
                JsonSerializer.Serialize(js, document, JsonOptions);
            }

            File.Move(tmpPath, filePath, overwrite: true);
        });
    }

    public async Task<BoardDocument> LoadAsync(string filePath)
    {
        return await Task.Run(() =>
        {
            using var fs = File.OpenRead(filePath);
            using var zip = new ZipArchive(fs, ZipArchiveMode.Read);

            var jsonEntry = zip.GetEntry("project.json")
                ?? throw new InvalidDataException("Invalid .boardy file: missing project.json.");

            BoardDocument doc;
            using (var js = jsonEntry.Open())
            {
                doc = JsonSerializer.Deserialize<BoardDocument>(js, JsonOptions)
                    ?? throw new InvalidDataException("Could not parse project.json.");
            }

            AssetStore.Clear();
            foreach (var kv in doc.AssetEntries)
            {
                var assetEntry = zip.GetEntry(kv.Value);
                if (assetEntry == null) continue;
                using var es = assetEntry.Open();
                using var ms = new MemoryStream();
                es.CopyTo(ms);
                AssetStore[kv.Key] = (ms.ToArray(), Path.GetExtension(kv.Value));
            }

            doc.GetActivePage();
            return doc;
        });
    }

    public string GetAutoSavePath()
    {
        Directory.CreateDirectory(AutoSaveFolder);
        return Path.Combine(AutoSaveFolder, "recovery.boardy");
    }

    public async Task SaveAutoSaveAsync(BoardDocument doc)
    {
        try { await SaveAsync(doc, GetAutoSavePath()); } catch { }
    }

    public void ClearAutoSave()
    {
        try
        {
            var p = GetAutoSavePath();
            if (File.Exists(p)) File.Delete(p);
        }
        catch { }
    }

    private static HashSet<string> CollectReferencedAssetIds(BoardDocument doc)
    {
        var ids = new HashSet<string>();
        foreach (var page in doc.Pages)
        {
            if (!string.IsNullOrEmpty(page.Appearance.CustomBackgroundAssetId))
                ids.Add(page.Appearance.CustomBackgroundAssetId);
            foreach (var el in page.Elements)
            {
                switch (el)
                {
                    case ImageElement img when !string.IsNullOrEmpty(img.AssetId): ids.Add(img.AssetId); break;
                    case GifElement gif when !string.IsNullOrEmpty(gif.AssetId): ids.Add(gif.AssetId); break;
                    case VideoElement vid when !string.IsNullOrEmpty(vid.AssetId): ids.Add(vid.AssetId); break;
                    case FloodFillElement fl when !string.IsNullOrEmpty(fl.AssetId): ids.Add(fl.AssetId); break;
                }
            }
        }
        return ids;
    }
}
