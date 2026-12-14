# Eldoria: Ashfall Chronicles (`v0.0.0`) — Dedicated Server Setup Guide (Linux VPS)

## 1. Prerequisites (Unity Editor)
1. Install **Unity `6000.6.9f1`**.
2. In **Unity Hub → Installs → `6000.6.9f1` → Add Modules**, install **Linux Dedicated Server Build Support**.
3. Pull the latest integration branch (`dev` or `triet/hardcore`):
   ```bash
   git pull origin dev
   ```

## 2. Build the Dedicated Server Binary
1. Open the project in Unity `6000.6.9f1`.
2. Ensure both production scenes are up to date (optional if just pulled):
   `Eldoria → Integration → Build Both Integrated + Dedicated Server Scenes`
3. Open **File → Build Profiles**:
   - Select **Dedicated Server** with target platform **Linux** (`UNITY_SERVER`).
   - Confirm **`Assets/Scenes/Production/Eldoria_Server.unity`** is enabled as the server entry scene in **Scenes In Build**.
   - Click **Build** into a folder (e.g., `Build/EldoriaServer_Linux/`).

## 3. Configure Firewall & Run on Linux VPS
1. Upload the built folder (`Build/EldoriaServer_Linux/`) to your Linux VPS (`scp` / SFTP).
2. Open **UDP port `7777`** on both the OS firewall and your cloud provider's security group:
   ```bash
   sudo ufw allow 7777/udp
   ```
3. Launch the headless server (defaults to **Sanctuary of Cinders** with automatic player realm switching across *Contested Frontier* and *Stormveil Sanctum*):
   ```bash
   chmod +x ./EldoriaAshfallChronicles.x86_64
   nohup ./EldoriaAshfallChronicles.x86_64 -batchmode -nographics --server --port 7777 --zone sanctuary > server.log 2>&1 &
   ```
   - Optional flags:
     - `--port <N>` (default `7777`)
     - `--zone <sanctuary|frontier|stormveil|crypt>` (default `sanctuary`)

## 4. Connect from Clients (`PLAY`)
1. Open the game normally and **Sign In / Register** (Unity Cloud Auth + Cloud Save loads your 3-slot hero roster).
2. Click **PLAY**, enter the Sanctuary Hub, and interact with **Contested Frontier** or **Stormveil Sanctum**.
   - If the official server (`54.251.70.63:7777`) is offline, the client automatically opens the **Custom Server IP & Port** fallback dialog so you can enter your VPS IP (e.g., `103.xxx.xxx.xxx` and port `7777`).
   - The client automatically remembers your saved custom server IP/port for quick reconnection.
   - To run Solo Offline or 1–4 player Co-op without a VPS, choose **OFFLINE & SELF-HOST (P2P / RELAY)** from the main menu.
