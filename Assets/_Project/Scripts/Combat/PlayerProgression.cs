using System;
using Eldoria.Gameplay;
using UnityEngine;

namespace Eldoria.Combat
{
    /// <summary>
    /// Tracks player XP and drives PlayerCombatant.LevelUp() along GDD Eq. (3.1) up to Level 20.
    /// Unlocks Level 15 Soul-Binding milestone automatically.
    /// </summary>
    [DisallowMultipleComponent]
    public class PlayerProgression : MonoBehaviour
    {
        [SerializeField] private PlayerCombatant combatant;
        [SerializeField] private int currentXp;
        [SerializeField] private int totalXpEarned;

        public event Action<int, int> XpChanged; // currentXp, xpRequiredForNext
        public event Action<int> LevelReached;
        public event Action SoulBindingUnlocked;

        public int Level => combatant != null ? combatant.Level : 1;
        public int CurrentXP => currentXp;
        public int TotalXpEarned => totalXpEarned;
        public int XpToNextLevel => Level >= CombatFormulas.MaxLevel ? 0 : CombatFormulas.XpRequired(Level);
        public bool IsSoulBindingUnlocked => Level >= CombatFormulas.SoulBindingLevel;

        private void Awake()
        {
            if (combatant == null) combatant = GetComponent<PlayerCombatant>();
        }

        private void OnEnable()
        {
            CombatEvents.EnemyKilled += OnEnemyKilled;
        }

        private void OnDisable()
        {
            CombatEvents.EnemyKilled -= OnEnemyKilled;
        }

        public void Initialize(PlayerCombatant targetCombatant)
        {
            combatant = targetCombatant;
        }

        private void OnEnemyKilled(EnemyKilledInfo info)
        {
            if (info.XpReward > 0) GrantXP(info.XpReward);
        }

        public void GrantXP(int amount)
        {
            if (amount <= 0) return;
            totalXpEarned += amount;
            if (Level >= CombatFormulas.MaxLevel)
            {
                XpChanged?.Invoke(currentXp, 0);
                return;
            }

            currentXp += amount;
            bool wasSoulBound = IsSoulBindingUnlocked;

            while (Level < CombatFormulas.MaxLevel)
            {
                int req = CombatFormulas.XpRequired(Level);
                if (currentXp < req) break;
                currentXp -= req;

                if (combatant != null)
                {
                    if (!combatant.LevelUp()) break;
                }
                else
                {
                    break;
                }

                LevelReached?.Invoke(Level);
                if (!wasSoulBound && IsSoulBindingUnlocked)
                {
                    wasSoulBound = true;
                    SoulBindingUnlocked?.Invoke();
                    CombatEvents.RaiseStatusBanner("Level 15 Reached: Soul-Binding Fusion Available! Visit Archon Soryu in Sanctuary (Optional)");
                }
            }

            XpChanged?.Invoke(currentXp, XpToNextLevel);
        }

        public void ResetForNewSeason()
        {
            currentXp = 0;
            totalXpEarned = 0;
            if (combatant != null)
            {
                combatant.ApplyClass(combatant.ClassType, 1);
            }
            XpChanged?.Invoke(currentXp, XpToNextLevel);
        }
    }
}
