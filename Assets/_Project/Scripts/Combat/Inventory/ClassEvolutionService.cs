using Eldoria.Core;
using Eldoria.Gameplay;
using UnityEngine;

namespace Eldoria.Combat.Inventory
{
    /// <summary>
    /// Handles optional Lv.15+ Class Fusion (Ash-Warden / Flame-Weaver -> Hellblade)
    /// and optional Revert back to a Base Class (100 Ash Shards). All base and fusion
    /// classes share CombatFormulas.MaxLevel (20).
    /// </summary>
    public static class ClassEvolutionService
    {
        public const int FusionUnlockLevel = CombatFormulas.SoulBindingLevel;
        public const int MaxClassLevel = CombatFormulas.MaxLevel;
        public const int RevertToBaseCostAshShards = 100;

        public static bool IsBaseClass(CharacterClassType cls) =>
            cls == CharacterClassType.AshWarden || cls == CharacterClassType.FlameWeaver;

        public static bool IsFusionClass(CharacterClassType cls) =>
            cls == CharacterClassType.Hellblade;

        public static bool CanEvolveToFusion(CharacterClassType currentClass, int currentLevel, out string reason)
        {
            if (!IsBaseClass(currentClass))
            {
                reason = IsFusionClass(currentClass)
                    ? "Already evolved into Hellblade."
                    : "Only Base Classes can fuse into Hellblade.";
                return false;
            }

            if (currentLevel < FusionUnlockLevel)
            {
                reason = $"Reach Level {FusionUnlockLevel} to unlock Fusion (Current: Lv.{currentLevel}).";
                return false;
            }

            reason = string.Empty;
            return true;
        }

        public static bool TryEvolveToHellblade(PlayerCombatant combatant, out string message)
        {
            if (combatant == null)
            {
                message = "No active hero found.";
                return false;
            }

            if (!CanEvolveToFusion(combatant.ClassType, combatant.Level, out message))
                return false;

            int preservedLevel = Mathf.Clamp(combatant.Level, FusionUnlockLevel, MaxClassLevel);
            combatant.ApplyClass(CharacterClassType.Hellblade, preservedLevel);
            message = $"Soul-Binding complete! Evolved into Hellblade (Lv.{preservedLevel}/{MaxClassLevel} MAX).";
            CombatEvents.RaiseStatusBanner(message);
            return true;
        }

        public static bool TryRevertToBaseClass(
            PlayerCombatant combatant,
            CharacterClassType targetBaseClass,
            PlayerWallet wallet,
            out string message)
        {
            if (combatant == null)
            {
                message = "No active hero found.";
                return false;
            }

            if (!IsFusionClass(combatant.ClassType))
            {
                message = "Only a fused Hellblade can revert to a Base Class.";
                return false;
            }

            if (!IsBaseClass(targetBaseClass))
            {
                message = "Select Ash-Warden or Flame-Weaver.";
                return false;
            }

            if (wallet == null || !wallet.TrySpend(CurrencyType.AshShards, RevertToBaseCostAshShards))
            {
                message = $"Need {RevertToBaseCostAshShards} Ash Shards to revert class.";
                return false;
            }

            int preservedLevel = Mathf.Clamp(combatant.Level, 1, MaxClassLevel);
            combatant.ApplyClass(targetBaseClass, preservedLevel);
            message = $"Reverted to {targetBaseClass} (Lv.{preservedLevel}/{MaxClassLevel} MAX).";
            CombatEvents.RaiseStatusBanner(message);
            return true;
        }

        public static bool TryRevertToBaseClass(
            PlayerCombatant combatant,
            CharacterClassType targetBaseClass,
            WalletData wallet,
            out string message)
        {
            if (combatant == null)
            {
                message = "No active hero found.";
                return false;
            }

            if (!IsFusionClass(combatant.ClassType))
            {
                message = "Only a fused Hellblade can revert to a Base Class.";
                return false;
            }

            if (!IsBaseClass(targetBaseClass))
            {
                message = "Select Ash-Warden or Flame-Weaver.";
                return false;
            }

            if (wallet == null || !wallet.TrySpend(CurrencyType.AshShards, RevertToBaseCostAshShards))
            {
                message = $"Need {RevertToBaseCostAshShards} Ash Shards to revert class.";
                return false;
            }

            int preservedLevel = Mathf.Clamp(combatant.Level, 1, MaxClassLevel);
            combatant.ApplyClass(targetBaseClass, preservedLevel);
            message = $"Reverted to {targetBaseClass} (Lv.{preservedLevel}/{MaxClassLevel} MAX).";
            CombatEvents.RaiseStatusBanner(message);
            return true;
        }
    }
}
