using System;

namespace Poyo.EditorToolbox.Editor
{
    [Serializable]
    internal sealed class UnityPackageEntry
    {
        public string guid = string.Empty;
        public string path;
        public bool isFolder;
        public long assetSize;
        public string assetHash = string.Empty;
    }
}
