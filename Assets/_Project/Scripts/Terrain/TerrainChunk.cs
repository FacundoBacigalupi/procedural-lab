using UnityEngine;
using ProceduralLab.Noise;

namespace ProceduralLab.Terrain
{
    // Represents one chunk of the terrain world.
    // Owns a GameObject with MeshFilter + MeshRenderer.
    // Generates its mesh lazily on first activation.
    public class TerrainChunk
    {
        public readonly ChunkCoord Coord;

        private readonly GameObject      _go;
        private readonly MeshFilter      _meshFilter;
        private readonly ChunkedTerrainSettings _settings;
        private          bool            _generated;

        public TerrainChunk(ChunkCoord coord, ChunkedTerrainSettings settings, Transform parent, Material material)
        {
            Coord     = coord;
            _settings = settings;

            _go = new GameObject($"Chunk {coord}");
            _go.transform.SetParent(parent);

            // Position the chunk in world space based on its coordinate.
            float worldSize = settings.ChunkWorldSize;
            _go.transform.position = new Vector3(coord.x * worldSize, 0f, coord.z * worldSize);

            _meshFilter = _go.AddComponent<MeshFilter>();
            var renderer = _go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
        }

        public void SetVisible(bool visible)
        {
            if (visible && !_generated)
                GenerateMesh();

            _go.SetActive(visible);
        }

        public bool IsVisible => _go != null && _go.activeSelf;

        public void Destroy()
        {
            if (_go != null)
                Object.Destroy(_go);
        }

        private void GenerateMesh()
        {
            int vertices = _settings.chunkSize + 1;

            // World offset is the chunk's origin in noise space.
            // Adjacent chunks share edge vertices because they sample the same world positions.
            var worldOffset = new Vector2(
                Coord.x * _settings.chunkSize,
                Coord.z * _settings.chunkSize
            );

            float[,] heightMap = NoiseGenerator.GenerateNoiseMapWorld(
                vertices, vertices, _settings.noiseSettings, worldOffset);

            // Reuse the existing mesh builder — inject settings as a TerrainSettings wrapper.
            var ts = new TerrainSettings
            {
                width           = _settings.chunkSize,
                depth           = _settings.chunkSize,
                meshScale       = _settings.meshScale,
                heightMultiplier = _settings.heightMultiplier,
                waterLevel      = _settings.waterLevel,
                noiseSettings   = _settings.noiseSettings,
            };

            _meshFilter.sharedMesh = TerrainMeshGenerator.GenerateMesh(heightMap, ts);
            _generated = true;
        }

        // Returns the world-space bounds used to draw debug Gizmos.
        public Bounds GetBounds()
        {
            float ws = _settings.ChunkWorldSize;
            var center = new Vector3(
                Coord.x * ws + ws * 0.5f,
                _settings.heightMultiplier * 0.5f,
                Coord.z * ws + ws * 0.5f);
            var size = new Vector3(ws, _settings.heightMultiplier, ws);
            return new Bounds(center, size);
        }
    }
}
