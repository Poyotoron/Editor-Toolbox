using System;
using System.Collections.Generic;

namespace Poyo.EditorToolbox.Editor
{
    [Serializable]
    internal sealed class PackageImportItem
    {
        public string path;
        public string fileName;
        public long fileLength;
        public long fileLastWriteTicks;
        public List<UnityPackageEntry> entries = new List<UnityPackageEntry>();
        public List<string> excludedGuids = new List<string>();
        public List<PackageImportFolderLabel> folderLabels = new List<PackageImportFolderLabel>();
        public PackageImportStatus status;
        public string message = string.Empty;
    }
}
