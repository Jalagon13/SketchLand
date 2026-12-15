using UnityEngine;
using UnityEngine.UI;

namespace SketchLand
{
    public sealed class MinimapUI : MonoBehaviour
    {
        [SerializeField] private MapManager _source;
        [SerializeField] private RawImage _image;
        [SerializeField] private RectTransform _marker;
        [SerializeField, Min(1)] private float _tilesAcross = 96;

        private void LateUpdate()
        {
            var texture = _source.Texture;
            var player = Player.Instance?.Character;
            bool visible = texture != null && player != null;
            _image.enabled = visible;
            _marker.gameObject.SetActive(visible);
            if (!visible) return;

            _image.texture = texture;
            Vector2 size = _image.rectTransform.rect.size;
            if (size.x <= 0 || size.y <= 0) return;
            Vector2 world = new(texture.width, texture.height);
            float scale = Mathf.Min(_tilesAcross / size.x, world.x / size.x, world.y / size.y);
            Vector2 span = size * scale;
            Vector2 position = player.transform.position;
            Vector2 origin = Vector2.Max(Vector2.zero, Vector2.Min(position - span * 0.5f, world - span));
            _image.uvRect = new Rect(origin / world, span / world);
            _marker.anchoredPosition = (position - origin) / scale;
        }
    }
}
