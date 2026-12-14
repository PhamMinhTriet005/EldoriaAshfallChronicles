using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;

namespace Eldoria.Integration.Editor
{
    /// <summary>
    /// Configures release branding (Eldoria_App_Icon.png build icon &amp; bundleVersion = 0.0.0)
    /// without altering companyName or productName so existing player save folders stay intact.
    /// </summary>
    public static class BrandingSetupEditor
    {
        public const string AppIconAssetPath = "Assets/_Project/Art/UI/Eldoria_App_Icon.png";
        public const string ReleaseVersion = "0.0.0";

        [MenuItem("Eldoria/Release/Apply App Icon & Version 0.0.0")]
        public static void ApplyBrandingFromCli()
        {
            if (!File.Exists(AppIconAssetPath))
                throw new FileNotFoundException($"App icon asset missing at '{AppIconAssetPath}'.", AppIconAssetPath);

            AssetDatabase.ImportAsset(AppIconAssetPath, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);

            if (AssetImporter.GetAtPath(AppIconAssetPath) is TextureImporter importer)
            {
                bool dirty = false;
                if (importer.textureType != TextureImporterType.Default) { importer.textureType = TextureImporterType.Default; dirty = true; }
                if (importer.npotScale != TextureImporterNPOTScale.None) { importer.npotScale = TextureImporterNPOTScale.None; dirty = true; }
                if (importer.mipmapEnabled) { importer.mipmapEnabled = false; dirty = true; }
                if (!importer.alphaIsTransparency) { importer.alphaIsTransparency = true; dirty = true; }
                if (importer.maxTextureSize != 1024) { importer.maxTextureSize = 1024; dirty = true; }
                if (importer.filterMode != FilterMode.Bilinear) { importer.filterMode = FilterMode.Bilinear; dirty = true; }
                if (importer.textureCompression != TextureImporterCompression.Uncompressed) { importer.textureCompression = TextureImporterCompression.Uncompressed; dirty = true; }

                if (dirty)
                    importer.SaveAndReimport();
            }

            Texture2D icon = AssetDatabase.LoadAssetAtPath<Texture2D>(AppIconAssetPath);
            if (icon == null)
                throw new System.InvalidOperationException($"Failed to load Texture2D from '{AppIconAssetPath}'.");

            PlayerSettings.bundleVersion = ReleaseVersion;
            PlayerSettings.SetIcons(NamedBuildTarget.Unknown, new[] { icon }, IconKind.Any);

            int[] standaloneSizes = PlayerSettings.GetIconSizes(NamedBuildTarget.Standalone, IconKind.Any);
            int slotCount = standaloneSizes != null && standaloneSizes.Length > 0 ? standaloneSizes.Length : 1;
            Texture2D[] standaloneIcons = new Texture2D[slotCount];
            for (int i = 0; i < slotCount; i++)
                standaloneIcons[i] = icon;
            PlayerSettings.SetIcons(NamedBuildTarget.Standalone, standaloneIcons, IconKind.Any);

            AssetDatabase.SaveAssets();
            Debug.Log($"[BrandingSetupEditor] Applied '{AppIconAssetPath}' & version '{ReleaseVersion}' across Default + Standalone ({slotCount} icon slots) cleanly!");
        }
    }
}
