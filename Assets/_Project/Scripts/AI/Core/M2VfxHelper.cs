using Eldoria.Gameplay;
using UnityEngine;

namespace Eldoria.AI
{
    /// <summary>
    /// Lightweight wrapper around M1's pooled SpriteVfx player and M2VisualAssets clips so enemies,
    /// bosses, and traps trigger crisp pixel-art skill VFX without crashing in stripped unit-test scenes.
    /// </summary>
    public static class M2VfxHelper
    {
        public static void PlayExplosion(Vector2 pos, float scaleMult = 1f) => PlayClip(M2VisualAssets.Active != null ? M2VisualAssets.Active.ExplosionClip : default, pos, Vector2.right, scaleMult);
        public static void PlayFlameBurst(Vector2 pos, float scaleMult = 1f) => PlayClip(M2VisualAssets.Active != null ? M2VisualAssets.Active.FlameBurstClip : default, pos, Vector2.right, scaleMult);
        public static void PlayAshCloud(Vector2 pos, float scaleMult = 1f) => PlayClip(M2VisualAssets.Active != null ? M2VisualAssets.Active.AshCloudClip : default, pos, Vector2.right, scaleMult);
        public static void PlayPriestAura(Vector2 pos, float scaleMult = 1f) => PlayClip(M2VisualAssets.Active != null ? M2VisualAssets.Active.PriestAuraClip : default, pos, Vector2.right, scaleMult);
        public static void PlayFireSlash(Vector2 pos, Vector2 dir, float scaleMult = 1f) => PlayClip(M2VisualAssets.Active != null ? M2VisualAssets.Active.FireSlashClip : default, pos, dir, scaleMult);
        public static void PlayPurpleSlam(Vector2 pos, float scaleMult = 1f) => PlayClip(M2VisualAssets.Active != null ? M2VisualAssets.Active.PurpleSlamClip : default, pos, Vector2.right, scaleMult);
        public static void PlayGreenHeal(Vector2 pos, float scaleMult = 1f) => PlayClip(M2VisualAssets.Active != null ? M2VisualAssets.Active.GreenHealClip : default, pos, Vector2.right, scaleMult);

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
