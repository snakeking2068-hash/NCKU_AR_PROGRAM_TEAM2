using System;
using UnityEngine;
using UnityEngine.EventSystems;

namespace Team2.Birding
{
    /// <summary>Pointer events for the prefab's transparent bird selection surface.</summary>
    [DisallowMultipleComponent]
    public sealed class WatchPointerCapture : MonoBehaviour, IPointerDownHandler
    {
        private Action<Vector2> onPressed;

        public void SetHandler(Action<Vector2> handler) => onPressed = handler;

        public void OnPointerDown(PointerEventData eventData)
        {
            if (eventData.button == PointerEventData.InputButton.Left)
                onPressed?.Invoke(eventData.position);
        }

        private void OnDestroy() => onPressed = null;
    }
}
