using TaxiEmpire.Audio;
using TaxiEmpire.World;
using UnityEngine;

namespace TaxiEmpire.Vehicles
{
    /// <summary>What a sliding tyre leaves behind: dark marks on the road, smoke and a squeal.</summary>
    [RequireComponent(typeof(VehicleController))]
    public sealed class TyreEffects : MonoBehaviour
    {
        private const int Pieces = 500;
        private const float Step = 0.14f, Lift = 0.018f, Threshold = 0.12f;

        [SerializeField] private Material markMaterial, smokeMaterial;

        private struct Trail
        {
            public bool Running;
            public Vector3 At, Left, Right;
            public float Dark;
        }

        private VehicleController vehicle;
        private readonly Trail[] trails = new Trail[4];
        private readonly Vector3[] points = new Vector3[Pieces * 4];
        private readonly Color32[] colours = new Color32[Pieces * 4];
        private GameObject road;
        private Mesh marks;
        private int next;
        private bool dirty;
        private ParticleSystem smoke;
        private AudioSource squeal, scrub;
        private float smokeDebt;

        /// <summary>Pieces of tyre mark laid so far.</summary>
        public int Laid { get; private set; }

        private void Awake()
        {
            vehicle = GetComponent<VehicleController>();
            BuildMarks();
            BuildSmoke();
            scrub = Voice(Synth.TyreScrub());
            squeal = Voice(Synth.TyreSqueal());
        }

        private AudioSource Voice(AudioClip clip)
        {
            var source = gameObject.AddComponent<AudioSource>();
            source.clip = clip;
            source.loop = true;
            source.playOnAwake = false;
            source.spatialBlend = 0.6f;
            source.minDistance = 6f;
            source.maxDistance = 70f;
            source.volume = 0f;
            return source;
        }

        private static void Sound(AudioSource source, float volume, float pitch)
        {
            source.volume = Mathf.MoveTowards(source.volume, volume, Time.fixedDeltaTime * (volume > source.volume ? 2.6f : 1.8f));
            source.pitch = Mathf.Lerp(source.pitch, pitch, Time.fixedDeltaTime * 4f);
            if (source.volume > 0.005f == source.isPlaying) return;
            if (source.isPlaying) source.Stop();
            else
            {
                source.time = Random.value * source.clip.length;   // every slide sounds a little different
                source.Play();
            }
        }

        private void OnDestroy()
        {
            if (road != null) Destroy(road);
            if (marks != null) Destroy(marks);
        }

        private void FixedUpdate()
        {
            float worst = 0f;
            float dry = Mathf.InverseLerp(0.80f, 1f, vehicle.SurfaceGrip);
            VehicleController.Wheel[] wheels = vehicle.Wheels;
            for (int k = 0; k < wheels.Length && k < trails.Length; k++)
            {
                float skid = vehicle.Skid[k];
                worst = Mathf.Max(worst, skid);
                if (skid < Threshold)
                {
                    trails[k].Running = false;
                    continue;
                }
                WheelHit hit = vehicle.Contacts[k];
                Mark(ref trails[k], hit, skid * Mathf.Lerp(0.25f, 0.62f, dry), wheels[k].collider.radius * 0.33f);
                smokeDebt += (skid - 0.25f) * dry * Time.fixedDeltaTime * 26f;
                if (smokeDebt >= 1f)
                {
                    smokeDebt = 0f;
                    Puff(hit.point, skid);
                }
            }
            smokeDebt = Mathf.Max(0f, smokeDebt);

            // first the rubber only scrubs over the road; it starts to sing when it really slides, and less so in the wet
            float speed = Mathf.Clamp01(vehicle.SpeedKmh / 90f), breath = 0.8f + 0.2f * Mathf.PerlinNoise(Time.time * 2.3f, 0.5f);
            Sound(scrub, Mathf.InverseLerp(0.10f, 0.7f, worst) * Mathf.Lerp(0.30f, 0.42f, dry), Mathf.Lerp(0.75f, 1.15f, speed));
            Sound(squeal, Mathf.InverseLerp(0.35f, 1f, worst) * Mathf.Lerp(0.02f, 0.24f, dry) * breath,
                Mathf.Lerp(0.82f, 1.02f, speed) + 0.05f * (Mathf.PerlinNoise(0.5f, Time.time * 1.7f) - 0.5f));
        }

        private void LateUpdate()
        {
            if (!dirty) return;
            dirty = false;
            marks.vertices = points;
            marks.colors32 = colours;
        }

        private void Mark(ref Trail trail, in WheelHit hit, float dark, float halfWidth)
        {
            Vector3 at = hit.point + hit.normal * Lift;
            Vector3 way = trail.Running ? at - trail.At : Vector3.zero;
            if (trail.Running && way.sqrMagnitude < Step * Step) return;
            Vector3 along = way.sqrMagnitude > 0.0001f ? way.normalized : transform.forward;
            Vector3 side = Vector3.Cross(hit.normal, along).normalized * halfWidth;
            Vector3 left = at - side, right = at + side;
            if (trail.Running && way.sqrMagnitude < 4f)
            {
                int v = next * 4;
                (points[v], points[v + 1], points[v + 2], points[v + 3]) = (trail.Left, trail.Right, left, right);
                colours[v] = colours[v + 1] = Shade(trail.Dark);
                colours[v + 2] = colours[v + 3] = Shade(dark);
                next = (next + 1) % Pieces;
                Laid++;
                dirty = true;
            }
            else dark = 0f;   // a mark starts softly
            (trail.Running, trail.At, trail.Left, trail.Right, trail.Dark) = (true, at, left, right, dark);
        }

        private static Color32 Shade(float dark) => new(10, 10, 11, (byte)(Mathf.Clamp01(dark) * 255f));

        private void Puff(Vector3 at, float skid)
        {
            var p = new ParticleSystem.EmitParams
            {
                position = at + Vector3.up * 0.12f,
                velocity = vehicle.Body.linearVelocity * 0.18f + new Vector3(Random.Range(-0.5f, 0.5f), Random.Range(0.5f, 1.1f), Random.Range(-0.5f, 0.5f)),
                startSize = Random.Range(1.0f, 1.7f),
                startLifetime = Random.Range(0.8f, 1.5f),
                startColor = new Color(0.82f, 0.82f, 0.84f, 0.30f * skid * Daylight),
            };
            smoke.Emit(p, 1);
        }

        /// <summary>The smoke is unlit, so by night it must not shine.</summary>
        private static float Daylight => TimeOfDay.Instance == null ? 1f : Mathf.Lerp(1f, 0.25f, TimeOfDay.Instance.Night);

        private void BuildMarks()
        {
            marks = new Mesh { name = "SkidMarks", bounds = new Bounds(Vector3.zero, Vector3.one * 10000f) };
            marks.MarkDynamic();
            var triangles = new int[Pieces * 6];
            for (int k = 0; k < Pieces; k++)
            {
                int v = k * 4, t = k * 6;
                (triangles[t], triangles[t + 1], triangles[t + 2]) = (v, v + 2, v + 1);
                (triangles[t + 3], triangles[t + 4], triangles[t + 5]) = (v + 1, v + 2, v + 3);
            }
            marks.vertices = points;
            marks.colors32 = colours;
            marks.SetTriangles(triangles, 0, false);
            marks.bounds = new Bounds(Vector3.zero, Vector3.one * 10000f);
            road = new GameObject("SkidMarks");
            road.AddComponent<MeshFilter>().sharedMesh = marks;
            var r = road.AddComponent<MeshRenderer>();
            r.sharedMaterial = markMaterial;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
        }

        private void BuildSmoke()
        {
            var go = new GameObject("TyreSmoke");
            go.transform.SetParent(transform, false);
            smoke = go.AddComponent<ParticleSystem>();
            smoke.Stop();
            ParticleSystem.MainModule main = smoke.main;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 70;
            main.playOnAwake = false;
            ParticleSystem.EmissionModule emission = smoke.emission;
            emission.enabled = false;
            ParticleSystem.ShapeModule shape = smoke.shape;
            shape.enabled = false;
            ParticleSystem.SizeOverLifetimeModule size = smoke.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.35f, 1f, 1.6f));
            ParticleSystem.ColorOverLifetimeModule colour = smoke.colorOverLifetime;
            colour.enabled = true;
            var fade = new Gradient();
            fade.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.15f), new GradientAlphaKey(0f, 1f) });
            colour.color = fade;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = smokeMaterial;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
        }

#if UNITY_EDITOR
        public void Configure(Material mark, Material puff) => (markMaterial, smokeMaterial) = (mark, puff);
#endif
    }
}
