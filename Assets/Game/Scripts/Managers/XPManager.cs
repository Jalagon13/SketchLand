using UnityEngine;

namespace SketchLand
{
    public sealed class XPManager : MonoBehaviour
    {
        public static XPManager Instance { get; private set; }
        public int CurrentXP { get; private set; }

        [SerializeField] private XPPickup _pickupPrefab;
        [SerializeField, Min(0f)] private float _pickupSpacing = 0.8f;

        private static readonly int[] PickupValues =
            { 2477, 1237, 617, 307, 149, 73, 37, 17, 7, 3, 1 };

        private void Awake() => Instance = this;

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        public void AddXP(int amount)
        {
            if (amount > 0) CurrentXP += Mathf.Min(amount, int.MaxValue - CurrentXP);
        }

        public void SubtractXP(int amount)
        {
            if (amount > 0) CurrentXP = Mathf.Max(0, CurrentXP - amount);
        }

        internal void LoseHalfOnDeath() => CurrentXP /= 2;

        private static int CountPickups(int amount)
        {
            int count = 0;
            foreach (int value in PickupValues)
            {
                count += amount / value;
                amount %= value;
                if (amount == 0) break;
            }
            return count;
        }

        private static Vector2 PickupOffset(int index, int count, float spacing)
        {
            if (count == 1) return Vector2.zero;

            // Keep neighboring sprites equally spaced around the death position.
            float radius = spacing / (2f * Mathf.Sin(Mathf.PI / count));
            float angle = index * (2f * Mathf.PI / count);
            return new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
        }

        internal void Drop(Vector2 position, int amount)
        {
            if (amount <= 0) return;
            int count = CountPickups(amount);
            int index = 0;
            foreach (int value in PickupValues)
            {
                while (amount >= value)
                {
                    Vector2 offset = PickupOffset(index++, count, _pickupSpacing);
                    var pickup = Instantiate(_pickupPrefab, position + offset, Quaternion.identity);
                    pickup.Spawn(value);
                    amount -= value;
                }
                if (amount == 0) break;
            }
        }

        internal void Collect(int amount, Vector3 position)
        {
            int before = CurrentXP;
            AddXP(amount);
            if (CurrentXP == before) return;

            WorldTextPopupManager.Instance.SpawnXPCollectPopup(position, CurrentXP - before);
            AudioManager.Instance.PlayOneShot(FMODEvents.Instance.XPPickupSFX, default);
        }
    }
}
