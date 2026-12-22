using System.Collections.Generic;
using UnityEngine;

namespace SketchLand
{
    [CreateAssetMenu(fileName = "New ItemSO", menuName = "OceanGame/Item/ItemSO")]
    public class ItemSO : ScriptableObject
    {
        [field: Header("Base Item")]
        [field: SerializeField] public string ItemName { get; private set; }
        [field: SerializeField, TextArea] public string Description { get; private set; }
        [field: SerializeField] public Sprite DisplayIcon { get; private set; }
        [field: SerializeField] public bool IsStackable { get; private set; } = true;

        [field: Header("Salvage")]
        [field: Tooltip("Materials returned per unit. Leave empty to prevent salvaging this item.")]
        [field: SerializeField] public List<Ingredient> SalvageOutputs { get; private set; } = new();

        public bool IsSalvageable => SalvageOutputs != null &&
            SalvageOutputs.Exists(output => output.Item != null && output.Amount > 0);

        [field: Header("Held Item Pose")]
        [field: Tooltip("HeldItemSprite local position relative to ItemGrip, copied directly from its Transform.")]
        [field: SerializeField] public Vector3 HeldPosition { get; private set; } = Vector3.zero;
        [field: Tooltip("HeldItemSprite local Z rotation in degrees, copied directly from its Transform.")]
        [field: SerializeField] public float HeldRotation { get; private set; } = 0f;
        [field: Tooltip("HeldItemSprite local scale, copied directly from its Transform.")]
        [field: SerializeField] public Vector3 HeldScale { get; private set; } = Vector3.one;
        
        public ushort GetId()
        {
            return GameDataRegistry.Instance.GetItemIdFromItemSO(this);
        }

        public virtual string GetDescription()
        {
            return Description;
        }

        // Continuous-use items can begin when selected during an existing held press.
        public virtual bool CanStartWhilePrimaryHeld => false;

        public virtual void OnPrimaryActionStarted(Player player) { }
        public virtual void OnPrimaryActionHeld(Player player) { }
        public virtual void OnPrimaryActionRelease(Player player) { }
        public virtual void OnPrimaryActionCancelled(Player player) => OnPrimaryActionRelease(player);

        public virtual bool HasHeldSecondaryAction => false;
        public virtual void OnSecondaryActionStarted(Player player) { }
        public virtual void OnSecondaryActionHeld(Player player) { }
        public virtual void OnSecondaryActionRelease(Player player) { }
        public virtual void OnSecondaryActionCancelled(Player player) => OnSecondaryActionRelease(player);
    }
}
