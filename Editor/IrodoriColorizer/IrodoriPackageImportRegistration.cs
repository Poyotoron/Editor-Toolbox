using System.Collections.Generic;
using Poyo.EditorToolbox.Editor;
using UnityEditor;

namespace Poyo.EditorToolbox.IrodoriColorizer.Editor
{
    [InitializeOnLoad]
    internal static class IrodoriPackageImportRegistration
    {
        static IrodoriPackageImportRegistration()
        {
            PackageImportLabelBridge.GetLabels = GetLabels;
            PackageImportLabelBridge.ApplyProjectLabel = IrodoriMenu.ApplyProject;
        }

        private static IReadOnlyList<PackageImportLabel> GetLabels()
        {
            var visibleLabels = IrodoriLabelResolver.GetVisibleLabels();
            var labels = new List<PackageImportLabel>(visibleLabels.Count);
            foreach (var label in visibleLabels)
            {
                labels.Add(new PackageImportLabel(label.Id, label.Name, label.Color));
            }

            return labels;
        }
    }
}
