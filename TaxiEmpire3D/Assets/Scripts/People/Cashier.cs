using TaxiEmpire.Vehicles;
using UnityEngine;

namespace TaxiEmpire.People
{
    /// <summary>Stands behind the till of a filling station, looks at whoever drives up and waves.</summary>
    [RequireComponent(typeof(PersonAnimator))]
    public sealed class Cashier : MonoBehaviour
    {
        private const float Notice = 21f, WaveTime = 2.6f;

        public VehicleController player;
        public Material uniform;
        public int look;

        private PersonAnimator person;
        private Quaternion home;
        private float waving;
        private bool greeted;

        public bool Waving => waving > 0f;

        private void Start()
        {
            person = GetComponent<PersonAnimator>();
            person.skin.sharedMaterial = uniform;
            person.SetLook(look);
            home = transform.rotation;
        }

        private void Update()
        {
            Vector3 to = Vector3.ProjectOnPlane(player.transform.position - transform.position, Vector3.up);
            bool here = to.sqrMagnitude < Notice * Notice;
            if (here && !greeted && player.SpeedKmh < 12f) (greeted, waving) = (true, WaveTime);
            if (to.sqrMagnitude > Notice * Notice * 2.5f) greeted = false;
            waving -= Time.deltaTime;
            person.Pose = waving > 0f ? PersonPose.Hail : PersonPose.Idle;
            // the body turns a little, not right round: the till is in front
            Quaternion wanted = here ? Quaternion.RotateTowards(home, Quaternion.LookRotation(to), 38f) : home;
            transform.rotation = Quaternion.Slerp(transform.rotation, wanted, 1f - Mathf.Exp(-3f * Time.deltaTime));
        }
    }
}
