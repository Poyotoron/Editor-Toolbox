using System;
using System.Collections.Generic;

namespace Poyo.EditorToolbox.Editor
{
    internal static class UnityPackageSelection
    {
        internal static HashSet<string> GetParentPaths(IReadOnlyList<UnityPackageEntry> entries)
        {
            var parentPaths = new HashSet<string>(StringComparer.Ordinal);
            foreach (var entry in entries)
            {
                var path = entry.path;
                for (var slash = path.LastIndexOf('/'); slash > 0; slash = path.LastIndexOf('/'))
                {
                    path = path.Substring(0, slash);
                    if (!parentPaths.Add(path))
                    {
                        break;
                    }
                }
            }

            return parentPaths;
        }

        internal static bool IsLeaf(UnityPackageEntry entry, HashSet<string> parentPaths)
        {
            return !entry.isFolder || !parentPaths.Contains(entry.path);
        }

        internal static int CountSelectableLeaves(
            IReadOnlyList<UnityPackageEntry> entries, ICollection<string> unchangedGuids)
        {
            return CountSelectedLeaves(entries, null, unchangedGuids);
        }

        internal static int CountSelectedLeaves(
            IReadOnlyList<UnityPackageEntry> entries, ICollection<string> excludedGuids, ICollection<string> unchangedGuids)
        {
            var parentPaths = GetParentPaths(entries);
            var count = 0;
            foreach (var entry in entries)
            {
                if (IsSelectedLeaf(entry, parentPaths, excludedGuids, unchangedGuids))
                {
                    count++;
                }
            }

            return count;
        }

        internal static HashSet<string> BuildIncludeGuids(
            IReadOnlyList<UnityPackageEntry> entries, ICollection<string> excludedGuids, ICollection<string> unchangedGuids)
        {
            var parentPaths = GetParentPaths(entries);
            var guidsByPath = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var entry in entries)
            {
                guidsByPath[entry.path] = entry.guid;
            }

            var includeGuids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var entry in entries)
            {
                if (!IsSelectedLeaf(entry, parentPaths, excludedGuids, unchangedGuids))
                {
                    continue;
                }

                includeGuids.Add(entry.guid);
                var path = entry.path;
                for (var slash = path.LastIndexOf('/'); slash > 0; slash = path.LastIndexOf('/'))
                {
                    path = path.Substring(0, slash);
                    if (guidsByPath.TryGetValue(path, out var guid))
                    {
                        includeGuids.Add(guid);
                    }
                }
            }

            return includeGuids;
        }

        private static bool IsSelectedLeaf(UnityPackageEntry entry, HashSet<string> parentPaths,
            ICollection<string> excludedGuids, ICollection<string> unchangedGuids)
        {
            return IsLeaf(entry, parentPaths) &&
                excludedGuids?.Contains(entry.guid) != true && unchangedGuids?.Contains(entry.guid) != true;
        }
    }
}
