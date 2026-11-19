using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace Eldoria
{
    /// <summary>Owns the canvas and routes between screens, HUD, management panels and modals.</summary>
    public class UIRoot : MonoBehaviour
    {
        public Game game;
        public Canvas canvas;
        public RectTransform root, worldLayer, hudLayer, panelLayer, modalLayer, toastLayer;
        public HUD hud;
        public WorldUI world;
        public ChatUI chat;
        GameObject screenObj;
        readonly List<GameObject> openPanels = new List<GameObject>();
        GameObject modal;
        readonly List<Text> toasts = new List<Text>();
        public string currentPanel = "";

        public static UIRoot Create(Game g)
        {
            if (EventSystem.current == null)
            {
                var es = new GameObject("EventSystem");
                es.AddComponent<EventSystem>();
                var mod = es.AddComponent<InputSystemUIInputModule>();
                mod.AssignDefaultActions();
                DontDestroyOnLoad(es);
            }
            var go = new GameObject("UI");
            DontDestroyOnLoad(go);
            var ui = go.AddComponent<UIRoot>();
            ui.game = g;
            ui.canvas = go.AddComponent<Canvas>();
            ui.canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            ui.canvas.sortingOrder = 10;
            var scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;
            go.AddComponent<GraphicRaycaster>();
            ui.root = (RectTransform)go.transform;
            ui.worldLayer = UIK.Stretch(UIK.Node(go.transform, "World"));
            ui.hudLayer = UIK.Stretch(UIK.Node(go.transform, "HUD"));
            ui.panelLayer = UIK.Stretch(UIK.Node(go.transform, "Panels"));
            ui.modalLayer = UIK.Stretch(UIK.Node(go.transform, "Modals"));
            ui.toastLayer = UIK.Stretch(UIK.Node(go.transform, "Toasts"));
            ui.world = ui.worldLayer.gameObject.AddComponent<WorldUI>();
            ui.world.Init(ui);
            EventBus.Toast += ui.Toast;
            return ui;
        }

        // ---------------- Screens ----------------

        void ClearScreen()
        {
            if (screenObj != null) Destroy(screenObj);
            screenObj = null;
            CloseAllPanels();
            CloseModal();
        }

        public void ShowTitle()
        {
            ClearScreen();
            HideHUD();
            screenObj = TitleScreen.Build(this).gameObject;
        }

        public void ShowCharacterSelect()
        {
            ClearScreen();
            HideHUD();
            screenObj = CharacterSelectScreen.Build(this).gameObject;
        }

        public void ShowHUD()
        {
            ClearScreen();
            if (hud == null)
            {
                hud = HUD.Build(this);
                chat = ChatUI.Build(this);
            }
            hud.gameObject.SetActive(true);
            chat.gameObject.SetActive(true);
            worldLayer.gameObject.SetActive(true);
        }

        void HideHUD()
        {
            if (hud != null) hud.gameObject.SetActive(false);
            if (chat != null) chat.gameObject.SetActive(false);
            InputMap.Blocked = false;
        }

        public void OnZoneLoaded(ZoneController z)
        {
            CloseAllPanels();
            if (hud != null) hud.OnZone(z);
            world.Clear();
        }

        // ---------------- Panels ----------------

        public bool AnyPanelOpen { get { return openPanels.Count > 0 || modal != null; } }

        public void CloseAllPanels()
        {
            foreach (var p in openPanels) if (p != null) Destroy(p);
            openPanels.Clear();
            currentPanel = "";
            InputMap.MenuOpen = modal != null;
        }

        GameObject OpenPanel(string id, System.Func<RectTransform> build)
        {
            bool same = currentPanel == id;
            CloseAllPanels();
            if (same) return null; // toggle off
            var p = build();
            if (p == null) return null;
            openPanels.Add(p.gameObject);
            currentPanel = id;
            InputMap.MenuOpen = true;
            if (game != null) game.audio.Play("sfx_ui_open", 0.4f, SfxBus.UI);
            return p.gameObject;
        }

        public void TogglePanel(string id)
        {
            switch (id)
            {
                case "inventory": OpenPanel(id, () => InventoryPanel.Build(this, false)); break;
                case "talents": OpenPanel(id, () => TalentPanel.Build(this)); break;
                case "map": OpenPanel(id, () => MapPanel.Build(this)); break;
                case "season": OpenPanel(id, () => SeasonPanel.Build(this)); break;
                case "settings": OpenPanel(id, () => SettingsPanel.Build(this)); break;
                case "credits": OpenPanel(id, () => CreditsPanel.Build(this)); break;
            }
        }

        public void RefreshPanel()
        {
            string id = currentPanel;
            if (string.IsNullOrEmpty(id)) return;
            currentPanel = "";
            CloseAllPanels();
            switch (id)
            {
                case "forge": OpenPanel(id, () => InventoryPanel.Build(this, true)); break;
                case "altar": OpenPanel(id, () => SoulAltarPanel.Build(this)); break;
                case "legacy": OpenPanel(id, () => LegacyPanel.Build(this)); break;
                case "merchant": OpenPanel(id, () => MerchantPanel.Build(this)); break;
                default: TogglePanel(id); break;
            }
        }

        public void OpenNPC(NPCRole role, NPC npc)
        {
            switch (role)
            {
                case NPCRole.Forge: OpenPanel("forge", () => InventoryPanel.Build(this, true)); break;
                case NPCRole.SoulAltar: OpenPanel("altar", () => SoulAltarPanel.Build(this)); break;
                case NPCRole.Legacy: OpenPanel("legacy", () => LegacyPanel.Build(this)); break;
                case NPCRole.Faction: OpenPanel("season", () => SeasonPanel.Build(this)); break;
                case NPCRole.Merchant: OpenPanel("merchant", () => MerchantPanel.Build(this)); break;
            }
        }

        public void OpenDungeonPrep()
        {
            CloseAllPanels();
            ShowModal(DungeonPrepModal.Build(this));
        }

        // ---------------- Modals ----------------

        public void ShowModal(RectTransform m)
        {
            CloseModal();
            modal = m.gameObject;
            InputMap.MenuOpen = true;
        }

        public void CloseModal()
        {
            if (modal != null) Destroy(modal);
            modal = null;
            InputMap.MenuOpen = openPanels.Count > 0;
        }

        public void ShowMessage(string title, string text)
        {
            ShowModal(Modals.Message(this, title, text, "Close", CloseModal));
        }

        public void Confirm(string title, string text, System.Action onYes)
        {
            ShowModal(Modals.Confirm(this, title, text, () => { CloseModal(); if (onYes != null) onYes(); }, CloseModal));
        }

        public void ShowRewardSummary(bool success, string title, string body)
        {
            CloseAllPanels();
            ShowModal(Modals.Message(this, title, body, "Return to Sanctuary of Cinders", () =>
            {
                CloseModal();
                game.LoadZone(ZoneId.Sanctuary);
            }, success ? Pal.Gold : Pal.Red));
            if (success) game.audio.Play("sfx_victory", 0.8f);
        }

        // ---------------- Toasts ----------------

        public void Toast(string text, Color c)
        {
            var t = UIK.Label(toastLayer, text, 22, c, TextAnchor.MiddleCenter, FontStyle.Bold);
            UIK.Place(t.rectTransform, new Vector2(0.5f, 1f), new Vector2(0, -170), new Vector2(1100, 30));
            toasts.Insert(0, t);
            var f = t.gameObject.AddComponent<UIFade>();
            f.life = 4f;
            for (int i = toasts.Count - 1; i >= 0; i--)
            {
                if (toasts[i] == null) { toasts.RemoveAt(i); continue; }
                if (i >= 5) { Destroy(toasts[i].gameObject); toasts.RemoveAt(i); continue; }
                toasts[i].rectTransform.anchoredPosition = new Vector2(0, -170 - i * 30);
            }
        }

        // ---------------- Global hotkeys ----------------

        void Update()
        {
            if (game == null || game.screen != GameScreen.InWorld) return;
            if (chat != null && chat.Focused) return;
            if (SettingsPanel.Rebinding) return;
            if (InputMap.Down(GameAction.Settings))
            {
                if (modal != null) { if (modal.GetComponent<ModalTag>() == null || modal.GetComponent<ModalTag>().escCloses) CloseModal(); }
                else if (openPanels.Count > 0) CloseAllPanels();
                else TogglePanel("settings");
                return;
            }
            if (modal != null) return;
            if (InputMap.Down(GameAction.Inventory)) TogglePanel("inventory");
            if (InputMap.Down(GameAction.Talents)) TogglePanel("talents");
            if (InputMap.Down(GameAction.Map)) TogglePanel("map");
            if (InputMap.Down(GameAction.Season)) TogglePanel("season");
        }
    }

    public class ModalTag : MonoBehaviour { public bool escCloses = true; }

    public class UIFade : MonoBehaviour
    {
        public float life = 3f;
        float t;
        Graphic g;
        void Start() { g = GetComponent<Graphic>(); }
        void Update()
        {
            t += Time.unscaledDeltaTime;
            if (g != null && t > life - 0.6f) { var c = g.color; c.a = Mathf.Clamp01((life - t) / 0.6f); g.color = c; }
            if (t >= life) Destroy(gameObject);
        }
    }
}
