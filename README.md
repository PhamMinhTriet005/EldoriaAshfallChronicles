# Eldoria: Ashfall Chronicles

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

## 3. MVP Acceptance Scope

* **Playable Classes:** 2 Base Classes (*Ash-Warden*, *Flame-Weaver*) + 1 Hybrid Class (*Hellblade*) with 4 active skills and dodge-roll i-frames.
* **3 Online Scenes:** *Sanctuary of Cinders* (Shared Hub), *Forgotten Crypt* (5-Zone PvE Dungeon), and *Contested Frontier* (Shared PvPvE & Boss Map).
* **Enemy Roster:** 4 Core AI Roles (*Ash Husk*, *Cinder-Archer*, *Iron-Bound Sentinel*, *Ash-Priest*) + 1 Multi-Phase Boss (*Warden Malakor*).
* **Systems & UI:** Prefix/Suffix loot generator (Common to Ember-Forged Orange), Inventory & Ember Forge, Keybind/Sensitivity Settings (`ESC`), 4-channel filtered Chat, and a **"Trigger Ashfall Reset"** debug button demonstrating seasonal reset and Legacy *Ember Sparks* conversion.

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
| Settings / Menus | `ESC` / `I` / `K` / `M` | Settings, Inventory, Skill Tree, World Map |

## 5. Getting Started & Running the Build

### Running the Playable Build

> *Update this section before release with the exact build archive name.*

1. Download and extract the latest standalone PC build from **GitHub Releases** (or the `/Builds/` archive).
2. Run `EldoriaAshfallChronicles.exe` (Windows) or `EldoriaAshfallChronicles.app` (macOS).
3. On the Title Screen, select **Start Host (Local Server + Client)** on the first instance, or **Join Server** with the Host IP / Unity Relay Join Code on additional instances (supports 2–4+ players).

### Opening the Project in Unity Editor

1. **Prerequisites:**
   * **Unity Editor:** Check exact version in `ProjectSettings/ProjectVersion.txt`
   * **Git LFS** installed (`git lfs install`)
2. **Clone the repository:**
   ```powershell
   git clone [https://github.com/PhamMinhTriet005/EldoriaAshfallChronicles.git](https://github.com/PhamMinhTriet005/EldoriaAshfallChronicles.git)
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
    │   ├── Production/         # SanctuaryOfCinders, ForgottenCrypt, ContestedFrontier
    │   └── Sandboxes/          # Individual test scenes (M1_Physics, M2_AI, M3_NetUI)
    └── Project/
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

## 8. External Asset Credits & Licenses

All third-party assets are stored under `Assets/ThirdParty/` and credited below. Core gameplay, physics, AI, networking, shaders, and UI logic are authored by the team.

| Asset / Pack Name | Category | Author / Source | License | Usage in Project |
| :--- | :--- | :--- | :--- | :--- |
| *0x72 DungeonTileset II* *(planned)* | 2D Pixel Sprites & Tiles | 0x72 (itch.io) | CC0 1.0 | Base dungeon tileset & character sprite references (customized palette) |
| *Free Effect and Bullet 16x16* | 2D Pixel VFX Sprites | BDragon1727 ([itch.io](https://bdragon1727.itch.io/free-effect-and-bullet-16x16)) | Free for non-commercial use; commercial use requires a contribution (any value); modification allowed; resale / redistribution prohibited | Class skill VFX (projectiles, slashes, impacts, explosions): `Fire` sheet for Flame-Weaver & Hellblade, `Purple` palette variant for Ash-Warden (`Assets/_Project/Art/VFX/Skills/<Class>/`) |
| *Freesound / Sonniss GDC Audio* *(planned)* | BGM & Combat SFX | Freesound.org / Sonniss | CC0 / Royalty-Free | Combat impacts, boss telegraphs, and dark-fantasy ambient loops |

*(Update every row with exact URLs and asset filenames as packs are imported.)*

## 9. Declaration of AI Tools Usage

* **Documentation:** Generative AI assistants were used to assist with GDD formatting, mathematical formula verification, and repository documentation templates (`README.md`, `CONTRIBUTING.md`).
* **Implementation:** Any AI-assisted code suggestions are reviewed, refactored, and tested by the owning team member before merging.