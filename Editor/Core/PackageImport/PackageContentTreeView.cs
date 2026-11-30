using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.IMGUI.Controls;
using UnityEditorInternal;
using UnityEngine;

namespace Poyo.EditorToolbox.Editor
{
    internal sealed class PackageContentTreeView : TreeView
    {
        private const string UnchangedTooltip = "プロジェクトにあるファイルと中身が同じなので、インポートしません。";
        private const string NewTooltip = "プロジェクトにまだ無いファイルです。";
        private const string ChangedTooltip = "プロジェクトにあるファイルと中身が違います。インポートすると上書きします。";
        private static readonly GUIContent NewFallback = new GUIContent("NEW", NewTooltip);
        private static readonly GUIContent ChangedFallback = new GUIContent("更新", ChangedTooltip);
        private static readonly GUIContent NewBadgeTooltip = new GUIContent(string.Empty, NewTooltip);
        private static readonly GUIContent ChangedBadgeTooltip = new GUIContent(string.Empty, ChangedTooltip);
        private static readonly GUIContent NoLabel = new GUIContent("ラベルなし");
        private static readonly GUIContent UnknownLabel = new GUIContent("（不明なラベル）");
        private static readonly GUIContent ProjectLabelTooltip =
            new GUIContent(string.Empty, "プロジェクトで今付いているラベルです。インポートしても変えません。");
        private static readonly Texture FolderIcon = EditorGUIUtility.IconContent("Folder Icon").image;
        private static readonly GUIContent NewBadge =
            new GUIContent(EditorGUIUtility.FindTexture("PackageBadgeNew"), NewTooltip);
        private static readonly GUIContent ChangedBadge =
            new GUIContent(EditorGUIUtility.FindTexture("playLoopOff"), ChangedTooltip);

        private sealed class PackageContentTreeItem : TreeViewItem
        {
            internal readonly string path;
            internal string guid;
            internal bool isFolder = true;
            internal bool isLeaf;
            internal PackageEntryState state;
            internal readonly List<string> leafGuids = new List<string>();
            internal int unchangedCount;
            internal int selectedCount;
            internal string labelId;
            internal string projectLabelId;
            internal GUIContent nameContent;
            internal GUIContent iconContent;
            internal GUIContent badge;
            internal bool dimmed;

            internal PackageContentTreeItem(int id, int depth, string path) : base(id, depth, Path.GetFileName(path))
            {
                this.path = path;
            }
        }

        private readonly List<PackageContentTreeItem> _rows = new List<PackageContentTreeItem>();
        private readonly Dictionary<string, PackageContentTreeItem> _rowsByPath =
            new Dictionary<string, PackageContentTreeItem>(StringComparer.Ordinal);
        private readonly HashSet<string> _excluded = new HashSet<string>(StringComparer.Ordinal);
        private readonly Dictionary<string, GUIContent> _labelNames =
            new Dictionary<string, GUIContent>(StringComparer.Ordinal);
        private IReadOnlyDictionary<PackageImportItem, HashSet<string>> _comparisonCache;
        private IReadOnlyDictionary<string, PackageImportLabel> _labelsById;
        private IReadOnlyList<PackageImportLabel> _labels;
        private PackageImportItem _item;
        private GUIStyle _nameStyle;
        private GUIStyle _projectLabelStyle;
        private bool _editable;
        private bool _labelsAvailable;

        internal event Action Changed;

        internal PackageContentTreeView(TreeViewState state) : base(state)
        {
            showAlternatingRowBackgrounds = true;
        }

        internal void SetComparisonCache(IReadOnlyDictionary<PackageImportItem, HashSet<string>> comparisonCache)
        {
            _comparisonCache = comparisonCache;
        }

        internal void SetItem(PackageImportItem item, bool editable)
        {
            _item = item;
            _editable = editable;
            Reload();
            ExpandAll();
        }

        internal void SetEditable(bool editable)
        {
            _editable = editable;
        }

        internal void SetLabelsAvailable(bool available)
        {
            _labelsAvailable = available;
        }

        internal void SetLabels(IReadOnlyList<PackageImportLabel> labels,
            IReadOnlyDictionary<string, PackageImportLabel> labelsById)
        {
            _labels = labels;
            _labelsById = labelsById;
            _labelNames.Clear();
            foreach (var pair in labelsById)
            {
                _labelNames.Add(pair.Key, new GUIContent(pair.Value.Name, pair.Value.Name));
            }
        }

        protected override bool CanMultiSelect(TreeViewItem item)
        {
            return false;
        }

        protected override TreeViewItem BuildRoot()
        {
            var root = new TreeViewItem(0, -1) { children = new List<TreeViewItem>() };
            _rows.Clear();
            _rowsByPath.Clear();
            if (_item == null)
            {
                return root;
            }

            HashSet<string> unchanged = null;
            _comparisonCache?.TryGetValue(_item, out unchanged);
            foreach (var entry in _item.entries)
            {
                var row = GetOrAddRow(entry.path, root);
                row.guid = entry.guid;
                row.isFolder = entry.isFolder;
                row.state = PackageImportComparer.GetState(entry);
            }

            var queue = PackageImportQueue.Instance;
            var getProjectLabelId = PackageImportLabelBridge.IsAvailable ? PackageImportLabelBridge.GetProjectLabelId : null;
            // NOTE: 子を先に集計すると、親フォルダのチェックにも配下の葉を反映できる。
            for (int i = _rows.Count - 1; i >= 0; i--)
            {
                var row = _rows[i];
                if (row.isFolder)
                {
                    row.labelId = queue.GetFolderLabel(row.path);
                    if (getProjectLabelId != null && AssetDatabase.IsValidFolder(row.path))
                    {
                        row.projectLabelId = getProjectLabelId(AssetDatabase.AssetPathToGUID(row.path));
                    }
                }

                if (row.guid == null)
                {
                    row.state = AssetDatabase.IsValidFolder(row.path)
                        ? PackageEntryState.Unchanged : PackageEntryState.New;
                }

                PrepareRow(row, unchanged);
                if (row.parent is PackageContentTreeItem parent)
                {
                    parent.leafGuids.AddRange(row.leafGuids);
                    parent.unchangedCount += row.unchangedCount;
                }
            }

            RecountSelection();
            return root;
        }

        private PackageContentTreeItem GetOrAddRow(string path, TreeViewItem root)
        {
            if (_rowsByPath.TryGetValue(path, out var row))
            {
                return row;
            }

            int slash = path.LastIndexOf('/');
            var parent = root;
            if (slash > 0)
            {
                string parentPath = path.Substring(0, slash);
                if (parentPath != "Assets" || _rowsByPath.ContainsKey(parentPath))
                {
                    parent = GetOrAddRow(parentPath, root);
                }
            }

            row = new PackageContentTreeItem(_rows.Count + 1, parent.depth + 1, path);
            parent.AddChild(row);
            _rowsByPath.Add(path, row);
            _rows.Add(row);
            return row;
        }

        private static void PrepareRow(PackageContentTreeItem row, HashSet<string> unchanged)
        {
            row.isLeaf = row.guid != null && (!row.isFolder || !row.hasChildren);
            if (row.isLeaf)
            {
                bool isUnchanged = unchanged?.Contains(row.guid) ?? (row.state == PackageEntryState.Unchanged);
                if (isUnchanged)
                {
                    row.state = PackageEntryState.Unchanged;
                    row.unchangedCount = 1;
                }
                else
                {
                    row.leafGuids.Add(row.guid);
                }
            }

            row.dimmed = row.leafGuids.Count == 0;
            var tooltip = row.dimmed ? UnchangedTooltip : row.path;
            row.nameContent = new GUIContent(row.displayName, tooltip);
            var icon = row.isFolder ? FolderIcon : InternalEditorUtility.GetIconForFile(row.path);
            row.iconContent = new GUIContent(icon, tooltip);
            if (row.state == PackageEntryState.New)
            {
                row.badge = NewBadge.image != null ? NewBadge : NewFallback;
            }
            else if (!row.isFolder && row.state == PackageEntryState.Changed)
            {
                row.badge = ChangedBadge.image != null ? ChangedBadge : ChangedFallback;
            }
        }

        private void RecountSelection()
        {
            _excluded.Clear();
            _excluded.UnionWith(_item.excludedGuids);
            foreach (var row in _rows)
            {
                row.selectedCount = 0;
                foreach (var guid in row.leafGuids)
                {
                    if (!_excluded.Contains(guid))
                    {
                        row.selectedCount++;
                    }
                }
            }
        }

        protected override void RowGUI(RowGUIArgs args)
        {
            _nameStyle = _nameStyle ?? new GUIStyle(EditorStyles.label) { clipping = TextClipping.Clip };
            var row = (PackageContentTreeItem)args.item;
            var rect = args.rowRect;
            float x = rect.x + GetContentIndent(row);
            var toggleRect = new Rect(x, rect.y, 16f, rect.height);
            bool isChecked = !row.dimmed && row.selectedCount == row.leafGuids.Count;
            using (new EditorGUI.DisabledScope(!_editable || row.dimmed))
            {
                EditorGUI.BeginChangeCheck();
                EditorGUI.showMixedValue = row.selectedCount > 0 && row.selectedCount < row.leafGuids.Count;
                bool next = EditorGUI.Toggle(toggleRect, isChecked);
                EditorGUI.showMixedValue = false;
                if (EditorGUI.EndChangeCheck())
                {
                    SetChecked(row, next);
                }
            }

            float right = rect.xMax - 2f;
            float badgeWidth = row.badge?.image != null ? row.badge.image.width : 36f;
            if (row.badge != null)
            {
                right -= badgeWidth;
                var badgeRect = new Rect(right, rect.y, badgeWidth, rect.height);
                if (row.badge.image != null)
                {
                    // NOTE: ラベルで画像を描くと、ツリーのアイコンサイズに合わせて横に縮む。
                    GUI.DrawTexture(badgeRect, row.badge.image, ScaleMode.ScaleToFit);
                    var tooltip = row.state == PackageEntryState.New ? NewBadgeTooltip : ChangedBadgeTooltip;
                    GUI.Label(badgeRect, tooltip, GUIStyle.none);
                }
                else
                {
                    GUI.Label(badgeRect, row.badge, EditorStyles.miniBoldLabel);
                }
            }

            if (row.isFolder && _labelsAvailable)
            {
                right -= 120f;
                DrawLabelMenu(new Rect(right, rect.y, 120f, rect.height), row);
                right -= 4f;
            }

            using (new EditorGUI.DisabledScope(row.dimmed))
            {
                GUI.Label(new Rect(x + 16f, rect.y, 16f, rect.height), row.iconContent);
                float nameX = x + 34f;
                GUI.Label(new Rect(nameX, rect.y, Mathf.Max(0f, right - nameX), rect.height), row.nameContent, _nameStyle);
            }
        }

        private void SetChecked(PackageContentTreeItem row, bool isChecked)
        {
            if (isChecked)
            {
                var selected = new HashSet<string>(row.leafGuids, StringComparer.Ordinal);
                _item.excludedGuids.RemoveAll(selected.Contains);
            }
            else
            {
                foreach (var guid in row.leafGuids)
                {
                    if (_excluded.Add(guid))
                    {
                        _item.excludedGuids.Add(guid);
                    }
                }
            }

            RecountSelection();
            Changed?.Invoke();
        }

        private void DrawLabelMenu(Rect rect, PackageContentTreeItem row)
        {
            var content = NoLabel;
            bool hasColor = false;
            bool showProjectLabel = false;
            var color = default(Color);
            if (!string.IsNullOrEmpty(row.labelId))
            {
                if (_labelsById.TryGetValue(row.labelId, out var label))
                {
                    hasColor = true;
                    color = label.Color;
                    content = _labelNames[row.labelId];
                }
                else
                {
                    content = UnknownLabel;
                }
            }
            else if (!string.IsNullOrEmpty(row.projectLabelId) &&
                _labelsById.TryGetValue(row.projectLabelId, out var projectLabel))
            {
                hasColor = true;
                showProjectLabel = true;
                color = projectLabel.Color;
                content = _labelNames[row.projectLabelId];
                _projectLabelStyle = _projectLabelStyle ?? new GUIStyle(EditorStyles.miniLabel)
                {
                    normal = { textColor = Color.gray }
                };
            }

            using (new EditorGUI.DisabledScope(!_editable))
            {
                if (GUI.Button(rect, GUIContent.none, EditorStyles.miniPullDown))
                {
                    ShowLabelMenu(rect, row);
                }

                float textX = rect.x + 4f;
                if (hasColor)
                {
                    EditorGUI.DrawRect(new Rect(textX, rect.center.y - 5f, 10f, 10f), color);
                    textX += 14f;
                }

                GUI.Label(new Rect(textX, rect.y, rect.xMax - textX - 16f, rect.height),
                    content, showProjectLabel ? _projectLabelStyle : EditorStyles.miniLabel);
                if (showProjectLabel)
                {
                    GUI.Label(rect, ProjectLabelTooltip, GUIStyle.none);
                }
            }
        }

        private void ShowLabelMenu(Rect rect, PackageContentTreeItem row)
        {
            var item = _item;
            string path = row.path;
            var menu = new GenericMenu();
            var clearLabel = NoLabel;
            if (!string.IsNullOrEmpty(row.projectLabelId) &&
                _labelsById.TryGetValue(row.projectLabelId, out var projectLabel))
            {
                clearLabel = new GUIContent($"今のラベルのまま（{projectLabel.Name}）");
            }

            menu.AddItem(clearLabel, string.IsNullOrEmpty(row.labelId), () => SetLabel(item, path, null));
            menu.AddSeparator(string.Empty);
            foreach (var label in _labels)
            {
                menu.AddItem(_labelNames[label.Id], row.labelId == label.Id, () => SetLabel(item, path, label.Id));
            }

            menu.DropDown(rect);
        }

        private void SetLabel(PackageImportItem item, string path, string labelId)
        {
            if (_item != item || !_editable || PackageImportRunner.IsRunning ||
                !PackageImportLabelBridge.IsAvailable || !_rowsByPath.TryGetValue(path, out var row))
            {
                return;
            }

            PackageImportQueue.Instance.SetFolderLabel(path, labelId);
            row.labelId = labelId;
            Changed?.Invoke();
        }
    }
}
