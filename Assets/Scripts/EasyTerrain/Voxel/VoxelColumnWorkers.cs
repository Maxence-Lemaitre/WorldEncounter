using System;
using System.Collections.Concurrent;
using System.Threading;
using EasyTerrain.Procedural;

namespace EasyTerrain.Voxel
{
    /// <summary>
    /// Threads dédiés à l'échantillonnage des colonnes (pas de Task : aucune allocation par requête).
    /// Request() depuis le thread principal ; TryGetDone() renvoie les colonnes terminées.
    /// </summary>
    public sealed class VoxelColumnWorkers : IDisposable
    {
        private readonly ConcurrentQueue<VoxelColumnData> _requests = new ConcurrentQueue<VoxelColumnData>();
        private readonly ConcurrentQueue<VoxelColumnData> _done = new ConcurrentQueue<VoxelColumnData>();
        private readonly SemaphoreSlim _signal = new SemaphoreSlim(0);
        private readonly Thread[] _threads;
        private readonly float _voxelSize;
        private readonly VoxelWorldSettings _settings;
        private readonly bool _withTrees;
        private volatile bool _running = true;

        public VoxelColumnWorkers(WorldModel model, float voxelSize, int threadCount, VoxelWorldSettings settings, bool withTrees)
        {
            _voxelSize = voxelSize;
            _settings = settings;
            _withTrees = withTrees;
            _threads = new Thread[threadCount];
            for (int i = 0; i < threadCount; i++)
            {
                var sampler = new VoxelColumnSampler(model);
                _threads[i] = new Thread(() => Run(sampler)) { IsBackground = true, Name = "VoxelColumnWorker" + i, Priority = ThreadPriority.BelowNormal };
                _threads[i].Start();
            }
        }

        public int Pending => _requests.Count;

        public void Request(VoxelColumnData data)
        {
            _requests.Enqueue(data);
            _signal.Release();
        }

        public bool TryGetDone(out VoxelColumnData data) => _done.TryDequeue(out data);

        private void Run(VoxelColumnSampler sampler)
        {
            while (_running)
            {
                _signal.Wait();
                if (!_running) break;
                if (!_requests.TryDequeue(out VoxelColumnData data)) continue;
                if (!data.Cancelled) sampler.Fill(data, _voxelSize, _settings, _withTrees);
                _done.Enqueue(data);
            }
        }

        public void Dispose()
        {
            _running = false;
            _signal.Release(_threads.Length);
            for (int i = 0; i < _threads.Length; i++) _threads[i].Join(200);
        }
    }
}
