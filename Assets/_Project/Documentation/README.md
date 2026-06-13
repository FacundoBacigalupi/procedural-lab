# Procedural Lab

A Unity (URP) learning lab for procedural generation techniques.
Each scene is an independent experiment that teaches one core concept.

## Project Info

| Item | Value |
|------|-------|
| Unity template | Universal 3D / URP |
| Render pipeline | URP |
| Target | PC / Desktop |

## How to use

1. Open the project in Unity (2022 LTS or later with URP).
2. Open any scene from `Assets/_Project/Scenes/`.
3. Press Play. Use right-click + WASD to fly around in 3D scenes.
4. Tweak Inspector parameters and press the Regenerate button (or context menu).
5. Each scene is independent — bugs in one scene do not affect others.

## Camera Controls (FlyCameraController)

| Input | Action |
|-------|--------|
| Right mouse button + mouse | Look around |
| WASD / Arrow keys | Move forward/back/left/right |
| Q / E | Move down / up |
| Left Shift | Fast mode (4x speed) |
| Scroll wheel | Adjust base speed |

## Scene Roadmap

| Scene | Phase | Topic |
|-------|-------|-------|
| `00_MainMenu` | Phase 0 | Optional launcher |
| `01_NoiseTexture` | Phase 1 | Perlin / FBM noise texture viewer |
| `02_HeightmapTerrain` | Phase 2 | Mesh terrain from heightmap |
| `03_TerrainBiomes` | Phase 3 | Biome rules (height, slope, humidity, temperature) |
| `04_TerrainChunks` | Phase 4 | Chunked streaming terrain |
| `05_CellularCaves2D` | Phase 5 | Cellular automata cave generation |
| `06_VoxelTerrain` | Phase 6 | Minecraft-style voxel terrain |
| `07_MarchingCubes` | Phase 7 | Smooth isosurface from density field |
| `08_ProceduralShaders` | Phase 8 | Water, lava, terrain blend shaders |
| `09_RayMarching` | Phase 9 | SDF ray marching in shader |
| `10_ComputeShaders` | Phase 10 | GPU compute noise and cellular automata |

## Folder Structure

```
Assets/_Project/
  Scenes/          — One .unity file per phase
  Scripts/
    Common/        — Shared utilities (SceneBootstrap)
    Camera/        — FlyCameraController
    Noise/         — NoiseSettings, NoiseGenerator (Phase 1+)
    Terrain/       — TerrainMeshGenerator (Phase 2+)
    Biomes/        — BiomeMapGenerator (Phase 3+)
    Caves2D/       — CellularCaveGenerator (Phase 5+)
    Voxels/        — VoxelChunk, VoxelWorld (Phase 6+)
    MarchingCubes/ — MarchingCubesGenerator (Phase 7+)
    RayMarching/   — RayMarchingController (Phase 9+)
    Compute/       — ComputeNoiseTexture (Phase 10+)
    UI/            — SimpleParameterUI (as needed)
  Shaders/
    ShaderGraph/   — Shader Graph assets
    HLSL/          — Hand-written HLSL includes
    RayMarching/   — SDF shaders (Phase 9+)
    Terrain/       — Terrain blend shaders (Phase 8+)
  ComputeShaders/  — .compute files (Phase 10+)
  Materials/       — Generated materials
  Prefabs/         — Reusable prefabs
  ScriptableObjects/ — Settings assets
  Textures/        — Generated textures
  Documentation/   — This README and notes
```

## Phase Log

### Phase 0 — Foundation
- Created folder structure under `Assets/_Project/`
- Added placeholder scenes for all 11 phases
- Added `FlyCameraController` (WASD + right-mouse look)
- Added `SceneBootstrap` (scene name overlay)
- Initialized Git repository

### Phase 1 — Noise Texture Viewer
_TODO_

### Phase 2 — Heightmap Terrain
_TODO_

### Phase 3 — Biomes
_TODO_

### Phase 4 — Chunked Terrain
_TODO_

### Phase 5 — 2D Cellular Caves
_TODO_

### Phase 6 — Voxel Terrain
_TODO_

### Phase 7 — Marching Cubes
_TODO_

### Phase 8 — Procedural Shaders
_TODO_

### Phase 9 — Ray Marching
_TODO_

### Phase 10 — Compute Shaders
_TODO_
