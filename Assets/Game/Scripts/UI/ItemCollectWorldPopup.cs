using System;
using DG.Tweening;
using TMPro;
using UnityEngine;

namespace SketchLand
{
    [RequireComponent(typeof(BoxCollider2D))]
    public class ItemCollectWorldPopup : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private TextMeshProUGUI _itemText;
        [SerializeField] private Transform _plateToMove;

        [Header("Animation")]
        [SerializeField, Min(0f)] private float _levitateHeight = 2f;
        [SerializeField, Min(0.01f)] private float _levitateDuration = 2f;
        [SerializeField, Min(0f)] private float _pauseDuration = 1f;
        [SerializeField, Min(0.01f)] private float _shrinkDuration = 0.25f;
        [SerializeField, Min(0.01f)] private float _verticalSpacing = 0.5f;
        [SerializeField, Min(1)] private int _maxPlacementChecks = 100;

        private Collider2D _plateCollider;
        private Sequence _sequence;
        private Vector3 _initialPlateLocalPosition;
        private Vector3 _initialPlateLocalScale;
        private bool _isXP;
        private Vector2 _labelSize;

        public int DisplayAmount { get; private set; }
        public event Action<ItemCollectWorldPopup> AnimationCompleted;

        private void Awake()
        {
            _plateCollider = GetComponent<Collider2D>();

            if (_plateToMove == null && transform.childCount > 0)
            {
                _plateToMove = transform.GetChild(0);
            }

            _initialPlateLocalPosition = _plateToMove.localPosition;
            _initialPlateLocalScale = _plateToMove.localScale;
            // Measure before the animation scales the label down to zero.
            var rect = _itemText.rectTransform;
            _labelSize = Vector2.Scale(rect.rect.size, rect.lossyScale);
        }

        private void OnDestroy()
        {
            _sequence?.Kill();
            AnimationCompleted = null;
        }

        public void Show(Vector3 position, string label, int amount, Color color, float fontSize, bool isXP)
        {
            // Reuse the live popup so a burst of pickups only has one label and one timer.
            _sequence?.Kill();
            _isXP = isXP;
            DisplayAmount += amount;
            _itemText.text = $"+{DisplayAmount} {label}";
            _itemText.color = color;
            _itemText.fontSize = fontSize;

            transform.position = position;
            float verticalOffset = isXP ? _levitateHeight : FindVerticalOffset();
            Vector3 targetLocalPosition = _initialPlateLocalPosition;

            transform.position += Vector3.up * verticalOffset;
            // XP rises within its row instead of passing through the item labels.
            float rise = isXP ? Mathf.Min(verticalOffset, _verticalSpacing) : verticalOffset;
            _plateToMove.localPosition = _initialPlateLocalPosition - Vector3.up * rise;
            _plateToMove.localScale = Vector3.zero;
            if (!isXP) Physics2D.SyncTransforms();

            _sequence = DOTween.Sequence()
                .SetLink(gameObject, LinkBehaviour.KillOnDestroy)
                .Append(_plateToMove.DOScale(_initialPlateLocalScale, _levitateDuration))
                .Join(_plateToMove.DOLocalMove(targetLocalPosition, _levitateDuration))
                .AppendInterval(_pauseDuration)
                .Append(_plateToMove.DOScale(Vector3.zero, _shrinkDuration).SetEase(Ease.InFlash))
                .OnComplete(() =>
                {
                    AnimationCompleted?.Invoke(this);
                    Destroy(gameObject);
                });
        }

        public void MoveAbove(ItemCollectWorldPopup item)
        {
            Vector3 position = transform.position;
            Vector3 other = item.transform.position;
            Vector2 separation = (_labelSize + item._labelSize) * 0.5f;
            if (Mathf.Abs(position.x - other.x) >= separation.x) return;

            position.y = Mathf.Max(position.y, other.y + separation.y + _verticalSpacing);
            transform.position = position;
        }

        private float FindVerticalOffset()
        {
            Vector3 spawnPosition = transform.position;
            Vector2 candidatePosition = spawnPosition + Vector3.up * _levitateHeight;
            Vector2 colliderSize = _plateCollider.bounds.size;

            for (int i = 0; i < _maxPlacementChecks; i++)
            {
                if (IsPlatePositionFree(candidatePosition, colliderSize))
                {
                    return candidatePosition.y - spawnPosition.y;
                }

                candidatePosition.y += _verticalSpacing;
            }

            Debug.LogWarning($"Could not find a free item popup position after {_maxPlacementChecks} checks. " + "The popup will use the last checked position.", this);

            return candidatePosition.y - spawnPosition.y;
        }

        private bool IsPlatePositionFree(Vector2 position, Vector2 size)
        {
            Collider2D[] overlappingColliders = Physics2D.OverlapBoxAll(position, size, 0f);

            foreach (Collider2D overlappingCollider in overlappingColliders)
            {
                ItemCollectWorldPopup otherPopup = overlappingCollider.GetComponentInParent<ItemCollectWorldPopup>();

                if (otherPopup != null && otherPopup != this && !otherPopup._isXP)
                {
                    return false;
                }
            }

            return true;
        }
    }
}
