using UnityEngine;
using ProceduralLab.Noise;

namespace ProceduralLab.MarchingCubes
{
    [System.Serializable]
    public class MCSettings
    {
        [Range(4, 64)]  public int width  = 32;
        [Range(4, 128)] public int height = 32;
        [Range(4, 64)]  public int depth  = 32;

        [Tooltip("Surface generated where density == isoLevel. 0 is the natural surface. " +
                 "Positive = cuts deeper into solid. Negative = floats above solid.")]
        [Range(-2f, 2f)] public float isoLevel = 0f;

        [Tooltip("Surface sits at this fraction of chunk height.")]
        [Range(0.1f, 0.9f)] public float surfaceLevel = 0.6f;

        public NoiseSettings surfaceNoise = new NoiseSettings();

        [Header("Caves")]
        public bool  useCaves       = true;
        [Tooltip("Voxels where cave noise < threshold get carved. 0.3 = visible caves, 0.5 = very cavernous.")]
        [Range(0f, 0.6f)]  public float caveThreshold = 0.3f;
        [Range(5f, 80f)]   public float caveScale     = 18f;
        public int   caveSeed = 42;
    }
}
