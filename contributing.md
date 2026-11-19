# Contributing Guide — Eldoria: Ashfall Chronicles

Welcome to the development workflow for **Eldoria: Ashfall Chronicles**.  
This guide defines our Git branching model, Unity scene/prefab conflict-prevention rules, and quality standards for team collaboration.

---

## 1. Environment & Unity Setup Rules

1. **Exact Unity Version Match:** All team members **must** use the exact same Unity Editor version (specified in `ProjectSettings/ProjectVersion.txt`) to prevent `.asset` and `.unity` serialization churn.
2. **Serialization Settings (Mandatory):** Ensure `Edit -> Project Settings -> Editor` has:
   - **Asset Serialization Mode:** `Force Text`
   - **Version Control Mode:** `Visible Meta Files`
3. **Never Move/Rename Assets Outside Unity:** Always move, rename, or delete folders/files **inside the Unity Editor** so `.meta` GUIDs stay intact and prefab references do not break.
4. **Always Commit `.meta` Files Together:** Every new script, sprite, prefab, or folder must be committed alongside its corresponding `.meta` file.

---

## 2. Git Branching & Commit Convention

### Branch Structure
- `main` — Stable, playable milestone builds only. Never push directly to `main`.
- `dev` — Weekly integration branch where tested features and prefabs are merged.
- Feature branches — Always branch off `dev` using module prefixes:
  - `feat/phys-<short-name>` — Gameplay & 2D Physics
  - `feat/ai-<short-name>` or `feat/combat-<short-name>` — AI, Boss, Balance & Loot
  - `feat/net-<short-name>` or `feat/ui-<short-name>` — Network, Chat, HUD & Maps
  - `fix/<short-name>` — Bug fixes
  - `docs/<short-name>` — GDD, README, Playtest Report, or Change Log updates

### Conventional Commit Format
Write short, descriptive English commit messages:
```text
<type>(<scope>): <short imperative description>
```
Examples:
- `feat(phys): implement knockback impulse with tenacity modifier`
- `feat(ai): add 2D A* grid pathfinding and Ash-Priest heal state`
- `feat(net): sync 4-channel chat RPCs with profanity masking`
- `fix(combat): clamp hyperbolic armor mitigation at 80 percent`

---

## 3. Daily Workflow & Zero-Conflict Scene Protocol

### Daily Steps
1. **Save & close/pause Unity** before switching branches so Unity does not lock files.
2. Pull the latest integration branch and create your feature branch:
   ```powershell
   git checkout dev
   git pull origin dev
   git checkout -b feat/ai-mob-fsm
   ```
3. Develop and test exclusively inside **your assigned Sandbox Scene** (`Assets/Scenes/Sandboxes/`) and save reusable work as **Prefabs** in your module's folder (see `.github/CODEOWNERS` for folder ownership).
4. Communicate across modules using interfaces in `Assets/Project/Scripts/Core/` rather than hard-referencing another module's MonoBehaviour classes.
5. Push your branch and open a **Pull Request (PR) into `dev`**. GitHub will automatically assign the relevant reviewer via `.github/CODEOWNERS`.
6. Once **at least 1 teammate approves**, merge the PR into `dev` and delete the merged feature branch.

### Shared Folders & Scene Lock Rule
Coordinate in team chat before editing shared folders (`Assets/Project/Scripts/Core/`, `ProjectSettings/`, `Packages/`, `Assets/Scenes/Production/`).  
Because Unity `.unity` scene files are difficult to auto-merge, **only one person may edit a Production Scene at a time:**
- Announce in team chat before modifying `SanctuaryOfCinders.unity`, `ForgottenCrypt.unity`, or `ContestedFrontier.unity`.
- Commit and push immediately when finished, then announce unlock.

---

## 4. Pull Request Checklist

Before opening a PR into `dev`, verify every item below:
- [ ] Code compiles in Unity with **zero Console errors** (warnings minimized).
- [ ] Tested in your Sandbox Scene (or Host + Client local test for Network features).
- [ ] All newly created assets/scripts include their `.meta` files; no personal `.vsconfig` or `Library/` files are staged.
- [ ] Any third-party sprite, audio, or font added under `Assets/ThirdParty/` is logged in `README.md` with its author, URL, and license.
- [ ] Any deviation from the GDD (e.g., tuned stat formula or scope adjustment after playtesting) is logged in the **GDD Change Log** table in `README.md`.

---

## 5. Code Ownership & AI Tool Transparency

- **Code Ownership:** Every member must review and understand the architecture, Unity lifecycle (`Awake`/`Start`/`Update`/`FixedUpdate`), and math/algorithms in their assigned module.
- **AI Tool Usage:** If AI tools are used to assist with boilerplate, debugging, or documentation, review and verify every line before committing, and keep the AI Tool Declaration in `README.md` up to date.