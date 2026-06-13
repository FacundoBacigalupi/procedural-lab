using UnityEngine;

namespace ProceduralLab.Biomes
{
    // A named biome with a display color and the conditions required to match it.
    // Biomes are evaluated in array order — the first one whose rule matches wins.
    [System.Serializable]
    public class BiomeDefinition
    {
        public string     name  = "Biome";
        public Color      color = Color.green;
        public BiomeRule  rule  = new BiomeRule();
    }
}
