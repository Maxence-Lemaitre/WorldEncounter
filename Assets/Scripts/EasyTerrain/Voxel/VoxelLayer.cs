using System.Collections.Generic;
using System.Diagnostics;
using EasyTerrain.Procedural;
using UnityEngine;

namespace EasyTerrain.Voxel
{
    /// <summary>
    /// Un niveau de détail du monde voxel (LOD 0 = voxels de voxelSize, LOD 1 = voxels doublés...). Chaque couche possède son
    /// échantillonnage de colonnes, sa file de chunks, ses jobs et ses versions ; le pool de chunks et le baker sont partagés.
    /// Une couche couvre l'anneau [rInner, rOuter] (en chunks de SA taille) autour du joueur.
    /// </summary>
    public sealed class VoxelLayer
    {
        #region État
        private readonly VoxelWorldSettings _s;
        private readonly VoxelChunkPool _pool;
        private readonly VoxelColliderBaker _baker;      // null hors LOD 0 : pas de collider au loin
        private readonly VoxelChunkBuilder _builder;
        private readonly VoxelColumnWorkers _workers;
        private readonly int _lod;
        private readonly float _chunkSize;
        private readonly float _yOffset;

        private readonly Dictionary<Vector2Int, VoxelColumnData> _columns = new Dictionary<Vector2Int, VoxelColumnData>(256);
        private readonly Dictionary<Vector3Int, VoxelChunkEntry> _entries = new Dictionary<Vector3Int, VoxelChunkEntry>(1024);
        private readonly List<VoxelChunkEntry> _active = new List<VoxelChunkEntry>(1024);
        private readonly List<VoxelChunkEntry> _queue = new List<VoxelChunkEntry>(256);
        private readonly List<VoxelColumnRequest> _missing = new List<VoxelColumnRequest>(256);
        private readonly List<VoxelColumnData> _tmpColumns = new List<VoxelColumnData>(64);
        private readonly List<VoxelBuildSlot> _building = new List<VoxelBuildSlot>(8);
        private readonly List<VoxelUploadSlot> _uploading = new List<VoxelUploadSlot>(8);
        private readonly Stack<VoxelChunkEntry> _entryPool = new Stack<VoxelChunkEntry>(256);
        private readonly Stack<VoxelColumnData> _columnPool = new Stack<VoxelColumnData>(64);

        private Vector3Int _center;
        private bool _hasCenter, _scanDirty = true;
        private int _versionCounter;
        private int _rOuter;
        private float _rInner;
        private bool _edgeSkirts;
        #endregion

        public int PendingChunks => _queue.Count + _building.Count + _uploading.Count;
        public int LoadedChunks => _active.Count;

        public VoxelLayer(VoxelWorldSettings settings, WorldModel model, VoxelMaterialSet materials, VoxelChunkPool pool, VoxelColliderBaker baker, int lod)
        {
            _s = settings;
            _pool = pool;
            _baker = baker;
            _lod = lod;
            _builder = new VoxelChunkBuilder(settings, materials, model.Seed, pool, lod);
            _chunkSize = _builder.ChunkSizeMeters;
            _yOffset = lod > 0 ? -_builder.VoxelSize * 0.25f : 0f;     // sous la couche fine : pas de z-fighting dans le recouvrement
            _workers = new VoxelColumnWorkers(model, _builder.VoxelSize, settings.samplerThreads, settings, lod == 0);
        }

        /// <summary>Anneau couvert, en chunks de cette couche. rInner = trou central (la couche plus fine le couvre).</summary>
        public void SetRange(float rInner, int rOuter, bool edgeSkirts)
        {
            if (!Mathf.Approximately(rInner, _rInner) || rOuter != _rOuter) _scanDirty = true;
            _rInner = rInner;
            _rOuter = rOuter;
            _edgeSkirts = edgeSkirts;
        }

        #region Boucle
        public void Tick(Vector3 playerPosition)
        {
            var c = new Vector3Int(Mathf.FloorToInt(playerPosition.x / _chunkSize), Mathf.FloorToInt(playerPosition.y / _chunkSize), Mathf.FloorToInt(playerPosition.z / _chunkSize));
            if (!_hasCenter || c != _center) { _center = c; _hasCenter = true; _scanDirty = true; }
            if (_scanDirty) Scan();
            PumpColumnRequests();
            CollectColumns();
            ScheduleBuilds();
            PollBuilds();
            ApplyUploads();
        }

        /// <summary>Re-maille tout (changement de style) en gardant les anciens maillages affichés jusqu'au remplacement.</summary>
        public void RestyleAll()
        {
            for (int i = 0; i < _active.Count; i++) Enqueue(_active[i]);
            foreach (KeyValuePair<Vector2Int, VoxelColumnData> kv in _columns) if (kv.Value.Ready) Expand(kv.Value);
            _queue.Sort(VoxelSort.EntryDesc);
        }

        public void Dispose()
        {
            for (int i = 0; i < _building.Count; i++) { VoxelBuildSlot s = _building[i]; _builder.Abort(ref s.Build); }
            for (int i = 0; i < _uploading.Count; i++) { VoxelUploadSlot s = _uploading[i]; _builder.Discard(ref s.Upload); }
            _building.Clear();
            _uploading.Clear();
            _workers.Dispose();
        }
        #endregion

        #region Colonnes
        private void Scan()
        {
            _scanDirty = false;
            int r = _rOuter;
            int u = r + _s.unloadMarginChunks;
            float inner2 = _rInner * _rInner;
            float innerKeep = Mathf.Max(0f, _rInner - 1f);
            float innerKeep2 = innerKeep * innerKeep;
            var c2 = new Vector2Int(_center.x, _center.z);

            _missing.Clear();
            for (int dz = -r; dz <= r; dz++)
            for (int dx = -r; dx <= r; dx++)
            {
                int d2 = dx * dx + dz * dz;
                if (d2 > r * r || d2 < inner2) continue;
                var coord = new Vector2Int(c2.x + dx, c2.y + dz);
                if (!_columns.ContainsKey(coord)) _missing.Add(new VoxelColumnRequest { Coord = coord, Priority = d2 });
            }
            _missing.Sort(VoxelSort.ColumnDesc);

            for (int i = _active.Count - 1; i >= 0; i--)
            {
                VoxelChunkEntry e = _active[i];
                int dx = e.Coord.x - c2.x, dz = e.Coord.z - c2.y;
                int d2 = dx * dx + dz * dz;
                if (d2 > u * u || (_rInner > 1f && d2 < innerKeep2)) ReleaseEntry(e, i);
            }
            _tmpColumns.Clear();
            foreach (KeyValuePair<Vector2Int, VoxelColumnData> kv in _columns)
            {
                int dx = kv.Key.x - c2.x, dz = kv.Key.y - c2.y;
                int d2 = dx * dx + dz * dz;
                bool drop = d2 > u * u || (_rInner > 1f && d2 < innerKeep2);
                if (!drop) continue;
                if (kv.Value.Ready) { if (kv.Value.ActiveChunks == 0) _tmpColumns.Add(kv.Value); }
                else kv.Value.Cancelled = true;
            }
            for (int i = 0; i < _tmpColumns.Count; i++)
            {
                _columns.Remove(_tmpColumns[i].Coord);
                _columnPool.Push(_tmpColumns[i]);
            }

            int cr = _s.colliderRadiusChunks;
            for (int i = 0; i < _active.Count; i++)
            {
                VoxelChunkEntry e = _active[i];
                e.Priority = EntryPriority(e.Coord);
                if (e.Chunk == null || _baker == null) continue;
                if (InColliderRange(e.Coord, _center, cr)) _baker.Enqueue(e.Chunk);
                else { _baker.Forget(e.Chunk); e.Chunk.InvalidateCollider(); }
            }
            _queue.Sort(VoxelSort.EntryDesc);
        }

        private void PumpColumnRequests()
        {
            int cap = _s.samplerThreads * 2;
            while (_missing.Count > 0 && _workers.Pending < cap)
            {
                Vector2Int coord = _missing[_missing.Count - 1].Coord;
                _missing.RemoveAt(_missing.Count - 1);
                VoxelColumnData data = _columnPool.Count > 0 ? _columnPool.Pop() : new VoxelColumnData();
                data.Reset(coord);
                _columns[coord] = data;
                _workers.Request(data);
            }
        }

        private void CollectColumns()
        {
            while (_workers.TryGetDone(out VoxelColumnData data))
            {
                if (data.Cancelled)
                {
                    if (_columns.TryGetValue(data.Coord, out VoxelColumnData cur) && cur == data) _columns.Remove(data.Coord);
                    _columnPool.Push(data);
                    _scanDirty = true;
                    continue;
                }
                data.Ready = true;
                Expand(data);
                _queue.Sort(VoxelSort.EntryDesc);
            }
        }

        /// <summary>Un chunk par tranche verticale qui croise la surface (marge : terrasses, surplombs, arbres, profondeur des grottes).</summary>
        private void Expand(VoxelColumnData col)
        {
            float vs = _builder.VoxelSize;
            float margin = (_s.overhangAmplitude * 4f + 2f) * vs + _s.terraceStep;
            float below = margin + (_lod == 0 && _s.enableCaves ? _s.caveMaxDepth : 0f);
            float above = margin + (_lod == 0 && _s.enableTrees && col.TreeCount > 0 ? _s.treeHeightMax + 3f : 0f);
            int y0 = Mathf.FloorToInt((col.MinHeight - below) / _chunkSize);
            int y1 = Mathf.FloorToInt((col.MaxHeight + above) / _chunkSize);
            for (int y = y0; y <= y1; y++)
            {
                var coord = new Vector3Int(col.Coord.x, y, col.Coord.y);
                if (_entries.ContainsKey(coord)) continue;
                VoxelChunkEntry e = _entryPool.Count > 0 ? _entryPool.Pop() : new VoxelChunkEntry();
                e.Coord = coord;
                e.Column = col;
                e.Chunk = null;
                e.Built = false;
                e.Queued = false;
                e.Priority = EntryPriority(coord);
                col.ActiveChunks++;
                _entries[coord] = e;
                _active.Add(e);
                Enqueue(e);
            }
        }

        private float EntryPriority(Vector3Int c)
        {
            float dx = c.x - _center.x, dz = c.z - _center.z, dy = c.y - _center.y;
            return dx * dx + dz * dz + dy * dy * 0.25f;
        }

        private static bool InColliderRange(Vector3Int c, Vector3Int o, int r) => Mathf.Abs(c.x - o.x) <= r && Mathf.Abs(c.z - o.z) <= r;
        #endregion

        #region Chunks
        private void Enqueue(VoxelChunkEntry e)
        {
            e.Version = ++_versionCounter;
            if (e.Queued) return;
            e.Queued = true;
            _queue.Add(e);
        }

        private void ReleaseEntry(VoxelChunkEntry e, int activeIndex)
        {
            if (e.Chunk != null)
            {
                _baker?.Forget(e.Chunk);
                _pool.ReturnChunk(e.Chunk);
                e.Chunk = null;
            }
            if (e.Queued) { _queue.Remove(e); e.Queued = false; }
            e.Column.ActiveChunks--;
            e.Column = null;
            e.Version = -1;
            _entries.Remove(e.Coord);
            int last = _active.Count - 1;
            _active[activeIndex] = _active[last];
            _active.RemoveAt(last);
            _entryPool.Push(e);
        }

        private bool WantsSkirt(Vector3Int c)
        {
            if (_lod > 0) return true;
            if (!_edgeSkirts) return false;
            float dx = c.x - _center.x, dz = c.z - _center.z;
            float edge = _rOuter - 1.5f;
            return dx * dx + dz * dz >= edge * edge;
        }

        private void ScheduleBuilds()
        {
            int max = _s.maxJobsInFlight;
            while (_queue.Count > 0 && _building.Count < max && _uploading.Count < max * 2)
            {
                VoxelChunkEntry e = _queue[_queue.Count - 1];
                _queue.RemoveAt(_queue.Count - 1);
                e.Queued = false;
                _building.Add(new VoxelBuildSlot { Entry = e, Build = _builder.Begin(e.Coord, e.Column, e.Version, WantsSkirt(e.Coord)) });
            }
        }

        private void PollBuilds()
        {
            for (int i = _building.Count - 1; i >= 0; i--)
            {
                VoxelBuildSlot s = _building[i];
                if (!s.Build.Handle.IsCompleted) continue;
                _building.RemoveAt(i);
                if (s.Entry.Version != s.Build.Version) { _builder.Abort(ref s.Build); continue; }
                _uploading.Add(new VoxelUploadSlot { Entry = s.Entry, Version = s.Build.Version, Upload = _builder.BeginUpload(ref s.Build) });
            }
        }

        private void ApplyUploads()
        {
            long start = Stopwatch.GetTimestamp();
            double budgetTicks = _s.applyBudgetMs * 0.001 * Stopwatch.Frequency;
            int applied = 0;
            for (int i = _uploading.Count - 1; i >= 0; i--)
            {
                VoxelUploadSlot s = _uploading[i];
                if (!s.Upload.Empty && !s.Upload.Handle.IsCompleted) continue;
                if (applied > 0 && Stopwatch.GetTimestamp() - start > budgetTicks) break;
                _uploading.RemoveAt(i);

                VoxelChunkEntry e = s.Entry;
                if (e.Version != s.Version) { _builder.Discard(ref s.Upload); continue; }

                if (s.Upload.Empty)
                {
                    if (e.Chunk != null) { _baker?.Forget(e.Chunk); _pool.ReturnChunk(e.Chunk); e.Chunk = null; }
                    _builder.Discard(ref s.Upload);
                }
                else
                {
                    if (e.Chunk == null)
                    {
                        e.Chunk = _pool.RentChunk();
                        e.Chunk.Place(e.Coord, _builder.ChunkOrigin(e.Coord) + new Vector3(0f, _yOffset, 0f));
                    }
                    else _baker?.Forget(e.Chunk);
                    e.Chunk.InvalidateCollider();
                    _builder.End(ref s.Upload, e.Chunk);
                    e.Chunk.Show();
                    if (_baker != null && InColliderRange(e.Coord, _center, _s.colliderRadiusChunks)) _baker.Enqueue(e.Chunk);
                }
                e.Built = true;
                applied++;
            }
        }
        #endregion

        /// <summary>Tous les chunks du rayon sont maillés et les colliders proches cuits (LOD 0).</summary>
        public bool IsAreaReady(Vector3 worldPosition, int radiusChunks)
        {
            int cx = Mathf.FloorToInt(worldPosition.x / _chunkSize), cz = Mathf.FloorToInt(worldPosition.z / _chunkSize);
            var here = new Vector3Int(cx, 0, cz);
            int cr = _s.colliderRadiusChunks;
            for (int dz = -radiusChunks; dz <= radiusChunks; dz++)
            for (int dx = -radiusChunks; dx <= radiusChunks; dx++)
                if (!_columns.TryGetValue(new Vector2Int(cx + dx, cz + dz), out VoxelColumnData col) || !col.Ready) return false;
            for (int i = 0; i < _active.Count; i++)
            {
                VoxelChunkEntry e = _active[i];
                if (Mathf.Abs(e.Coord.x - cx) > radiusChunks || Mathf.Abs(e.Coord.z - cz) > radiusChunks) continue;
                if (!e.Built || e.Queued) return false;
                if (e.Chunk != null && InColliderRange(e.Coord, here, cr) && !e.Chunk.ColliderReady) return false;
            }
            return true;
        }
    }
}
