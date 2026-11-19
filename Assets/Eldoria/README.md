# Eldoria: Ashfall Chronicles — Playable MVP (Unity 6, URP 2D)

## How to run
1. Open the project in Unity 6 (6000.x). Wait for the asset import to finish.
2. Open `Assets/Scenes/SampleScene.unity` (any scene works) and press **Play**.
   The whole game bootstraps from code (`Eldoria.Game`, `RuntimeInitializeOnLoadMethod`) — no prefabs or scene setup needed.
3. If pixel art looks blurry, use the menu **Eldoria → Reimport Pixel Art**. **Eldoria → Clear Save Data** wipes PlayerPrefs saves.

## Controls (rebindable in ESC → Settings)
WASD move · Mouse aim · LMB primary · RMB core skill · Q / E active skills · R hybrid skill · Space dodge (i-frames) ·
F or 1 potion · G interact/loot · Alt+P PvP flag (10 s channel, contested zones) · Enter chat · Tab cycle chat channel ·
I inventory · K skill tree · M map · J faction & season · ESC settings. Gamepad: twin-stick layout.

## MVP scope coverage (GDD Table 7.1)
| System | Implementation |
|---|---|
| Classes | Ash-Warden, Flame-Weaver (base) + Hellblade hybrid via Level-15 Soul-Binding; 4 active skills + dodge each; talent tree (K) |
| Scenes | Sanctuary of Cinders (shared hub), Forgotten Crypt (5-zone dungeon, 15-min rift timer), Contested Frontier (PvPvE + World Boss) |
| AI | Ash Husk (Boids separation + seek, death ash cloud), Cinder-Archer (HFSM, Eq. 3.5 target leading, evade hop), Iron-Bound Sentinel (A* intercept between player and backline, frontal 70 % projectile shield, cone slam), Ash-Priest (blackboard lowest-HP heal tether 8 %/s, flee when tank dies), Corrupted Elites (Molten / Vampiric / Hasted), Warden Malakor (multi-phase boss, weighted-utility skill selector, telegraphs, enrage < 50 %, poise / stagger 4 s +30 %), Ignis-Vahl World Boss (meteors, tail sweep, flame breath, Ember Pillar shield phases) |
| Physics | Rigidbody2D zero gravity + linear damping 12, knockback impulse Eq. 2.1 with mass tiers 1 / 2.5 / ∞ and tenacity, swept projectiles with pierce and ricochet (Eq. 2.2), circle / cone AoE with Line-of-Sight linecasts |
| Formulas | Eq. 3.1 XP, 3.2 mitigation (cap 80 %), 3.3 damage buckets + crits + γPvP 0.6, 3.4 EHP, 3.6 zone / player-count scaling (25 m proximity in overworld, party size in dungeons) — see `Combat/CombatMath.cs` |
| Online | `INetworkService` abstraction with a local server-authoritative simulation: realm login, shared world with other online players, optional party (1–4, aura, friendly-fire protection, synced instance), faction PvP flag, 4-channel chat (World / Zone / Party / Whisper) with Trie profanity filter (***), chat bubbles, /mute. The interface is the swap point for Netcode for GameObjects + Unity Relay. |
| Items & economy | 4 rarities, prefix/suffix generator, unidentified Rare/Legendary drops, Ember Forge (identify, reroll, upgrade to Ember-Forged, salvage with confirmations), Ash Shards / Unstable Ember / Ember Sparks, 20 % unbanked-ember death drop, outpost banking |
| Season | Faction & Season panel with countdown, leaderboard, territory control and **Trigger Ashfall Reset (Debug)** converting Ember 100:1 into permanent Sparks; Legacy Mastery shop (hub speed, stash tab, cosmetics, titles) |
| UI / UX | Title & server login, character select with season / legacy status, combat HUD (Fig. 6.1), boss + poise bar, inventory, forge, soul altar, map, settings (rebinds with conflict detection, sensitivity 0.1–3.0x, deadzone, camera smoothing, audio buses, ally spell opacity), reward summary, credits |

Debug tools for acceptance testing: ESC → Settings → System (grant XP / jump to Lv. 15, currencies, loot, spawn World Boss, Ashfall reset).

See `CREDITS.md` for all asset licenses.
