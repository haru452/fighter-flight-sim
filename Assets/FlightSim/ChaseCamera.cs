using UnityEngine;

namespace FlightSim
{
    /// <summary>
    /// Follows the aircraft from behind and above and looks the same way the pilot does: parallel to the nose, with the
    /// aircraft's bank. Position is rigid in the aircraft frame; rotation eases toward the aircraft's attitude.
    /// </summary>
    public class ChaseCamera : MonoBehaviour
    {
        [SerializeField] private Transform target;
        [SerializeField] private Vector3 offset = new Vector3(0f, 4f, -22f);
        [SerializeField] private float rotationSharpness = 6f;

        public Transform Target { get { return target; } set { target = value; } }

        private void LateUpdate()
        {
            if (target == null) return;
            transform.position = target.TransformPoint(offset);
            float k = 1f - Mathf.Exp(-rotationSharpness * Time.deltaTime);
            transform.rotation = Quaternion.Slerp(transform.rotation, target.rotation, k);
        }
    }
}
