using UnityEngine;

namespace FlightSim
{
    /// <summary>Follows the aircraft from behind and above; position is rigid, rotation eases toward the aircraft's.</summary>
    public class ChaseCamera : MonoBehaviour
    {
        [SerializeField] private Transform target;
        [SerializeField] private Vector3 offset = new Vector3(0f, 4f, -22f);
        [SerializeField] private float lookAhead = 30f;
        [SerializeField] private float rotationSharpness = 6f;

        public Transform Target { get { return target; } set { target = value; } }

        private void LateUpdate()
        {
            if (target == null) return;
            transform.position = target.TransformPoint(offset);
            Vector3 aim = target.TransformPoint(new Vector3(0f, 0f, lookAhead)) - transform.position;
            Quaternion want = Quaternion.LookRotation(aim, target.up);
            float k = 1f - Mathf.Exp(-rotationSharpness * Time.deltaTime);
            transform.rotation = Quaternion.Slerp(transform.rotation, want, k);
        }
    }
}
