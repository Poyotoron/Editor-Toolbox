using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Poyo.EditorToolbox.Editor
{
    internal static class PackageImportComparer
    {
        private readonly struct CacheEntry
        {
            internal readonly long Size;
            internal readonly long LastWriteTicks;
            internal readonly string Hash;

            internal CacheEntry(long size, long lastWriteTicks, string hash)
            {
                Size = size;
                LastWriteTicks = lastWriteTicks;
                Hash = hash;
            }
        }

        private static readonly Dictionary<string, CacheEntry> _hashes =
            new Dictionary<string, CacheEntry>(StringComparer.Ordinal);

        internal static PackageEntryState GetState(UnityPackageEntry entry)
        {
            if (entry.isFolder)
            {
                return AssetDatabase.IsValidFolder(entry.path) ? PackageEntryState.Unchanged : PackageEntryState.New;
            }

            string projectPath = AssetDatabase.GUIDToAssetPath(entry.guid);
            if (string.IsNullOrEmpty(projectPath) || !File.Exists(projectPath))
            {
                return PackageEntryState.New;
            }

            try
            {
                var file = new FileInfo(projectPath);
                long size = file.Length;
                if (size != entry.assetSize)
                {
                    return PackageEntryState.Changed;
                }

                long lastWriteTicks = file.LastWriteTimeUtc.Ticks;
                if (!_hashes.TryGetValue(projectPath, out var cached) ||
                    cached.Size != size || cached.LastWriteTicks != lastWriteTicks)
                {
                    cached = new CacheEntry(size, lastWriteTicks, UnityPackageArchive.ComputeFileHash(projectPath));
                    _hashes[projectPath] = cached;
                }

                return string.Equals(cached.Hash, entry.assetHash, StringComparison.OrdinalIgnoreCase)
                    ? PackageEntryState.Unchanged
                    : PackageEntryState.Changed;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                Debug.LogWarning(EditorToolboxInfo.LogPrefix +
                    "プロジェクトのファイルを読めなかったため、更新ありとして扱います: " +
                    projectPath + " (" + ex.Message + ")");
                return PackageEntryState.Changed;
            }
        }

        internal static HashSet<string> GetUnchangedGuids(PackageImportItem item)
        {
            var entries = item.entries;
            var parentPaths = UnityPackageSelection.GetParentPaths(entries);
            var unchanged = new HashSet<string>(StringComparer.Ordinal);
            double startedAt = EditorApplication.timeSinceStartup;
            double lastProgressAt = double.NegativeInfinity;
            try
            {
                for (int i = 0; i < entries.Count; i++)
                {
                    var entry = entries[i];
                    if (UnityPackageSelection.IsLeaf(entry, parentPaths) && GetState(entry) == PackageEntryState.Unchanged)
                    {
                        unchanged.Add(entry.guid);
                    }

                    double now = EditorApplication.timeSinceStartup;
                    if (now - startedAt >= 0.5 && now - lastProgressAt >= 0.1)
                    {
                        EditorUtility.DisplayProgressBar("プロジェクトのファイルと比べています", item.fileName,
                            (float)(i + 1) / entries.Count);
                        lastProgressAt = now;
                    }
                }

                return unchanged;
            }
            finally
            {
                if (!double.IsNegativeInfinity(lastProgressAt))
                {
                    EditorUtility.ClearProgressBar();
                }
            }
        }
    }
}
