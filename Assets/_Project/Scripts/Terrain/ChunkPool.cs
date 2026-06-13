using System.Collections.Generic;
using UnityEngine;

namespace ProceduralLab.Terrain
{
    // Pre-allocates TerrainChunk GameObjects so the chunk manager never calls
    // Instantiate or Destroy during runtime streaming.
    //
    // Rent(coord)  — take a chunk from the pool and configure it for the given coordinate.
    // Return(chunk) — clear the chunk's mesh and put it back in the available queue.
    public class ChunkPool
    {
        private readonly Queue<TerrainChunk>    _available = new();
        private readonly Transform              _parent;
        private readonly Material               _material;

        public int Available => _available.Count;
        public int Created   { get; private set; }

        public ChunkPool(Transform parent, Material material, int preWarm)
        {
            _parent   = parent;
            _material = material;

            for (int i = 0; i < preWarm; i++)
                _available.Enqueue(Allocate());
        }

        // Returns a chunk positioned and named for coord.
        // Mesh generation still happens lazily inside TerrainChunk.SetVisible().
        public TerrainChunk Rent(ChunkCoord coord, ChunkedTerrainSettings settings)
        {
            var chunk = _available.Count > 0 ? _available.Dequeue() : Allocate();
            chunk.Reassign(coord, settings);
            return chunk;
        }

        // Resets and re-queues a chunk so it can be used for a different coordinate.
        public void Return(TerrainChunk chunk)
        {
            chunk.ResetForPool();
            _available.Enqueue(chunk);
        }

        // Destroys every pooled GameObject — call this when the scene unloads.
        public void DestroyAll()
        {
            while (_available.Count > 0)
                _available.Dequeue().Destroy();
        }

        private TerrainChunk Allocate()
        {
            Created++;
            return new TerrainChunk(_parent, _material);
        }
    }
}
