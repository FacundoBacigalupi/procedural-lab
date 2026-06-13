using UnityEngine;
using ProceduralLab.Noise;
using ProceduralLab.Biomes;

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

        [Header("Island Falloff")]
        [Tooltip("Pull terrain edges to zero to create an island surrounded by water.")]
        public bool  enableFalloff = false;
        [Tooltip("XZ world-space center of the island. Use 'Center Island on Viewer' context menu to set.")]
        public Vector2 islandCenter = Vector2.zero;
        [Tooltip("World-space radius from islandCenter where falloff begins.")]
        [Range(10f, 1000f)] public float islandRadius = 80f;
        [Tooltip("World-space width of the falloff ramp (terrain drops to zero over this distance).")]
        [Range(5f,  300f)]  public float falloffWidth  = 40f;
        [Tooltip("Square falloff produces a rectangular island; radial produces a circular one.")]
        public bool  squareFalloff = false;

        [Tooltip("Draw chunk boundaries as Gizmos in the Scene view.")]
        public bool showDebugBounds = true;

        [Header("Biomes")]
        public NoiseSettings temperatureNoise = new NoiseSettings { seed = 1000, scale = 120f, octaves = 3 };
        public NoiseSettings humidityNoise    = new NoiseSettings { seed = 2000, scale = 100f, octaves = 3 };
        [Range(0f, 1f)]
        public float altitudeCooling = 0.6f;
        public BiomeDefinition[] biomes;
        [Range(0f, 0.15f)]
        public float biomeBlendZone = 0.04f;

        [Header("Object Scatter")]
        public ScatterLayer[] scatterLayers;

        [Header("LOD")]
        [Tooltip("Reduce mesh resolution for chunks farther from the viewer.")]
        public bool enableLOD = true;
        [Tooltip("Chebyshev chunk distance where mesh switches to half resolution (LOD1).")]
        [Range(1, 8)]  public int lod1Distance = 2;
        [Tooltip("Chebyshev chunk distance where mesh switches to quarter resolution (LOD2).")]
        [Range(2, 16)] public int lod2Distance = 5;
        [Tooltip("Zero out the detail texture on LOD1+ chunks to reduce GPU cost.")]
        public bool lodFadeDetailTexture = true;

        // World-space size of one chunk side.
        public float ChunkWorldSize => chunkSize * meshScale;
    }
}
