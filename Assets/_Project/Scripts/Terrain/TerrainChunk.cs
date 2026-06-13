using UnityEngine;
using ProceduralLab.Noise;
using ProceduralLab.Biomes;

namespace ProceduralLab.Terrain
{
    // Represents one streamable chunk of terrain.
    //
    // LOD levels (Chebyshev chunk distance from viewer):
    //   LOD0 — full resolution  (step = 1)
    //   LOD1 — half resolution  (step = 2)  beyond lod1Distance
    //   LOD2 — quarter resolution (step = 4) beyond lod2Distance
    //
    // The heightmap and colormap are always stored at full resolution.
    // Mesh generation downsamples them on the fly using the current LOD step.
    // Scatter objects are placed at full resolution and are unaffected by LOD.
    public class TerrainChunk
    {
        public ChunkCoord Coord      { get; private set; }
        public float[,]   HeightMap  => _heightMap;

        private readonly GameObject          _go;
        private readonly MeshFilter          _meshFilter;
        private readonly MeshRenderer        _meshRenderer;
        private readonly MeshCollider        _meshCollider;
        private readonly Transform           _scatterRoot;
        private readonly MaterialPropertyBlock _propBlock = new MaterialPropertyBlock();

        private ChunkedTerrainSettings _settings;
        private bool     _generated;
        private int      _lodStep = 1;  // 1 = full, 2 = half, 4 = quarter
        private Mesh     _mesh;
        private float[,] _heightMap;   // always full resolution
        private Color[,] _colorMap;    // always full resolution

        // Pool constructor — no coord yet; just creates the reusable GameObject.
        public TerrainChunk(Transform parent, Material material)
        {
            _go = new GameObject("Chunk_Pooled");
            _go.transform.SetParent(parent);
            _go.SetActive(false);

            _meshFilter           = _go.AddComponent<MeshFilter>();
            _meshRenderer         = _go.AddComponent<MeshRenderer>();
            _meshRenderer.sharedMaterial = material;
            _meshCollider         = _go.AddComponent<MeshCollider>();

            var scatterGo = new GameObject("_Scatter");
            scatterGo.transform.SetParent(_go.transform);
            scatterGo.transform.localPosition = Vector3.zero;
            _scatterRoot = scatterGo.transform;
        }

        // Assigns this chunk to a new coordinate and pre-generates the heightmap
        // so the composite water heightmap is always up-to-date before mesh is built.
        public void Reassign(ChunkCoord coord, ChunkedTerrainSettings settings)
        {
            Coord      = coord;
            _settings  = settings;
            _generated = false;
            _lodStep   = 1;
            _go.name   = $"Chunk {coord}";

            float ws = settings.ChunkWorldSize;
            _go.transform.position = new Vector3(coord.x * ws, 0f, coord.z * ws);

            ClearMesh();
            GenerateHeightMap();
        }

        // Applies the correct LOD step for a given Chebyshev distance.
        // Sets the detail-texture property block override, and rebuilds the mesh
        // if the LOD step changed on an already-generated chunk.
        // Called BEFORE SetVisible so new chunks generate at the right resolution.
        public void ApplyLOD(int chebDistance, ChunkedTerrainSettings settings)
        {
            int step = ComputeLodStep(chebDistance, settings);

            // Detail texture: suppress via MaterialPropertyBlock at LOD1+
            if (settings.lodFadeDetailTexture)
            {
                if (step > 1)
                {
                    _propBlock.SetFloat("_DetailStrength", 0f);
                    _meshRenderer.SetPropertyBlock(_propBlock);
                }
                else
                {
                    _meshRenderer.SetPropertyBlock(null);
                }
            }

            if (step == _lodStep) return;
            _lodStep = step;

            if (_generated) RebuildMeshFromHeightMap();
            // If not yet generated, SetVisible → GenerateMesh will use the new _lodStep.
        }

        // Hides and clears the chunk so the pool can reuse its GameObject.
        public void ResetForPool()
        {
            _go.SetActive(false);
            _generated = false;
            _lodStep   = 1;
            _meshRenderer.SetPropertyBlock(null);
            ClearMesh();
        }

        public void SetVisible(bool visible)
        {
            if (visible && !_generated)
                GenerateMesh();
            _go.SetActive(visible);
        }

        // Modifies the stored heightmap with a smooth circular brush and rebuilds the mesh.
        public void BrushAt(Vector3 worldPos, float radius, float strength)
        {
            if (_heightMap == null || _colorMap == null) return;

            float meshScale  = _settings.meshScale;
            float cellRadius = radius / meshScale;
            int   ri         = Mathf.CeilToInt(cellRadius);

            Vector3 origin = _go.transform.position;
            int cx = Mathf.RoundToInt((worldPos.x - origin.x) / meshScale);
            int cz = Mathf.RoundToInt((worldPos.z - origin.z) / meshScale);

            int  w       = _heightMap.GetLength(0);
            int  d       = _heightMap.GetLength(1);
            bool changed = false;

            for (int dz = -ri; dz <= ri; dz++)
            for (int dx = -ri; dx <= ri; dx++)
            {
                int ix = cx + dx, iz = cz + dz;
                if (ix < 0 || ix >= w || iz < 0 || iz >= d) continue;

                float dist = Mathf.Sqrt(dx * dx + dz * dz);
                if (dist > cellRadius) continue;

                float falloff = 1f - dist / cellRadius;
                falloff *= falloff;
                _heightMap[ix, iz] = Mathf.Clamp01(_heightMap[ix, iz] + strength * falloff);
                changed = true;
            }

            if (changed) RebuildMeshFromHeightMap();
        }

        public bool IsVisible => _go != null && _go.activeSelf;

        // Hard-destroys the underlying GameObject (call only when discarding the pool).
        public void Destroy()
        {
            if (_go != null) Object.Destroy(_go);
        }

        public Bounds GetBounds()
        {
            float ws     = _settings.ChunkWorldSize;
            var   center = new Vector3(Coord.x * ws + ws * 0.5f,
                                       _settings.heightMultiplier * 0.5f,
                                       Coord.z * ws + ws * 0.5f);
            return new Bounds(center, new Vector3(ws, _settings.heightMultiplier, ws));
        }

        // ── Private ───────────────────────────────────────────────────────────────

        private static int ComputeLodStep(int chebDist, ChunkedTerrainSettings s)
        {
            if (!s.enableLOD)                   return 1;
            if (chebDist >= s.lod2Distance)     return 4;
            if (chebDist >= s.lod1Distance)     return 2;
            return 1;
        }

        private void SetMesh(Mesh newMesh)
        {
            if (_mesh != null) Object.Destroy(_mesh);
            _mesh = newMesh;
            _meshFilter.sharedMesh   = _mesh;
            _meshCollider.sharedMesh = _mesh;
        }

        private void ClearMesh()
        {
            if (_mesh != null) { Object.Destroy(_mesh); _mesh = null; }
            _meshFilter.sharedMesh   = null;
            _meshCollider.sharedMesh = null;
            _heightMap = null;
            _colorMap  = null;
        }

        // Generates the full-resolution heightmap only (with falloff applied).
        // Called eagerly from Reassign so HeightMap is available for the water composite.
        private void GenerateHeightMap()
        {
            int vertices    = _settings.chunkSize + 1;
            var worldOffset = new Vector2(
                Coord.x * _settings.chunkSize,
                Coord.z * _settings.chunkSize);

            _heightMap = NoiseGenerator.GenerateNoiseMapWorld(
                vertices, vertices, _settings.noiseSettings, worldOffset);

            if (_settings.enableFalloff)
            {
                var chunkOrigin = new Vector2(
                    Coord.x * _settings.ChunkWorldSize,
                    Coord.z * _settings.ChunkWorldSize);
                FalloffGenerator.ApplyWorld(_heightMap, chunkOrigin, _settings.meshScale,
                    _settings.islandRadius, _settings.falloffWidth,
                    _settings.squareFalloff, _settings.islandCenter);
            }
        }

        // Builds full-res colormap, then generates mesh at current LOD step.
        // Scatter is always placed at full resolution.
        private void GenerateMesh()
        {
            int     vertices    = _settings.chunkSize + 1;
            var     worldOffset = new Vector2(
                Coord.x * _settings.chunkSize,
                Coord.z * _settings.chunkSize);

            float[,] temperatureMap = NoiseGenerator.GenerateNoiseMapWorld(
                vertices, vertices, _settings.temperatureNoise, worldOffset);
            float[,] humidityMap    = NoiseGenerator.GenerateNoiseMapWorld(
                vertices, vertices, _settings.humidityNoise, worldOffset);

            int w = vertices, d = vertices;
            for (int z = 0; z < d; z++)
                for (int x = 0; x < w; x++)
                    temperatureMap[x, z] = Mathf.Clamp01(
                        temperatureMap[x, z] - _heightMap[x, z] * _settings.altitudeCooling);

            float[,] slopeMap = SlopeUtility.CalculateSlopeMap(
                _heightMap, _settings.heightMultiplier, _settings.meshScale);

            var biomes = _settings.biomes;
            if (biomes == null || biomes.Length == 0)
                biomes = BiomeMapGenerator.CreateDefaultBiomes();

            _colorMap = BiomeMapGenerator.GenerateBiomeColors(
                _heightMap, temperatureMap, humidityMap, slopeMap,
                biomes, Color.magenta, _settings.biomeBlendZone);

            // Mesh at current LOD, scatter at full resolution.
            SetMesh(TerrainMeshGenerator.GenerateMeshWithColors(
                DownsampleFloat(_heightMap, _lodStep),
                BuildTerrainSettings(),
                DownsampleColor(_colorMap,  _lodStep)));

            int chunkSeed = _settings.noiseSettings.seed + Coord.x * 373 + Coord.z * 7919;
            TerrainScatter.Scatter(_heightMap, BuildTerrainSettings(1),
                _settings.scatterLayers, _scatterRoot, chunkSeed);

            _generated = true;
        }

        // Rebuilds mesh at current LOD step from stored full-res maps (brush path or LOD switch).
        private void RebuildMeshFromHeightMap()
        {
            SetMesh(TerrainMeshGenerator.GenerateMeshWithColors(
                DownsampleFloat(_heightMap, _lodStep),
                BuildTerrainSettings(),
                DownsampleColor(_colorMap,  _lodStep)));
        }

        private TerrainSettings BuildTerrainSettings(int step = -1)
        {
            if (step < 1) step = _lodStep;
            return new TerrainSettings
            {
                width            = _settings.chunkSize / step,
                depth            = _settings.chunkSize / step,
                meshScale        = _settings.meshScale  * step,
                heightMultiplier = _settings.heightMultiplier,
                waterLevel       = _settings.waterLevel,
                noiseSettings    = _settings.noiseSettings,
            };
        }

        // ── Downsample helpers ────────────────────────────────────────────────────

        private static float[,] DownsampleFloat(float[,] src, int step)
        {
            if (step <= 1) return src;
            int sw = src.GetLength(0), sd = src.GetLength(1);
            int dw = (sw - 1) / step + 1, dd = (sd - 1) / step + 1;
            float[,] dst = new float[dw, dd];
            for (int iz = 0, z = 0; iz < dd; iz++, z += step)
            for (int ix = 0, x = 0; ix < dw; ix++, x += step)
                dst[ix, iz] = src[Mathf.Min(x, sw - 1), Mathf.Min(z, sd - 1)];
            return dst;
        }

        private static Color[,] DownsampleColor(Color[,] src, int step)
        {
            if (step <= 1) return src;
            int sw = src.GetLength(0), sd = src.GetLength(1);
            int dw = (sw - 1) / step + 1, dd = (sd - 1) / step + 1;
            Color[,] dst = new Color[dw, dd];
            for (int iz = 0, z = 0; iz < dd; iz++, z += step)
            for (int ix = 0, x = 0; ix < dw; ix++, x += step)
                dst[ix, iz] = src[Mathf.Min(x, sw - 1), Mathf.Min(z, sd - 1)];
            return dst;
        }
    }
}
