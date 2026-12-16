using System.Collections.Generic;
using System.IO;
using Eldoria.Combat.Loot;
using UnityEditor;
using UnityEngine;

namespace Eldoria.Combat.Editor
{
    /// <summary>
    /// Copies Ninja Adventure item icons and loot SFX into M2 folders and generates
    /// AffixDefinition, ItemBaseDefinition, and LootTableDefinition ScriptableObject assets.
    /// </summary>
    public static class M2DataBuilder
    {
        public const string NinjaPackRoot = @"C:\Users\ADMIN\Downloads\Ninja Adventure - Asset Pack\Ninja Adventure - Asset Pack";
        public const string DataRoot = "Assets/_Project/Data";
        public const string ItemArtRoot = "Assets/_Project/Art/Items";
        public const string EnemySfxRoot = "Assets/_Project/Audio/SFX/Enemies";

        private static readonly (string key, string srcRel, string dstRel)[] ItemIcons =
        {
            ("Sword", @"Items\Equipment\Weapon\Sword.png", "Equipment/Sword.png"),
            ("BigSword", @"Items\WeaponCharacter\BigSword\Sprite.png", "Equipment/BigSword.png"),
            ("MagicWand", @"Items\WeaponCharacter\MagicWand\Sprite.png", "Equipment/MagicWand.png"),
            ("Sai", @"Items\WeaponCharacter\Sai\Sprite.png", "Equipment/Sai.png"),
            ("Axe", @"Items\WeaponCharacter\Axe\Sprite.png", "Equipment/Axe.png"),
            ("Katana", @"Items\WeaponCharacter\Katana\Sprite.png", "Equipment/Katana.png"),
            ("Hammer", @"Items\WeaponCharacter\Hammer\Sprite.png", "Equipment/Hammer.png"),
            ("BookFire", @"Items\Equipment\Book\BookFire.png", "Equipment/BookFire.png"),
            ("ArmorSamuraiRed", @"Items\Equipment\Armor\ArmorSamuraiRed.png", "Equipment/ArmorSamuraiRed.png"),
            ("ArmorIron", @"Items\Equipment\Armor\ArmorIron.png", "Equipment/ArmorIron.png"),
            ("HoodDark", @"Items\Equipment\Hat\HoodDark.png", "Equipment/HoodDark.png"),
            ("ShoesNinjaDark", @"Items\Equipment\Shoes\BootsIron.png", "Equipment/ShoesNinjaDark.png"),
            ("BootsWinged", @"Items\Equipment\Shoes\BootsWinged.png", "Equipment/BootsWinged.png"),
            ("BraceletGold", @"Items\Equipment\Hand\BraceletGold.png", "Equipment/BraceletGold.png"),
            ("RingJewelGold", @"Items\Equipment\Ring\RingJewelGold.png", "Equipment/RingJewelGold.png"),
            ("Lance", @"Items\WeaponCharacter\Lance\Sprite.png", "Equipment/Lance.png"),
            ("Rapier", @"Items\WeaponCharacter\Rapier\Sprite.png", "Equipment/Rapier.png"),
            ("Bow2", @"Items\WeaponCharacter\Bow2\Sprite.png", "Equipment/Bow2.png"),
            ("BookThunder", @"Items\Equipment\Book\BookThunder.png", "Equipment/BookThunder.png"),
            ("BookWind", @"Items\Equipment\Book\BookWind.png", "Equipment/BookWind.png"),
            ("Ninjaku", @"Items\WeaponCharacter\Ninjaku\Sprite.png", "Equipment/Ninjaku.png"),
            ("ArmorSamuraiBlue", @"Items\Equipment\Armor\ArmorSamuraiBlue.png", "Equipment/ArmorSamuraiBlue.png"),
            ("ArmorNinjaGold", @"Items\Equipment\Armor\ArmorNinjaGold.png", "Equipment/ArmorNinjaGold.png"),
            ("HelmetSamuraiRed", @"Items\Equipment\Helmet\HelmetSamuraiRed.png", "Equipment/HelmetSamuraiRed.png"),
            ("HatWitchRed", @"Items\Equipment\Hat\HatWitchRed.png", "Equipment/HatWitchRed.png"),
            ("TiaraJewelGold", @"Items\Equipment\Jewelry\TiaraJewelGold.png", "Equipment/TiaraJewelGold.png"),
            ("RingSkullPurple", @"Items\Equipment\Ring\RingSkullPurple.png", "Equipment/RingSkullPurple.png"),
            ("MagicSword", @"Items\Equipment\Weapon\MagicSword.png", "Equipment/MagicSword.png"),
            ("ArmorGold", @"Items\Equipment\Armor\ArmorGold.png", "Equipment/ArmorGold.png"),
            ("TiaraJewelPurple", @"Items\Equipment\Jewelry\TiaraJewelPurple.png", "Equipment/TiaraJewelPurple.png"),
            ("RingJewelPurple", @"Items\Equipment\Ring\RingJewelPurple.png", "Equipment/RingJewelPurple.png"),
            ("AshShards", @"Items\Resource\Rock.png", "World/AshShards.png"),
            ("UnstableEmber", @"Items\Resource\GemRed.png", "World/UnstableEmber.png"),
            ("EmberSparks", @"Items\Resource\GemYellow.png", "World/EmberSparks.png"),
            ("PotionOrb", @"Items\Potion\LifePot.png", "World/PotionOrb.png"),
            ("EmberChest", @"Items\Treasure\BigTreasureChest.png", "World/EmberChest.png"),
            ("EmberAnvil", @"Items\Equipment\Tool\Anvil.png", "World/EmberAnvil.png")
        };

        public static IReadOnlyList<(string key, string assetPath)> GetExportedIconAssetPaths()
        {
            var list = new List<(string key, string assetPath)>(ItemIcons.Length);
            for (int i = 0; i < ItemIcons.Length; i++)
            {
                list.Add((ItemIcons[i].key, $"{ItemArtRoot}/{ItemIcons[i].dstRel}"));
            }
            return list;
        }

        private static readonly (string srcRel, string dstFile)[] LootSfx =
        {
            (@"Audio\Sounds\Bonus\Coin.wav", "sfx_drop_ash.wav"),
            (@"Audio\Sounds\Bonus\PowerUp2.wav", "sfx_drop_legendary.wav"),
            (@"Audio\Sounds\Menu\Accept4.wav", "sfx_ui_forge.wav")
        };

        [MenuItem("Eldoria/M2/1. Build Loot & Item Data")]
        public static void BuildAllData()
        {
            EnsureFolder("Assets/_Project/Art");
            EnsureFolder(ItemArtRoot);
            EnsureFolder(ItemArtRoot + "/Equipment");
            EnsureFolder(ItemArtRoot + "/World");
            EnsureFolder("Assets/_Project/Audio/SFX");
            EnsureFolder(EnemySfxRoot);
            EnsureFolder(DataRoot);
            EnsureFolder(DataRoot + "/Affixes");
            EnsureFolder(DataRoot + "/Items");
            EnsureFolder(DataRoot + "/LootTables");

            var iconSprites = ImportIcons();
            ImportAudio();
            AssetDatabase.Refresh();

            // Re-load imported sprites after Refresh
            foreach (var entry in ItemIcons)
            {
                string assetPath = $"{ItemArtRoot}/{entry.dstRel}";
                var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(assetPath);
                if (sprite != null) iconSprites[entry.key] = sprite;
            }

            CreateAffixAssets();
            CreateItemAssets(iconSprites);
            CreateLootTableAssets();

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[M2DataBuilder] Built Affixes, Items, LootTables, and imported Ninja Adventure item icons/SFX.");
        }

        private static Dictionary<string, Sprite> ImportIcons()
        {
            var result = new Dictionary<string, Sprite>();
            if (!Directory.Exists(NinjaPackRoot))
            {
                Debug.LogWarning($"[M2DataBuilder] Ninja Adventure pack not found at {NinjaPackRoot}; skipping icon copy.");
                return result;
            }

            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            foreach (var entry in ItemIcons)
            {
                string src = Path.Combine(NinjaPackRoot, entry.srcRel);
                string assetPath = $"{ItemArtRoot}/{entry.dstRel}";
                string dst = Path.Combine(projectRoot, assetPath);
                if (File.Exists(src) && !File.Exists(dst))
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(dst));
                    File.Copy(src, dst, false);
                }
            }
            AssetDatabase.Refresh();

            foreach (var entry in ItemIcons)
            {
                string assetPath = $"{ItemArtRoot}/{entry.dstRel}";
                var importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
                if (importer != null)
                {
                    importer.textureType = TextureImporterType.Sprite;
                    importer.spritePixelsPerUnit = 16f;
                    importer.filterMode = FilterMode.Point;
                    importer.textureCompression = TextureImporterCompression.Uncompressed;
                    importer.SaveAndReimport();
                }
            }
            return result;
        }

        private static void ImportAudio()
        {
            if (!Directory.Exists(NinjaPackRoot)) return;
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            foreach (var entry in LootSfx)
            {
                string src = Path.Combine(NinjaPackRoot, entry.srcRel);
                string dst = Path.Combine(projectRoot, EnemySfxRoot, entry.dstFile);
                if (File.Exists(src) && !File.Exists(dst))
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(dst));
                    File.Copy(src, dst, false);
                }
            }
        }

        private static void CreateAffixAssets()
        {
            foreach (AffixData data in ItemCatalogFactory.CreateDefaultAffixes())
            {
                string path = $"{DataRoot}/Affixes/Affix_{data.Id}.asset";
                var asset = AssetDatabase.LoadAssetAtPath<AffixDefinition>(path);
                if (asset == null)
                {
                    asset = ScriptableObject.CreateInstance<AffixDefinition>();
                    asset.Data = data;
                    AssetDatabase.CreateAsset(asset, path);
                }
                else
                {
                    asset.Data = data;
                    EditorUtility.SetDirty(asset);
                }
            }
        }

        private static void CreateItemAssets(Dictionary<string, Sprite> icons)
        {
            foreach (ItemBaseData data in ItemCatalogFactory.CreateDefaultItemCatalog())
            {
                string path = $"{DataRoot}/Items/ItemBase_{data.Id}.asset";
                var asset = AssetDatabase.LoadAssetAtPath<ItemBaseDefinition>(path);
                Sprite icon = (!string.IsNullOrEmpty(data.IconResourceKey) && icons.TryGetValue(data.IconResourceKey, out Sprite s)) ? s : null;
                if (asset == null)
                {
                    asset = ScriptableObject.CreateInstance<ItemBaseDefinition>();
                    asset.Data = data;
                    asset.Icon = icon;
                    AssetDatabase.CreateAsset(asset, path);
                }
                else
                {
                    asset.Data = data;
                    if (icon != null) asset.Icon = icon;
                    EditorUtility.SetDirty(asset);
                }
            }
        }

        private static void CreateLootTableAssets()
        {
            LootTableData[] tables =
            {
                ItemCatalogFactory.CreateTier1LootTable(),
                ItemCatalogFactory.CreateTier2LootTable(),
                ItemCatalogFactory.CreateTier3EliteLootTable(),
                ItemCatalogFactory.CreateBossLootTable(),
                ItemCatalogFactory.CreateBossEmberChestTable()
            };

            foreach (LootTableData data in tables)
            {
                string path = $"{DataRoot}/LootTables/LootTable_{data.Id}.asset";
                var asset = AssetDatabase.LoadAssetAtPath<LootTableDefinition>(path);
                if (asset == null)
                {
                    asset = ScriptableObject.CreateInstance<LootTableDefinition>();
                    asset.Data = data;
                    AssetDatabase.CreateAsset(asset, path);
                }
                else
                {
                    asset.Data = data;
                    EditorUtility.SetDirty(asset);
                }
            }
        }

        private static void EnsureFolder(string folder)
        {
            if (AssetDatabase.IsValidFolder(folder)) return;
            string parent = Path.GetDirectoryName(folder).Replace('\\', '/');
            string leaf = Path.GetFileName(folder);
            if (!AssetDatabase.IsValidFolder(parent)) EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, leaf);
        }
    }
}
