using UnityEngine;

namespace Eldoria.Gameplay
{
    /// <summary>Plays <see cref="PlayerSfxSet.Active"/> sounds for one player's actions. Added by PlayerController.</summary>
    [DisallowMultipleComponent]
    public sealed class PlayerAudio : MonoBehaviour
    {
        private PlayerController controller;
        private PlayerCombatant combatant;
        private SkillCaster caster;

        public static PlayerAudio Ensure(GameObject player)
        {
            if (player == null) return null;
            return player.TryGetComponent(out PlayerAudio audio) ? audio : player.AddComponent<PlayerAudio>();
        }

        private void Awake()
        {
            controller = GetComponent<PlayerController>();
            combatant = GetComponent<PlayerCombatant>();
            caster = GetComponent<SkillCaster>();
            if (controller != null) controller.Dodged += OnDodged;
            if (combatant != null)
            {
                combatant.PotionDrunk += OnPotion;
                combatant.LevelledUp += OnLevelUp;
            }
            if (caster != null) caster.SkillReleased += OnSkillReleased;
        }

        private void OnDestroy()
        {
            if (controller != null) controller.Dodged -= OnDodged;
            if (combatant != null)
            {
                combatant.PotionDrunk -= OnPotion;
                combatant.LevelledUp -= OnLevelUp;
            }
            if (caster != null) caster.SkillReleased -= OnSkillReleased;
        }

        private static PlayerSfxSet Set => PlayerSfxSet.Active;

        private void OnDodged() { if (Set != null) SfxPlayer.Play(Set.Dodge); }
        private void OnPotion() { if (Set != null) SfxPlayer.Play(Set.DrinkPotion); }
        private void OnLevelUp(int level) { if (Set != null) SfxPlayer.Play(Set.LevelUp); }

        private void OnSkillReleased(SkillDefinition skill)
        {
            if (Set == null || skill == null || combatant == null || combatant.Class == null) return;
            if (Set.TryGetSkill(combatant.Class.ClassType, skill.Slot, out SfxClip clip)) SfxPlayer.Play(clip);
        }
    }
}
