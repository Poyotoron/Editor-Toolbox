using System;
using System.Collections.Generic;

namespace Poyo.EditorToolbox.Editor
{
    public static class PackageImportLabelBridge
    {
        // NOTE: 単体版が入っていると統合版の色付け機能はコンパイルされないため、統合版から関数を登録する。
        public static Func<IReadOnlyList<PackageImportLabel>> GetLabels;
        public static Func<string, string> GetProjectLabelId; // フォルダの GUID を受け取り、現在のラベルの ID を返す。ラベルがなければ null を返す。
        public static Action<string[], string> ApplyProjectLabel;

        internal static bool IsAvailable =>
            GetLabels != null &&
            ApplyProjectLabel != null &&
            EditorToolboxToggles.IsOn(EditorToolboxToggle.IrodoriColorizer);
    }
}
