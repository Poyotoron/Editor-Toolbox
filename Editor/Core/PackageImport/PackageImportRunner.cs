using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Compilation;
using UnityEngine;

namespace Poyo.EditorToolbox.Editor
{
    [InitializeOnLoad]
    internal static class PackageImportRunner
    {
        private const string RunningKey = "net.maaaaa.editor-toolbox.PackageImport.Running";
        private const string TempDirectory = "Temp/EditorToolbox/PackageImport";

        private enum FinishKind
        {
            Completed,
            Failed,
            Stopped
        }

        private static double _idleSince = -1;
        private static bool _resolveAfterReload;

        internal static bool IsRunning => SessionState.GetBool(RunningKey, false);

        static PackageImportRunner()
        {
            AssetDatabase.importPackageCompleted += OnImportCompleted;
            AssetDatabase.importPackageFailed += OnImportFailed;
            AssetDatabase.importPackageCancelled += OnImportCancelled;
            CompilationPipeline.assemblyCompilationFinished += OnAssemblyCompilationFinished;
            EditorApplication.update += OnUpdate;

            var queue = PackageImportQueue.Instance;
            if (!queue.running)
            {
                return;
            }

            if (!IsRunning)
            {
                var item = GetCurrentItem(queue);
                if (item?.status == PackageImportStatus.Importing)
                {
                    item.status = PackageImportStatus.Failed;
                    item.message = "Unity が終了したため止まりました。";
                }

                queue.running = false;
                queue.phase = PackageImportPhase.None;
                queue.currentIndex = -1;
                queue.Save();
            }
            else if (queue.phase == PackageImportPhase.WaitingResult)
            {
                // NOTE: スクリプトを含むパッケージでは、完了コールバックより先にドメインリロードが起きることがある。
                //       リロード後、エディタの処理が落ち着いてからファイルが入ったかを確かめる。
                _resolveAfterReload = true;
            }
        }

        internal static bool TryStart(out string error)
        {
            if (EditorToolboxLegacy.IsInstalled)
            {
                error = "旧名の Marshmallow Jar が入っているあいだは使えません。";
                return false;
            }

            if (IsRunning)
            {
                error = "すでにインポート中です。";
                return false;
            }

            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                error = "Play モード中は開始できません。";
                return false;
            }

            if (EditorApplication.isCompiling || EditorApplication.isUpdating)
            {
                error = "コンパイル中は開始できません。少し待ってからもう一度押してください。";
                return false;
            }

            var queue = PackageImportQueue.Instance;
            int total = 0;
            foreach (var item in queue.items)
            {
                if (item.status == PackageImportStatus.Failed)
                {
                    item.status = PackageImportStatus.Waiting;
                    item.message = string.Empty;
                }

                if (item.status == PackageImportStatus.Waiting)
                {
                    total++;
                }
            }

            if (total == 0)
            {
                error = "インポートする unitypackage がありません。";
                return false;
            }

            queue.batchTotal = total;
            queue.batchPosition = 0;
            queue.importedCount = 0;
            queue.compileError = false;
            queue.stopRequested = false;
            queue.startedAt = EditorApplication.timeSinceStartup;
            queue.running = true;
            queue.phase = PackageImportPhase.Settling;
            queue.currentIndex = -1;
            _idleSince = -1;
            queue.Save();
            SessionState.SetBool(RunningKey, true);
            DeleteTemporaryFiles();

            error = string.Empty;
            return true;
        }

        internal static void RequestStop()
        {
            var queue = PackageImportQueue.Instance;
            queue.stopRequested = true;
            queue.Save();
        }

        private static void OnUpdate()
        {
            if (!IsRunning)
            {
                return;
            }

            if (EditorApplication.isPlayingOrWillChangePlaymode ||
                EditorApplication.isCompiling || EditorApplication.isUpdating)
            {
                _idleSince = -1;
                return;
            }

            var queue = PackageImportQueue.Instance;
            bool awaitingReloadResult = queue.phase == PackageImportPhase.WaitingResult && _resolveAfterReload;
            if (!awaitingReloadResult && queue.phase != PackageImportPhase.Settling)
            {
                return;
            }

            // NOTE: インポートから数フレーム後にコンパイルが始まることがあるため、結果の確認や次のインポートの前に待つ。
            double now = EditorApplication.timeSinceStartup;
            if (_idleSince < 0)
            {
                _idleSince = now;
            }

            if (now - _idleSince < 1.0)
            {
                return;
            }

            if (awaitingReloadResult)
            {
                ResolveAfterReload();
                return;
            }

            var current = GetCurrentItem(queue);
            if (current?.status == PackageImportStatus.Done)
            {
                ApplyFolderLabels(current);
                DeleteTemporaryFiles();
            }

            if (queue.stopRequested)
            {
                Finish(FinishKind.Stopped);
                return;
            }

            for (int index = queue.currentIndex + 1; index < queue.items.Count; index++)
            {
                if (queue.items[index].status == PackageImportStatus.Waiting)
                {
                    StartItem(index);
                    return;
                }
            }

            Finish(FinishKind.Completed);
        }

        private static void StartItem(int index)
        {
            var queue = PackageImportQueue.Instance;
            var item = queue.items[index];
            queue.currentIndex = index;
            queue.batchPosition++;
            item.status = PackageImportStatus.Importing;

            if (!File.Exists(item.path))
            {
                Fail("ファイルが見つかりません: " + item.fileName);
                return;
            }

            try
            {
                var file = new FileInfo(item.path);
                if (file.Length != item.fileLength || file.LastWriteTimeUtc.Ticks != item.fileLastWriteTicks)
                {
                    Fail("一覧に追加したあとにファイルが変わりました。「読み込み直す」を押してください。");
                    return;
                }
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                Fail(ex.Message);
                return;
            }

            // NOTE: 前のパッケージで入ったファイルも比較に含めるため、各行の開始時に調べる。
            var unchanged = PackageImportComparer.GetUnchangedGuids(item);
            var include = UnityPackageSelection.BuildIncludeGuids(item.entries, item.excludedGuids, unchanged);
            if (include.Count == 0)
            {
                item.status = PackageImportStatus.Skipped;
                item.message = UnityPackageSelection.CountSelectableLeaves(item.entries, unchanged) == 0
                    ? "すべて変更なしのため、インポートしませんでした。"
                    : "インポートするファイルが選ばれていません。";
                queue.phase = PackageImportPhase.Settling;
                _idleSince = -1;
                queue.Save();
                return;
            }

            string importPath = item.path;
            if (include.Count != item.entries.Count)
            {
                importPath = Path.GetFullPath(Path.Combine(TempDirectory, item.fileName));
                try
                {
                    WriteFiltered(item, importPath, include);
                }
                catch (OperationCanceledException)
                {
                    Fail("書き出しを取り消しました。");
                    return;
                }
                catch (Exception ex)
                {
                    Fail(ex.Message);
                    return;
                }
            }

            var pendingAssetGuids = new List<string>();
            foreach (var entry in item.entries)
            {
                if (!entry.isFolder && include.Contains(entry.guid))
                {
                    pendingAssetGuids.Add(entry.guid);
                }
            }

            // NOTE: ImportPackage の呼び出し中に結果が届く場合も、保存済みの状態を参照できるようにする。
            queue.pendingAssetGuids = pendingAssetGuids;
            queue.phase = PackageImportPhase.WaitingResult;
            queue.Save();
            try
            {
                AssetDatabase.ImportPackage(importPath, false);
            }
            catch (Exception ex)
            {
                Debug.LogException(ex);
                Fail(ex.Message);
            }
        }

        private static void WriteFiltered(PackageImportItem item, string path, HashSet<string> include)
        {
            double lastProgressAt = double.NegativeInfinity;
            try
            {
                UnityPackageArchive.WriteFiltered(item.path, path, include, progress =>
                {
                    double now = EditorApplication.timeSinceStartup;
                    if (now - lastProgressAt < 0.1)
                    {
                        return false;
                    }

                    lastProgressAt = now;
                    return EditorUtility.DisplayCancelableProgressBar("インポートする分を書き出しています",
                        item.fileName, progress);
                });
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }
        }

        private static PackageImportItem GetCurrentItem(PackageImportQueue queue)
        {
            int index = queue.currentIndex;
            return index >= 0 && index < queue.items.Count ? queue.items[index] : null;
        }

        private static bool IsCurrentResult(string packageName, out PackageImportItem item)
        {
            var queue = PackageImportQueue.Instance;
            item = GetCurrentItem(queue);
            if (!IsRunning || queue.phase != PackageImportPhase.WaitingResult || item == null)
            {
                return false;
            }

            string expected = Path.GetFileNameWithoutExtension(item.fileName);
            return string.Equals(Path.GetFileNameWithoutExtension(packageName), expected, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(Path.GetFileName(packageName), expected, StringComparison.OrdinalIgnoreCase);
        }

        private static void ResolveAfterReload()
        {
            _resolveAfterReload = false;
            var queue = PackageImportQueue.Instance;
            foreach (string guid in queue.pendingAssetGuids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (string.IsNullOrEmpty(path) || !File.Exists(path))
                {
                    Fail("インポートの結果を受け取れませんでした。");
                    return;
                }
            }

            MarkCurrentDone(GetCurrentItem(queue));
        }

        private static void OnImportCompleted(string packageName)
        {
            if (!IsCurrentResult(packageName, out var item))
            {
                return;
            }

            _resolveAfterReload = false;
            MarkCurrentDone(item);
        }

        private static void MarkCurrentDone(PackageImportItem item)
        {
            var queue = PackageImportQueue.Instance;
            item.status = PackageImportStatus.Done;
            queue.importedCount++;
            queue.phase = PackageImportPhase.Settling;
            _idleSince = -1;
            queue.pendingAssetGuids.Clear();
            queue.Save();
            Debug.Log(EditorToolboxInfo.LogPrefix +
                $"unitypackage をインポートしました（{queue.batchPosition}/{queue.batchTotal}）: {item.fileName}");
        }

        private static void OnImportFailed(string packageName, string errorMessage)
        {
            if (IsCurrentResult(packageName, out _))
            {
                Fail(errorMessage);
            }
        }

        private static void OnImportCancelled(string packageName)
        {
            if (IsCurrentResult(packageName, out _))
            {
                Fail("インポートが取り消されました。");
            }
        }

        private static void OnAssemblyCompilationFinished(string assemblyPath, CompilerMessage[] messages)
        {
            if (!IsRunning)
            {
                return;
            }

            var queue = PackageImportQueue.Instance;
            foreach (var message in messages)
            {
                if (message.type == CompilerMessageType.Error)
                {
                    queue.compileError = true;
                    queue.Save();
                    return;
                }
            }
        }

        private static void ApplyFolderLabels(PackageImportItem item)
        {
            if (!PackageImportLabelBridge.IsAvailable)
            {
                return;
            }

            var folderPaths = UnityPackageSelection.GetParentPaths(item.entries);
            foreach (var entry in item.entries)
            {
                if (entry.isFolder)
                {
                    folderPaths.Add(entry.path);
                }
            }

            var guidsByLabel = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            foreach (var label in PackageImportQueue.Instance.folderLabels)
            {
                if (!folderPaths.Contains(label.path) || !AssetDatabase.IsValidFolder(label.path))
                {
                    continue;
                }

                string guid = AssetDatabase.AssetPathToGUID(label.path);
                if (string.IsNullOrEmpty(guid))
                {
                    continue;
                }

                if (!guidsByLabel.TryGetValue(label.labelId, out var guids))
                {
                    guids = new List<string>();
                    guidsByLabel.Add(label.labelId, guids);
                }

                guids.Add(guid);
            }

            foreach (var pair in guidsByLabel)
            {
                PackageImportLabelBridge.ApplyProjectLabel(pair.Value.ToArray(), pair.Key);
            }
        }

        private static void DeleteTemporaryFiles()
        {
            try
            {
                if (Directory.Exists(TempDirectory))
                {
                    foreach (string path in Directory.EnumerateFiles(TempDirectory))
                    {
                        File.Delete(path);
                    }
                }
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                Debug.LogWarning(EditorToolboxInfo.LogPrefix +
                    "インポート用の一時ファイルを削除できませんでした: " + ex.Message);
            }
        }

        private static void Fail(string reason)
        {
            var queue = PackageImportQueue.Instance;
            var item = GetCurrentItem(queue);
            if (item != null)
            {
                item.status = PackageImportStatus.Failed;
                item.message = reason;
            }

            queue.pendingAssetGuids.Clear();
            DeleteTemporaryFiles();
            Debug.LogError(EditorToolboxInfo.LogPrefix +
                $"「{item?.fileName}」のインポートに失敗しました: {reason}");
            Finish(FinishKind.Failed);
        }

        private static void Finish(FinishKind kind)
        {
            var queue = PackageImportQueue.Instance;
            var item = GetCurrentItem(queue);
            queue.running = false;
            queue.phase = PackageImportPhase.None;
            queue.currentIndex = -1;
            queue.stopRequested = false;
            queue.pendingAssetGuids.Clear();
            _resolveAfterReload = false;
            queue.Save();
            SessionState.EraseBool(RunningKey);

            if (kind == FinishKind.Failed)
            {
                EditorToolboxNotifier.Notify(EditorToolboxNotificationEvent.Import, false, "インポート失敗",
                    $"「{item?.fileName}」のインポートに失敗したため、{queue.batchTotal} 件中 " +
                    $"{queue.batchPosition} 件目で止めました: {item?.message}");
                return;
            }

            double elapsed = EditorApplication.timeSinceStartup - queue.startedAt;
            if (elapsed < EditorToolboxNotifier.MinSeconds)
            {
                return;
            }

            string duration = EditorToolboxNotifier.FormatElapsed(elapsed);
            if (kind == FinishKind.Stopped)
            {
                EditorToolboxNotifier.Notify(EditorToolboxNotificationEvent.Import, true, "連続インポート中止",
                    $"unitypackage を {queue.importedCount} 件インポートして止めました（{duration}）");
            }
            else if (queue.compileError)
            {
                EditorToolboxNotifier.Notify(EditorToolboxNotificationEvent.Import, false, "コンパイルエラー",
                    $"unitypackage を {queue.importedCount} 件インポートしたあと、" +
                    $"スクリプトのコンパイルでエラーが出ました（{duration}）");
            }
            else
            {
                EditorToolboxNotifier.Notify(EditorToolboxNotificationEvent.Import, true, "連続インポート完了",
                    $"unitypackage を {queue.importedCount} 件インポートしました（{duration}）");
            }
        }
    }
}
