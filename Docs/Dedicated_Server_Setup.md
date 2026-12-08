# Eldoria: Ashfall Chronicles — Dedicated Server Setup Guide (Linux VPS)

## 1. Prerequisites (Unity Editor)
1. Install **Unity `6000.6.9f1`**.
2. In **Unity Hub → Installs → `6000.6.9f1` → Add Modules**, install **Linux Dedicated Server Build Support**.
3. Pull branch `phu`:
   ```bash
   git pull origin phu
   ```

## 2. Build the Dedicated Server Binary
1. Open the project in Unity `6000.6.9f1`.
2. Ensure the integrated scene is up to date (optional if just pulled):
   `Eldoria → Integration → Build Playable Integrated Scene (M1 + M2 + M3)`
3. Open **File → Build Profiles**:
   - Select **Dedicated Server** with target platform **Linux** (`UNITY_SERVER`).
   - Confirm **`Assets/Scenes/Production/Eldoria_Integrated.unity`** is enabled in **Scenes In Build**.
   - Click **Build** into a folder (e.g., `Build/EldoriaServer_Linux/`).

## 3. Configure Firewall & Run on Linux VPS
1. Upload the built folder (`Build/EldoriaServer_Linux/`) to your Linux VPS (`scp` / SFTP).
2. Open **UDP port `7777`** on both the OS firewall and your cloud provider's security group:
   ```bash
   sudo ufw allow 7777/udp
   ```
3. Launch the headless server in `Contested Frontier` (Open Map):
   ```bash
   chmod +x ./EldoriaAshfallChronicles.x86_64
   nohup ./EldoriaAshfallChronicles.x86_64 -batchmode -nographics --server --port 7777 --zone frontier > server.log 2>&1 &
   ```
   - Optional flags:
     - `--port <N>` (default `7777`)
     - `--zone <frontier|crypt|sanctuary>` (default `frontier`)

## 4. Connect from Clients
1. Open the game normally, **Sign In / Register** (Unity Cloud Auth + Cloud Save loads your progress).
2. In **ROOM CODE / HOST IP**, enter your VPS public IP (e.g., `103.xxx.xxx.xxx` or `103.xxx.xxx.xxx:7777`).
3. Click **Join Server** → enter **Contested Frontier** to fight World Boss Ignis-Vahl and interact with other players 24/7.
   - The client automatically remembers the last joined server IP for quick reconnection.
   - To run solo or party **Forgotten Crypt**, use **Offline** or **Host Server** as usual.
