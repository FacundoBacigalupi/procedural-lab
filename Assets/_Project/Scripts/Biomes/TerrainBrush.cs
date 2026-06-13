using UnityEngine;
using UnityEngine.InputSystem;
using ProceduralLab.Terrain;

namespace ProceduralLab.Biomes
{
    // Attach to any active GameObject.
    // Assign either terrain (BiomeTerrain) or chunkedTerrain (TerrainChunkManager) — not both.
    // Left mouse held  → raise terrain under cursor.
    // Right mouse held → lower terrain under cursor.
    // Scroll wheel     → resize brush radius.
    public class TerrainBrush : MonoBehaviour
    {
        [SerializeField] private BiomeTerrain          terrain;
        [SerializeField] private TerrainChunkManager   chunkedTerrain;

        [Header("Brush")]
        [SerializeField] private float brushRadius   = 5f;
        [SerializeField] private float brushStrength = 0.005f;
        [SerializeField] private float maxDistance   = 500f;

        [Header("Radius Control")]
        [SerializeField] private float scrollSensitivity = 0.5f;
        [SerializeField] private float minRadius         = 1f;
        [SerializeField] private float maxRadius         = 40f;

        private LineRenderer _ring;
        private const int    RingSegments = 48;

        private void Start() => CreateRingIndicator();

        private void Update()
        {
            var mouse = Mouse.current;
            if (mouse == null) return;

            float scroll = mouse.scroll.ReadValue().y;
            if (scroll != 0f)
                brushRadius = Mathf.Clamp(brushRadius + scroll * scrollSensitivity, minRadius, maxRadius);

            Ray ray = UnityEngine.Camera.main.ScreenPointToRay(mouse.position.ReadValue());
            if (!Physics.Raycast(ray, out RaycastHit hit, maxDistance) || !IsValidHit(hit))
            {
                _ring.enabled = false;
                return;
            }

            _ring.enabled = true;
            UpdateRing(hit.point, hit.normal);

            bool raise = mouse.leftButton.isPressed  || mouse.leftButton.wasPressedThisFrame;
            bool lower = mouse.rightButton.isPressed || mouse.rightButton.wasPressedThisFrame;

            if (raise || lower)
            {
                float strength = brushStrength * (raise ? 1f : -1f);
                if (terrain != null)
                    terrain.BrushAt(hit.point, brushRadius, strength);
                else if (chunkedTerrain != null)
                    chunkedTerrain.BrushAt(hit.point, brushRadius, strength);
            }
        }

        // ── Helpers ───────────────────────────────────────────────────────────────

        private bool IsValidHit(RaycastHit hit)
        {
            if (terrain != null)
                return hit.collider.gameObject == terrain.gameObject;
            if (chunkedTerrain != null)
                return hit.collider.transform.IsChildOf(chunkedTerrain.transform);
            return false;
        }

        // ── Ring indicator ────────────────────────────────────────────────────────

        private void CreateRingIndicator()
        {
            var go = new GameObject("BrushRing");
            _ring  = go.AddComponent<LineRenderer>();

            _ring.useWorldSpace     = true;
            _ring.loop              = true;
            _ring.positionCount     = RingSegments;
            _ring.widthMultiplier   = 0.15f;
            _ring.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _ring.receiveShadows    = false;

            var mat = new Material(Shader.Find("Universal Render Pipeline/Unlit"))
                { color = Color.yellow };
            _ring.sharedMaterial = mat;
        }

        private void UpdateRing(Vector3 center, Vector3 normal)
        {
            Vector3 up      = normal.normalized;
            Vector3 forward = Vector3.Cross(up, Vector3.right).normalized;
            if (forward.sqrMagnitude < 0.01f) forward = Vector3.Cross(up, Vector3.forward).normalized;
            Vector3 right   = Vector3.Cross(forward, up).normalized;

            Vector3 offset = up * 0.3f;
            for (int i = 0; i < RingSegments; i++)
            {
                float angle = (float)i / RingSegments * Mathf.PI * 2f;
                Vector3 pt  = center + offset
                            + right   * (Mathf.Cos(angle) * brushRadius)
                            + forward * (Mathf.Sin(angle) * brushRadius);
                _ring.SetPosition(i, pt);
            }
        }

        private void OnDestroy()
        {
            if (_ring != null) Destroy(_ring.gameObject);
        }
    }
}
