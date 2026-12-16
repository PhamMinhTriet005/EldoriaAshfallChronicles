using UnityEngine;
using UnityEngine.UI;

namespace Eldoria.Network
{
    /// <summary>
    /// Displays a 3-second floating chat bubble above a player avatar or HUD anchor.
    /// </summary>
    public sealed class FloatingChatBubble : MonoBehaviour
    {
        public const float DefaultDisplayDuration = 3f;

        [SerializeField] private Text bubbleText;
        [SerializeField] private CanvasGroup canvasGroup;
        [SerializeField] private ulong ownerClientId;
        [SerializeField] private bool matchAnyLocalSender = true;

        private float remainingSeconds;
        private ulong lastSenderClientId;

        public ulong LastSenderClientId => lastSenderClientId;
        public bool IsVisible => remainingSeconds > 0f;

        public void Configure(Text textLabel, CanvasGroup group, ulong clientId, bool anyLocal = true)
        {
            bubbleText = textLabel;
            canvasGroup = group;
            ownerClientId = clientId;
            matchAnyLocalSender = anyLocal;
            SetVisible(false);
        }

        private void OnEnable()
        {
            M3EventBus.ChatMessageReceived += HandleChatMessage;
            SetVisible(false);
        }

        private void OnDisable()
        {
            M3EventBus.ChatMessageReceived -= HandleChatMessage;
        }

        private void Update()
        {
            if (remainingSeconds <= 0f)
                return;

            remainingSeconds -= Time.deltaTime;
            if (remainingSeconds <= 0f)
                SetVisible(false);
            else if (canvasGroup != null && remainingSeconds < 0.5f)
                canvasGroup.alpha = Mathf.Clamp01(remainingSeconds / 0.5f);
        }

        public void ShowMessage(string message)
        {
            if (bubbleText != null)
                bubbleText.text = message;

            remainingSeconds = DefaultDisplayDuration;
            SetVisible(true);
        }

        public void HandleChatMessage(ChatMessageData msg)
        {
            if (msg.SenderName == "System")
                return;

            if (!matchAnyLocalSender && msg.SenderClientId != ownerClientId)
                return;

            lastSenderClientId = msg.SenderClientId;
            ShowMessage($"[{msg.Channel}] {msg.SenderName}: {msg.Body}");
        }

        private void SetVisible(bool visible)
        {
            if (canvasGroup != null)
            {
                canvasGroup.alpha = visible ? 1f : 0f;
                canvasGroup.blocksRaycasts = false;
            }

            if (bubbleText != null)
                bubbleText.enabled = visible;
        }
    }
}
