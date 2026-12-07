using System;
using System.Collections.Generic;
using Eldoria.Core;
using UnityEngine;

namespace Eldoria.Network
{
    /// <summary>
    /// Handles 4-channel chat (All, Zone, Party, Whisper), slash commands (/w, /p, /z, /all, /mute, /unmute),
    /// profanity masking via <see cref="ProfanityFilterTrie"/>, and NGO RPC routing via <see cref="NetworkPlayerAvatar"/>.
    /// </summary>
    public sealed class MultiChannelChatManager : MonoBehaviour
    {
        public const int MaxHistoryCount = 60;

        private readonly ProfanityFilterTrie filter = new ProfanityFilterTrie();
        private readonly List<ChatMessageData> history = new List<ChatMessageData>(MaxHistoryCount);

        public ProfanityFilterTrie Filter => filter;
        public IReadOnlyList<ChatMessageData> History => history;

        private void OnEnable()
        {
            NetworkPlayerAvatar.NetworkChatReceived += HandleNetworkChat;
        }

        private void OnDisable()
        {
            NetworkPlayerAvatar.NetworkChatReceived -= HandleNetworkChat;
        }

        public void SubmitRawInput(string rawText, ChatChannel activeChannel, string senderName, ulong senderClientId)
        {
            if (string.IsNullOrWhiteSpace(rawText))
                return;

            string trimmed = rawText.Trim();
            if (TryHandleMuteCommand(trimmed))
                return;

            ChatChannel resolvedChannel = activeChannel;
            string targetName = string.Empty;
            string body = trimmed;

            if (trimmed.StartsWith("/w ", StringComparison.OrdinalIgnoreCase))
            {
                string rest = trimmed.Substring(3).TrimStart();
                int spaceIdx = rest.IndexOf(' ');
                if (spaceIdx <= 0) return;
                resolvedChannel = ChatChannel.Whisper;
                targetName = rest.Substring(0, spaceIdx).Trim();
                body = rest.Substring(spaceIdx + 1).Trim();
            }
            else if (trimmed.StartsWith("/p ", StringComparison.OrdinalIgnoreCase))
            {
                resolvedChannel = ChatChannel.Party;
                body = trimmed.Substring(3).Trim();
            }
            else if (trimmed.StartsWith("/z ", StringComparison.OrdinalIgnoreCase))
            {
                resolvedChannel = ChatChannel.Zone;
                body = trimmed.Substring(3).Trim();
            }
            else if (trimmed.StartsWith("/all ", StringComparison.OrdinalIgnoreCase))
            {
                resolvedChannel = ChatChannel.All;
                body = trimmed.Substring(5).Trim();
            }

            if (string.IsNullOrWhiteSpace(body))
                return;

            string sanitized = filter.Sanitize(body);
            string safeSender = string.IsNullOrWhiteSpace(senderName) ? "Ashborn" : senderName.Trim();

            NetworkPlayerAvatar localAvatar = NetworkPlayerAvatar.LocalInstance;
            if (localAvatar != null && localAvatar.IsNetworkSpawned)
            {
                localAvatar.SubmitChatMessage(resolvedChannel, senderClientId, safeSender, targetName, sanitized);
                return;
            }

            DeliverLocally(new ChatMessageData
            {
                Channel = resolvedChannel,
                SenderClientId = senderClientId,
                SenderName = safeSender,
                TargetName = targetName,
                Body = sanitized,
                TimestampUtcSeconds = DateTimeOffset.UtcNow.ToUnixTimeSeconds()
            });
        }

        private void HandleNetworkChat(ChatMessageData msg)
        {
            msg.Body = filter.Sanitize(msg.Body);
            DeliverLocally(msg);
        }

        private bool TryHandleMuteCommand(string trimmed)
        {
            if (trimmed.StartsWith("/mute ", StringComparison.OrdinalIgnoreCase))
            {
                string target = trimmed.Substring(6).Trim();
                if (filter.MuteUser(target))
                    PushSystemNotice($"Muted {target}.");
                return true;
            }

            if (trimmed.StartsWith("/unmute ", StringComparison.OrdinalIgnoreCase))
            {
                string target = trimmed.Substring(8).Trim();
                if (filter.UnmuteUser(target))
                    PushSystemNotice($"Unmuted {target}.");
                return true;
            }

            return false;
        }

        private void PushSystemNotice(string text)
        {
            DeliverLocally(new ChatMessageData
            {
                Channel = ChatChannel.All,
                SenderClientId = 0,
                SenderName = "System",
                TargetName = string.Empty,
                Body = text,
                TimestampUtcSeconds = DateTimeOffset.UtcNow.ToUnixTimeSeconds()
            });
        }

        private void DeliverLocally(ChatMessageData msg)
        {
            if (msg.SenderName != "System" && filter.IsMuted(msg.SenderName))
                return;

            if (history.Count >= MaxHistoryCount)
                history.RemoveAt(0);
            history.Add(msg);
            M3EventBus.RaiseChatMessage(msg);
        }
    }
}
