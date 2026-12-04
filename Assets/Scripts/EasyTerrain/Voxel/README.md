# EasyTerrain VoxelWorld (namespace `EasyTerrain.Voxel`)

Second generation mode next to the classic Terrain mode (which is untouched). Same `WorldModel` (height, climate, biomes),
rendered as a soft-blocky mesh (terraces + Surface Nets) with caves, voxel trees and distance LOD.
Unity 6 · URP · Burst + Collections + Mathematics.

## Setup (6 steps)
1. Create **Easy Terrain > Voxel > World Settings** (or reuse `WorldData/Voxel/VoxelWorldSettings.asset`).
2. Create one **VoxelPalette** per biome (surface / sub-layer / rock / accent textures, thicknesses, snow altitude) and list them in
   *Biome Palettes* (biome -> palette). Set a *Default Palette* for the others.
3. Make a material using the shader `EasyTerrain/Voxel/Lit` (or leave empty: the streamer creates one).
4. In a scene, add an empty GameObject with **VoxelWorldStreamer**; assign your `ProceduralWorldSettings`, the Voxel settings, the material and the player Transform.
5. (Optional) On your player, assign the `VoxelWorldStreamer` (see `PrototypePlayer`): it waits for ground + colliders before spawning.
6. Press Play. Tune the style live in the Voxel settings asset.

## Live style (no world regeneration)
`blockiness` (0 smooth -> 1 terraces), `terraceStep`, `edgeSoftness`, `overhang*`, `textureTileSize`, `pixelArt`, view/LOD ranges:
chunks are re-meshed, old meshes stay visible until replaced.
Changing `voxelSize`, caves, trees or `enableLod` regenerates the world.

## Architecture
```
VoxelWorldStreamer -> VoxelLayer[0] (near)  \
                   -> VoxelLayer[1] (far x2) } columns (threads) -> DensityJob -> SurfaceNetsJob -> CopyMeshJob -> MeshData
                      VoxelColliderBaker (LOD0, 1 bake/frame, Physics.BakeMesh in a job)
```
- Columns (34x34 heights + biome weights + trees) are sampled once per column on worker threads; chunks reuse them.
- Chunks are 32^3 cells with a 1-sample border: neighbours compute identical border vertices (no seams).
- LOD1 = voxels x2, no trees/caves, vertical skirts hide cracks, drawn 0.5 m lower than LOD0 in the overlap ring.
- Zero steady-state allocation: pooled native buffers, chunk GameObjects/Meshes, entries and columns.

## Files
`VoxelWorldStreamer` · `VoxelLayer` · `VoxelChunkBuilder` · `DensityField` (caves, trees, terraces) · `SurfaceNetsMesher` ·
`VoxelMeshUploader` · `VoxelColumnSampler/Workers/Data` · `VoxelMaterialSet` · `VoxelPalette` · `VoxelWorldSettings` ·
`VoxelColliderBaker` · `VoxelChunk(+Pool)` · `Shaders/VoxelLit.shader` · `VoxelChunkTester` (synchronous test grid).

## Limits
LOD0 has no edge skirts (they leave flat plates under tree crowns); LOD1 skirts hide the ring cracks.
Meshes use 16-bit indices (<= 65k vertices per chunk). Max 8 biomes, 32 trees per column. Collider radius is horizontal and
covers the full column height. Trees/caves are absent in LOD1.
