namespace ProceduralLab.Terrain
{
    // Integer grid coordinate identifying a chunk in the world.
    // Used as dictionary key — must implement Equals and GetHashCode.
    [System.Serializable]
    public struct ChunkCoord : System.IEquatable<ChunkCoord>
    {
        public int x;
        public int z;

        public ChunkCoord(int x, int z) { this.x = x; this.z = z; }

        public bool Equals(ChunkCoord other) => x == other.x && z == other.z;
        public override bool Equals(object obj) => obj is ChunkCoord c && Equals(c);
        public override int  GetHashCode()      => x * 397 ^ z;
        public override string ToString()       => $"Chunk({x},{z})";
    }
}
