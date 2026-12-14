using Eldoria.AI;
using Eldoria.AI.Dungeon;
using Eldoria.Core;
using Eldoria.Gameplay;
using Eldoria.Network;
using Eldoria.PhysicsSystems;
using Eldoria.UI;
using UnityEngine;

namespace Eldoria.Integration
{
    /// <summary>
    /// Drives Stormveil Sanctum's visual and mechanical barometric/gale atmosphere
    /// when Kurokaze &amp; Takekage fall (Calm -> RisingPressure -> CrimsonTempest / JadeMaelstrom / TwinConvergence).
    /// - CrimsonTempest (Ryujin, Blue): -10% MoveSpeed, +15% Crit Chance, indigo storm + rain + lightning.
    /// - JadeMaelstrom (Seiryu, Green): -15% Armor, +15% MoveSpeed &amp; +15% Cooldown Haste, emerald gale mist.
    /// - TwinConvergence (&lt;=5s kill): BOTH Ryujin &amp; Seiryu auras active simultaneously.
    /// </summary>
    public sealed class StormveilAtmosphereController : MonoBehaviour
    {
        public const float AzureMoveSpeedMultiplier = 0.90f;
        public const float AzureCritChanceBonus = 0.15f;
        public const float JadeArmorMultiplier = 0.85f;
        public const float JadeMoveSpeedMultiplier = 1.15f;
        public const float JadeCooldownRateMultiplier = 1.15f;

        public const float TempestMoveSpeedMultiplier = AzureMoveSpeedMultiplier;
        public const float TempestCritChanceBonus = AzureCritChanceBonus;

        private ScreenFlowController screenFlow;
        private ZoneRouter zoneRouter;
        private M2StormveilSanctumBuilder stormveilBuilder;
        private NetworkEnemySyncController enemySync;
        private PlayerCombatant playerCombatant;
        private KinematicMotor2D playerMotor;

        private StormveilAtmosphereState currentState = StormveilAtmosphereState.Calm;
        private byte currentBrokenSeals;
        private float pressureIntensity;
        private float fogOffsetX;
        private float fogOffsetY;
        private float rainTimer;
        private float lightningCooldown = 7.5f;
        private float lightningFlashAlpha;

        private Texture2D solidTintTex;
        private Texture2D vignetteEdgeTex;

        public StormveilAtmosphereState CurrentState => currentState;
        public byte CurrentBrokenSeals => currentBrokenSeals;
        public float PressureIntensity => pressureIntensity;

        public void Configure(
            ScreenFlowController flow,
            ZoneRouter router,
            M2StormveilSanctumBuilder builder = null,
            NetworkEnemySyncController sync = null)
        {
            screenFlow = flow;
            zoneRouter = router;
            if (builder != null) stormveilBuilder = builder;
            if (sync != null) enemySync = sync;
        }

        public void BindPlayer(PlayerCombatant combatant)
        {
            if (playerCombatant != null && playerCombatant != combatant)
                ClearPlayerPressureModifiers();
            playerCombatant = combatant;
            playerMotor = combatant != null ? combatant.GetComponent<KinematicMotor2D>() : null;
        }

        private void OnDisable()
        {
            ClearPlayerPressureModifiers();
        }

        private void OnDestroy()
        {
            ClearPlayerPressureModifiers();
        }

        private void Update()
        {
            ResolveDependencies();
            EvaluateAtmosphereState();

            float target = M2StormveilSanctumBuilder.IsActiveConvergenceState(currentState)
                ? 1.0f
                : (currentState == StormveilAtmosphereState.RisingPressure ? 0.45f : 0f);

            float dt = Time.deltaTime;
            pressureIntensity = Mathf.MoveTowards(pressureIntensity, target, dt * 0.85f);

            if (pressureIntensity > 0.01f)
            {
                float windFactor = (currentState == StormveilAtmosphereState.JadeMaelstrom || currentState == StormveilAtmosphereState.TwinConvergence) ? 1.5f : 1.0f;
                fogOffsetX = (fogOffsetX + dt * (0.045f + 0.055f * pressureIntensity) * windFactor) % 1f;
                fogOffsetY = (fogOffsetY + dt * (0.015f + 0.025f * pressureIntensity) * windFactor) % 1f;
                rainTimer += dt * 14f * windFactor;

                if (currentState == StormveilAtmosphereState.CrimsonTempest || currentState == StormveilAtmosphereState.TwinConvergence)
                {
                    lightningCooldown -= dt;
                    if (lightningCooldown <= 0f)
                    {
                        lightningCooldown = UnityEngine.Random.Range(6.0f, 11.0f);
                        lightningFlashAlpha = 0.28f;
                    }
                }
            }

            if (lightningFlashAlpha > 0f)
                lightningFlashAlpha = Mathf.Max(0f, lightningFlashAlpha - dt * 2.2f);

            ApplyPlayerPressureModifiers();
        }

        public void EvaluateAtmosphereStateForTest(ZoneId zone, StormveilAtmosphereState state, byte seals)
        {
            if (zone != ZoneId.StormveilSanctum)
            {
                currentState = StormveilAtmosphereState.Calm;
                currentBrokenSeals = 0;
            }
            else
            {
                currentState = state;
                currentBrokenSeals = seals;
            }
            ApplyPlayerPressureModifiers();
        }

        private void ResolveDependencies()
        {
            if (zoneRouter == null)
                zoneRouter = FindFirstObjectByType<ZoneRouter>(FindObjectsInactive.Exclude);
            if (screenFlow == null)
                screenFlow = FindFirstObjectByType<ScreenFlowController>(FindObjectsInactive.Exclude);
            if (stormveilBuilder == null)
                stormveilBuilder = FindFirstObjectByType<M2StormveilSanctumBuilder>(FindObjectsInactive.Exclude);
            if (enemySync == null)
                enemySync = FindFirstObjectByType<NetworkEnemySyncController>(FindObjectsInactive.Exclude);
        }

        private void EvaluateAtmosphereState()
        {
            if (zoneRouter == null || zoneRouter.CurrentZone != ZoneId.StormveilSanctum)
            {
                currentState = StormveilAtmosphereState.Calm;
                currentBrokenSeals = 0;
                return;
            }

            if (stormveilBuilder != null && stormveilBuilder.IsRealmActive)
            {
                currentState = stormveilBuilder.AtmosphereState;
                currentBrokenSeals = stormveilBuilder.BrokenSealsCount;
                return;
            }

            if (enemySync != null)
            {
                currentState = (StormveilAtmosphereState)Mathf.Clamp(enemySync.SyncedAtmosphereStateByte, 0, 4);
                currentBrokenSeals = enemySync.SyncedBrokenSealsByte;
                return;
            }

            currentState = StormveilAtmosphereState.Calm;
            currentBrokenSeals = 0;
        }

        private void ApplyPlayerPressureModifiers()
        {
            bool inStormveil = zoneRouter == null || zoneRouter.CurrentZone == ZoneId.StormveilSanctum;
            bool hasAzure = inStormveil && (currentState == StormveilAtmosphereState.CrimsonTempest || currentState == StormveilAtmosphereState.TwinConvergence);
            bool hasJade = inStormveil && (currentState == StormveilAtmosphereState.JadeMaelstrom || currentState == StormveilAtmosphereState.TwinConvergence);

            float moveMult = (hasAzure ? AzureMoveSpeedMultiplier : 1f) * (hasJade ? JadeMoveSpeedMultiplier : 1f);
            float critBonus = hasAzure ? AzureCritChanceBonus : 0f;
            float armorMult = hasJade ? JadeArmorMultiplier : 1f;
            float hasteMult = hasJade ? JadeCooldownRateMultiplier : 1f;

            if (playerMotor != null)
                playerMotor.ExternalMoveSpeedMultiplier = moveMult;
            if (playerCombatant != null)
            {
                playerCombatant.ExternalCritChanceBonus = critBonus;
                playerCombatant.ExternalArmorMultiplier = armorMult;
                playerCombatant.ExternalCooldownRateMultiplier = hasteMult;
            }
        }

        private void ClearPlayerPressureModifiers()
        {
            if (playerMotor != null)
                playerMotor.ExternalMoveSpeedMultiplier = 1f;
            if (playerCombatant != null)
            {
                playerCombatant.ExternalCritChanceBonus = 0f;
                playerCombatant.ExternalArmorMultiplier = 1f;
                playerCombatant.ExternalCooldownRateMultiplier = 1f;
            }
        }

        public string GetHudStatusLabel()
        {
            if (currentState == StormveilAtmosphereState.RisingPressure)
            {
                if (stormveilBuilder != null && stormveilBuilder.TwinKillWindowRemaining > 0.05f)
                    return $"<color=#FFE066><b>Stormveil Seal ({currentBrokenSeals}/2) — Twin Convergence Window: {stormveilBuilder.TwinKillWindowRemaining:0.0}s!</b></color>";
                return $"<color=#99D6FF><b>Stormveil Seals ({currentBrokenSeals}/2) — Air Pressure Rising</b></color>";
            }
            if (currentState == StormveilAtmosphereState.CrimsonTempest)
                return "<color=#66B3FF><b>AZURE TEMPEST — Ryujin at Central Island (-10% Spd / +15% Crit)</b></color>";
            if (currentState == StormveilAtmosphereState.JadeMaelstrom)
                return "<color=#4DFF99><b>JADE MAELSTROM — Seiryu at Central Island (-15% Armor / +15% Spd & Haste)</b></color>";
            if (currentState == StormveilAtmosphereState.TwinConvergence)
                return "<color=#FF66CC><b>TWIN CONVERGENCE — Ryujin & Seiryu Awaken! (-15% Armor / +15% Crit & Haste)</b></color>";
            return string.Empty;
        }

        private void OnGUI()
        {
            if (pressureIntensity <= 0.01f)
                return;

            bool inCombat = screenFlow == null || screenFlow.CurrentScreen == GameScreenId.Combat;
            if (!inCombat)
                return;

            GUI.depth = 50;
            EnsureTextures();

            Color prev = GUI.color;
            Rect full = new Rect(0f, 0f, Screen.width, Screen.height);

            // 1. Atmospheric barometric tint tailored per active dragon event
            float stormLerp = Mathf.InverseLerp(0.45f, 1.0f, pressureIntensity);
            Color mistColor = new Color(0.12f, 0.16f, 0.28f, 0.16f);
            Color tempestColor = currentState switch
            {
                StormveilAtmosphereState.JadeMaelstrom => new Color(0.05f, 0.22f, 0.14f, 0.30f),
                StormveilAtmosphereState.TwinConvergence => new Color(0.14f, 0.10f, 0.22f, 0.34f),
                _ => new Color(0.18f, 0.05f, 0.14f, 0.34f)
            };
            GUI.color = Color.Lerp(mistColor, tempestColor, stormLerp) * new Color(1f, 1f, 1f, Mathf.Clamp01(pressureIntensity * 1.4f));
            GUI.DrawTexture(full, solidTintTex);

            // 2. Drifting Ninja Adventure Fog.png
            Texture2D fogTex = M2VisualAssets.Active != null ? M2VisualAssets.Active.StormFogTexture : null;
            if (fogTex != null)
            {
                Color fogTint = currentState == StormveilAtmosphereState.JadeMaelstrom
                    ? new Color(0.68f, 1f, 0.80f, 0.12f + 0.16f * pressureIntensity)
                    : new Color(0.85f, 0.88f, 1f, 0.10f + 0.14f * pressureIntensity);
                GUI.color = fogTint;
                GUI.DrawTextureWithTexCoords(full, fogTex, new Rect(fogOffsetX, fogOffsetY, 1.5f, 1.2f), alphaBlend: true);
            }

            // 3. Pulsing edge pressure vignette
            if (vignetteEdgeTex != null)
            {
                float pulse = 0.85f + 0.15f * Mathf.Sin(Time.unscaledTime * 3.2f);
                Color activeVignette = currentState switch
                {
                    StormveilAtmosphereState.JadeMaelstrom => new Color(0.14f, 0.78f, 0.42f, 0.50f),
                    StormveilAtmosphereState.TwinConvergence => new Color(0.55f, 0.24f, 0.78f, 0.56f),
                    _ => new Color(0.75f, 0.12f, 0.25f, 0.55f)
                };
                GUI.color = Color.Lerp(new Color(0.30f, 0.55f, 0.85f, 0.25f), activeVignette, stormLerp) * new Color(1f, 1f, 1f, pressureIntensity * pulse);
                GUI.DrawTexture(full, vignetteEdgeTex);
            }

            // 4. Slanted animated storm rain / emerald squall streaks during active convergence
            if (stormLerp > 0.1f)
            {
                Sprite[] rainFrames = M2VisualAssets.Active != null ? M2VisualAssets.Active.StormRainFrames : null;
                if (rainFrames != null && rainFrames.Length > 0)
                {
                    Sprite sp = rainFrames[(int)rainTimer % rainFrames.Length];
                    if (sp != null && sp.texture != null)
                    {
                        Texture2D rt = sp.texture;
                        Rect r = sp.textureRect;
                        Rect uv = new Rect(r.x / rt.width, r.y / rt.height, r.width / rt.width, r.height / rt.height);
                        GUI.color = currentState == StormveilAtmosphereState.JadeMaelstrom
                            ? new Color(0.62f, 1f, 0.76f, 0.22f * stormLerp)
                            : new Color(0.78f, 0.88f, 1f, 0.24f * stormLerp);
                        for (int col = 0; col < 10; col++)
                        for (int row = 0; row < 5; row++)
                        {
                            float rx = ((col * 160f + rainTimer * 28f) % (Screen.width + 64f)) - 32f;
                            float ry = ((row * 160f + rainTimer * 64f) % (Screen.height + 64f)) - 32f;
                            GUI.DrawTextureWithTexCoords(new Rect(rx, ry, 28f, 28f), rt, uv, alphaBlend: true);
                        }
                    }
                }
            }

            // 5. Lightning flash
            if (lightningFlashAlpha > 0.005f)
            {
                GUI.color = new Color(0.85f, 0.92f, 1f, lightningFlashAlpha);
                GUI.DrawTexture(full, solidTintTex);
            }

            GUI.color = prev;
        }

        private void EnsureTextures()
        {
            if (solidTintTex == null)
            {
                solidTintTex = new Texture2D(1, 1, TextureFormat.RGBA32, false, linear: true);
                solidTintTex.SetPixel(0, 0, Color.white);
                solidTintTex.Apply();
            }

            if (vignetteEdgeTex == null)
            {
                const int size = 64;
                vignetteEdgeTex = new Texture2D(size, size, TextureFormat.RGBA32, false, linear: true)
                {
                    wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Bilinear
                };
                float half = (size - 1) * 0.5f;
                for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float dx = (x - half) / half;
                    float dy = (y - half) / half;
                    float r = Mathf.Clamp01(Mathf.Sqrt(dx * dx + dy * dy) / 1.15f);
                    float a = Mathf.Pow(r, 2.2f);
                    vignetteEdgeTex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
                vignetteEdgeTex.Apply();
            }
        }
    }
}
