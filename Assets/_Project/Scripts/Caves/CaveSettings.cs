using UnityEngine;

namespace ProceduralLab.Caves
{
    [System.Serializable]
    public class CaveSettings
    {
        public int seed = 0;

        [Range(8, 256)]
        public int width = 128;

        [Range(8, 256)]
        public int height = 128;

        [Tooltip("Probability that a cell starts as a wall (1 = all walls, 0 = no walls).")]
        [Range(0f, 1f)]
        public float fillPercent = 0.45f;

        [Tooltip("How many smoothing passes to run. More passes = rounder, more organic caves.")]
        [Range(0, 10)]
        public int smoothIterations = 5;

        [Tooltip("A cell becomes/stays a wall if it has >= this many wall neighbors (Moore neighborhood). 4 is the classic value.")]
        [Range(1, 8)]
        public int neighborThreshold = 4;

        [Header("Connectivity")]
        [Tooltip("Floor regions smaller than this are filled as solid rock.")]
        [Range(0, 500)]
        public int minRegionSize = 50;

        [Tooltip("Carve tunnels so every floor region is reachable from the start.")]
        public bool connectRooms = true;

        [Tooltip("Half-width of carved tunnels in cells (1 = 3x3 passage).")]
        [Range(1, 5)]
        public int passageRadius = 1;
    }
}
