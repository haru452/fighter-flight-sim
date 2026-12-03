using UnityEngine;

namespace FlightSim
{
    /// <summary>Pilot's eye view: fixed to the aircraft at the canopy, looking along the nose.</summary>
    public class CockpitCamera : MonoBehaviour
    {
        [SerializeField] private Transform target;
        [SerializeField] private Vector3 eyeOffset = new Vector3(0f, 1.0f, 3.6f);

        public Transform Target { get { return target; } set { target = value; } }

        private void LateUpdate()
        {
            if (target == null) return;
            transform.position = target.TransformPoint(eyeOffset);
            transform.rotation = target.rotation;
        }
    }
}
