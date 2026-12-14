using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;

namespace Eldoria.Integration.Editor
{
    /// <summary>
    /// Configures release branding (Eldoria_App_Icon.png build icon &amp; bundleVersion = 0.0.0)
    /// without altering companyName or productName so existing player save folders stay intact,
    /// and bakes the pixel-art Ashfall Sanctuary Twilight login backdrop.
    /// </summary>
    public static class BrandingSetupEditor
    {
        public const string AppIconAssetPath = "Assets/_Project/Art/UI/Eldoria_App_Icon.png";
        public const string LoginBackdropAssetPath = "Assets/_Project/Art/UI/Eldoria_Login_Backdrop.png";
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
            int slotCount = standaloneSizes != null && standaloneSizes.Length > 0 ? sizesOrOne(standaloneSizes) : 1;
            Texture2D[] standaloneIcons = new Texture2D[slotCount];
            for (int i = 0; i < slotCount; i++)
                standaloneIcons[i] = icon;
            PlayerSettings.SetIcons(NamedBuildTarget.Standalone, standaloneIcons, IconKind.Any);

            BakeLoginBackdrop();
            AssetDatabase.SaveAssets();
            Debug.Log($"[BrandingSetupEditor] Applied '{AppIconAssetPath}', '{LoginBackdropAssetPath}' & version '{ReleaseVersion}' across Default + Standalone ({slotCount} icon slots) cleanly!");
        }

        [MenuItem("Eldoria/Release/Build Login Backdrop & Branding")]
        public static void BuildLoginBackdropAndBrandingFromCli()
        {
            ApplyBrandingFromCli();
        }

        private static int sizesOrOne(int[] sizes) => sizes != null && sizes.Length > 0 ? sizes.Length : 1;

        public static void BakeLoginBackdrop()
        {
            const int width = 640;
            const int height = 360;

            var tex = new Texture2D(width, height, TextureFormat.RGBA32, false);
            tex.filterMode = FilterMode.Point;

            Color cTop = new Color(0.032f, 0.036f, 0.062f, 1f);
            Color cMid = new Color(0.088f, 0.058f, 0.095f, 1f);
            Color cHorizon = new Color(0.285f, 0.112f, 0.082f, 1f);
            Color cEmberGlow = new Color(0.56f, 0.21f, 0.08f, 1f);
            Color cGround = new Color(0.048f, 0.046f, 0.064f, 1f);

            var rng = new System.Random(20261214);
            var pixels = new Color[width * height];

            for (int y = 0; y < height; y++)
            {
                float ny = (float)y / (height - 1);
                for (int x = 0; x < width; x++)
                {
                    float nx = (float)x / (width - 1);
                    Color col;
                    if (ny > 0.34f)
                    {
                        float skyT = (ny - 0.34f) / 0.66f;
                        col = skyT < 0.5f
                            ? Color.Lerp(cHorizon, cMid, skyT * 2f)
                            : Color.Lerp(cMid, cTop, (skyT - 0.5f) * 2f);

                        // Subtle crescent-band glow near volcanic horizon
                        float glowBand = Mathf.Exp(-Mathf.Pow((ny - 0.36f) * 6.5f, 2f)) * Mathf.Exp(-Mathf.Pow((nx - 0.5f) * 2.2f, 2f));
                        col = Color.Lerp(col, cEmberGlow, glowBand * 0.55f);

                        if (ny > 0.52f && (rng.Next(0, 1000) < 2))
                            col = Color.Lerp(col, new Color(0.95f, 0.86f, 0.72f, 1f), 0.65f);
                    }
                    else
                    {
                        float gT = ny / 0.34f;
                        col = Color.Lerp(new Color(0.025f, 0.026f, 0.038f, 1f), cGround, gT);
                    }

                    // Far mountain range silhouette (y around 0.32..0.49)
                    float ridgeFar = 0.34f
                        + 0.065f * Mathf.Sin(nx * 5.2f + 0.4f)
                        + 0.035f * Mathf.Cos(nx * 13.7f - 0.8f)
                        + 0.014f * Mathf.Sin(nx * 31f);
                    if (ny <= ridgeFar && ny > 0.30f)
                        col = new Color(0.095f, 0.062f, 0.088f, 1f);

                    // Mid obsidian cliff silhouette
                    float ridgeNear = 0.29f
                        + 0.045f * Mathf.Cos(nx * 6.4f + 1.1f)
                        + 0.022f * Mathf.Sin(nx * 17.5f + 0.3f);
                    if (ny <= ridgeNear)
                    {
                        col = new Color(0.045f, 0.042f, 0.060f, 1f);
                        // Faint lava crack highlights at horizon base
                        if (ny > 0.22f && Mathf.Abs(Mathf.Sin(nx * 24f + ny * 18f)) > 0.965f)
                            col = Color.Lerp(col, new Color(0.92f, 0.36f, 0.12f, 1f), 0.65f);
                    }

                    pixels[y * width + x] = col;
                }
            }

            tex.SetPixels(pixels);

            // Stamp atmospheric pixel-art Sanctuary landmarks from Ninja Adventure Stormveil sprites
            StampSilhouette(tex, "Assets/_Project/Art/DungeonM2/Stormveil/TempleFacade.png", 64, 92, 2, new Color(0.32f, 0.25f, 0.30f, 0.88f));
            StampSilhouette(tex, "Assets/_Project/Art/DungeonM2/Stormveil/ToriiGate.png", 500, 96, 2, new Color(0.45f, 0.24f, 0.24f, 0.90f));
            StampSilhouette(tex, "Assets/_Project/Art/DungeonM2/Stormveil/SakuraFullTree.png", 18, 86, 2, new Color(0.36f, 0.22f, 0.28f, 0.90f));
            StampSilhouette(tex, "Assets/_Project/Art/DungeonM2/Stormveil/PineTree.png", 564, 94, 2, new Color(0.22f, 0.26f, 0.26f, 0.90f));
            StampSilhouette(tex, "Assets/_Project/Art/DungeonM2/Stormveil/PineTree.png", 464, 90, 2, new Color(0.24f, 0.26f, 0.28f, 0.88f));
            StampSilhouette(tex, "Assets/_Project/Art/DungeonM2/Stormveil/MossyBoulder.png", 142, 74, 2, new Color(0.24f, 0.22f, 0.26f, 0.86f));

            // Apply subtle radial dark edge vignette so center LoginCard reads effortlessly
            Color[] finalPx = tex.GetPixels();
            for (int y = 0; y < height; y++)
            {
                float cy = (y - height * 0.5f) / (height * 0.5f);
                for (int x = 0; x < width; x++)
                {
                    float cx = (x - width * 0.5f) / (width * 0.5f);
                    float d = Mathf.Clamp01(Mathf.Sqrt(cx * cx + cy * cy));
                    float dark = 1f - Mathf.Pow(d, 2.4f) * 0.55f;
                    int idx = y * width + x;
                    finalPx[idx].r *= dark;
                    finalPx[idx].g *= dark;
                    finalPx[idx].b *= dark;
                }
            }
            tex.SetPixels(finalPx);
            tex.Apply();

            string fullOut = Path.GetFullPath(LoginBackdropAssetPath);
            string dir = Path.GetDirectoryName(fullOut);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                Directory.CreateDirectory(dir);
            File.WriteAllBytes(fullOut, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);

            AssetDatabase.ImportAsset(LoginBackdropAssetPath, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
            if (AssetImporter.GetAtPath(LoginBackdropAssetPath) is TextureImporter backImp)
            {
                backImp.textureType = TextureImporterType.Sprite;
                backImp.spriteImportMode = SpriteImportMode.Single;
                backImp.filterMode = FilterMode.Point;
                backImp.mipmapEnabled = false;
                backImp.npotScale = TextureImporterNPOTScale.None;
                backImp.textureCompression = TextureImporterCompression.Uncompressed;
                backImp.SaveAndReimport();
            }
        }

        private static void StampSilhouette(Texture2D target, string assetPath, int dstX, int dstY, int scale, Color tint)
        {
            string full = Path.GetFullPath(assetPath);
            if (!File.Exists(full))
                return;

            var src = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            if (!ImageConversion.LoadImage(src, File.ReadAllBytes(full)))
            {
                Object.DestroyImmediate(src);
                return;
            }

            Color[] srcPx = src.GetPixels();
            int sw = src.width;
            int sh = src.height;
            for (int sy = 0; sy < sh; sy++)
            {
                for (int sx = 0; sx < sw; sx++)
                {
                    Color sp = srcPx[sy * sw + sx];
                    if (sp.a < 0.25f) continue;

                    Color blended = new Color(sp.r * tint.r, sp.g * tint.g, sp.b * tint.b, sp.a * tint.a);
                    for (int oy = 0; oy < scale; oy++)
                    for (int ox = 0; ox < scale; ox++)
                    {
                        int tx = dstX + sx * scale + ox;
                        int ty = dstY + sy * scale + oy;
                        if (tx < 0 || tx >= target.width || ty < 0 || ty >= target.height) continue;
                        Color bg = target.GetPixel(tx, ty);
                        target.SetPixel(tx, ty, Color.Lerp(bg, blended, blended.a));
                    }
                }
            }
            Object.DestroyImmediate(src);
        }
    }
}
