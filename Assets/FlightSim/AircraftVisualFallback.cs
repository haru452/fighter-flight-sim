using UnityEngine;

namespace FlightSim
{
    /// <summary>
    /// Shows the 3D model if its meshes are present, otherwise the primitive placeholder. The Raptor3D model is not in the
    /// repository, so in a fresh clone the scene's model has no meshes; the placeholder keeps the aircraft visible.
    /// </summary>
    public class AircraftVisualFallback : MonoBehaviour
    {
        [SerializeField] private GameObject model;
        [SerializeField] private GameObject placeholder;

        private void Awake()
        {
            bool ok = model != null && HasMesh(model);
            if (model != null) model.SetActive(ok);
            if (placeholder != null) placeholder.SetActive(!ok);
        }

        private static bool HasMesh(GameObject go)
        {
            foreach (MeshFilter mf in go.GetComponentsInChildren<MeshFilter>(true))
                if (mf.sharedMesh != null) return true;
            return false;
        }
    }
}
