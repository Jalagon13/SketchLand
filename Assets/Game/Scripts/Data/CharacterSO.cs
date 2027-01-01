using System.Collections.Generic;
using FMODUnity;
using Sirenix.OdinInspector;
using UnityEngine;

namespace SketchLand
{
    [CreateAssetMenu(fileName = "New Character SO", menuName = "SketchLand/Character")]
    public class CharacterSO : ScriptableObject
    {

        [Header("Core Stats")]
        [field: SerializeField] public Vector2 BodyColliderSize { get; private set; } = Vector2.one;
        [field: SerializeField] public int BaseMaxHealth { get; private set; }
        [field: SerializeField] public int BaseDefense { get; private set; }
        [field: SerializeField] public int BaseDamage { get; private set; }
        [field: Tooltip("Fraction of the global maximum knockback speed. 0 = none, 1 = full strength before target resistance.")]
        [field: SerializeField, Range(0f, 1f)] public float KnockbackForce { get; private set; }
        [field: Tooltip("Fraction of incoming knockback blocked. 0 = no resistance, 1 = immune.")]
        [field: SerializeField, Range(0f, 1f)] public float BaseKbResist { get; private set; }
        [field: SerializeField] public float BaseSpeed { get; private set; }
        [field: SerializeField] public float BaseIFrameDuration { get; private set; }
        [field: SerializeField] public float BaseTurnSharpness { get; private set; }
        [field: SerializeField] public bool CanBeKnockedBacked { get; private set; } = true;
        [field: SerializeField] public bool CanDie { get; private set; } = true;
        [field: SerializeField, Tooltip("Disable for characters immune to lava contact damage.")]
        public bool TakesLavaDamage { get; private set; } = true;
        [field: SerializeField] public bool CanDamagePlayerOnTouch { get; private set; }
        [field: SerializeField] public ServerCharacter CharacterPrefab { get; private set; }

        [field: Header("Fall Damage")]
        [field: Tooltip("When disabled, this character skips fall tracking and takes no fall damage. Disable for permanently flying NPCs.")]
        [field: SerializeField] public bool CanTakeFallDamage { get; private set; } = true;
        [field: SerializeField, MinValue(0f)] public float FallDamageThreshold { get; private set; } = 5f;
        [field: SerializeField, MinValue(0f)] public float DamagePerExtraTile { get; private set; } = 2f;

        [field: Header("Natural Spawning")]
        [field: Tooltip("Amount this NPC contributes to local and global population limits. Supports fractions, e.g. 0.5 for small creatures or 3 for large monsters.")]
        [field: SerializeField, MinValue(0.01f)] public float SpawnCost { get; private set; } = 1f;
        public bool EnableNaturalSpawning;
        [ShowIf(nameof(EnableNaturalSpawning)), Range(0f, 1f)]
        [Tooltip("Chance to spawn after natural selection. A failed roll skips this spawn attempt.")]
        public float NaturalSpawnChance = 1f;
        [ShowIf(nameof(EnableNaturalSpawning)), ListDrawerSettings(ListElementLabelName = nameof(CharacterSpawnRule.Name))]
        public List<CharacterSpawnRule> SpawnRules = new();

#if UNITY_EDITOR
        // Reindex on the next spawn attempt after live Inspector edits.
        public static int SpawnRevision { get; private set; }
        private void OnValidate() => SpawnRevision++;
#endif

        [Header("AI State Machine")]
        [SerializeReference]
        public CharacterRootState RootState;
        
        [field: Header("Game Feel")]
        [field: SerializeField] public EventReference CharacterDamagedSFX { get; private set; }
        [field: SerializeField] public EventReference CharacterDeathSFX { get; private set; }

        [field: Header("Drops")]
        [field: SerializeField, MinValue(0)] public int MinXP { get; private set; }
        [field: SerializeField, MinValue(0)] public int MaxXP { get; private set; }
        [field: SerializeField] public List<LootDropEntry> LootDrops = new();

        public void DropLoot(Vector2 position)
        {
            int min = Mathf.Max(0, MinXP);
            int max = Mathf.Max(min, MaxXP);
            if (max > 0)
            {
                // Roll an inclusive range without overflowing at int.MaxValue.
                int amount = min == max ? min : Random.Range(min - 1, max) + 1;
                XPManager.Instance.Drop(position, amount);
            }

            if (LootDrops == null) return;

            for (int i = 0; i < LootDrops.Count; i++)
            {
                LootDrops[i].TryDrop(position);
            }
        }
    }
}
