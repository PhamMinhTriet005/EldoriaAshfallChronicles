# Eldoria: Ashfall Chronicles

**Version:** `0.0.0` *(Pre-Release Build)* · **Engine:** Unity `6000.6.9f1` (URP 2D)

**An Always-Online 2D Pixel-Art Hack & Slash Action-RPG / MMORPG built in Unity (URP 2D)**

## 1. Project Overview

*Eldoria: Ashfall Chronicles* blends fast-paced top-down Hack & Slash combat, procedural Prefix/Suffix itemization, and seasonal resets (*Diablo IV*, *Path of Exile*) with vibrant 2D pixel-art readability and hybrid class Soul-Binding (*Soul Knight Prequel*) alongside Always-Online shared maps, optional 1–4 player parties, and Faction PvP (*AION 2*, *Black Desert*).

### Core Technical Pillars

* **Modern Game Engine:** Unity 6 (or Unity 2022.3 LTS) with Universal Render Pipeline (**URP 2D**), Pixel Perfect Camera, RuleTiles, and `Light2D`.
* **2D Physics Module (Box2D):** `Rigidbody2D` zero-gravity movement with linear damping ($\mu_d = 12.0$), Tenacity-scaled knockback impulses, continuous-collision piercing/ricochet projectiles ($\vec{v}' = \vec{v} - 2(\vec{v}\cdot\hat{n})\hat{n}$), and Line-of-Sight AoE raycasting.
* **AI Module:** 4-tier enemy hierarchy — Boids-steered Swarmers (*Ash Husk*), Hierarchical FSM Squads with shared blackboard synergy (*Iron-Bound Sentinel*, *Ash-Priest*, *Cinder-Archer* with target leading), procedural Affix Elites, and Multi-Phase Boss AI (*Warden Malakor* with Poise/Stagger gauge).
* **Always-Online Network Module (Unity NGO):** Server-Authoritative Client-Server architecture supporting shared online zones, optional 1–4 player parties, toggleable Faction PvP (`Alt + P`), and a 4-channel Chat Box (`All`, `Zone`, `Party`, `Whisper`) with automated `***` profanity filtering.

## 2. Module Ownership

| Role | GitHub | Core Responsibilities |
| :--- | :--- | :--- |
| **Gameplay & Physics** | `@NHThong23` | Player controller, 2D physics kinematics, knockback, projectile ballistics, class skills (*Hellblade*), camera & game feel. |
| **AI & Combat Systems** | `@PhamMinhTriet005` | Hierarchical FSM squad AI, A* pathfinding, Boss AI (*Warden Malakor*), combat/balance math, procedural Prefix/Suffix loot & inventory. |
| **Network, Level & UI/UX** | `@Phu2302` | Always-Online Unity NGO sync, optional party, PvP flag, 4-channel chat RPCs, tilemaps, HUD/menus, audio & seasonal reset flow. |

## 3. MVP & Current Feature Scope

* **Playable Classes & Optional Fusion (Max Level 20):** Create new heroes from 2 Base Classes (*Ash-Warden*, *Flame-Weaver*), level up cleanly to **Level 20 MAX**, and optionally evolve into **Hellblade** at **Lv.15+** via **Archon Soryu** in Sanctuary (players can choose to stay a Pure Base Class all the way to Lv.20 or revert back to a Base Class for 100 Ash Shards). All Base and Fusion classes share Level 20 Max Cap.
* **Sanctuary Hub NPCs, Upgrades, Exchange & Skill Tree (`[K]`):**
  * **Goro, Ember Forgemaster (Blacksmith):** Upgrade equipment from **`+0` to `+10`** (`+8%` base stats per tier, up to `+80%`), Reroll affixes, Upgrade Rare → Ember-Forged, and Ascend Ember-Forged → Prismatic.
  * **Elder Ren, Ash Alchemist (Material Exchange):** Two-way currency conversion (`Ash Shards ↔ Unstable Ember ↔ Ember Sparks`) cleanly in Sanctuary.
  * **Master Kuro, Mastery Sage (`[K]` Skill Tree):** 3-branch, 9-node Mastery Skill Tree (**Path of Ember** Offense, **Path of Iron** Defense & Life-on-Kill, **Path of Tempest** Agility, Cooldown Haste & Bonus XP/Ash), powered by Level 1–20 Mastery Points + Ember Spark bonus points + 50 Ash Respec.
  * **Archon Soryu, Fusion Oracle:** Optional Lv.15+ Class Fusion (`Hellblade`) and `100 Ash Shards` Revert.
* **Playable Realms:**
  * **Sanctuary of Cinders (Ashen Sanctuary)** — `36m × 28m` *Ninja Adventure* layered courtyard hub with temple plaza medallion, central Koi fountain, Torii North Gate, Dojo/Shrine/Watchtower buildings, Ember Shrine, Ember Forge Anvil, 3 Realm Portals, and Y-sorted stone pillars & walkable archways.
  * **Forgotten Crypt** — 5-Zone PvE Dungeon (`15:00` Rift) with animated spike traps, Iron Gates, shrines, Ember Chests, and multi-phase boss *Warden Malakor* (Solo Offline or P2P/Relay Co-op).
  * **Contested Frontier** — Open-World PvPvE map with persistent respawns, Unstable Ember nodes, Corrupted Elites, Faction PvP (`Alt + P`), and World Boss *Ignis-Vahl* (Official / Custom Self-Hosted Server in `PLAY`, or Solo/P2P in `OFFLINE & SELF-HOST`).
  * **Stormveil Sanctum** — `140m × 120m` 4th Realm built from *Ninja Adventure* assets for **25+ concurrent players** across 6 biome regions, featuring *Jade Stalker*, *Cursed Lantern*, *Azure Oni*, regional bosses **Kurokaze, the Storm Tengu** & **Takekage, the Bamboo Colossus**, plus the **5-Second Dual-Boss Twin Convergence** event that awakens articulated Sky Dragons **Ryujin, the Tempest Dragon** and **Seiryu, the Jade Maelstrom** with distinct barometric Buff/Debuff auras and Tempest monster mutations (*Tempest Drake*, *Storm Wisp*). Connects to the Online Server in `PLAY` mode (with Custom Server IP fallback when offline) and supports Solo/P2P in `OFFLINE & SELF-HOST`.
  * **Proving Grounds of Ash (Interactive Tutorial Simulation)** — Live 8-stage hands-on training arena (Movement & Aim -> Primary Attack & Ember -> Core & Q/E Skills -> Dodge Red Telegraphs -> Potions & Shrine -> Live Ash Husk Combat -> Loot & Equip `[G]`/`[I]` -> Extraction Portal) with a Lv.15 3-class switcher and strict save isolation.
* **Multiplayer, Offline, Self-Host & Party Visibility:**
  * **PLAY (Official / Custom Server):** Connects to the official Linux dedicated server or automatically opens a **Custom Server IP & Port** fallback modal when unreachable so players can join any self-hosted server (`ip:port`). Players connect **Solo (`PartyId == 0`)** by default with opt-in `/invite` / Accept / Decline / Leave / Kick party controls.
  * **Offline & Self-Host (P2P / Unity Relay):** Play Solo Offline, Host Co-op via Unity Relay (`6`-character Room Code) / LAN IP (automatically grouping host & friends into the same party), or Join friends without an external dedicated server.
  * **Teammate Identification:** Party & P2P co-op teammates stand out via a pulsing **emerald-green aura glow + underfoot emerald ring**, `★`/`♦` emerald nameplates & HP bars, **off-screen directional edge arrows**, **top-left live Party HUD cards**, and **vivid emerald minimap markers**.
  * **Account & Roster:** Unity Authentication + 3-Slot Cloud/Local Hero Roster (`AccountSaveRepository`), safe autosave restore guards, and clean Disconnect / Logout / Exit Game flows.
* **Enemy Roster:** Core AI Roles (*Ash Husk*, *Crypt Skitterer*, *Ember Slime*, *Iron-Bound Sentinel*, *Cinder-Archer*, *Ash-Priest*, *Jade Stalker*, *Cursed Lantern*, *Azure Oni*, *Tempest Drake*, *Storm Wisp*), procedural 1–2 Affix Corrupted Elites (`Molten`, `Vampiric`, `Hasted`), and **6 Boss Encounters** (*Warden Malakor*, *Ignis-Vahl*, *Kurokaze*, *Takekage*, *Ryujin*, and *Seiryu*).
* **Loot, Items & UI Systems:** Prefix/Suffix procedural generator across **31 equipment bases** (`Common` to `Ember-Forged` Orange plus **animated Rainbow `Prismatic` Mythic tier** featuring 4 signature chase uniques with active/reactive combat effects and Ember Forge Ascension `EmberForged -> Prismatic`), 10s kill-ownership / party-shared dungeon loot, **tiered floor drop lifetimes (`60s` / `90s` / `120s` / `180s` Prismatic, 8s blink warning, and `48`-drop floor cap)**, `[I]` Bag & Ember Forge, Witcher-style Loot Popup, ESC Keybind/Audio Settings, 4-channel filtered Chat, Minimap, and **"The Great Ashfall"** seasonal reset.

## 4. Controls (PC Default)

| Action | Default Keybind | Notes |
| :--- | :--- | :--- |
| Move Character | `W`, `A`, `S`, `D` | 8-directional normalized movement |
| Aim / Target | `Mouse Cursor` | Decoupled aim vector (adjustable `0.1x–3.0x` sensitivity in `ESC`) |
| Primary / Core Skill | `LMB` / `RMB` | Basic attack generates Ember; Core skill consumes Ember |
| Active Skills 1–3 | `Q`, `E`, `R` | Class & Level 15 Soul-Binding Hybrid skills |
| Dodge / Dash | `Spacebar` | `0.25s` impulse dash with `0.2s` i-frames |
| Health Potion | `1` / `F` | Restores 35% Max HP over 2s (max 3 charges) |
| Interact / Loot | `G` / `Left Click` | Pick up loot, interact with shrines/NPCs |
| PvP Flag Toggle | `Alt + P` | Toggle Faction Hostility in contested zones |
| Multi-Channel Chat | `Enter` / `Tab` | Focus/send chat; cycle `[All]`, `[Zone]`, `[Party]`, `[Whisper]` |
| Settings / Menus | `ESC` / `I` / `K` / `M` | Settings, Inventory, Mastery Skill Tree `[K]`, World Map |

## 5. Getting Started & Running the Build

### Running the Playable Build

1. Download and extract the latest client build from **GitHub Releases** (or open `Assets/Scenes/Production/Eldoria_Integrated.unity` in Unity Editor).
2. Run `EldoriaAshfallChronicles.exe` (Windows) and Sign In or Register (or launch **Tutorial** directly before signing in).
3. On the main menu:
   * **PLAY:** Enter the 3-slot Character Select screen and join via Official Dedicated Server (automatically opens the **Custom Server IP & Port** fallback dialog if the default server is offline so you can point to your own self-hosted server).
   * **OFFLINE & SELF-HOST (P2P / RELAY):** Play Solo Offline across all unlocked realms, Host a P2P / Unity Relay session (shares a copyable Room Code), or Join via Room Code / Host IP.
   * **TUTORIAL (HOW TO PLAY):** Launch straight into the interactive 8-stage *Proving Grounds of Ash* training arena without modifying your saved heroes.

### Opening the Project in Unity Editor

1. **Prerequisites:**
   * **Unity Editor:** Check exact version in `ProjectSettings/ProjectVersion.txt`
   * **Git LFS** installed (`git lfs install`)
2. **Clone the repository:**
   ```powershell
   git clone https://github.com/PhamMinhTriet005/EldoriaAshfallChronicles.git
   cd EldoriaAshfallChronicles
   git checkout dev
   ```
3. Open the folder in **Unity Hub**, wait for packages (URP 2D, Input System, Netcode for GameObjects) to resolve, and open your assigned Sandbox Scene under `Assets/Scenes/Sandboxes/` or a Production Scene under `Assets/Scenes/Production/`.
4. Read `CONTRIBUTING.md` before creating branches or opening Pull Requests.

## 6. Repository Structure

```text
EldoriaAshfallChronicles/
├── .github/CODEOWNERS          # Module-based PR reviewer assignment
├── CONTRIBUTING.md             # Team Git workflow & Unity scene rules
├── Docs/                       # GDD & Playtest Reports
├── Packages/                   # Unity Package Manager manifest
├── ProjectSettings/            # Unity URP 2D, Input & Physics2D settings
└── Assets/
    ├── ThirdParty/             # Licensed external sprites, audio & fonts
    ├── Scenes/
    │   ├── Production/         # Eldoria_Integrated.unity, Eldoria_Server.unity, Forgotten_Crypt.unity
    │   └── Sandboxes/          # Individual test scenes (M1_Physics, M2_AI, M3_NetUI)
    └── _Project/
        ├── Art/                # Sprites & Animations (32x32, 64x64, 96x96)
        ├── Audio/              # BGM & SFX clips
        ├── Data/               # ScriptableObject databases (Stats, Skills, Loot)
        ├── Prefabs/            # Player, Enemies, Environment, UI_Network
        └── Scripts/            # Core, Gameplay, Physics2D, AI, Combat, Network, UI
```

## 7. GDD Change Log

Every design or scope change made during implementation and playtesting is logged below with its rationale:

| Change ID & Date | GDD Section | Original GDD Specification | Updated Implementation | Playtest Evidence / Rationale |
| :--- | :--- | :--- | :--- | :--- |
| `CHG-001` (2026-11-19) | All Sections | Initial GDD Baseline | Initial repository & architecture setup | Formal acceptance baseline for development. |
| `CHG-002` (2026-11-27) | §2.2 Table 2.1 (Interact) | Interact / Loot on `G` / `Left Click` | `Interact` input action bound to `G` (+ D-Pad Down) only | `Left Click` is already Primary Attack; binding both would swing the weapon on every loot pickup. Click-to-loot can be added later by the UI layer on hovered items. |
| `CHG-003` (2026-12-09) | §6.2 & §7 (Network / Login Flow) | Always-Online Official Server only | Split **PLAY** (Dedicated + **Custom Server IP Fallback**) vs **Offline & Self-Host (P2P / Unity Relay)** + **3-Slot Roster** | Ensures the game remains fully playable in Solo Offline, LAN P2P, Unity Relay Co-op, and custom self-hosted dedicated servers even when the cloud server is down. |
| `CHG-004` (2026-12-10) | §4.5 (Loot & Drop Sync) | Unbounded ground loot pickup | Added **Party-Shared Dungeon Loot**, **10s Kill-Ownership Lock** with live countdown prompt, and **Tiered Drop Lifetimes (`60s`/`90s`/`120s`, 8s blink) + 48-Drop Floor Cap** | Prevents floor clutter during sustained Open World / Dungeon grinding and stops ninja-looting on boss/elite drops while letting lower-tier clutter expire cleanly. |
| `CHG-005` (2026-12-11) | §6.2 (Onboarding & Training) | Static control reference only | Added **4-Tab How-to-Play Guide** (`TutorialOverlayUI`) + **Interactive 8-Stage Playable Tutorial Simulation** (*Proving Grounds of Ash*) & **Exit Game** | Gives new players hands-on practice with combat, red telegraphs, shrines, gear equip, and all 3 classes at Lv.15 without risking their real saved roster. |
| `CHG-006` (2026-12-14) | §4.2 & §5.2 (World & Bosses) | 3 realms (*Sanctuary*, *Forgotten Crypt*, *Contested Frontier*) | Added 4th Realm **Stormveil Sanctum** built with *Ninja Adventure* tilesets (`140m × 120m` for 25+ players), **Jade Stalker**, **Cursed Lantern**, **Azure Oni**, and bosses **Kurokaze** & **Takekage** | Expands PvE/PvPvE progression with a distinct Ninja Adventure temple biome accessible across Online Server (`PLAY`) and Offline/P2P modes. |
| `CHG-007` (2026-12-14) | §5.2 & §6.3 (Events & World Sync) | Single open-world boss encounters | Added **5-Second Dual-Boss Twin Convergence** spawning articulated Sky Dragons **Ryujin** (`DragonBlue`) & **Seiryu** (`DragonGreen`), barometric Buff/Debuff auras, and Tempest monster mutations (`Tempest Drake`, `Storm Wisp`), plus Ninja Adventure **Ashen Sanctuary** overhaul | Rewards coordinated raid groups who synchronize boss kills within 5 seconds while transforming the surrounding world dynamically. |
| `CHG-008` (2026-12-14) | §4.4 & §4.5 (Rarity & Chase Gear) | `Ember-Forged` top rarity across 15 item bases | Added **Prismatic (Rainbow) Mythic Tier**, expanded catalog to **31 Ninja Adventure bases**, added **4 signature chase Prismatic uniques** with active combat/reactive effects, and wired Ember Forge Ascension (`EmberForged -> Prismatic` for 60 Unstable Ember) | Gives endgame dungeon and Twin-Convergence hunters animated chase gear and an Unstable Ember sink in the Ember Forge. |
| `CHG-009` (2026-12-14) | §6.1, §7 & Release `v0.0.0` | Auto-party on join & plain remote labels | Disabled server auto-party (opt-in invites on server; auto-party on P2P/Relay Host), added **emerald-green teammate glow/foot-ring + off-screen directional edge pointers + left party HUD cards + emerald minimap dots**, and set **`Eldoria_App_Icon.png`** + **`v0.0.0`** build metadata | Prevents accidental parties on public servers while making true party/co-op teammates unmistakable in chaotic fights ahead of the `v0.0.0` release. |
| `CHG-010` (2026-12-14) | §3 & §4 (Hub NPCs, Skill Tree & Evolution) | Single Legacy Speed perk & free Hellblade start | Added 4 Sanctuary NPCs (**Goro** `+0..+10` upgrade, **Elder Ren** `Ash ↔ Ember ↔ Sparks` exchange, **Master Kuro** 3-branch 9-node `[K]` Skill Tree, **Archon Soryu** optional Lv.15+ Hellblade Fusion / `100 Ash` Revert with Lv.20 Max cap across all classes) | Deepens Sanctuary Hub gameplay loop, material utility, build customization, and meaningful Lv.15 Soul-Binding choice. |
| `CHG-011` (2026-12-14) | §6.2 & UI Polish | Plain Login card & Credits dialog | Added animated **Ashfall Sanctuary Twilight** login backdrop, persistent bottom-right `v0.0.0` watermark, and startup **Developer Notice** dialog with credits & `phamtriet15@gmail.com` copy button | Welcomes first-time testers cleanly, surfaces current version & dev contact, and gives the title screen cohesive dark-fantasy atmosphere. |

## 8. External Asset Credits & Licenses

Third-party sprites, tilesets, visual effects, and audio packs used in *Eldoria: Ashfall Chronicles* are credited below. All gameplay, physics, combat math, AI, networking, shaders, and UI systems are authored by the team.

| Asset / Pack Name | Category | Author / Source | License Summary | Usage in Project |
| :--- | :--- | :--- | :--- | :--- |
| *Free 2D Top-Down Pixel Dungeon Asset Pack* | Dungeon Environment & Animated Props | CraftPix ([itch.io](https://free-game-assets.itch.io/free-2d-top-down-pixel-dungeon-asset-pack)) | Free-Game-Assets / CraftPix Free License (commercial & personal use allowed; no standalone asset resale) | Dungeon floor/props, animated 5-frame Spike Traps, animated Chest Open (`EmberChest`), Iron Gate Bars, Fire Braziers & Torches (`Assets/_Project/Art/DungeonM2/`). |
| *Ninja Adventure - Asset Pack* | Characters, Monsters, Bosses, Tilesets, Items & Audio | Pixel-Boy & AAA ([itch.io](https://pixel-boy.itch.io/ninja-adventure-asset-pack)) | **CC0 1.0 Universal (Public Domain)** | Tier 1–2 enemy walk/idle sprite sheets, Boss flipbooks (*Warden Malakor*, *Ignis-Vahl*, *Kurokaze* `TenguBlue`, *Takekage* `GiantBamboo`), articulated Sky Dragons (`DragonBlue`, `DragonGreen`), Sanctuary & Stormveil Tilemaps (`TilesetTemple`, `TilesetFloor`, `TilesetNature`, `TilesetWater`), 31 equipment/currency icons, projectile/impact FX, and combat/loot/UI SFX (`Assets/_Project/Art/` & `Assets/_Project/Audio/`). |
| *Free Undead Tileset Top-Down Pixel Art* | Top-Down Crypt Tileset & Props | CraftPix ([itch.io](https://free-game-assets.itch.io/free-undead-tileset-top-down-pixel-art)) | Free-Game-Assets / CraftPix Free License (commercial & personal use allowed; no standalone asset resale) | Crypt & Contested Frontier terrain tilesets, walls, skulls, ruins, and environmental details (`Assets/_Project/Art/Tileset/`). |
| *Free Effect and Bullet 16x16* | 2D Pixel VFX Sprites | BDragon1727 ([itch.io](https://bdragon1727.itch.io/free-effect-and-bullet-16x16)) | Free for non-commercial use; commercial use requires a contribution; modification allowed; resale prohibited | Class skill VFX sheets (slashes, impacts, fire/arcane projectiles, explosions) under `Assets/_Project/Art/VFX/Skills/<Class>/`. |
| *Unity 6 Packages & A\* Pathfinding* | Engine, Networking & Pathfinding SDKs | Unity Technologies & Aron Granberg | Unity Companion / Package License; A\* Pathfinding Project Free License | URP 2D (`Light2D`), Unity Input System, Netcode for GameObjects (`com.unity.netcode.gameobjects`), Unity Gaming Services (Authentication, Cloud Save, Relay, Multiplayer), and 2D A\* Grid Graph pathfinding. |

## 9. Declaration of AI Tools Usage

*Eldoria: Ashfall Chronicles* used AI coding assistants strictly as development aids alongside human engineering design, testing, and review:

* **Tools Used:** AI pair-programming & coding assistants (Claude / Gemini / Cursor / Antigravity agentic workflows).
* **Scope of AI Assistance:**
  * **Architecture & Prototyping:** Structuring modular C# 9.0 interfaces, Sync/RPC contracts, UI state machines, and Unity Editor automation builders (`M2DungeonBuilder`, `M3SandboxBuilder`, `IntegrationSceneBuilder`).
  * **Implementation & Refactoring:** Assisting with boilerplate code, edge-case guards, UI layout coordinates, bug diagnosis, and resolving serialization or multiplayer synchronization bugs.
  * **Automated Test Authoring:** Writing EditMode and PlayMode NUnit test suites (`Eldoria.M3.Tests`, `Eldoria.Integration.Tests`, `Eldoria.AI.Tests`, `Eldoria.Combat.Tests`) covering combat math, AI states, loot lifecycles, P2P/Custom-IP flows, and tutorial progression.
  * **Documentation:** Formatting and maintaining `README.md`, `contributing.md`, and technical GDD change-log notes.
* **Human Review, Verification & Asset Policy:**
  * All AI-assisted code is inspected, compiled in Unity `6000.6.9f1` (`BUILD_EXIT=0`, zero Console errors), verified through EditMode + PlayMode automated test suites (`0` failures), and playtested in Unity before being committed to `origin`.
  * No unlicensed external art/audio or unauthorized generated asset packages are bundled in the project; all visual and audio assets strictly originate from the credited packs in **Section 8**.

## 10. Release Notes (`v0.0.0`)

* **Pre-Release Baseline (`v0.0.0`):**
  * **Realms & Bosses:** Playable *Ashen Sanctuary*, *Forgotten Crypt* (*Warden Malakor*), *Contested Frontier* (*Ignis-Vahl*), *Stormveil Sanctum* (*Kurokaze*, *Takekage*, and Dual-Boss Convergence *Ryujin* & *Seiryu*), plus the 8-stage interactive *Proving Grounds of Ash* tutorial simulation.
  * **Gear & Mythic Progression:** 31 equipment bases including **Prismatic (Rainbow)** chase items with active effects, `+0..+10` Blacksmith Enhancement, 3-branch Mastery Skill Tree `[K]`, Material Exchange, and optional Lv.15+ Class Fusion.
  * **Networking & Co-op Readability:** Dedicated Server (`Eldoria_Server.unity`), Custom IP Fallback, Unity Relay P2P Host/Join, opt-in Party invites, and emerald-green teammate highlight glow, foot halo rings, off-screen directional indicators, and Party HUD cards.
  * **Build Identity & Onboarding:** Custom **Eldoria: Ashfall Chronicles** application icon (`Assets/_Project/Art/UI/Eldoria_App_Icon.png`), animated Ashfall Login Backdrop, persistent bottom-right `v0.0.0` version display, and Startup Developer Notice dialog.

## 11. Contact & Feedback

Have bug reports, balance suggestions, or feature ideas for *Eldoria: Ashfall Chronicles*? Reach out directly at:
* **Developer Email:** `phamtriet15@gmail.com`