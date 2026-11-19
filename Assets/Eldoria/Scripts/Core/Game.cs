using UnityEngine;

namespace Eldoria
{
    public enum GameScreen { Title, CharacterSelect, InWorld }

    /// <summary>
    /// Root game manager: boots every module (art, audio, settings, online server, UI), owns save data and
    /// drives the screen flow Title/Login → Character Select → Sanctuary Hub ⇄ Dungeon/Overworld → Reward Summary.
    /// </summary>
    public class Game : MonoBehaviour
    {
        public static Game I;

        public GameSettings settings;
        public AccountData account;
        public CharacterData character;
        public SimulatedServer server;
        public AudioManager audio;
        public CameraRig cam;
        public UIRoot ui;
        public PlayerUnit player;
        public GameScreen screen = GameScreen.Title;
        GameObject zoneRoot;
        float autosave = 30f;

        /// <summary>Resets all static state so the game works with domain reload disabled (Unity 6 default "fast enter play mode").</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            I = null;
            Art.ResetStatics();
            LevelBuilder.ResetStatics();
            Unit.All.Clear();
            Interactable.All.Clear();
            Projectile.All.Clear();
            ZoneController.Current = null;
            CameraRig.I = null;
            InputMap.Blocked = false;
            InputMap.MenuOpen = false;
            SettingsPanel.Rebinding = false;
            EventBus.ResetStatics();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Bootstrap()
        {
            if (I != null) return;
            var go = new GameObject("Eldoria");
            go.AddComponent<Game>();
        }

        void Awake()
        {
            if (I != null && I != this) { Destroy(gameObject); return; }
            I = this;
            DontDestroyOnLoad(gameObject);
            Application.targetFrameRate = 120;
            Layers.SetupCollisionMatrix();
            Art.Init();
            settings = GameSettings.Load();
            account = AccountData.Load();
            character = CharacterData.Load();
            audio = gameObject.AddComponent<AudioManager>();
            server = gameObject.AddComponent<SimulatedServer>();
            cam = CameraRig.Create();
            ui = UIRoot.Create(this);
        }

        void Start()
        {
            ShowTitle();
        }

        // ------------------------------------------------------------------
        //  Screen flow
        // ------------------------------------------------------------------

        public void ShowTitle()
        {
            screen = GameScreen.Title;
            UnloadZone();
            if (server.Connected) server.Disconnect();
            audio.PlayMusic("bgm_title");
            ui.ShowTitle();
        }

        public void Login(string accountName, string realm)
        {
            account.accountName = string.IsNullOrEmpty(accountName) ? "Traveler" : accountName;
            account.realm = realm;
            account.Save();
            server.Connect(account.accountName, realm);
            ShowCharacterSelect();
        }

        public void ShowCharacterSelect()
        {
            screen = GameScreen.CharacterSelect;
            UnloadZone();
            audio.PlayMusic("bgm_title");
            ui.ShowCharacterSelect();
        }

        public void CreateCharacter(string name, string classId, Faction faction)
        {
            character = new CharacterData
            {
                name = string.IsNullOrEmpty(name) ? "Wanderer" : name,
                baseClass = classId,
                classId = classId,
                faction = faction,
                exists = true,
                potions = 3,
            };
            character.weapon = ItemDB.StarterWeapon(classId);
            character.armor = ItemDB.StarterArmor();
            character.Save();
            EnterWorld();
        }

        public void EnterWorld()
        {
            screen = GameScreen.InWorld;
            ui.ShowHUD();
            LoadZone(ZoneId.Sanctuary);
        }

        public void LoadZone(ZoneId id)
        {
            SaveAll();
            UnloadZone();
            zoneRoot = new GameObject("Zone_" + id);
            ZoneController z;
            switch (id)
            {
                case ZoneId.ForgottenCrypt: z = zoneRoot.AddComponent<CryptZone>(); break;
                case ZoneId.ContestedFrontier: z = zoneRoot.AddComponent<FrontierZone>(); break;
                default: z = zoneRoot.AddComponent<HubZone>(); break;
            }
            ZoneController.Current = z;
            z.Build();
            audio.PlayMusic(z.music);
            ui.OnZoneLoaded(z);
            if (EventBus.ZoneLoaded != null) EventBus.ZoneLoaded();
            server.SystemMessage("You entered " + z.zoneName + ".");
        }

        void UnloadZone()
        {
            Time.timeScale = 1f;
            player = null;
            if (cam != null) cam.target = null;
            if (zoneRoot != null)
            {
                zoneRoot.SetActive(false);
                Destroy(zoneRoot);
            }
            zoneRoot = null;
            ZoneController.Current = null;
            Unit.All.Clear();
            Interactable.All.Clear();
            Projectile.All.Clear();
        }

        public void ReturnToHub()
        {
            if (screen != GameScreen.InWorld) return;
            LoadZone(ZoneId.Sanctuary);
        }

        // ------------------------------------------------------------------
        //  Progression & inventory
        // ------------------------------------------------------------------

        public void GrantXP(int amount)
        {
            if (amount <= 0 || character == null) return;
            int before = character.Level;
            character.xp += amount;
            int after = character.Level;
            if (player != null) EventBus.ShowNumber(player.Center + Vector2.up * 1.2f, "+" + amount + " XP", Pal.Azure, false);
            if (after > before)
            {
                audio.Play("sfx_level_up", 0.9f);
                if (player != null)
                {
                    player.RecalculateStats();
                    player.hp = player.maxHP;
                    player.ember = player.maxEmber;
                    Fx.RingPulse(player.Pos, 3f, Pal.Gold, 0.6f);
                }
                EventBus.ShowToast("LEVEL UP! You are now level " + after + ". (+1 Skill Point)", Pal.Gold);
                if (after >= CombatMath.SoulBindLevel && before < CombatMath.SoulBindLevel && !character.IsHybrid)
                    EventBus.ShowToast("Level 15 reached: visit Seer Ilyra at the Soul Altar to bind a secondary soul!", Pal.Azure);
                if (EventBus.LevelUp != null) EventBus.LevelUp(after);
            }
            EventBus.FireStats();
        }

        public bool AddToInventory(Item it)
        {
            if (character.inventory.Count >= character.InventoryCapacity(account))
            {
                EventBus.ShowToast("Inventory full! Salvage items at the Ember Forge.", Pal.Red);
                return false;
            }
            character.inventory.Add(it);
            EventBus.FireInventory();
            return true;
        }

        public void Equip(Item it)
        {
            if (it == null) return;
            character.inventory.Remove(it);
            Item old = null;
            switch (it.slot)
            {
                case ItemSlot.Weapon: old = character.weapon; character.weapon = it; break;
                case ItemSlot.Armor: old = character.armor; character.armor = it; break;
                case ItemSlot.Amulet: old = character.amulet; character.amulet = it; break;
            }
            if (old != null && !string.IsNullOrEmpty(old.baseName)) character.inventory.Add(old);
            if (player != null) { player.RecalculateStats(); player.RefreshWeaponSprite(); }
            audio.Play("sfx_drop_item", 0.6f);
            EventBus.FireInventory();
        }

        public void Unequip(ItemSlot slot)
        {
            Item it = slot == ItemSlot.Weapon ? character.weapon : slot == ItemSlot.Armor ? character.armor : character.amulet;
            if (it == null || string.IsNullOrEmpty(it.baseName)) return;
            if (character.inventory.Count >= character.InventoryCapacity(account)) { EventBus.ShowToast("Inventory full.", Pal.Red); return; }
            if (slot == ItemSlot.Weapon) character.weapon = null;
            else if (slot == ItemSlot.Armor) character.armor = null;
            else character.amulet = null;
            character.inventory.Add(it);
            if (player != null) { player.RecalculateStats(); player.RefreshWeaponSprite(); }
            EventBus.FireInventory();
        }

        public void Salvage(Item it)
        {
            if (it == null || !character.inventory.Contains(it)) return;
            character.inventory.Remove(it);
            int s = it.SalvageShards(), e = it.SalvageEmber();
            character.ashShards += s;
            character.unstableEmber += e;
            audio.Play("sfx_ui_forge", 0.7f);
            EventBus.ShowToast("Salvaged " + it.DisplayName + ": +" + s + " Ash Shards" + (e > 0 ? ", +" + e + " Unstable Ember" : ""), Pal.TextDim);
            EventBus.FireInventory();
            EventBus.FireCurrency();
        }

        /// <summary>Soul-Binding at Level 15: Ash-Warden + Flame-Weaver = Hellblade.</summary>
        public bool SoulBind(string secondSoul)
        {
            if (character.Level < CombatMath.SoulBindLevel || character.IsHybrid) return false;
            var hybrid = Classes.HybridOf(character.baseClass, secondSoul);
            if (hybrid == null || !hybrid.playableInMVP) return false;
            character.secondSoul = secondSoul;
            character.classId = hybrid.id;
            character.talents.Clear(); // talent points refunded into the hybrid tree
            SaveAll();
            audio.Play("sfx_level_up", 1f);
            EventBus.ShowToast("SOUL-BOUND! You are now a " + hybrid.name + ". Your Hybrid skill [R] is unlocked.", Pal.Azure);
            // respawn the avatar with the new class
            if (player != null && ZoneController.Current != null)
            {
                Vector2 at = player.Pos;
                LoadZone(ZoneController.Current.id);
                if (player != null) { Fx.RingPulse(player.Pos, 4f, Pal.Azure, 0.8f); Fx.Glow(player.Center, Pal.Azure, 6f, 1f); }
            }
            return true;
        }

        /// <summary>
        /// Simulated "Trigger Ashfall Reset" (GDD 7.3): wipes level and gear, converts Unstable Ember 100:1
        /// plus seasonal milestones into permanent Ember Sparks.
        /// </summary>
        public string TriggerAshfall()
        {
            var c = character;
            int totalEmber = c.unstableEmber + c.carriedEmber;
            int fromEmber = totalEmber / 100;
            int milestones = 0;
            if (c.Level >= 10) milestones += 3;
            if (c.Level >= 15) milestones += 3;
            if (c.Level >= 20) milestones += 4;
            if (c.IsHybrid) milestones += 2;
            milestones += Mathf.Min(10, c.bossKills);
            milestones += Mathf.Min(10, c.worldBossKills * 2);
            milestones += Mathf.Min(5, c.pvpKills / 5);
            milestones += Mathf.Min(5, c.highestTierCleared + 1);
            int sparks = fromEmber + milestones;
            account.emberSparks += sparks;
            string title = "Ashfall Survivor S" + account.season;
            if (!account.titles.Contains(title)) account.titles.Add(title);
            account.season++;
            account.totalAshfalls++;
            account.seasonStartTicks = System.DateTime.UtcNow.Ticks;
            string summary = "THE GREAT ASHFALL sweeps across Eldoria.\n\nAll physical gear and accumulated power decay into dust.\n\n" +
                "Unstable Ember converted: " + totalEmber + " → " + fromEmber + " Ember Sparks (100 : 1)\n" +
                "Seasonal milestones: +" + milestones + " Ember Sparks\n" +
                "New title earned: \"" + title + "\"\n\n" +
                "Total Ember Sparks: " + account.emberSparks + "\nSeason " + account.season + " begins now. Theorycraft a new build!";
            CharacterData.Delete();
            character = new CharacterData();
            account.Save();
            settings.Save();
            return summary;
        }

        public void ShowRewardSummary(bool success, string title, string text, ZoneController z)
        {
            var c = character;
            string body = text + "\n\n" +
                "Monsters slain: " + z.runKills + "\n" +
                "XP gained: +" + z.runXP + "  (Level " + c.Level + ")\n" +
                "Ash Shards collected: +" + z.runShards + "\n" +
                "Unstable Ember collected: +" + z.runEmber + "\n" +
                "Loot: " + (z.runLoot.Count == 0 ? "none" : string.Join(", ", z.runLoot.ToArray()));
            SaveAll();
            ui.ShowRewardSummary(success, title, body);
        }

        public void SaveAll()
        {
            if (character != null && character.exists) character.Save();
            if (account != null) account.Save();
            if (settings != null) settings.Save();
        }

        void Update()
        {
            autosave -= Time.unscaledDeltaTime;
            if (autosave <= 0f) { autosave = 30f; if (screen == GameScreen.InWorld) SaveAll(); }
        }

        void OnApplicationQuit() { SaveAll(); }
    }
}
