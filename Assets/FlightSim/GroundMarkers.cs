using UnityEngine;

namespace FlightSim
{
    /// <summary>
    /// Makes motion readable against the scenery. At start it gives the sibling "Ground" plane a grid texture (one cell
    /// every <c>gridCellM</c> m, made in code so no texture asset is needed) and spawns a grid of towers (every
    /// <c>spacing</c> m, out to <c>halfCount</c> towers each way). Without the grid the ground is one flat colour and,
    /// seen from 3,000 m with the chase camera locked to the aircraft, the aircraft looks as if it is standing still.
    /// Visual only.
    /// </summary>
    public class GroundMarkers : MonoBehaviour
    {
        [SerializeField] private Material material;
        [SerializeField] private float spacing = 2000f;
        [SerializeField] private int halfCount = 10;
        [SerializeField] private float gridCellM = 250f;

        private void Start()
        {
            ApplyGroundGrid();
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

        private void ApplyGroundGrid()
        {
            Transform ground = transform.parent != null ? transform.parent.Find("Ground") : null;
            Renderer r = ground != null ? ground.GetComponent<Renderer>() : null;
            if (r == null)
            {
                Debug.LogWarning("GroundMarkers: no sibling 'Ground' renderer, ground grid skipped");
                return;
            }
            // A Unity plane is 10 m per unit of scale.
            float sizeM = 10f * ground.lossyScale.x;
            Material m = r.material; // per-instance copy; the shared Ground.mat asset is not changed
            m.mainTexture = MakeGridTexture(m.color);
            m.mainTextureScale = Vector2.one * (sizeM / gridCellM);
            m.color = Color.white; // the texture already carries the ground colour
        }

        /// <summary>Ground-coloured cell with darker lines on two edges; mipmapped and anisotropic so it stays clean far away.</summary>
        private static Texture2D MakeGridTexture(Color baseColor)
        {
            const int n = 128;
            const int line = 6;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, true)
            {
                name = "GroundGrid",
                wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Trilinear,
                anisoLevel = 9,
            };
            Color cell = baseColor;
            Color lineColor = Color.Lerp(baseColor, Color.black, 0.45f);
            Color checker = Color.Lerp(baseColor, Color.white, 0.08f);
            var px = new Color[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    bool onLine = x < line || y < line;
                    bool half = (x < n / 2) ^ (y < n / 2);
                    px[y * n + x] = onLine ? lineColor : (half ? checker : cell);
                }
            tex.SetPixels(px);
            tex.Apply(true, true);
            return tex;
        }
    }
}
