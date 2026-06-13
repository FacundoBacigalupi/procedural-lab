using UnityEngine;

namespace ProceduralLab.Terrain
{
    [System.Serializable]
    public class HydraulicErosionSettings
    {
        [Header("Simulation")]
        [Tooltip("Number of water droplets simulated. More droplets = more carving detail.")]
        [Range(1000, 200000)]
        public int numDroplets = 50000;

        [Tooltip("Maximum steps a single droplet can take before it evaporates.")]
        [Range(2, 128)]
        public int maxLifetime = 30;

        [Header("Physics")]
        [Tooltip("How much a droplet keeps its previous direction vs. pure gradient. " +
                 "0 = always follow slope, 1 = ignore slope (straight lines).")]
        [Range(0f, 1f)]
        public float inertia = 0.05f;

        [Tooltip("Gravitational acceleration applied to droplet speed on slopes.")]
        [Range(0f, 20f)]
        public float gravity = 4f;

        [Header("Erosion / Deposition")]
        [Tooltip("Radius in vertices of the erosion brush. Larger = smoother, more diffuse craters.")]
        [Range(1, 8)]
        public int erosionRadius = 3;

        [Tooltip("How much sediment the droplet can carry relative to speed × water volume.")]
        [Range(1f, 16f)]
        public float sedimentCapacityFactor = 4f;

        [Tooltip("Floor on sediment capacity so slow/shallow droplets still erode a little.")]
        [Range(0f, 0.1f)]
        public float minSedimentCapacity = 0.01f;

        [Tooltip("Fraction of erodible material picked up each step (when under capacity).")]
        [Range(0f, 1f)]
        public float erodeSpeed = 0.3f;

        [Tooltip("Fraction of excess sediment deposited each step (when over capacity).")]
        [Range(0f, 1f)]
        public float depositSpeed = 0.3f;

        [Tooltip("Fraction of water that evaporates each step. Higher = shorter, weaker rivers.")]
        [Range(0f, 0.1f)]
        public float evaporateSpeed = 0.01f;

        [Header("Initial State")]
        [Range(0.1f, 2f)]
        public float initialWaterVolume = 1f;

        [Range(0f, 2f)]
        public float initialSpeed = 1f;
    }
}
