using UnityEditor;
using UnityEngine;

namespace Eldoria.EditorTools
{
    /// <summary>
    /// Pixel-perfect import settings for all art under Assets/Resources/Sprites (point filter, no compression,
    /// no mipmaps, 16 PPU) and streaming for music. Runs automatically on import.
    /// </summary>
    public class PixelArtImporter : AssetPostprocessor
    {
        void OnPreprocessTexture()
        {
            if (!assetPath.Replace('\\', '/').Contains("Resources/Sprites")) return;
            var ti = (TextureImporter)assetImporter;
            ti.textureType = TextureImporterType.Sprite;
            ti.spriteImportMode = SpriteImportMode.Single;
            ti.spritePixelsPerUnit = 16;
            ti.filterMode = FilterMode.Point;
            ti.textureCompression = TextureImporterCompression.Uncompressed;
            ti.mipmapEnabled = false;
            ti.alphaIsTransparency = true;
            ti.wrapMode = TextureWrapMode.Clamp;
            ti.npotScale = TextureImporterNPOTScale.None;
        }

        void OnPreprocessAudio()
        {
            var path = assetPath.Replace('\\', '/');
            if (!path.Contains("Resources/Audio/Music")) return;
            var ai = (AudioImporter)assetImporter;
            var s = ai.defaultSampleSettings;
            s.loadType = AudioClipLoadType.Streaming;
            ai.defaultSampleSettings = s;
        }

        [MenuItem("Eldoria/Reimport Pixel Art")]
        static void Reimport()
        {
            AssetDatabase.ImportAsset("Assets/Resources/Sprites", ImportAssetOptions.ImportRecursive | ImportAssetOptions.ForceUpdate);
            Debug.Log("[Eldoria] Pixel art reimported with point filtering.");
        }

        [MenuItem("Eldoria/Clear Save Data")]
        static void ClearSave()
        {
            PlayerPrefs.DeleteKey("eldoria_character_v1");
            PlayerPrefs.DeleteKey("eldoria_account_v1");
            PlayerPrefs.DeleteKey("eldoria_settings_v1");
            PlayerPrefs.Save();
            Debug.Log("[Eldoria] Save data cleared.");
        }
    }
}
