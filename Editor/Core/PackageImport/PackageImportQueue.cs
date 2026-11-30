using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace Poyo.EditorToolbox.Editor
{
    [Serializable]
    internal sealed class PackageImportQueue
    {
        internal const string FilePath = "Temp/EditorToolbox/PackageImportQueue.json";

        private static PackageImportQueue _instance;

        public int schemaVersion = 1;
        public List<PackageImportItem> items = new List<PackageImportItem>();
        public List<PackageImportFolderLabel> folderLabels = new List<PackageImportFolderLabel>(); // 同じパスのフォルダには一覧全体で同じ色ラベルを使う。
        public bool running;
        public int currentIndex = -1;
        public PackageImportPhase phase;
        public List<string> pendingAssetGuids = new List<string>(); // 現在のパッケージでインポート予定のファイルの GUID（フォルダを除く）
        public double startedAt;
        public int batchTotal;
        public int batchPosition;
        public int importedCount;
        public bool compileError;
        public bool stopRequested;

        internal static PackageImportQueue Instance => _instance ?? (_instance = Load());
        internal static int Version { get; private set; }

        internal string GetFolderLabel(string path)
        {
            return folderLabels.Find(label => string.Equals(label.path, path, StringComparison.Ordinal))?.labelId;
        }

        internal void SetFolderLabel(string path, string labelId)
        {
            folderLabels.RemoveAll(label => string.Equals(label.path, path, StringComparison.Ordinal));
            if (labelId != null)
            {
                folderLabels.Add(new PackageImportFolderLabel { path = path, labelId = labelId });
            }
        }

        internal void Save()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
            File.WriteAllText(FilePath, JsonUtility.ToJson(this, false), Encoding.UTF8);
            Version++;
        }

        internal static bool TryCreateItem(string fullPath, out PackageImportItem item, out string error)
        {
            var candidate = new PackageImportItem { path = fullPath, fileName = Path.GetFileName(fullPath) };
            if (!TryReload(candidate, out error))
            {
                item = null;
                return false;
            }

            item = candidate;
            return true;
        }

        internal static bool TryReload(PackageImportItem item, out string error)
        {
            try
            {
                var file = new FileInfo(item.path);
                if (!file.Exists)
                {
                    error = "ファイルが見つかりません: " + item.fileName;
                    return false;
                }

                long fileLength = file.Length;
                long lastWriteTicks = file.LastWriteTimeUtc.Ticks;
                double lastProgressAt = double.NegativeInfinity;
                var entries = UnityPackageArchive.ReadEntries(item.path, progress =>
                {
                    double now = EditorApplication.timeSinceStartup;
                    if (now - lastProgressAt < 0.1)
                    {
                        return false;
                    }

                    lastProgressAt = now;
                    return EditorUtility.DisplayCancelableProgressBar("unitypackage を読み込んでいます",
                        item.fileName, progress);
                });

                var guids = new HashSet<string>(StringComparer.Ordinal);
                foreach (var entry in entries)
                {
                    guids.Add(entry.guid);
                }

                item.entries = entries;
                item.fileLength = fileLength;
                item.fileLastWriteTicks = lastWriteTicks;
                item.excludedGuids.RemoveAll(guid => !guids.Contains(guid));
                item.status = PackageImportStatus.Waiting;
                item.message = string.Empty;
                error = string.Empty;
                return true;
            }
            catch (OperationCanceledException)
            {
                error = "読み込みを取り消しました。";
                return false;
            }
            catch (Exception ex) when (ex is InvalidDataException || ex is IOException || ex is UnauthorizedAccessException)
            {
                error = ex.Message;
                return false;
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }
        }

        private static PackageImportQueue Load()
        {
            if (!File.Exists(FilePath))
            {
                return new PackageImportQueue();
            }

            try
            {
                var queue = JsonUtility.FromJson<PackageImportQueue>(File.ReadAllText(FilePath, Encoding.UTF8));
                if (queue == null)
                {
                    throw new InvalidDataException("一覧のデータが空です。");
                }

                queue.items = queue.items ?? new List<PackageImportItem>();
                queue.folderLabels = queue.folderLabels ?? new List<PackageImportFolderLabel>();
                queue.pendingAssetGuids = queue.pendingAssetGuids ?? new List<string>();
                return queue;
            }
            catch (Exception ex) when (ex is ArgumentException || ex is InvalidDataException ||
                ex is IOException || ex is UnauthorizedAccessException)
            {
                Debug.LogWarning(EditorToolboxInfo.LogPrefix +
                    "連続インポートの一覧を読めなかったため、空の一覧から始めます: " + ex.Message);
                return new PackageImportQueue();
            }
        }
    }
}
