using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Eldoria
{
    /// <summary>Multi-channel chat box: [All] [Zone] [Party] [Whisper]. Enter focuses / sends, Tab cycles channels.</summary>
    public class ChatUI : MonoBehaviour
    {
        UIRoot ui;
        Text log;
        InputField input;
        readonly Text[] tabs = new Text[4];
        readonly List<string> lines = new List<string>();
        int channel; // 0 All(World), 1 Zone, 2 Party, 3 Whisper
        int closedFrame = -1;
        static readonly string[] tabNames = { "All", "Zone", "Party", "Whisper" };

        public bool Focused { get { return input != null && input.isFocused; } }

        public static ChatUI Build(UIRoot ui)
        {
            var bg = UIK.Panel(ui.hudLayer, "Chat", new Color(0.04f, 0.04f, 0.06f, 0.62f));
            bg.raycastTarget = false;
            UIK.Place(bg.rectTransform, new Vector2(0, 0), new Vector2(14, 14), new Vector2(560, 268));
            var c = bg.gameObject.AddComponent<ChatUI>();
            c.ui = ui;
            for (int i = 0; i < 4; i++)
            {
                int idx = i;
                var b = UIK.Button(bg.transform, tabNames[i], () => c.SetChannel(idx), 14);
                UIK.Place((RectTransform)b.transform, new Vector2(0, 1), new Vector2(8 + i * 92, -6), new Vector2(86, 24));
                c.tabs[i] = b.GetComponentInChildren<Text>();
            }
            var hint = UIK.Label(bg.transform, "Tab: switch · /help", 12, Pal.TextDim, TextAnchor.MiddleRight);
            UIK.Place(hint.rectTransform, new Vector2(1, 1), new Vector2(-8, -8), new Vector2(160, 20));
            c.log = UIK.Label(bg.transform, "", 15, Color.white, TextAnchor.LowerLeft);
            UIK.Place(c.log.rectTransform, new Vector2(0, 0), new Vector2(10, 44), new Vector2(540, 186));
            c.log.verticalOverflow = VerticalWrapMode.Truncate;
            c.input = UIK.Input(bg.transform, "Press Enter to chat...", 16);
            UIK.Place((RectTransform)c.input.transform, new Vector2(0, 0), new Vector2(8, 8), new Vector2(544, 30));
            c.input.characterLimit = 160;
            c.input.onEndEdit.AddListener(c.OnEndEdit);
            c.input.onValueChanged.AddListener(s => { if (s.Contains("\t")) c.input.text = s.Replace("\t", ""); });
            EventBus.Chat += c.OnChat;
            c.SetChannel(0);
            foreach (var m in Game.I.server.history) c.OnChat(m);
            return c;
        }

        void SetChannel(int i)
        {
            channel = i;
            for (int k = 0; k < 4; k++)
                tabs[k].text = k == channel ? "<color=#FF6B1A>[" + tabNames[k] + "]</color>" : tabNames[k];
            if (input != null)
            {
                var ph = input.placeholder as Text;
                if (ph != null) ph.text = "[" + tabNames[channel] + "] " + (channel == 3 ? "/w Name message  (or /r reply)" : "Press Enter to chat...");
            }
        }

        ChatChannel CurrentChannel
        {
            get { return channel == 1 ? ChatChannel.Zone : channel == 2 ? ChatChannel.Party : channel == 3 ? ChatChannel.Whisper : ChatChannel.World; }
        }

        void OnEndEdit(string text)
        {
            var kb = Keyboard.current;
            bool submitted = kb != null && (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame);
            if (submitted && !string.IsNullOrEmpty(text.Trim()))
            {
                string t = text.Trim();
                if (CurrentChannel == ChatChannel.Whisper && !t.StartsWith("/"))
                {
                    var last = Game.I.server.lastWhisperFrom;
                    t = string.IsNullOrEmpty(last) ? "/w " + t : "/r " + t;
                }
                Game.I.server.SendChat(t, CurrentChannel);
            }
            input.text = "";
            closedFrame = Time.frameCount;
            InputMap.Blocked = false;
        }

        void OnChat(ChatMessage m)
        {
            if (this == null) return;
            string line;
            switch (m.channel)
            {
                case ChatChannel.World: line = "<color=#F4C430>[World]</color> <b>" + m.sender + ":</b> " + m.text; break;
                case ChatChannel.Zone: line = "<color=#E6E6E6>[Zone]</color> <b>" + m.sender + ":</b> " + m.text; break;
                case ChatChannel.Party: line = "<color=#5A8DFF>[Party]</color> <b>" + m.sender + ":</b> " + m.text; break;
                case ChatChannel.Whisper:
                    bool mine = Game.I != null && m.sender == Game.I.character.name;
                    line = "<color=#E08BFF>[Whisper] " + (mine ? "To " + m.target : "From " + m.sender) + ":</color> " + m.text; break;
                default: line = "<color=#8FE3A0>[System] " + m.text + "</color>"; break;
            }
            lines.Add(line);
            if (lines.Count > 60) lines.RemoveAt(0);
            Refresh();
            if (m.channel == ChatChannel.Whisper && Game.I != null && m.sender != Game.I.character.name) Game.I.audio.Play("sfx_chat", 0.5f, SfxBus.UI);
        }

        void Refresh()
        {
            if (log == null) return;
            int start = Mathf.Max(0, lines.Count - 9);
            log.text = string.Join("\n", lines.GetRange(start, lines.Count - start).ToArray());
        }

        void Update()
        {
            var kb = Keyboard.current;
            if (kb == null) return;
            if (Focused)
            {
                InputMap.Blocked = true;
                if (kb.tabKey.wasPressedThisFrame) SetChannel((channel + 1) % 4);
                if (kb.escapeKey.wasPressedThisFrame) { input.text = ""; input.DeactivateInputField(); InputMap.Blocked = false; closedFrame = Time.frameCount; }
                return;
            }
            if (ui.AnyPanelOpen && ui.currentPanel == "settings") return;
            if (closedFrame == Time.frameCount) return;
            int chatCode = Game.I.settings.GetBinding(GameAction.Chat);
            bool open = (chatCode < InputMap.MouseBase && chatCode > 0 && kb[(Key)chatCode].wasPressedThisFrame) || kb.numpadEnterKey.wasPressedThisFrame;
            if (open)
            {
                input.Select();
                input.ActivateInputField();
                InputMap.Blocked = true;
            }
            else if (kb.tabKey.wasPressedThisFrame && !ui.AnyPanelOpen) SetChannel((channel + 1) % 4);
        }

        void OnDestroy() { EventBus.Chat -= OnChat; }
    }
}
