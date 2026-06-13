using UnityEngine;
using UnityEngine.InputSystem;

namespace ProceduralLab.Voxels
{
    // Attach to any active GameObject in the voxel scene (e.g. the camera or terrain root).
    // Left-click  → remove the voxel under the cursor.
    // Right-click → place a new voxel on the face under the cursor.
    //
    // Requires the VoxelTerrain GameObject to have a MeshCollider (added automatically
    // by VoxelTerrain via [RequireComponent]).
    public class VoxelInteraction : MonoBehaviour
    {
        [SerializeField] private VoxelTerrain terrain;
        [SerializeField] private float        maxDistance = 20f;
        [SerializeField] private LayerMask    raycastMask = ~0; // all layers by default

        private void Update()
        {
            var mouse = Mouse.current;
            if (mouse == null) return;

            bool remove = mouse.leftButton.wasPressedThisFrame;
            bool place  = mouse.rightButton.wasPressedThisFrame;
            if (!remove && !place) return;

            Ray ray = UnityEngine.Camera.main.ScreenPointToRay(mouse.position.ReadValue());
            if (!Physics.Raycast(ray, out RaycastHit hit, maxDistance, raycastMask)) return;
            if (hit.collider.gameObject != terrain.gameObject) return;

            // Convert the hit point and face normal into local voxel space.
            Vector3 localHit    = terrain.transform.InverseTransformPoint(hit.point);
            Vector3 localNormal = terrain.transform.InverseTransformDirection(hit.normal);

            if (remove)
            {
                // Step half a cell inward along the face normal to land inside the target voxel.
                Vector3 inside = localHit - localNormal * 0.5f;
                terrain.RemoveVoxel(
                    Mathf.FloorToInt(inside.x),
                    Mathf.FloorToInt(inside.y),
                    Mathf.FloorToInt(inside.z));
            }
            else
            {
                // Step half a cell outward to land in the empty cell adjacent to the hit face.
                Vector3 outside = localHit + localNormal * 0.5f;
                terrain.PlaceVoxel(
                    Mathf.FloorToInt(outside.x),
                    Mathf.FloorToInt(outside.y),
                    Mathf.FloorToInt(outside.z));
            }
        }
    }
}
