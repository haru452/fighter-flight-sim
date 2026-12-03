using UnityEngine;

namespace FlightSim
{
    /// <summary>
    /// Spawns a grid of towers on the ground at start (every <c>spacing</c> m, out to <c>halfCount</c> towers each
    /// way) so speed, height and heading can be read against the scenery. Visual only.
    /// </summary>
    public class GroundMarkers : MonoBehaviour
    {
        [SerializeField] private Material material;
        [SerializeField] private float spacing = 2000f;
        [SerializeField] private int halfCount = 10;

        private void Start()
        {
            for (int i = -halfCount; i <= halfCount; i++)
                for (int j = -halfCount; j <= halfCount; j++)
                {
                    float h = 60f + 40f * ((i + j) & 3);
                    GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    Destroy(go.GetComponent<Collider>());
                    go.name = "Marker_" + i + "_" + j;
                    go.transform.SetParent(transform, false);
                    go.transform.localPosition = new Vector3(i * spacing, h * 0.5f, j * spacing);
                    go.transform.localScale = new Vector3(40f, h, 40f);
                    if (material != null) go.GetComponent<MeshRenderer>().sharedMaterial = material;
                }
        }
    }
}
