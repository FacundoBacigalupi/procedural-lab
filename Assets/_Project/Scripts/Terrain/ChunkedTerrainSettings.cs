using UnityEngine;
using ProceduralLab.Noise;

namespace ProceduralLab.Terrain
{
    [System.Serializable]
    public class ChunkedTerrainSettings
    {
        [Tooltip("Quads per chunk side. Vertices per chunk = (chunkSize+1)^2.")]
        [Range(8, 128)]
        public int chunkSize = 32;

        [Tooltip("How many chunks to load in each direction from the viewer. 3 = 7x7 grid.")]
        [Range(1, 8)]
        public int viewDistance = 3;

        [Range(0.1f, 10f)]
        public float meshScale = 1f;

        [Range(1f, 100f)]
        public float heightMultiplier = 8f;

        [Range(0f, 1f)]
        public float waterLevel = 0.4f;

        public NoiseSettings noiseSettings = new NoiseSettings();

        [Tooltip("Draw chunk boundaries as Gizmos in the Scene view.")]
        public bool showDebugBounds = true;

        // World-space size of one chunk side.
        public float ChunkWorldSize => chunkSize * meshScale;
    }
}
