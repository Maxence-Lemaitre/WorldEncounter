using System.Collections.Generic;
using Unity.Jobs;
using UnityEngine;

namespace EasyTerrain.Voxel
{
    /// <summary>Cuit le maillage de collision dans un job (Physics.BakeMesh). Un chunk à la fois : au plus un collider par image.</summary>
    public sealed class VoxelColliderBaker
    {
        private struct BakeJob : IJob
        {
            public EntityId MeshId;
            public void Execute() => Physics.BakeMesh(MeshId, false);
        }

        private readonly List<VoxelChunk> _pending = new List<VoxelChunk>(16);
        private VoxelChunk _current;
        private JobHandle _handle;

        public int Pending => _pending.Count + (_current != null ? 1 : 0);

        public void Enqueue(VoxelChunk chunk)
        {
            if (chunk.ColliderQueued || chunk.ColliderReady) return;
            chunk.ColliderQueued = true;
            _pending.Add(chunk);
        }

        /// <summary>Retire le chunk de la file (avant de modifier son maillage ou de le recycler).</summary>
        public void Forget(VoxelChunk chunk)
        {
            if (_current == chunk)
            {
                _handle.Complete();
                _current = null;
            }
            else if (chunk.ColliderQueued)
            {
                _pending.Remove(chunk);
            }
            chunk.ColliderQueued = false;
        }

        public void Tick()
        {
            if (_current != null && _handle.IsCompleted)
            {
                _handle.Complete();
                VoxelChunk c = _current;
                _current = null;
                c.ColliderQueued = false;
                if (c.gameObject.activeSelf) c.EnableCollider();
            }
            if (_current != null) return;

            while (_pending.Count > 0)
            {
                VoxelChunk c = _pending[0];
                _pending.RemoveAt(0);
                if (c == null || !c.gameObject.activeSelf || c.Mesh.vertexCount == 0) { if (c != null) c.ColliderQueued = false; continue; }
                _current = c;
                _handle = new BakeJob { MeshId = c.Mesh.GetEntityId() }.Schedule();
                JobHandle.ScheduleBatchedJobs();
                return;
            }
        }

        public void Dispose()
        {
            if (_current != null) { _handle.Complete(); _current.ColliderQueued = false; _current = null; }
            for (int i = 0; i < _pending.Count; i++) if (_pending[i] != null) _pending[i].ColliderQueued = false;
            _pending.Clear();
        }
    }
}
