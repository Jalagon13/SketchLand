using UnityEngine.EventSystems;

namespace SketchLand
{
    public class DesktopShortcut : UnityEngine.UI.Button
    {
        public override void OnPointerClick(PointerEventData eventData)
        {
            // The first press selects the icon. Keyboard submit still opens it directly.
            if (eventData.clickCount == 2)
                base.OnPointerClick(eventData);
        }
    }
}
