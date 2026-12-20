using UnityEngine;
using UnityEngine.EventSystems;

namespace TaxiEmpire.UI
{
    /// <summary>Shared press bookkeeping: each control follows only the finger that pressed it.</summary>
    public abstract class TouchInput : MonoBehaviour, IPointerDownHandler, IPointerUpHandler
    {
        protected int PointerId { get; private set; }
        public bool IsHeld { get; private set; }

        public virtual void OnPointerDown(PointerEventData e)
        {
            if (IsHeld) return;
            IsHeld = true;
            PointerId = e.pointerId;
        }

        public virtual void OnPointerUp(PointerEventData e)
        {
            if (IsHeld && e.pointerId == PointerId) IsHeld = false;
        }

        protected virtual void OnDisable() => IsHeld = false;
    }
}
