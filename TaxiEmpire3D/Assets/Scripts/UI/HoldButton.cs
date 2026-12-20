using UnityEngine;

namespace TaxiEmpire.UI
{
    /// <summary>A pedal: the value rises while held and falls when released, so a tap is gentle.</summary>
    public sealed class HoldButton : TouchInput
    {
        [SerializeField] private float riseSpeed = 4f;
        [SerializeField] private float fallSpeed = 7f;

        private RectTransform rect;

        public float Value { get; private set; }

        private void Awake() => rect = (RectTransform)transform;

        private void Update()
        {
            Value = Mathf.MoveTowards(Value, IsHeld ? 1f : 0f, (IsHeld ? riseSpeed : fallSpeed) * Time.deltaTime);
            rect.localScale = Vector3.one * Mathf.Lerp(1f, 0.92f, Value);
        }

        protected override void OnDisable()
        {
            base.OnDisable();
            Value = 0f;
        }

#if UNITY_EDITOR
        public void Configure(float rise, float fall)
        {
            riseSpeed = rise;
            fallSpeed = fall;
        }
#endif
    }
}
