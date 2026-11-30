namespace Poyo.EditorToolbox.Editor
{
    // NOTE: 名前は保存キー、数値はキャッシュの添字になるため、既存の項目を変更しない。
    public enum EditorToolboxToggle
    {
        HierarchyToggles = 0,
        // NOTE: この機能は削除した。名前は保存キー、数値はキャッシュの添字なので、値だけ残す。
        StripVariantSuffix = 1,
        SceneSetup = 2,
        VrcSdkAutoFill = 3,
        InspectorNewWindowButton = 4,
        IrodoriColorizer = 5,
        CompletionNotifications = 6,
        NotifyUploadSound = 7,
        NotifyUploadWebhook = 8,
        NotifyBatchUploadSound = 9,
        NotifyBatchUploadWebhook = 10,
        NotifyOutfitConversionSound = 11,
        NotifyOutfitConversionWebhook = 12,
        NotifyPlayModeSound = 13,
        NotifyPlayModeWebhook = 14,
        NotifyImportSound = 15,
        NotifyImportWebhook = 16,
        InspectorCopyToButton = 17,
    }
}
