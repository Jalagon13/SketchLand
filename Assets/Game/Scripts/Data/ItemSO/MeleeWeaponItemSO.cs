using UnityEngine;

namespace SketchLand
{
    [CreateAssetMenu(fileName = "New MeleeWeaponItemSO", menuName = "OceanGame/Item/MeleeWeaponItemSO")]
    public class MeleeWeaponItemSO : SwingItemSO
    {
        public override bool CanStartWhilePrimaryHeld => true;

        public override void OnPrimaryActionHeld(Player player) => StartSwing(player);

        public override string GetDescription() => DescribeStats(
            $"Damage: {MeleeDamage}<br>Knockback: {KnockbackForce:P0}"
            + $"<br>Swing cooldown: {SwingCooldown:0.##} s");
    }
}
