using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace Eldoria
{
    public enum ChatChannel { World, Zone, Party, Whisper, System }

    public class ChatMessage
    {
        public ChatChannel channel;
        public string sender;
        public string target;
        public string text;
        public float time;
    }

    /// <summary>A replicated remote player record.</summary>
    public class OnlinePlayer
    {
        public string name;
        public string classId;
        public string sprite;
        public string weapon;
        public Faction faction;
        public int level;
        public int partyId;
        public bool pvpFlagged;
        public string title = "";
        public ZoneId zone;
        public int score;
    }

    /// <summary>Optional party (1–4 players): shared aura, synchronized private instances, friendly-fire protection.</summary>
    public class Party
    {
        public int id;
        public readonly List<OnlinePlayer> members = new List<OnlinePlayer>();   // remote members (local player is implicit)
        public int Count { get { return members.Count + 1; } }
        public bool IsFull { get { return Count >= 4; } }
    }

    /// <summary>
    /// Server-side chat sanitizer: Trie dictionary of prohibited words with leetspeak normalisation.
    /// Matches whole words only (so "Hellblade" stays intact) and masks with *** (GDD 2.4).
    /// </summary>
    public class ProfanityFilter
    {
        class TrieNode { public Dictionary<char, TrieNode> next = new Dictionary<char, TrieNode>(); public bool end; }
        readonly TrieNode root = new TrieNode();

        public ProfanityFilter(IEnumerable<string> words)
        {
            foreach (var w in words) Add(w);
        }

        void Add(string w)
        {
            var n = root;
            foreach (var ch in w.ToLowerInvariant())
            {
                TrieNode nx;
                if (!n.next.TryGetValue(ch, out nx)) { nx = new TrieNode(); n.next[ch] = nx; }
                n = nx;
            }
            n.end = true;
        }

        static char Normalize(char c)
        {
            c = char.ToLowerInvariant(c);
            switch (c)
            {
                case '0': return 'o';
                case '1': return 'i';
                case '!': return 'i';
                case '3': return 'e';
                case '4': return 'a';
                case '@': return 'a';
                case '5': return 's';
                case '$': return 's';
                case '7': return 't';
            }
            return c;
        }

        static bool IsWordChar(char c) { return char.IsLetterOrDigit(c) || c == '@' || c == '$' || c == '!'; }

        public string Sanitize(string input)
        {
            if (string.IsNullOrEmpty(input)) return input;
            var sb = new StringBuilder();
            int i = 0;
            while (i < input.Length)
            {
                if (!IsWordChar(input[i])) { sb.Append(input[i]); i++; continue; }
                int start = i;
                while (i < input.Length && IsWordChar(input[i])) i++;
                string word = input.Substring(start, i - start);
                sb.Append(IsBlocked(word) ? "***" : word);
            }
            return sb.ToString();
        }

        bool IsBlocked(string word)
        {
            // strip repeated letters ("shiiit") by testing both raw and squeezed forms
            return Match(word, false) || Match(word, true);
        }

        bool Match(string word, bool squeeze)
        {
            var n = root;
            char prev = '\0';
            foreach (var raw in word)
            {
                char c = Normalize(raw);
                if (squeeze && c == prev) continue;
                prev = c;
                TrieNode nx;
                if (!n.next.TryGetValue(c, out nx)) return false;
                n = nx;
            }
            return n.end;
        }
    }

    /// <summary>Network abstraction so the always-online layer can be swapped for Netcode for GameObjects / a dedicated server.</summary>
    public interface INetworkService
    {
        bool Connected { get; }
        string Realm { get; }
        int OnlineCount { get; }
        void Connect(string account, string realm);
        void Disconnect();
        void SendChat(string raw);
        List<OnlinePlayer> PlayersFor(ZoneId zone, int count);
    }

    /// <summary>
    /// Local authoritative server simulation: maintains the realm roster, routes 4-channel chat
    /// (World / Zone / Party / Whisper) through the profanity filter, manages optional parties and invites.
    /// </summary>
    public class SimulatedServer : MonoBehaviour, INetworkService
    {
        public readonly List<OnlinePlayer> roster = new List<OnlinePlayer>();
        public readonly Party party = new Party();
        public readonly List<ChatMessage> history = new List<ChatMessage>();
        public ProfanityFilter filter;
        public float territoryAshes = 0.5f;
        public string lastWhisperFrom = "";
        bool connected;
        string realm = "Cinderfall-01";
        float chatterTimer = 4f;
        float rosterTimer = 20f;

        public bool Connected { get { return connected; } }
        public string Realm { get { return realm; } }
        public int OnlineCount { get { return roster.Count + 1 + 1200; } }

        static readonly string[] banned = { "fuck", "fucking", "shit", "bitch", "asshole", "bastard", "crap", "dick", "piss", "wtf", "stfu", "damn", "idiot", "moron", "noob", "retard", "trash" };
        static readonly string[] names = { "Kira", "Rex", "Kai", "Lunara", "Thorne", "Vex", "Mira", "Draven", "Sable", "Orin", "Nyx", "Brakka", "Selene", "Corvin", "Ysolde", "Fenn", "Ashlynn", "Garrik", "Ember", "Rook", "Talia", "Zephyr", "Quill", "Morrow", "Isolde", "Bram", "Wren", "Cassia", "Dusk", "Halvar", "Pyra", "Juno", "Soren", "Vale", "Lyra", "Grim", "Odette", "Raze", "Tamsin", "Ulric" };
        static readonly string[] sprites = { "knight_m", "knight_f", "wizzard_m", "wizzard_f", "elf_m", "elf_f", "lizard_m", "lizard_f", "archer_m" };
        static readonly string[] weapons = { "weapon_knight_sword", "weapon_duel_sword", "weapon_golden_sword", "weapon_axe", "weapon_katana", "weapon_mace", "weapon_saw_sword", "weapon_red_gem_sword" };
        static readonly string[] titles = { "", "", "", "Ashfall Survivor", "Pyre-Touched", "Crypt Delver", "Ember Hoarder", "Vanguard Captain", "Order Zealot" };

        static readonly string[] worldLines =
        {
            "Need DPS for Ignis! Frontier nexus, hurry", "LF2M Forgotten Crypt tier 2, need a healer-killer", "WTS Cinderforged Greatsword, 300 shards",
            "Anyone know where the Ember nodes respawn?", "Ashes Order rallying at the west outpost!", "Ember Vanguard will NOT bow to the cycle!",
            "how do I unlock Hellblade?", "Soul-Binding at 15 is so worth it", "Season ends soon... spending my sparks on the cloak",
            "Malakor's leap smash is brutal lol", "dodge INTO the fire rings, not away", "lf party, crypt runs, ash-warden lvl 12",
            "who's farming the frontier? watch out for flagged reds", "just got an Aegis of the First Ashfall drop!!", "this boss slam is shit fast"
        };
        static readonly string[] zoneLines =
        {
            "anyone want to group?", "brb repairing gear", "that priest heals so much, kill it first", "nice crit!", "gg",
            "careful, archers kite back if you get close", "the sentinel shield blocks projectiles from the front", "o/", "selling potions cheap", "wtf was that hit"
        };
        static readonly string[] partyLines =
        {
            "Focus the Ash-Priest!", "Ash Barrier ready!", "I'll tank the sentinel", "Dodge the red circles!", "Need a potion, give me a sec", "Boss poise almost full!", "On my way"
        };
        static readonly string[] whisperReplies =
        {
            "hey! what's up?", "sure, send me an invite", "sorry, busy farming right now", "Trade Greatsword?", "lol nice", "maybe later, doing crypt runs"
        };

        void Awake()
        {
            filter = new ProfanityFilter(banned);
        }

        public void Connect(string account, string realmName)
        {
            realm = realmName;
            connected = true;
            roster.Clear();
            var used = new HashSet<string>();
            int n = 36;
            for (int i = 0; i < n; i++)
            {
                string nm = names[Random.Range(0, names.Length)];
                if (used.Contains(nm)) nm += Random.Range(2, 99);
                used.Add(nm);
                string sp = sprites[Random.Range(0, sprites.Length)];
                string cls = sp.StartsWith("wizzard") ? "weaver" : Random.value < 0.25f ? "hellblade" : "warden";
                var p = new OnlinePlayer
                {
                    name = nm,
                    classId = cls,
                    sprite = sp,
                    weapon = weapons[Random.Range(0, weapons.Length)],
                    faction = Random.value < 0.5f ? Faction.AshesOrder : Faction.EmberVanguard,
                    level = Random.Range(4, 21),
                    title = titles[Random.Range(0, titles.Length)],
                    zone = (ZoneId)Random.Range(0, 3),
                    score = Random.Range(100, 9000),
                };
                if (p.classId == "hellblade" && p.level < 15) p.classId = "warden";
                roster.Add(p);
            }
            party.id = Random.Range(1000, 9999);
            party.members.Clear();
            SystemMessage("Connected to realm " + realm + ". Welcome to Eldoria, " + account + "!");
            SystemMessage("Chat: Enter to type, Tab to switch channel. Commands: /all /z /p /w Name msg /r msg /invite Name /leave /mute Name /unmute Name /who /help");
        }

        public void Disconnect()
        {
            connected = false;
            party.members.Clear();
        }

        public List<OnlinePlayer> PlayersFor(ZoneId zone, int count)
        {
            var list = new List<OnlinePlayer>();
            foreach (var p in roster)
            {
                if (list.Count >= count) break;
                if (p.zone == zone && !party.members.Contains(p)) list.Add(p);
            }
            foreach (var p in roster)
            {
                if (list.Count >= count) break;
                if (!list.Contains(p) && !party.members.Contains(p) && Random.value < 0.3f) { p.zone = zone; list.Add(p); }
            }
            if (zone == ZoneId.ContestedFrontier)
                foreach (var p in list) p.pvpFlagged = Game.I != null && p.faction != Game.I.character.faction ? Random.value < 0.6f : Random.value < 0.4f;
            else
                foreach (var p in list) p.pvpFlagged = false;
            return list;
        }

        public OnlinePlayer Find(string name)
        {
            foreach (var p in roster) if (string.Equals(p.name, name, System.StringComparison.OrdinalIgnoreCase)) return p;
            return null;
        }

        // ---------------- Chat routing ----------------

        public void SystemMessage(string text) { Deliver(new ChatMessage { channel = ChatChannel.System, sender = "", text = text, time = Time.time }); }

        public void Broadcast(ChatChannel ch, string sender, string text)
        {
            Deliver(new ChatMessage { channel = ch, sender = sender, text = text, time = Time.time });
        }

        bool IsMuted(string name)
        {
            return Game.I != null && Game.I.settings.mutedPlayers.Contains(name);
        }

        void Deliver(ChatMessage m)
        {
            if (!string.IsNullOrEmpty(m.sender) && IsMuted(m.sender)) return; // client-side mute/block
            bool filterOn = Game.I == null || Game.I.settings.profanityFilter;
            if (filterOn && m.channel != ChatChannel.System) m.text = filter.Sanitize(m.text); // sanitized before relay
            history.Add(m);
            if (history.Count > 200) history.RemoveAt(0);
            if (EventBus.Chat != null) EventBus.Chat(m);
            // Zone chat shows a 3-second floating bubble above the speaker
            if (m.channel == ChatChannel.Zone || m.channel == ChatChannel.Party)
            {
                Unit speaker = null;
                if (Game.I != null && Game.I.player != null && m.sender == Game.I.player.displayName) speaker = Game.I.player;
                else if (ZoneController.Current != null) speaker = ZoneController.Current.FindBot(m.sender);
                if (speaker != null && EventBus.ChatBubble != null) EventBus.ChatBubble(speaker, m.text);
            }
        }

        public void SendChat(string raw) { SendChat(raw, ChatChannel.World); }

        /// <summary>Parses slash commands and routes a message from the local player.</summary>
        public void SendChat(string raw, ChatChannel defaultChannel)
        {
            if (string.IsNullOrEmpty(raw)) return;
            raw = raw.Trim();
            if (raw.Length == 0) return;
            string me = Game.I != null ? Game.I.character.name : "You";
            ChatChannel ch = defaultChannel;
            string text = raw;
            string target = null;
            if (raw.StartsWith("/"))
            {
                string cmd = raw;
                string rest = "";
                int sp = raw.IndexOf(' ');
                if (sp > 0) { cmd = raw.Substring(0, sp); rest = raw.Substring(sp + 1).Trim(); }
                cmd = cmd.ToLowerInvariant();
                switch (cmd)
                {
                    case "/all": case "/world": case "/a": ch = ChatChannel.World; text = rest; break;
                    case "/z": case "/zone": case "/s": ch = ChatChannel.Zone; text = rest; break;
                    case "/p": case "/party": ch = ChatChannel.Party; text = rest; break;
                    case "/w": case "/whisper": case "/tell":
                        {
                            int s2 = rest.IndexOf(' ');
                            if (s2 <= 0) { SystemMessage("Usage: /w CharacterName message"); return; }
                            target = rest.Substring(0, s2);
                            text = rest.Substring(s2 + 1);
                            ch = ChatChannel.Whisper;
                            break;
                        }
                    case "/r":
                        if (string.IsNullOrEmpty(lastWhisperFrom)) { SystemMessage("Nobody has whispered you yet."); return; }
                        target = lastWhisperFrom; text = rest; ch = ChatChannel.Whisper; break;
                    case "/invite": Invite(rest); return;
                    case "/leave": LeaveParty(); return;
                    case "/kick": Kick(rest); return;
                    case "/mute": case "/block": Mute(rest, true); return;
                    case "/unmute": case "/unblock": Mute(rest, false); return;
                    case "/who": Who(); return;
                    case "/help":
                        SystemMessage("/all msg · /z msg · /p msg · /w Name msg · /r msg · /invite Name · /kick Name · /leave · /mute Name · /unmute Name · /who");
                        return;
                    default: SystemMessage("Unknown command " + cmd + ". Type /help."); return;
                }
            }
            if (string.IsNullOrEmpty(text)) return;
            if (ch == ChatChannel.Party && party.members.Count == 0) { SystemMessage("You are not in a party. Use /invite Name."); return; }
            if (ch == ChatChannel.Whisper)
            {
                var t = Find(target);
                if (t == null) { SystemMessage("Player '" + target + "' is not online."); return; }
                Deliver(new ChatMessage { channel = ch, sender = me, target = t.name, text = text, time = Time.time });
                StartCoroutine(Reply(t, ChatChannel.Whisper, whisperReplies[Random.Range(0, whisperReplies.Length)], Random.Range(1.5f, 4f)));
                return;
            }
            Deliver(new ChatMessage { channel = ch, sender = me, text = text, time = Time.time });
            if (ch == ChatChannel.Party && party.members.Count > 0 && Random.value < 0.6f)
                StartCoroutine(Reply(party.members[Random.Range(0, party.members.Count)], ChatChannel.Party, partyLines[Random.Range(0, partyLines.Length)], Random.Range(1f, 3f)));
        }

        System.Collections.IEnumerator Reply(OnlinePlayer from, ChatChannel ch, string text, float delay)
        {
            yield return new WaitForSeconds(delay);
            if (from == null) yield break;
            if (ch == ChatChannel.Whisper)
            {
                lastWhisperFrom = from.name;
                Deliver(new ChatMessage { channel = ch, sender = from.name, target = Game.I != null ? Game.I.character.name : "", text = text, time = Time.time });
            }
            else Deliver(new ChatMessage { channel = ch, sender = from.name, text = text, time = Time.time });
        }

        void Who()
        {
            var z = ZoneController.Current;
            var sb = new StringBuilder("Players in your zone: ");
            int n = 0;
            if (z != null)
                foreach (var u in Unit.All)
                {
                    var b = u as BotPlayer;
                    if (b == null) continue;
                    if (n++ > 0) sb.Append(", ");
                    sb.Append(b.displayName + " (Lv." + b.level + ")");
                }
            if (n == 0) sb.Append("nobody else.");
            SystemMessage(sb.ToString());
        }

        void Mute(string name, bool mute)
        {
            if (string.IsNullOrEmpty(name) || Game.I == null) return;
            var list = Game.I.settings.mutedPlayers;
            if (mute) { if (!list.Contains(name)) list.Add(name); SystemMessage(name + " has been muted/blocked."); }
            else { list.Remove(name); SystemMessage(name + " has been unmuted."); }
            Game.I.settings.Save();
        }

        // ---------------- Party ----------------

        public void Invite(string name)
        {
            if (string.IsNullOrEmpty(name)) { SystemMessage("Usage: /invite CharacterName"); return; }
            var p = Find(name);
            if (p == null) { SystemMessage("Player '" + name + "' is not online."); return; }
            if (party.members.Contains(p)) { SystemMessage(p.name + " is already in your party."); return; }
            if (party.IsFull) { SystemMessage("Your party is full (4/4)."); return; }
            SystemMessage("Party invite sent to " + p.name + "...");
            StartCoroutine(InviteResponse(p));
        }

        System.Collections.IEnumerator InviteResponse(OnlinePlayer p)
        {
            yield return new WaitForSeconds(Random.Range(1f, 2.5f));
            if (Random.value < 0.8f)
            {
                party.members.Add(p);
                p.partyId = party.id;
                p.faction = Game.I != null ? Game.I.character.faction : p.faction;
                SystemMessage(p.name + " joined the party. (" + party.Count + "/4) Shared aura: +" + (4 * (party.Count - 1)) + "% damage & armor.");
                Deliver(new ChatMessage { channel = ChatChannel.Party, sender = p.name, text = "hi! ready when you are", time = Time.time });
                OnPartyChanged(p, true);
            }
            else SystemMessage(p.name + " declined your party invite.");
        }

        public void Kick(string name)
        {
            var p = party.members.Find(m => string.Equals(m.name, name, System.StringComparison.OrdinalIgnoreCase));
            if (p == null) { SystemMessage("No party member named '" + name + "'."); return; }
            party.members.Remove(p);
            p.partyId = 0;
            SystemMessage(p.name + " was removed from the party.");
            OnPartyChanged(p, false);
        }

        public void LeaveParty()
        {
            if (party.members.Count == 0) { SystemMessage("You are not in a party."); return; }
            var copy = new List<OnlinePlayer>(party.members);
            party.members.Clear();
            foreach (var m in copy) { m.partyId = 0; OnPartyChanged(m, false); }
            SystemMessage("You left the party.");
        }

        void OnPartyChanged(OnlinePlayer p, bool joined)
        {
            var g = Game.I;
            if (g == null) return;
            if (g.player != null)
            {
                g.player.partyId = party.Count > 1 ? party.id : 0;
                g.player.RecalculateStats();
            }
            var z = ZoneController.Current;
            if (z != null)
            {
                var b = z.FindBot(p.name);
                if (b != null)
                {
                    b.partyId = p.partyId;
                    b.mode = joined ? BotPlayer.Mode.Follow : (z.id == ZoneId.ContestedFrontier ? BotPlayer.Mode.Frontier : BotPlayer.Mode.Wander);
                    b.leader = joined ? g.player : null;
                    b.faction = p.faction;
                }
            }
            if (EventBus.PartyChanged != null) EventBus.PartyChanged();
        }

        // ---------------- Simulation tick ----------------

        void Update()
        {
            if (!connected) return;
            chatterTimer -= Time.deltaTime;
            if (chatterTimer <= 0f)
            {
                chatterTimer = Random.Range(6f, 14f);
                var who = roster[Random.Range(0, roster.Count)];
                float r = Random.value;
                if (r < 0.45f) Broadcast(ChatChannel.World, who.name, worldLines[Random.Range(0, worldLines.Length)]);
                else if (r < 0.85f && ZoneController.Current != null)
                {
                    // zone chat comes from someone actually standing in this zone
                    BotPlayer speaker = null;
                    var candidates = new List<BotPlayer>();
                    foreach (var u in Unit.All) { var b = u as BotPlayer; if (b != null && b.partyId == 0) candidates.Add(b); }
                    if (candidates.Count > 0) speaker = candidates[Random.Range(0, candidates.Count)];
                    if (speaker != null) Broadcast(ChatChannel.Zone, speaker.displayName, zoneLines[Random.Range(0, zoneLines.Length)]);
                }
                else if (party.members.Count > 0)
                {
                    var m = party.members[Random.Range(0, party.members.Count)];
                    Broadcast(ChatChannel.Party, m.name, partyLines[Random.Range(0, partyLines.Length)]);
                }
            }
            rosterTimer -= Time.deltaTime;
            if (rosterTimer <= 0f)
            {
                rosterTimer = 30f;
                foreach (var p in roster) { if (Random.value < 0.1f) p.level = Mathf.Min(20, p.level + 1); p.score += Random.Range(0, 120); }
            }
        }
    }
}
