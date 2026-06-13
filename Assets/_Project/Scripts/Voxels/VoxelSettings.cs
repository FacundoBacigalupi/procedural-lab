using UnityEngine;
using ProceduralLab.Noise;

namespace ProceduralLab.Voxels
{
    [System.Serializable]
    public class VoxelSettings
    {
        [Range(4, 64)]  public int width  = 32;
        [Range(4, 128)] public int height = 32;
        [Range(4, 64)]  public int depth  = 32;

        [Tooltip("Surface sits at this fraction of chunk height. 0.6 = surface at 60% height.")]
        [Range(0.1f, 0.9f)] public float surfaceLevel = 0.6f;

        public NoiseSettings surfaceNoise = new NoiseSettings();

        [Header("Caves")]
        public bool useCaves = true;

        [Tooltip("Lower = bigger caves. n1 * n2 < threshold → hollow out.")]
        [Range(0f, 0.4f)] public float caveThreshold = 0.18f;

        [Range(5f, 80f)] public float caveScale = 18f;

        public int caveSeed = 42;
    }
}
