using UnityEngine;

namespace SketchLand
{
    [CreateAssetMenu(fileName = "New MeleeWeaponItemSO", menuName = "OceanGame/Item/MeleeWeaponItemSO")]
    public class MeleeWeaponItemSO : SwingItemSO
    {
        public override bool CanStartWhilePrimaryHeld => true;

        public override void OnPrimaryActionHeld(Player player) => StartSwing(player);

        public override float GetSwingDuration(PlayerFood food) => SwingDuration / GetSwingSpeedMultiplier(food);
        public override float GetSwingCooldown(PlayerFood food) => SwingCooldown / GetSwingSpeedMultiplier(food);

        private static float GetSwingSpeedMultiplier(PlayerFood food) =>
            food != null ? Mathf.Max(0.01f, food.ApplyMeleeSpeedBonus(1f)) : 1f;

        public override float GetStrikeReach(PlayerFood food) => food != null
            ? food.ApplyMeleeRangeBonus(StrikeReach) : StrikeReach;

        public override int GetMeleeDamage(PlayerFood food) => food != null
            ? food.ApplyMeleeDamageBonus(MeleeDamage) : MeleeDamage;

        public override string GetDescription() => DescribeStats(
            $"Damage: {MeleeDamage}<br>Knockback: {KnockbackForce:P0}"
            + $"<br>Swing cooldown: {SwingCooldown:0.##} s");
    }
}
