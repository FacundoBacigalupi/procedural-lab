using UnityEngine;

namespace ProceduralLab.Terrain
{
    // Maps a normalized height range [0, 1] to a color.
    // Rules should be ordered from lowest to highest maxHeight.
    // The first rule whose maxHeight >= sample value is applied.
    [System.Serializable]
    public class HeightColorRule
    {
        public string label    = "Zone";
        public Color  color    = Color.white;
        [Range(0f, 1f)]
        public float  maxHeight = 1f;
    }
}
