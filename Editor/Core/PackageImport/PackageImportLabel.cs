using UnityEngine;

namespace Poyo.EditorToolbox.Editor
{
    public readonly struct PackageImportLabel
    {
        public readonly string Id;
        public readonly string Name;
        public readonly Color Color;

        public PackageImportLabel(string id, string name, Color color)
        {
            Id = id;
            Name = name;
            Color = color;
        }
    }
}
