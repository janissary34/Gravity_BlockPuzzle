using System;
using UnityEngine;
using UnityEngine.EventSystems;

namespace GravityPuzzle.Presentation.Views
{
    /// <summary>Reports how long a graphic is held down. Leaving it with the finger still down keeps the hold.</summary>
    [DisallowMultipleComponent]
    public sealed class HoldButton : MonoBehaviour, IPointerDownHandler, IPointerUpHandler
    {
        private bool isHeld;

        public event Action Pressed;
        public event Action Released;

        public void OnPointerDown(PointerEventData eventData)
        {
            if (isHeld)
                return;

            isHeld = true;
            Pressed?.Invoke();
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            Release();
        }

        // Neither a hidden button nor a paused game gets the finger's release.
        private void OnDisable()
        {
            Release();
        }

        private void OnApplicationPause(bool paused)
        {
            if (paused)
                Release();
        }

        private void Release()
        {
            if (!isHeld)
                return;

            isHeld = false;
            Released?.Invoke();
        }
    }
}
