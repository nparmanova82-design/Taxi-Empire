using System.Collections;
using System.Linq;
using NUnit.Framework;
using TaxiEmpire.Core;
using TaxiEmpire.Traffic;
using TaxiEmpire.Vehicles;
using TaxiEmpire.World;
using UnityEngine;
using UnityEngine.TestTools;

namespace TaxiEmpire.Tests
{
    /// <summary>Weight, tyres and crashes: every model drives by its own numbers.</summary>
    public sealed class PhysicsTests
    {
        private VehicleController Car => TestCity.Car;
        private float Tilt => Vector3.Angle(Car.transform.up, Vector3.up);

        [UnitySetUp]
        public IEnumerator LoadCity()
        {
            yield return TestCity.Load();
            TestCity.Player.enabled = false;
            Time.timeScale = 3f;
        }

        [UnityTearDown]
        public IEnumerator Restore()
        {
            Time.timeScale = 1f;
            yield return null;
        }

        private IEnumerator Drive(float seconds, float gas = 0f, float brake = 0f, float steer = 0f, bool hand = false)
        {
            Car.SetInput(new VehicleInput { Throttle = gas, Brake = brake, Steer = steer, Handbrake = hand });
            yield return new WaitForSeconds(seconds);
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator Every_model_stands_level_pulls_away_and_stays_on_its_wheels()
        {
            TestCity.ClearStreets();
            yield return new WaitForSeconds(1f);
            Vector3 start = Car.transform.position;
            float yaw = Car.transform.eulerAngles.y;
            foreach (VehicleDefinition model in Garage.Instance.Catalogue)
            {
                Car.GetComponent<CarBody>().Wear(model);
                TestCity.Teleport(new Vector3(start.x, 0f, start.z), yaw);
                yield return Drive(1.2f);
                Assert.That(Car.transform.position.y, Is.EqualTo(0f).Within(0.06f), $"{model.id} does not stand at its height");
                Assert.Less(Tilt, 1.5f, $"{model.id} stands crooked");
                Assert.AreEqual(model.massKg, Car.Body.mass);
                yield return Drive(4f, gas: 1f);
                float speed = Car.SpeedKmh, worst = 0f;
                Assert.Greater(speed, 25f, $"{model.id} does not pull away");
                for (int k = 0; k < 4; k++)
                {
                    yield return Drive(0.4f, gas: 0.4f, steer: k % 2 == 0 ? 1f : -1f);
                    worst = Mathf.Max(worst, Tilt);
                }
                Debug.Log($"[Test] {model.id}: {speed:F0} km/h after 4 s, leans up to {worst:F1} deg in a slalom");
                Assert.Less(worst, 20f, $"{model.id} rolls over");
            }
        }

        [UnityTest]
        public IEnumerator The_handbrake_makes_the_car_slide_and_leaves_marks()
        {
            TestCity.ClearStreets();
            var tyres = Car.GetComponent<TyreEffects>();
            yield return Drive(2f, gas: 0.6f);
            int calm = tyres.Laid;
            yield return Drive(2.5f, gas: 1f);
            Car.SetInput(new VehicleInput { Steer = 1f, Handbrake = true });
            float worst = 0f, end = Time.time + 1.5f;
            while (Time.time < end)
            {
                worst = Mathf.Max(worst, Mathf.Max(Car.Skid[2], Car.Skid[3]));
                yield return new WaitForFixedUpdate();
            }
            Debug.Log($"[Test] rear skid {worst:F2}, marks {calm} -> {tyres.Laid}, tilt {Tilt:F1}");
            Assert.Greater(worst, 0.5f, "the rear wheels do not slide");
            Assert.Greater(tyres.Laid, calm + 10, "no marks on the road");
            Assert.Less(Tilt, 20f);
        }

        [UnityTest]
        public IEnumerator Abs_keeps_the_wheels_turning_on_snow()
        {
            TestCity.ClearStreets();
            WeatherSystem.Instance.Set(WeatherKind.Snow, true);
            yield return Drive(6f, gas: 0.7f);
            float speed = Car.ForwardSpeed, end = Time.time + 15f, turning = 0f, steps = 0f;
            bool abs = false;
            Car.SetInput(new VehicleInput { Brake = 1f });
            while (Car.ForwardSpeed > 3f && Time.time < end)
            {
                abs |= Car.AbsActive;
                steps++;
                if (Car.Wheels.Take(2).All(w => Mathf.Abs(w.collider.rpm) > 15f)) turning++;
                yield return new WaitForFixedUpdate();
            }
            Debug.Log($"[Test] snow stop from {speed * 3.6f:F0} km/h, abs {abs}, front wheels turning {turning / steps:P0}");
            Assert.Less(Car.ForwardSpeed, 3.1f, "the car does not stop on snow");
            Assert.Greater(turning / steps, 0.7f, "the front wheels lock");
        }

        [UnityTest]
        public IEnumerator A_crash_shares_the_blow_and_dents_the_body_until_it_is_repaired()
        {
            yield return new WaitForSeconds(2f);
            NpcCar target = Object.FindObjectsByType<NpcCar>(FindObjectsSortMode.None).Where(n => n.isActiveAndEnabled && !n.Crashed && n.Speed > 2f)
                .OrderBy(n => Vector3.Distance(n.transform.position, Car.transform.position)).First();
            Transform t = target.transform;
            float yaw = t.eulerAngles.y;
            Vector3 behind = t.position - t.forward * 9f;
            TestCity.Teleport(new Vector3(behind.x, 0f, behind.z), yaw);
            yield return new WaitForFixedUpdate();
            Vector3 ahead = Car.transform.forward;
            float pace = 14f + target.Speed;
            Car.Body.linearVelocity = ahead * pace;
            Car.SetInput(new VehicleInput { Throttle = 0.5f });
            var shell = Car.GetComponent<CarBody>().Skin.body.GetComponent<MeshFilter>();
            Mesh factory = shell.sharedMesh;
            float end = Time.time + 4f, before = 0f;
            while (!target.Crashed && Time.time < end)
            {
                before = target.Speed;
                yield return new WaitForFixedUpdate();
            }
            Assert.IsTrue(target.Crashed, "the cars never met");
            yield return new WaitForFixedUpdate();
            float hit = Vector3.Dot(target.Velocity, ahead), kept = Vector3.Dot(Car.Body.linearVelocity, ahead);
            Debug.Log($"[Test] {pace:F1} m/s into a car at {before:F1}: it leaves at {hit:F1}, the taxi goes on at {kept:F1}, dent {Car.GetComponent<CarDents>().Depth * 100f:F1} cm");
            Assert.Greater(hit, before + 1.5f, "the other car was not pushed");
            Assert.Greater(kept, 1f, "the taxi stopped as if at a wall");
            Assert.Less(kept, pace - 2f, "the taxi did not feel the blow");
            Assert.Greater(Car.GetComponent<CarDents>().Depth, 0.02f, "not a scratch");
            Assert.AreNotSame(factory, shell.sharedMesh);
            var state = Car.GetComponent<VehicleState>();
            Assert.Less(state.Condition, 1f);
            Car.SetInput(new VehicleInput { Brake = 1f });
            state.Condition = 1f;
            yield return null;
            yield return null;
            Assert.AreSame(factory, shell.sharedMesh, "a repair does not straighten the body");
        }
    }
}
