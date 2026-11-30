using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.IMGUI.Controls;
using UnityEditorInternal;
using UnityEngine;

namespace Poyo.EditorToolbox.Editor
{
    internal sealed class PackageImportWindow : EditorWindow
    {
        private const string LastDirectoryKey = "net.maaaaa.editor-toolbox.PackageImport.LastDirectory";
        private const string PackageExtension = ".unitypackage";
        private const float Padding = 4f;
        private const float RowSpacing = 4f;
        private const string DropHint = "unitypackage をここにドラッグ＆ドロップするか、「＋」で追加してください。";
        private const string EnableColorizerHint = "フォルダの色ラベルは、Irodori Colorizer を ON にすると使えます。";
        private static readonly Color DarkDividerColor = new Color(0.1f, 0.1f, 0.1f);
        private static readonly Color LightDividerColor = new Color(0.6f, 0.6f, 0.6f);
        private static readonly Color FailedColor = new Color(0.9f, 0.3f, 0.3f);
        private static readonly GUIContent QueueTitle = new GUIContent("上から順にインポートします");
        private static readonly GUIContent NoSelection =
            new GUIContent("左の一覧で unitypackage を選ぶと、中身が表示されます。");
        private static readonly GUIContent StartContent = new GUIContent("インポート開始");
        private static readonly GUIContent ClearCompletedContent = new GUIContent("完了したものを外す");
        private static readonly GUIContent StopContent = new GUIContent("中止");
        private static readonly GUIContent AllContent = new GUIContent("すべて");
        private static readonly GUIContent NoneContent = new GUIContent("なし");
        private static readonly GUIContent ReloadContent = new GUIContent("読み込み直す");
        private static readonly GUIContent ComparingLater = new GUIContent("選択件数は実行後に更新します。");
        private static readonly GUILayoutOption[] QueueScrollOptions = { GUILayout.ExpandHeight(true) };

        private struct QueueRow
        {
            internal GUIContent title;
            internal GUIContent status;
        }

        [SerializeField] private TreeViewState _treeState = new TreeViewState();
        [SerializeField] private string _selectedPath;
        private readonly Dictionary<PackageImportItem, HashSet<string>> _unchangedByItem =
            new Dictionary<PackageImportItem, HashSet<string>>();
        private readonly Dictionary<string, PackageImportLabel> _labelsById =
            new Dictionary<string, PackageImportLabel>(StringComparer.Ordinal);
        private readonly List<PackageImportLabel> _labels = new List<PackageImportLabel>();
        private readonly List<QueueRow> _rows = new List<QueueRow>();
        private PackageImportQueue _queue;
        private ReorderableList _list;
        private PackageContentTreeView _tree;
        private PackageImportItem _selectedItem;
        private GUIStyle _rowTitleStyle;
        private GUIStyle _rowStatusStyle;
        private GUIStyle _directoryStyle;
        private GUIStyle _dropHintStyle;
        private Vector2 _queueScroll;
        private GUIContent _batchStatus;
        private GUIContent _fileTitle;
        private GUIContent _directory;
        private GUIContent _selectionCount;
        private bool _canStart;
        private bool _hasCompleted;
        private bool _wasRunning;
        private int _lastVersion = -1;

        [MenuItem("Tools/" + EditorToolboxInfo.DisplayName + "/Import Packages…", false, 1051)]
        internal static void Open()
        {
            var window = GetWindow<PackageImportWindow>(false, "Import Packages", true);
            window.minSize = new Vector2(640f, 360f);
        }

        private void OnEnable()
        {
            if (EditorToolboxLegacy.IsInstalled)
            {
                return;
            }

            _queue = PackageImportQueue.Instance;
            _list = new ReorderableList(_queue.items, typeof(PackageImportItem), true, false, true, true);
            _list.drawElementCallback = DrawQueueRow;
            _list.drawNoneElementCallback = DrawDropHint;
            _list.onSelectCallback = OnSelect;
            _list.onAddCallback = PickPackage;
            _list.onCanAddCallback = CanEditList;
            _list.onCanRemoveCallback = CanEditList;
            _list.onRemoveCallback = RemoveItem;
            _list.onReorderCallback = SaveQueue;
            _tree = new PackageContentTreeView(_treeState);
            _tree.SetComparisonCache(_unchangedByItem);
            _tree.Changed += OnTreeChanged;
            _wasRunning = PackageImportRunner.IsRunning;
            RefreshLabels();
            RefreshComparisons();
            SelectItem(_queue.items.FindIndex(item => item.path == _selectedPath));
        }

        private void OnFocus()
        {
            if (_tree == null)
            {
                return;
            }

            RefreshLabels();
            _wasRunning = PackageImportRunner.IsRunning;
            if (!_wasRunning)
            {
                RefreshComparisons();
                RefreshTree();
            }

            RefreshDisplay();
        }

        private void OnInspectorUpdate()
        {
            if (_tree == null || _lastVersion == PackageImportQueue.Version)
            {
                return;
            }

            bool running = PackageImportRunner.IsRunning;
            if (_wasRunning && !running)
            {
                RefreshComparisons();
                RefreshTree();
            }

            _wasRunning = running;
            RefreshDisplay();
            Repaint();
        }

        private void OnGUI()
        {
            if (EditorToolboxLegacy.DrawWarningIfInstalled())
            {
                return;
            }

            EnsureStyles();
            bool running = PackageImportRunner.IsRunning;
            float leftWidth = Mathf.Clamp(position.width * 0.4f, 240f, 420f);
            float height = position.height - 2f * Padding;
            var left = new Rect(Padding, Padding, leftWidth - 2f * Padding, height);
            var divider = new Rect(leftWidth, 0f, 1f, position.height);
            var right = new Rect(divider.xMax + Padding, Padding, position.width - divider.xMax - 2f * Padding, height);

            GUILayout.BeginArea(left);
            DrawQueue(running);
            GUILayout.EndArea();

            EditorGUI.DrawRect(divider, EditorGUIUtility.isProSkin ? DarkDividerColor : LightDividerColor);

            GUILayout.BeginArea(right);
            DrawContents(running);
            GUILayout.EndArea();

            HandleDragAndDrop(running);
        }

        private void EnsureStyles()
        {
            if (_rowTitleStyle != null)
            {
                return;
            }

            _rowTitleStyle = new GUIStyle(EditorStyles.label) { clipping = TextClipping.Clip };
            _rowStatusStyle = new GUIStyle(EditorStyles.miniLabel) { alignment = TextAnchor.MiddleRight };
            _directoryStyle = new GUIStyle(EditorStyles.miniLabel) { clipping = TextClipping.Clip };
            _dropHintStyle = new GUIStyle(EditorStyles.wordWrappedMiniLabel) { alignment = TextAnchor.MiddleLeft };
        }

        private void DrawQueue(bool running)
        {
            GUILayout.Label(QueueTitle, EditorStyles.boldLabel);
            _list.draggable = !running;
            _list.elementHeight = _queue.items.Count == 0 ? 42f : EditorGUIUtility.singleLineHeight + 2f;
            _queueScroll = EditorGUILayout.BeginScrollView(_queueScroll, QueueScrollOptions);
            _list.DoLayoutList();
            EditorGUILayout.EndScrollView();

            if (running && _batchStatus != null)
            {
                GUILayout.Label(_batchStatus, _dropHintStyle);
            }

            EditorGUILayout.BeginHorizontal();
            if (running)
            {
                using (new EditorGUI.DisabledScope(_queue.stopRequested))
                {
                    if (GUILayout.Button(StopContent))
                    {
                        PackageImportRunner.RequestStop();
                        RefreshDisplay();
                    }
                }
            }
            else
            {
                using (new EditorGUI.DisabledScope(!_canStart || EditorApplication.isPlayingOrWillChangePlaymode))
                {
                    if (GUILayout.Button(StartContent))
                    {
                        StartImport();
                    }
                }

                using (new EditorGUI.DisabledScope(!_hasCompleted))
                {
                    if (GUILayout.Button(ClearCompletedContent))
                    {
                        ClearCompleted();
                    }
                }
            }

            EditorGUILayout.EndHorizontal();
        }

        private void DrawQueueRow(Rect rect, int index, bool active, bool focused)
        {
            if (index >= _rows.Count)
            {
                return;
            }

            var row = _rows[index];
            float statusWidth = _rowStatusStyle.CalcSize(row.status).x;
            var previousColor = GUI.contentColor;
            if (_queue.items[index].status == PackageImportStatus.Failed)
            {
                GUI.contentColor = FailedColor;
            }

            EditorGUI.LabelField(new Rect(rect.x, rect.y, Mathf.Max(0f, rect.width - statusWidth - RowSpacing),
                rect.height), row.title, _rowTitleStyle);
            EditorGUI.LabelField(new Rect(rect.xMax - statusWidth, rect.y, statusWidth, rect.height),
                row.status, _rowStatusStyle);
            GUI.contentColor = previousColor;
        }

        private void DrawDropHint(Rect rect)
        {
            rect.xMin += Padding;
            rect.xMax -= Padding;
            GUI.Label(rect, DropHint, _dropHintStyle);
        }

        private void DrawContents(bool running)
        {
            if (_selectedItem == null)
            {
                GUILayout.Label(NoSelection, EditorStyles.wordWrappedLabel);
                return;
            }

            GUILayout.Label(_fileTitle, EditorStyles.boldLabel);
            GUILayout.Label(_directory, _directoryStyle);
            if (_selectedItem.status == PackageImportStatus.Failed)
            {
                EditorGUILayout.HelpBox(_selectedItem.message, MessageType.Error);
            }

            bool editable = IsEditable(_selectedItem, running);
            EditorGUILayout.BeginHorizontal();
            using (new EditorGUI.DisabledScope(!editable))
            {
                if (GUILayout.Button(AllContent))
                {
                    UpdateSelection(true);
                }

                if (GUILayout.Button(NoneContent))
                {
                    UpdateSelection(false);
                }
            }

            using (new EditorGUI.DisabledScope(running))
            {
                if (GUILayout.Button(ReloadContent))
                {
                    ReloadPackage();
                    GUIUtility.ExitGUI();
                }
            }

            EditorGUILayout.EndHorizontal();
            bool labelsAvailable = PackageImportLabelBridge.IsAvailable;
            _tree.SetEditable(editable);
            _tree.SetLabelsAvailable(labelsAvailable);
            _tree.OnGUI(GUILayoutUtility.GetRect(0f, 100000f, 0f, 100000f));
            GUILayout.Label(_selectionCount, EditorStyles.miniLabel);
            if (!labelsAvailable)
            {
                EditorGUILayout.HelpBox(EnableColorizerHint, MessageType.Info);
            }
        }

        private void RefreshLabels()
        {
            _labels.Clear();
            _labelsById.Clear();
            var labels = PackageImportLabelBridge.IsAvailable ? PackageImportLabelBridge.GetLabels() : null;
            if (labels != null)
            {
                foreach (var label in labels)
                {
                    if (!_labelsById.ContainsKey(label.Id))
                    {
                        _labelsById.Add(label.Id, label);
                        _labels.Add(label);
                    }
                }
            }

            _tree.SetLabels(_labels, _labelsById);
        }

        private void RefreshComparisons()
        {
            if (PackageImportRunner.IsRunning)
            {
                return;
            }

            _unchangedByItem.Clear();
            foreach (var item in _queue.items)
            {
                _unchangedByItem.Add(item, PackageImportComparer.GetUnchangedGuids(item));
            }
        }

        private void RefreshDisplay()
        {
            _lastVersion = PackageImportQueue.Version;
            _rows.Clear();
            _canStart = false;
            _hasCompleted = false;
            _batchStatus = null;
            _selectionCount = ComparingLater;

            for (int i = 0; i < _queue.items.Count; i++)
            {
                var item = _queue.items[i];
                _canStart |= IsEditable(item, false);
                _hasCompleted |= IsCompleted(item);

                string status = GetStatusLabel(item.status);
                if (_unchangedByItem.TryGetValue(item, out var unchanged))
                {
                    int selected = UnityPackageSelection.CountSelectedLeaves(item.entries, item.excludedGuids, unchanged);
                    int selectable = UnityPackageSelection.CountSelectableLeaves(item.entries, unchanged);
                    status = $"{status}  {selected} / {selectable}";
                    if (item == _selectedItem)
                    {
                        string count = $"{selected} / {selectable} 件を選択";
                        if (unchanged.Count > 0)
                        {
                            count += $"（変更なし {unchanged.Count} 件）";
                        }

                        _selectionCount = new GUIContent(count);
                    }
                }

                _rows.Add(new QueueRow
                {
                    title = new GUIContent($"{i + 1}. {item.fileName}", item.path),
                    status = new GUIContent(status)
                });
            }

            if (_selectedItem != null)
            {
                _fileTitle = new GUIContent(_selectedItem.fileName, _selectedItem.path);
                string directory = Path.GetDirectoryName(_selectedItem.path);
                _directory = new GUIContent(directory, directory);
            }

            if (_queue.running)
            {
                int index = _queue.currentIndex;
                string fileName = index >= 0 && index < _queue.items.Count ? _queue.items[index].fileName : string.Empty;
                string status = $"インポート中: {_queue.batchPosition} / {_queue.batchTotal}  {fileName}";
                if (_queue.stopRequested)
                {
                    status += "（このパッケージのあとで止めます）";
                }

                _batchStatus = new GUIContent(status);
            }
        }

        private static string GetStatusLabel(PackageImportStatus status)
        {
            switch (status)
            {
                case PackageImportStatus.Importing:
                    return "インポート中";
                case PackageImportStatus.Done:
                    return "完了";
                case PackageImportStatus.Skipped:
                    return "スキップ";
                case PackageImportStatus.Failed:
                    return "失敗";
                default:
                    return "待機";
            }
        }

        private static bool IsEditable(PackageImportItem item, bool running)
        {
            return !running && (item.status == PackageImportStatus.Waiting || item.status == PackageImportStatus.Failed);
        }

        private static bool IsCompleted(PackageImportItem item)
        {
            return item.status == PackageImportStatus.Done || item.status == PackageImportStatus.Skipped;
        }

        private void SelectItem(int index)
        {
            var item = index >= 0 && index < _queue.items.Count ? _queue.items[index] : null;
            bool selectionChanged = item != _selectedItem;
            _list.index = item != null ? index : -1;
            _selectedItem = item;
            _selectedPath = item?.path;
            RefreshTree();
            if (selectionChanged)
            {
                _tree.SetSelection(Array.Empty<int>());
                _treeState.scrollPos = Vector2.zero;
            }

            RefreshDisplay();
        }

        private void RefreshTree()
        {
            bool editable = _selectedItem != null && IsEditable(_selectedItem, PackageImportRunner.IsRunning);
            _tree.SetItem(_selectedItem, editable);
        }

        private void OnSelect(ReorderableList list)
        {
            SelectItem(list.index);
        }

        private static bool CanEditList(ReorderableList list)
        {
            return !PackageImportRunner.IsRunning;
        }

        private void SaveQueue(ReorderableList list)
        {
            _queue.Save();
            RefreshDisplay();
        }

        private void OnTreeChanged()
        {
            SaveQueue(_list);
            Repaint();
        }

        private void UpdateSelection(bool select)
        {
            _selectedItem.excludedGuids.Clear();
            if (!select)
            {
                var parents = UnityPackageSelection.GetParentPaths(_selectedItem.entries);
                var unchanged = _unchangedByItem[_selectedItem];
                foreach (var entry in _selectedItem.entries)
                {
                    if (UnityPackageSelection.IsLeaf(entry, parents) && !unchanged.Contains(entry.guid))
                    {
                        _selectedItem.excludedGuids.Add(entry.guid);
                    }
                }
            }

            SaveQueue(_list);
            RefreshTree();
        }

        private void ReloadPackage()
        {
            if (!PackageImportQueue.TryReload(_selectedItem, out var error))
            {
                Debug.LogWarning(EditorToolboxInfo.LogPrefix + error);
                ShowNotification(new GUIContent(error));
                return;
            }

            _unchangedByItem[_selectedItem] = PackageImportComparer.GetUnchangedGuids(_selectedItem);
            SaveQueue(_list);
            RefreshTree();
        }

        private void StartImport()
        {
            if (!PackageImportRunner.TryStart(out var error))
            {
                ShowNotification(new GUIContent(error));
                return;
            }

            _wasRunning = true;
            RefreshDisplay();
            GUIUtility.ExitGUI();
        }

        private void RemoveItem(ReorderableList list)
        {
            int index = list.index;
            if (index < 0 || index >= _queue.items.Count)
            {
                return;
            }

            var item = _queue.items[index];
            _queue.items.RemoveAt(index);
            _unchangedByItem.Remove(item);
            _queue.Save();
            SelectItem(_queue.items.IndexOf(_selectedItem));
        }

        private void ClearCompleted()
        {
            foreach (var item in _queue.items)
            {
                if (IsCompleted(item))
                {
                    _unchangedByItem.Remove(item);
                }
            }

            _queue.items.RemoveAll(IsCompleted);
            _queue.Save();
            SelectItem(_queue.items.IndexOf(_selectedItem));
        }

        private void PickPackage(ReorderableList list)
        {
            string path = EditorUtility.OpenFilePanel("unitypackage を追加",
                EditorPrefs.GetString(LastDirectoryKey, string.Empty), "unitypackage");
            if (!string.IsNullOrEmpty(path))
            {
                EditorPrefs.SetString(LastDirectoryKey, Path.GetDirectoryName(path));
                AddPaths(new[] { path });
            }

            GUIUtility.ExitGUI();
        }

        private void AddPaths(IEnumerable<string> paths)
        {
            if (PackageImportRunner.IsRunning)
            {
                return;
            }

            string firstMessage = null;
            int lastAdded = -1;
            foreach (string path in paths)
            {
                string fullPath;
                try
                {
                    fullPath = Path.GetFullPath(path);
                }
                catch (Exception ex) when (ex is ArgumentException || ex is IOException || ex is NotSupportedException)
                {
                    string message = "ファイルのパスを読み取れませんでした: " + ex.Message;
                    Debug.LogWarning(EditorToolboxInfo.LogPrefix + message);
                    firstMessage = firstMessage ?? message;
                    continue;
                }

                if (!IsPackagePath(fullPath))
                {
                    continue;
                }

                if (_queue.items.Exists(item => string.Equals(item.path, fullPath, StringComparison.OrdinalIgnoreCase)))
                {
                    firstMessage = firstMessage ?? "すでに一覧にあります: " + Path.GetFileName(fullPath);
                    continue;
                }

                if (!PackageImportQueue.TryCreateItem(fullPath, out var item, out var error))
                {
                    Debug.LogWarning(EditorToolboxInfo.LogPrefix + error);
                    firstMessage = firstMessage ?? error;
                    continue;
                }

                lastAdded = _queue.items.Count;
                _queue.items.Add(item);
                _unchangedByItem.Add(item, PackageImportComparer.GetUnchangedGuids(item));
            }

            if (lastAdded >= 0)
            {
                _queue.Save();
                SelectItem(lastAdded);
            }

            if (firstMessage != null)
            {
                ShowNotification(new GUIContent(firstMessage));
            }
        }

        private static bool IsPackagePath(string path)
        {
            return string.Equals(Path.GetExtension(path), PackageExtension, StringComparison.OrdinalIgnoreCase);
        }

        private void HandleDragAndDrop(bool running)
        {
            var current = Event.current;
            if (current.type != EventType.DragUpdated && current.type != EventType.DragPerform)
            {
                return;
            }

            var paths = DragAndDrop.paths;
            bool canDrop = !running && Array.Exists(paths, IsPackagePath);
            DragAndDrop.visualMode = canDrop ? DragAndDropVisualMode.Copy : DragAndDropVisualMode.Rejected;
            if (canDrop && current.type == EventType.DragPerform)
            {
                DragAndDrop.AcceptDrag();
                AddPaths(paths);
            }

            current.Use();
        }
    }
}
