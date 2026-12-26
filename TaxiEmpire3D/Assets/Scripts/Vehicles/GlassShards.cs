using TaxiEmpire.Audio;
using UnityEngine;

namespace TaxiEmpire.Vehicles
{
    /// <summary>Broken car windows: a shower of small bright cubes and the sound of it. One for the whole street.</summary>
    public sealed class GlassShards : MonoBehaviour
    {
        public static GlassShards Instance { get; private set; }

        public Mesh crumb;
        public Material glass;
        [Tooltip("A recording of a breaking window; without one it is synthesised")]
        public AudioClip recording;

        private ParticleSystem crumbs;
        private AudioSource sound;
        private float nextSound;

        private void Awake()
        {
            Instance = this;
            crumbs = gameObject.AddComponent<ParticleSystem>();
            crumbs.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            ParticleSystem.MainModule main = crumbs.main;
            (main.playOnAwake, main.loop, main.maxParticles) = (false, false, 700);
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.gravityModifier = 1f;
            main.startRotation3D = true;
            ParticleSystem.EmissionModule emission = crumbs.emission;
            emission.enabled = false;
            ParticleSystem.ShapeModule shape = crumbs.shape;
            shape.enabled = false;
            ParticleSystem.CollisionModule ground = crumbs.collision;
            (ground.enabled, ground.type, ground.quality) = (true, ParticleSystemCollisionType.World, ParticleSystemCollisionQuality.Low);
            (ground.bounce, ground.dampen, ground.lifetimeLoss) = (0.22f, 0.45f, 0f);
            ground.collidesWith = ~((1 << LayerMask.NameToLayer("Vehicle")) | (1 << LayerMask.NameToLayer("Traffic")) | (1 << LayerMask.NameToLayer("People")) | (1 << LayerMask.NameToLayer("Debris")));
            var r = GetComponent<ParticleSystemRenderer>();
            (r.renderMode, r.mesh, r.sharedMaterial) = (ParticleSystemRenderMode.Mesh, crumb, glass);
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            sound = gameObject.AddComponent<AudioSource>();
            (sound.playOnAwake, sound.spatialBlend, sound.minDistance, sound.maxDistance, sound.rolloffMode) = (false, 0.8f, 6f, 90f, AudioRolloffMode.Linear);
            if (recording == null) recording = Synth.BrokenGlass();
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        /// <summary>A pane bursts; the box, the way it faces and the push are in the car's space.</summary>
        public void Burst(Transform car, Bounds pane, Vector3 normal, Vector3 push, float area)
        {
            var body = car.GetComponent<Rigidbody>();
            Vector3 along = body != null && !body.isKinematic ? body.linearVelocity : Vector3.zero;
            int count = Mathf.Clamp(Mathf.RoundToInt(area * 130f), 18, 90);
            var one = new ParticleSystem.EmitParams();
            for (int k = 0; k < count; k++)
            {
                Vector3 at = pane.min + Vector3.Scale(pane.size, new Vector3(Random.value, Random.value, Random.value));
                one.position = car.TransformPoint(at);
                one.velocity = along * Random.Range(0.6f, 1f) + car.TransformDirection(push * Random.Range(0.2f, 1f) + normal * Random.Range(0.2f, 1.8f)) + Random.insideUnitSphere * 0.9f;
                one.startSize = Random.Range(0.010f, 0.028f);
                one.startLifetime = Random.Range(5f, 11f);
                one.rotation3D = Random.insideUnitSphere * 180f;
                one.angularVelocity3D = Random.insideUnitSphere * 500f;
                crumbs.Emit(one, 1);
            }
            if (Time.time < nextSound) return;
            nextSound = Time.time + 0.12f;
            transform.position = car.TransformPoint(pane.center);   // particles live in the world and stay where they are
            sound.pitch = Random.Range(0.92f, 1.1f);
            sound.PlayOneShot(recording, 0.75f);
        }
    }
}
