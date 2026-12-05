# Eldoria: Ashfall Chronicles — Player Classes & Skills Reference

*As of 2026-12-05 · Gameplay & Physics module (`@NHThong23`)*

The MVP ships three playable classes: two base classes, **Ash-Warden** (tank) and **Flame-Weaver** (mage), and one hybrid, **Hellblade** (unlocked through Level 15 Soul-Binding). All numbers below are the values currently in code (`ClassDefinition.cs`) and in the class assets. Values marked *proposed* are not in the GDD yet and still need team review (see [Design notes](#7-design-notes)).

---

## 1. Overview

### Skill slots and controls

| Slot | Key | Role |
| --- | --- | --- |
| Primary | `LMB` | Basic attack. No cost, short cooldown, **generates Ember** on hit. |
| Core | `RMB` | Signature attack. **Consumes Ember**. |
| Skill 1 | `Q` | Mobility / utility skill. Cooldown only. |
| Skill 2 | `E` | Ranged / control skill. Cooldown only. |
| Hybrid | `R` | Ultimate. Locked until Level 15; only Hellblade has one in the MVP. |
| Dodge | `Space` | Shared by all classes. |
| Potion | `1` / `F` | Shared by all classes. |

**Ember** is the class resource. It starts at 0 and resets to 0 on class change. Primary hits give **+5 Ember per enemy hit**; Core and Hybrid skills spend it. A skill cannot be cast without enough Ember, while on cooldown, or while the caster is stunned.

### Where the data lives

| What | Path |
| --- | --- |
| Class assets (UI reads skill name, Ember cost, cooldown here) | `Assets/_Project/Prefabs/Player/Classes/Class_<Class>.asset` (skills are sub-assets) |
| Code defaults | `Assets/_Project/Scripts/Gameplay/ClassDefinition.cs` |
| Field meanings | `Assets/_Project/Scripts/Gameplay/SkillDefinition.cs` |
| Player prefab | `Assets/_Project/Prefabs/Player/Player.prefab` |
| Skill VFX | `Assets/_Project/Art/VFX/Skills/<Class>/<Class>_SkillVfx.asset` |
| Shared status VFX | `Assets/_Project/Art/VFX/Skills/Shared/SharedVfx.asset` |

Runtime API for the HUD: `combatant.Class.GetSkill(slot)` → `DisplayName`, `EmberCost`, `Cooldown`; `skillCaster.CooldownRemaining(slot)`; `skillCaster.IsSlotUnlocked(slot)`; `combatant.Shield`, `ArmorBuff`, `ArmorBuffRemaining`.

### Reading the skill tables

| Term | Meaning |
| --- | --- |
| Multiplier | Skill damage = ATK × Multiplier, before mitigation. |
| Radius / Range | Metres. 1 m = 1 tile = 16 px. |
| Cone | Full angle of a melee cone, centred on the aim direction. |
| Windup | Delay between key press and the hit. Default 0.1 s. |
| Recovery | Lock after the hit. Default 0.15 s. |
| Move while casting | Fraction of move speed kept during windup/recovery. Default 50%. |
| Knockback | Impulse (N·s) on a standard-mass target, reduced by its Tenacity. |
| Poise | Damage to the target's stagger gauge (elites and bosses). |

---

## 2. Core combat rules

### Damage

```
raw        = ATK × SkillMultiplier
crit       = 1.5 + CritDamageBonus       (chance: class CritChance, 5% for all MVP classes)
mitigation = R / (R + 50 × AttackerLevel + 400), capped at 80%
final      = raw × crit × (1 − mitigation) × (0.6 if PvP) × (1.3 if target staggered)
```

- **R** is the target's **Armor** for Physical and Bleed damage, and its **Elemental Resistance** for Fire and other elements. True damage ignores mitigation.
- Consequence: Ash-Warden's Armor buff does **not** reduce Fire damage.
- Every hit deals at least 1 damage.

### Knockback and mass

- Velocity added = Impulse / Mass × (1 − Tenacity) in the hit direction. Movement uses linear damping 12, so knockback fades in about 0.3 s.
- Mass: standard 1, elite 2.5, immune ∞. All MVP classes have Tenacity 0.

### Stun

- Stunned units cannot move, cast or dodge; a stun interrupts a skill in windup.
- Duration = base × (1 − Tenacity). Bosses (Tenacity 1) are immune and are only stopped by Poise/Stagger. Stuns shorter than 0.05 s are ignored.
- Units that are dashing or knockback-immune are not stunned.
- Visual: yellow fire halo above the head.

### Poise and Stagger

- Elites and bosses have a Poise gauge. Skill Poise damage drains it; at 0 the target is **Staggered for 4 s** and takes **+30% damage**.

### Shield

- Absorbs damage before HP. A new shield **replaces** the current one if larger (does not stack) and resets its timer.
- Default duration 6 s (Ash Barrier); a skill may set its own.
- Visual: water seal when gained, translucent water bubble while active.

### Armor buff

- Adds Armor for a duration; a new buff keeps the larger value and resets the timer.
- Visual: character sprite grows to 115%; the hitbox stays the same size.

### Ignite (burn)

| Property | Value |
| --- | --- |
| Damage | 4% of the caster's ATK per second per stack (Fire) |
| Duration | 4 s per stack, ticks every 1 s |
| Max stacks | 10 (oldest stack is replaced) |

Each hit from an Ignite skill adds one stack. Visual: small flames on the body.

### Dodge (all classes)

| Property | Value |
| --- | --- |
| Distance | 3.5 m |
| Duration | 0.25 s |
| Invulnerability | 0.2 s |
| Cooldown | 0.8 s |

Cannot be used while stunned. Visual: water droplet trail behind the character.

### Health potion (all classes)

Restores **35% Max HP over 2 s**. **3 charges**, refilled on class change and by combat orb pickups (+1 each); reviving does not refill them. Visual: green light pillar at the start, green sparkles while healing.

---

## 3. Ash-Warden (Tank)

Front-line tank. Highest HP and Armor, slowest move speed. Controls fights with knockback, stuns and Ash Barrier shields.

| Stat | Lv 1 | Per level | Lv 20 |
| --- | --- | --- | --- |
| HP | 220 | +35 | 885 |
| ATK | 18 | +3 | 75 |
| Armor | 60 | +12 | 288 |
| Max Ember | 100 | — | 100 |
| Move speed | 4.2 m/s | — | 4.2 m/s |
| Crit chance | 5% | — | 5% |

### LMB — Shield Bash *(proposed)*

Shoves the shield forward in a short, narrow cone. Hits harder on knockback than a weapon swing.

| Type | Multiplier | Radius | Cone | Knockback | Poise | Cooldown | Ember |
| --- | --- | --- | --- | --- | --- | --- | --- |
| Melee cone, Physical | ×1.0 | 1.4 m | 80° | 4 | 5 | 0.6 s | +5 / hit |

Hit-stop 0.04 s, light screen shake.

### RMB — Cinder Slam

Slams the ground around the Warden, knocking everyone back and raising an **Ash Barrier** shield.

| Type | Multiplier | Radius | Knockback | Poise | Cooldown | Ember cost |
| --- | --- | --- | --- | --- | --- | --- |
| Circle AoE, Physical | ×2.2 | 2.6 m | 9 | 20 | 1 s | 35 |

- **Shield:** 15% Max HP for 6 s (Lv 1: 33).
- Windup 0.25 s; the Warden cannot move while casting.

### Q — Bulwark Charge *(proposed)*

Stomps the ground at the starting point, charges forward with doubled Armor, then slams the ground where it lands, **stunning** enemies around the landing point.

| Hit | Type | Multiplier | Radius | Stun | Poise |
| --- | --- | --- | --- | --- | --- |
| Start slam | Physical | ×1.2 | 2 m around the start point | — | 12 |
| Landing slam | Physical | ×1.2 | 2 m around the end point | 1.0 s | 12 |

| Dash | Armor buff | Cooldown | Windup |
| --- | --- | --- | --- |
| 4.5 m in 0.3 s (invulnerable for the first 0.15 s) | +100% base Armor for 4 s | 9 s | 0.05 s |

- Hits land **only at the two points** (start and landing), not along the dash; both need line of sight. No knockback, so stunned enemies stay in place.
- An enemy within 2 m of both points takes both hits (×2.4 total) but is stunned only by the landing slam.
- **Armor buff:** +100% base Armor for 4 s (Lv 1: 60 → 120 Armor, Physical mitigation vs a Lv 1 attacker from 12% to 21%).
### E — Tremor Wave *(stun proposed)*

Sends a ground wave forward that passes through every enemy in its path.

| Type | Multiplier | Speed | Range | Width (radius) | Pierce | Stun | Knockback | Cooldown |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| Projectile, Physical | ×1.2 | 9 m/s | 8 m | 0.45 m | all (99) | 0.75 s | 2 | 10 s |

Windup 0.15 s. Every enemy hit is damaged and stunned.

---

## 4. Flame-Weaver (Mage)

Ranged burst caster. Lowest HP and Armor, fastest move speed, largest Ember pool. Every damaging skill deals Fire damage; most apply Ignite.

| Stat | Lv 1 | Per level | Lv 20 |
| --- | --- | --- | --- |
| HP | 130 | +18 | 472 |
| ATK | 28 | +5.2 | 126.8 |
| Armor | 20 | +4 | 96 |
| Max Ember | 180 | — | 180 |
| Move speed | 4.5 m/s | — | 4.5 m/s |
| Crit chance | 5% | — | 5% |

### LMB — Ember Bolt

Fast firebolt that ignites the target.

| Type | Multiplier | Speed | Range | Radius | Knockback | Cooldown | Ember |
| --- | --- | --- | --- | --- | --- | --- | --- |
| Projectile, Fire | ×0.9 | 16 m/s | 11 m | 0.15 m | 0.5 | 0.4 s | +5 / hit |

Applies Ignite. Windup 0.05 s, recovery 0.1 s.

### RMB — Fireball

Slow fireball that explodes on impact or at max range.

| Type | Multiplier | Speed | Range | Explosion radius | Explosion damage | Knockback | Poise | Cooldown | Ember cost |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| Projectile + AoE, Fire | ×1.2 | 11 m/s | 10 m | 2.2 m | ×1.8 (×1.2 × 1.5); the enemy hit directly takes both | 6 (explosion) | 15 | 0.8 s | 30 |

Applies Ignite. Windup 0.2 s.

### Q — Rebounding Cinder

Fires 3 cinders in a fan; each bounces off walls.

| Type | Multiplier (each) | Count | Spread | Speed | Range | Bounces | Knockback | Cooldown |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| Projectile, Fire | ×1.1 | 3 | 30° | 13 m/s | 22 m | 3 | 1 | 5 s |

Applies Ignite. Reflection: v′ = v − 2(v·n)n.

### E — Flame Lance

Fast, heavy lance that pierces through a line of enemies.

| Type | Multiplier | Speed | Range | Radius | Pierce | Knockback | Poise | Cooldown |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| Projectile, Fire | ×1.8 | 20 m/s | 14 m | 0.22 m | 3 | 3 | 10 | 7 s |

Windup 0.2 s. Does not apply Ignite.

---

## 5. Hellblade (Hybrid: Warden + Weaver)

Melee bruiser unlocked by Level 15 Soul-Binding. Mid HP and Armor, Fire damage on every skill, and the only class with an **R** ultimate.

| Stat | Lv 1 | Per level | Lv 20 |
| --- | --- | --- | --- |
| HP | 190 | +29 | 741 |
| ATK | 24 | +4.2 | 103.8 |
| Armor | 45 | +9 | 216 |
| Max Ember | 140 | — | 140 |
| Move speed | 4.5 m/s | — | 4.5 m/s |
| Crit chance | 5% | — | 5% |

### LMB — Molten Cleave

Wide fiery swing. Every enemy hit erupts in a small shockwave.

| Type | Multiplier | Radius | Cone | Knockback | Poise | Cooldown | Ember |
| --- | --- | --- | --- | --- | --- | --- | --- |
| Melee cone, Fire | ×1.0 | 1.7 m | 120° | 2 | 5 | 0.5 s | +5 / hit |

- **Shockwave:** ×0.35 Fire damage in 1.2 m around each enemy hit. No knockback, Poise, Ember or chaining.
- Hit-stop 0.03 s.

### RMB — Infernal Slam

Slams the blade into the ground in front of the Hellblade.

| Type | Multiplier | Radius | Offset | Knockback | Poise | Cooldown | Ember cost |
| --- | --- | --- | --- | --- | --- | --- | --- |
| Circle AoE, Fire | ×2.4 | 2.4 m | 1.2 m ahead | 8 | 22 | 1 s | 35 |

Applies Ignite. Windup 0.25 s; cannot move while casting.

### Q — Searing Rush *(shield proposed)*

Dashes forward, burning every enemy along the path, and gains a shield.

| Type | Multiplier | Hit radius | Dash | Knockback | Poise | Cooldown |
| --- | --- | --- | --- | --- | --- | --- |
| Dash strike, Fire | ×1.5 | 0.9 m (along path) | 5 m in 0.25 s | 4 | 10 | 7 s |

- Applies Ignite.
- **Shield:** 10% Max HP for 4 s (Lv 1: 19; Lv 20: 74).
- Windup 0.05 s.

### E — Ember Crescent

Throws a crescent of fire that pierces and bounces once.

| Type | Multiplier | Speed | Range | Radius | Pierce | Bounces | Knockback | Cooldown |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| Projectile, Fire | ×1.6 | 12 m/s | 16 m | 0.4 m | 2 | 1 | 4 | 7 s |

Windup 0.15 s. Visual: spinning fire ring.

### R — Soulfire Cataclysm (Hybrid, Lv 15+)

Huge fire eruption around the Hellblade with an Ash Barrier.

| Type | Multiplier | Radius | Knockback | Poise | Cooldown | Ember cost |
| --- | --- | --- | --- | --- | --- | --- |
| Circle AoE, Fire | ×4.0 | 4 m | 12 | 40 | 18 s | 50 |

- Applies Ignite.
- **Shield:** 15% Max HP for 6 s.
- Windup 0.45 s; cannot move while casting. Hit-stop 0.1 s, heavy screen shake.

---

## 6. Visual effects

All sprites come from *Free Effect and Bullet 16x16* by BDragon1727 (see README credits). Each class uses one colour sheet; shared status effects use the Water, Green and Fire sheets.

| Class | Sheet | Notes |
| --- | --- | --- |
| Ash-Warden | Purple | Shield push on LMB, purple swirl at the Q start and landing points, tall wave on E, stun sparks on hit. |
| Flame-Weaver | Fire | Fire bolts and explosions; Fireball detonation scaled ×4.5. |
| Hellblade | Fire | Tall slash arc on LMB, fire ring on E, large burst on R. |

| Status | Sheet | Effect |
| --- | --- | --- |
| Dodge | Water | Droplet trail behind the character |
| Heal (potion) | Green | Light pillar at the start, sparkles every 0.5 s |
| Shield | Water | Seal on gain, translucent bubble while active |
| Stun | Fire | Yellow halo above the head |
| Burn (Ignite) | Fire | Small flames on the body |
| Armor buff | — | Sprite scaled to 115%, hitbox unchanged |

---

## 7. Design notes

- Class stats and the Ember, Ignite, Ash Barrier, Molten Cleave shockwave, dodge and potion rules follow the GDD.
- The following were added during implementation and are **proposed values pending review** by the AI & Combat owner (`@PhamMinhTriet005`). They should be logged as a GDD Change Log entry (`CHG-003`) in the README:
  - Ash-Warden LMB changed from a slash to **Shield Bash**.
  - Ash-Warden Q **Bulwark Charge**: damage at the start point, damage + 1 s stun at the landing point, +100% Armor for 4 s.
  - Ash-Warden E **Tremor Wave**: 0.75 s stun on every enemy hit.
  - Hellblade Q **Searing Rush**: 10% Max HP shield for 4 s.
- Most skill names and numbers were designed in code; the GDD does not define a full per-skill table.
- Enemy AI should check `IStunnable.IsStunned` so stuns also stop monster behaviour, not just movement.
