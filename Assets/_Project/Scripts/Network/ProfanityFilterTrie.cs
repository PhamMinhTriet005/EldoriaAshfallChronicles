using System;
using System.Collections.Generic;
using System.Text;

namespace Eldoria.Network
{
    /// <summary>
    /// Trie-based profanity filter (English & Vietnamese) and per-user mute registry.
    /// </summary>
    public sealed class ProfanityFilterTrie
    {
        private sealed class TrieNode
        {
            public readonly Dictionary<char, TrieNode> Children = new Dictionary<char, TrieNode>();
            public bool IsEndOfWord;
        }

        private static readonly string[] DefaultBlacklist =
        {
            // English
            "fuck", "shit", "bitch", "asshole", "bastard", "dick", "cunt", "slut", "whore",
            "idiot", "moron", "retard", "stfu", "kys", "noob", "trash",
            // Vietnamese
            "dm", "dmm", "vcl", "vl", "cl", "cc", "dcm", "dkm", "du", "dit", "lon", "buoi", "cac",
            "ngu", "cho", "occho", "me"
        };

        private readonly TrieNode root = new TrieNode();
        private readonly HashSet<string> mutedUsers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public ProfanityFilterTrie()
        {
            for (int i = 0; i < DefaultBlacklist.Length; i++)
                AddWord(DefaultBlacklist[i]);
        }

        public void AddWord(string word)
        {
            if (string.IsNullOrWhiteSpace(word))
                return;

            string clean = word.Trim().ToLowerInvariant();
            TrieNode current = root;
            for (int i = 0; i < clean.Length; i++)
            {
                char ch = clean[i];
                if (!current.Children.TryGetValue(ch, out TrieNode next))
                {
                    next = new TrieNode();
                    current.Children[ch] = next;
                }
                current = next;
            }
            current.IsEndOfWord = true;
        }

        public string Sanitize(string rawMessage)
        {
            if (string.IsNullOrEmpty(rawMessage))
                return string.Empty;

            StringBuilder sb = new StringBuilder(rawMessage.Length);
            int i = 0;
            while (i < rawMessage.Length)
            {
                if (!char.IsLetterOrDigit(rawMessage[i]))
                {
                    sb.Append(rawMessage[i]);
                    i++;
                    continue;
                }

                int start = i;
                while (i < rawMessage.Length && char.IsLetterOrDigit(rawMessage[i]))
                    i++;

                string token = rawMessage.Substring(start, i - start);
                sb.Append(MatchesWord(token.ToLowerInvariant()) ? "***" : token);
            }

            return sb.ToString();
        }

        public bool MuteUser(string displayName)
        {
            if (string.IsNullOrWhiteSpace(displayName))
                return false;
            return mutedUsers.Add(displayName.Trim());
        }

        public bool UnmuteUser(string displayName)
        {
            if (string.IsNullOrWhiteSpace(displayName))
                return false;
            return mutedUsers.Remove(displayName.Trim());
        }

        public bool IsMuted(string displayName)
        {
            if (string.IsNullOrWhiteSpace(displayName))
                return false;
            return mutedUsers.Contains(displayName.Trim());
        }

        public void ClearMuted() => mutedUsers.Clear();

        private bool MatchesWord(string lowerToken)
        {
            TrieNode current = root;
            for (int i = 0; i < lowerToken.Length; i++)
            {
                if (!current.Children.TryGetValue(lowerToken[i], out current))
                    return false;
            }
            return current.IsEndOfWord;
        }
    }
}
