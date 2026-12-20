using System.Collections;
using System.Linq;
using NUnit.Framework;
using TaxiEmpire.Core;
using TaxiEmpire.Player;
using TaxiEmpire.UI;
using TaxiEmpire.Vehicles;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;

namespace TaxiEmpire.Tests
{
    /// <summary>Drives the real City_Capital scene and checks how the car behaves.</summary>
    public sealed class DrivingTests
    {
        private PlayerController player;
        private VehicleController car;

        [UnitySetUp]
        public IEnumerator LoadCity()
        {
            yield return TestCity.Load();
            player = TestCity.Player;
            car = TestCity.Car;
            TestCity.ClearStreets();
            Time.timeScale = 3f;
            yield return new WaitForSeconds(1.5f);
        }

        [UnityTearDown]
        public IEnumerator Restore()
        {
            Time.timeScale = 1f;
            yield return null;
        }

        /// <summary>Holds one input for a while; the player component is off so it cannot overwrite it.</summary>
        private IEnumerator Drive(float seconds, float gas = 0f, float brake = 0f, float steer = 0f, bool hand = false)
        {
            player.enabled = false;
            car.SetInput(new VehicleInput { Throttle = gas, Brake = brake, Steer = steer, Handbrake = hand });
            yield return new WaitForSeconds(seconds);
        }

        private float Tilt => Vector3.Angle(car.transform.up, Vector3.up);

        [UnityTest]
        public IEnumerator Car_rests_on_its_wheels()
        {
            Vector3 before = car.transform.position;
            yield return new WaitForSeconds(2f);
            float axle = car.GetComponentsInChildren<Transform>().First(t => t.name == "Wheel_FL").localPosition.y;
            Debug.Log($"[Test] body {car.transform.position.y:F3}, front wheel centre {axle:F3} in the body");
            Assert.IsTrue(car.IsGrounded, "wheels do not touch the road");
            Assert.Less(Tilt, 1.5f, "car is tilted");
            Assert.Less(Vector3.Distance(before, car.transform.position), 0.1f, "parked car creeps");
            Assert.That(car.transform.position.y, Is.EqualTo(0f).Within(0.06f), "body height is off");
        }

        [UnityTest]
        public IEnumerator Gas_accelerates_straight_ahead()
        {
            Vector3 start = car.transform.position;
            yield return Drive(6f, gas: 1f);
            Vector3 moved = car.transform.position - start;
            Debug.Log($"[Test] after 6 s: {car.SpeedKmh:F0} km/h, {moved.z:F0} m, gear {car.Gear}");
            Assert.That(car.SpeedKmh, Is.InRange(45f, 110f));
            Assert.Greater(moved.z, 30f);
            Assert.Less(Mathf.Abs(moved.x), 0.6f, "car pulls to one side");
            Assert.Greater(car.Gear, 1);
        }

        [UnityTest]
        public IEnumerator Brake_stops_the_car()
        {
            yield return Drive(5f, gas: 1f);
            float speed = car.ForwardSpeed;
            Vector3 from = car.transform.position;
            player.enabled = false;
            car.SetInput(new VehicleInput { Brake = 1f });
            float limit = Time.time + 8f;
            while (car.ForwardSpeed > 0.9f && Time.time < limit) yield return new WaitForFixedUpdate();
            float distance = Vector3.Distance(from, car.transform.position);
            float ideal = speed * speed / (2f * car.Definition.brakeDeceleration);
            Debug.Log($"[Test] braking from {speed * 3.6f:F0} km/h took {distance:F1} m (ideal {ideal:F1} m)");
            Assert.Less(car.ForwardSpeed, 1f, "car did not stop");
            Assert.Less(distance, ideal * 1.8f + 2f);
        }

        [UnityTest]
        public IEnumerator Holding_brake_when_stopped_reverses()
        {
            yield return Drive(3f, brake: 1f);
            Assert.Less(car.ForwardSpeed, -1.5f);
            Assert.AreEqual(-1, car.Gear);
        }

        [UnityTest]
        public IEnumerator Steering_right_turns_right_and_keeps_the_car_upright()
        {
            yield return Drive(2.5f, gas: 0.8f);
            float yaw = car.transform.eulerAngles.y;
            yield return Drive(1.2f, gas: 0.3f, steer: 1f);
            float turned = Mathf.DeltaAngle(yaw, car.transform.eulerAngles.y);
            Debug.Log($"[Test] turned {turned:F0} deg, tilt {Tilt:F1}");
            Assert.Greater(turned, 15f);
            Assert.Less(Tilt, 12f);
        }

        [UnityTest]
        public IEnumerator Hard_steering_at_speed_does_not_roll_over()
        {
            yield return Drive(7f, gas: 1f);
            float worst = 0f;
            for (int k = 0; k < 6; k++)
            {
                yield return Drive(0.35f, gas: 0.5f, steer: k % 2 == 0 ? 1f : -1f);
                worst = Mathf.Max(worst, Tilt);
            }
            Debug.Log($"[Test] worst tilt in slalom {worst:F1}");
            Assert.Less(worst, 20f);
        }

        [UnityTest]
        public IEnumerator Gas_button_on_screen_moves_the_car()
        {
            var gas = GameObject.Find("Gas").GetComponent<HoldButton>();
            var touch = new PointerEventData(EventSystem.current) { pointerId = 1 };
            ExecuteEvents.Execute(gas.gameObject, touch, ExecuteEvents.pointerDownHandler);
            yield return new WaitForSeconds(3f);
            Assert.Greater(car.SpeedKmh, 15f);
            ExecuteEvents.Execute(gas.gameObject, touch, ExecuteEvents.pointerUpHandler);
            yield return new WaitForSeconds(0.5f);
            Assert.Less(car.Throttle01, 0.01f, "gas stays pressed after release");
        }

        [UnityTest]
        public IEnumerator Camera_stays_behind_the_car()
        {
            yield return Drive(4f, gas: 1f);
            Transform cam = Camera.main.transform;
            Vector3 local = car.transform.InverseTransformPoint(cam.position);
            Debug.Log($"[Test] camera in car space {local}");
            Assert.That(-local.z, Is.InRange(3f, 10f));
            Assert.Less(Mathf.Abs(local.x), 1f);
            Assert.Greater(local.y, 1f);
        }

        [UnityTest]
        public IEnumerator Pause_freezes_the_game()
        {
            GameManager.Instance.SetPaused(true);
            Assert.AreEqual(0f, Time.timeScale);
            Assert.IsTrue(GameObject.Find("PausePanel") != null, "pause panel is hidden");
            yield return null;
            GameManager.Instance.SetPaused(false);
            Assert.AreEqual(1f, Time.timeScale);
        }
    }
}
