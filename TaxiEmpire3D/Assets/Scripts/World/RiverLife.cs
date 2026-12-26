using System;
using TaxiEmpire.People;
using UnityEngine;

namespace TaxiEmpire.World
{
    /// <summary>Small ships, motorboats and jet skis going up and down the river. Each kind has its own lane, so nobody ever meets.</summary>
    public sealed class RiverLife : MonoBehaviour
    {
        [Serializable]
        public sealed class Lane
        {
            [Tooltip("A closed line, points the same distance apart")]
            public Vector3[] points = Array.Empty<Vector3>();
            public float step = 3f;

            public Vector3 At(float metres, out Vector3 forward)
            {
                float u = Mathf.Repeat(metres / step, points.Length);
                int k = (int)u, n = points.Length;
                forward = (points[(k + 2) % n] - points[(k + n - 1) % n]).normalized;
                return Vector3.Lerp(points[k % n], points[(k + 1) % n], u - k);
            }
        }

        [Serializable]
        public sealed class Craft
        {
            public Transform body;
            public int lane;
            public float start, speed, bob = 0.05f, lean = 0.5f;
            [Tooltip("Sits astride and holds the handlebar: jet skis")]
            public PersonAnimator rider;
            [NonSerialized] public float roll;
        }

        // the handlebar and the footwells of the jet ski, see city_extras.py
        private static readonly Vector3 Bar = new(0.36f, 1.0f, 0.42f), Ankle = new(0.36f, 0.45f, 0.16f);

        public Lane[] lanes = Array.Empty<Lane>();
        public Craft[] crafts = Array.Empty<Craft>();

        private Camera view;

        private void Start()
        {
            view = Camera.main;
            foreach (Craft c in crafts)
            {
                if (c.rider == null) continue;
                c.rider.Pose = PersonPose.Drive;
                (c.rider.HasHands, c.rider.HasFeet, c.rider.KeepsHold) = (true, true, true);
            }
        }

        private void Update()
        {
            float t = Time.time;
            Vector3 eye = view != null ? view.transform.position : Vector3.zero;
            foreach (Craft c in crafts)
            {
                Vector3 p = lanes[c.lane].At(c.start + c.speed * t, out Vector3 forward);
                if ((p - eye).sqrMagnitude > 420f * 420f)
                {
                    if (c.body.gameObject.activeSelf) c.body.gameObject.SetActive(false);
                    continue;
                }
                if (!c.body.gameObject.activeSelf) c.body.gameObject.SetActive(true);
                lanes[c.lane].At(c.start + c.speed * (t + 0.8f), out Vector3 next);
                float turn = Vector3.SignedAngle(forward, next, Vector3.up);
                c.roll = Mathf.Lerp(c.roll, Mathf.Clamp(turn * c.lean, -24f, 24f), 1f - Mathf.Exp(-4f * Time.deltaTime));
                float wave = t * 1.7f + c.start;
                p.y += Mathf.Sin(wave) * c.bob;
                c.body.SetPositionAndRotation(p, Quaternion.LookRotation(forward)
                    * Quaternion.Euler(Mathf.Sin(wave * 0.83f) * c.bob * 22f - Mathf.Min(4f, c.speed * 0.25f), 0f, -c.roll + Mathf.Sin(wave * 1.2f) * c.bob * 18f));
                if (c.rider != null) Hold(c);
            }
        }

        private static void Hold(Craft c)
        {
            Transform b = c.body;
            Vector3 ahead = b.forward, up = b.up, right = b.right;
            Vector3 Wrist(float side) => b.TransformPoint(new Vector3(Bar.x * side, Bar.y, Bar.z)) - ahead * 0.082f + up * 0.026f;
            // the grip runs along the hand's own Z, the fingers point down its Y: see hand_shape in build_people.py
            (c.rider.HandL, c.rider.TurnL) = (Wrist(-1f), Quaternion.LookRotation(right, -ahead));
            (c.rider.HandR, c.rider.TurnR) = (Wrist(1f), Quaternion.LookRotation(-right, -ahead));
            c.rider.FootL = b.TransformPoint(new Vector3(-Ankle.x, Ankle.y, Ankle.z));
            c.rider.FootR = b.TransformPoint(Ankle);
            c.rider.FootTurnL = c.rider.FootTurnR = b.rotation;
        }
    }
}
