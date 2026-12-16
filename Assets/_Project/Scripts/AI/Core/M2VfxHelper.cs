using System;
using Eldoria.Gameplay;
using UnityEngine;

namespace Eldoria.AI
{
    public enum M2VfxKind : byte
    {
        Explosion = 0,
        FlameBurst = 1,
        AshCloud = 2,
        PriestAura = 3,
        FireSlash = 4,
        PurpleSlam = 5,
        GreenHeal = 6,
        ThunderStrike = 7,
        IceNova = 8,
        RootBurst = 9,
        RockSpike = 10,
        CrimsonSlash = 11,
        ConvergenceRune = 12
    }

    /// <summary>
    /// Lightweight wrapper around M1's pooled SpriteVfx player and M2VisualAssets clips so enemies,
    /// bosses, and traps trigger crisp pixel-art skill VFX without crashing in stripped unit-test scenes.
    /// </summary>
    public static class M2VfxHelper
    {
        public static event Action<M2VfxKind, Vector2, Vector2, float> VfxPlayed;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetVfxHooks()
        {
            VfxPlayed = null;
        }

        public static void PlayExplosion(Vector2 pos, float scaleMult = 1f) => PlayByKind(M2VfxKind.Explosion, pos, Vector2.right, scaleMult, broadcast: true);
        public static void PlayFlameBurst(Vector2 pos, float scaleMult = 1f) => PlayByKind(M2VfxKind.FlameBurst, pos, Vector2.right, scaleMult, broadcast: true);
        public static void PlayAshCloud(Vector2 pos, float scaleMult = 1f) => PlayByKind(M2VfxKind.AshCloud, pos, Vector2.right, scaleMult, broadcast: true);
        public static void PlayPriestAura(Vector2 pos, float scaleMult = 1f) => PlayByKind(M2VfxKind.PriestAura, pos, Vector2.right, scaleMult, broadcast: true);
        public static void PlayFireSlash(Vector2 pos, Vector2 dir, float scaleMult = 1f) => PlayByKind(M2VfxKind.FireSlash, pos, dir, scaleMult, broadcast: true);
        public static void PlayPurpleSlam(Vector2 pos, float scaleMult = 1f) => PlayByKind(M2VfxKind.PurpleSlam, pos, Vector2.right, scaleMult, broadcast: true);
        public static void PlayGreenHeal(Vector2 pos, float scaleMult = 1f) => PlayByKind(M2VfxKind.GreenHeal, pos, Vector2.right, scaleMult, broadcast: true);
        public static void PlayThunderStrike(Vector2 pos, float scaleMult = 1f) => PlayByKind(M2VfxKind.ThunderStrike, pos, Vector2.right, scaleMult, broadcast: true);
        public static void PlayIceNova(Vector2 pos, float scaleMult = 1f) => PlayByKind(M2VfxKind.IceNova, pos, Vector2.right, scaleMult, broadcast: true);
        public static void PlayRootBurst(Vector2 pos, float scaleMult = 1f) => PlayByKind(M2VfxKind.RootBurst, pos, Vector2.right, scaleMult, broadcast: true);
        public static void PlayRockSpike(Vector2 pos, float scaleMult = 1f) => PlayByKind(M2VfxKind.RockSpike, pos, Vector2.right, scaleMult, broadcast: true);
        public static void PlayCrimsonSlash(Vector2 pos, Vector2 dir, float scaleMult = 1f) => PlayByKind(M2VfxKind.CrimsonSlash, pos, dir, scaleMult, broadcast: true);
        public static void PlayConvergenceRune(Vector2 pos, float scaleMult = 1f) => PlayByKind(M2VfxKind.ConvergenceRune, pos, Vector2.right, scaleMult, broadcast: true);

        public static void PlayByKind(M2VfxKind kind, Vector2 pos, Vector2 dir, float scaleMult = 1f, bool broadcast = false)
        {
            if (broadcast)
                VfxPlayed?.Invoke(kind, pos, dir, scaleMult);

            if (M2VisualAssets.Active == null)
                return;

            VfxClip clip;
            switch (kind)
            {
                case M2VfxKind.Explosion: clip = M2VisualAssets.Active.ExplosionClip; break;
                case M2VfxKind.FlameBurst: clip = M2VisualAssets.Active.FlameBurstClip; break;
                case M2VfxKind.AshCloud: clip = M2VisualAssets.Active.AshCloudClip; break;
                case M2VfxKind.PriestAura: clip = M2VisualAssets.Active.PriestAuraClip; break;
                case M2VfxKind.FireSlash: clip = M2VisualAssets.Active.FireSlashClip; break;
                case M2VfxKind.PurpleSlam: clip = M2VisualAssets.Active.PurpleSlamClip; break;
                case M2VfxKind.GreenHeal: clip = M2VisualAssets.Active.GreenHealClip; break;
                case M2VfxKind.ThunderStrike: clip = M2VisualAssets.Active.ThunderStrikeClip; break;
                case M2VfxKind.IceNova: clip = M2VisualAssets.Active.IceNovaClip; break;
                case M2VfxKind.RootBurst: clip = M2VisualAssets.Active.RootBurstClip; break;
                case M2VfxKind.RockSpike: clip = M2VisualAssets.Active.RockSpikeClip; break;
                case M2VfxKind.CrimsonSlash: clip = M2VisualAssets.Active.CrimsonSlashClip; break;
                case M2VfxKind.ConvergenceRune: clip = M2VisualAssets.Active.ConvergenceRuneClip; break;
                default: clip = default; break;
            }

            PlayClip(clip, pos, dir, scaleMult);
        }

        public static void PlayArcBurst(Vector2 origin, Vector2 dir, float radius, float coneAngleDeg, int count, bool useFireSlash, float scaleMult = 1.15f)
        {
            if (M2VisualAssets.Active == null || count <= 0) return;
            Vector2 baseDir = dir.sqrMagnitude > 1e-4f ? dir.normalized : Vector2.right;
            float baseAngle = Mathf.Atan2(baseDir.y, baseDir.x) * Mathf.Rad2Deg;
            float half = coneAngleDeg * 0.5f;

            for (int i = 0; i < count; i++)
            {
                float t = count == 1 ? 0.5f : (float)i / (count - 1);
                float ang = (baseAngle - half + coneAngleDeg * t) * Mathf.Deg2Rad;
                Vector2 sampleDir = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang));
                Vector2 samplePos = origin + sampleDir * (radius * 0.65f);

                if (useFireSlash)
                {
                    PlayFireSlash(samplePos, sampleDir, scaleMult);
                }
                else
                {
                    PlayFlameBurst(samplePos, scaleMult);
                }
            }
        }

        private static void PlayClip(VfxClip clip, Vector2 pos, Vector2 dir, float scaleMult)
        {
            if (!clip.IsValid) return;
            clip.Scale = (clip.Scale > 0f ? clip.Scale : 1f) * Mathf.Max(0.1f, scaleMult);
            SpriteVfx.Play(clip, pos, dir);
        }
    }
}
