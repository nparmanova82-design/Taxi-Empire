using TaxiEmpire.Core;
using UnityEngine;
using UnityEngine.EventSystems;

namespace TaxiEmpire.UI
{
    /// <summary>On-screen steering wheel turned by dragging a finger around its centre.</summary>
    public sealed class SteeringWheelControl : TouchInput, IDragHandler
    {
        [SerializeField] private float maxAngle = 150f;
        [SerializeField] private float returnSpeed = 420f;

        private RectTransform rect;
        private float lastPointerAngle;
        private float angle;

        /// <summary>-1 full left .. 1 full right.</summary>
        public float Value => Mathf.Clamp(angle / maxAngle * GameSettings.SteeringSensitivity, -1f, 1f);

        private void Awake() => rect = (RectTransform)transform;

        public override void OnPointerDown(PointerEventData e)
        {
            bool wasHeld = IsHeld;
            base.OnPointerDown(e);
            if (!wasHeld) lastPointerAngle = PointerAngle(e);
        }

        public void OnDrag(PointerEventData e)
        {
            if (!IsHeld || e.pointerId != PointerId) return;
            float now = PointerAngle(e);
            angle = Mathf.Clamp(angle - Mathf.DeltaAngle(lastPointerAngle, now), -maxAngle, maxAngle);
            lastPointerAngle = now;
        }

        private void Update()
        {
            if (!IsHeld) angle = Mathf.MoveTowards(angle, 0f, returnSpeed * Time.deltaTime);
            rect.localRotation = Quaternion.Euler(0f, 0f, -angle);
        }

        protected override void OnDisable()
        {
            base.OnDisable();
            angle = 0f;
        }

        private float PointerAngle(PointerEventData e)
        {
            Vector2 center = RectTransformUtility.WorldToScreenPoint(e.pressEventCamera, rect.position);
            Vector2 d = e.position - center;
            return Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg;
        }
    }
}
