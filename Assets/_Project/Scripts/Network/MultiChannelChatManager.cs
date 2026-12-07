using System;
using System.Collections.Generic;
using Eldoria.Core;
using UnityEngine;
#if ELDORIA_NGO
using Unity.Collections;
using Unity.Netcode;
#endif

namespace Eldoria.Network
{
    /// <summary>
    /// Handles 4-channel chat (All, Zone, Party, Whisper), slash commands (/w, /p, /z, /all, /mute, /unmute),
    /// profanity masking via <see cref="ProfanityFilterTrie"/>, and NGO RPC broadcast.
    /// </summary>
#if ELDORIA_NGO
    public sealed class MultiChannelChatManager : NetworkBehaviour
#else
    public sealed class MultiChannelChatManager : MonoBehaviour
#endif
    {
        public const int MaxHistoryCount = 60;

        private readonly ProfanityFilterTrie filter = new ProfanityFilterTrie();
        private readonly List<ChatMessageData> history = new List<ChatMessageData>(MaxHistoryCount);

        public ProfanityFilterTrie Filter => filter;
        public IReadOnlyList<ChatMessageData> History => history;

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

#if ELDORIA_NGO
            if (IsSpawned)
            {
                SubmitChatServerRpc((byte)resolvedChannel, senderClientId, safeSender, targetName, sanitized);
                return;
            }
#endif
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

#if ELDORIA_NGO
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        private void SubmitChatServerRpc(byte channelByte, ulong senderId, FixedString64Bytes senderName, FixedString64Bytes targetName, FixedString128Bytes rawBody)
        {
            string cleanBody = filter.Sanitize(rawBody.ToString());
            BroadcastChatClientRpc(channelByte, senderId, senderName, targetName, cleanBody);
        }

        [Rpc(SendTo.Everyone)]
        private void BroadcastChatClientRpc(byte channelByte, ulong senderId, FixedString64Bytes senderName, FixedString64Bytes targetName, FixedString128Bytes cleanBody)
        {
            DeliverLocally(new ChatMessageData
            {
                Channel = (ChatChannel)channelByte,
                SenderClientId = senderId,
                SenderName = senderName.ToString(),
                TargetName = targetName.ToString(),
                Body = cleanBody.ToString(),
                TimestampUtcSeconds = DateTimeOffset.UtcNow.ToUnixTimeSeconds()
            });
        }
#endif
    }
}
