using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using Stopwatch = System.Diagnostics.Stopwatch;

namespace EasyTerrain.Procedural
{
    /// <summary>
    /// Monde infini : charge des chunks de terrain autour d'une cible (le joueur) et décharge les chunks lointains.
    ///
    /// ProceduralTerrainStreamer
    /// ├── WorldModel      relief, climat, biomes        (pur calcul, thread-safe)
    /// ├── ChunkBuilder    calcule un chunk en arrière-plan (tableaux seulement)
    /// └── Pool de Terrain réutilisés, remplis image par image avec un budget en millisecondes
    ///
    /// Cycle d'un chunk :  File d'attente ─> Calcul (thread) ─> Prêt ─> Application (thread principal) ─> Actif ─> Déchargé (pool)
    /// Chaque chunk est calculé depuis les coordonnées MONDE : les bords de deux chunks voisins sont identiques.
    ///
    /// Optimisations de rendu (anneaux autour du joueur, en chunks) :
    ///   anneau collider    : TerrainCollider actif seulement tout près
    ///   anneau ombres      : le terrain ne projette d'ombre que tout près
    ///   anneau végétation  : arbres, feuillage et herbe générés seulement jusqu'à la distance d'affichage
    ///   précision du relief: pixel error croissant avec la distance
    ///   palette locale     : 4 textures par chunk = une seule passe de rendu
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-50)]
    public sealed class ProceduralTerrainStreamer : MonoBehaviour
    {
        [Tooltip("Matériau de l'eau douce (rivières et lacs), shader EasyTerrain/ProceduralWater. Vide = pas d'eau douce visible.")]
        [SerializeField] private Material freshWaterMaterial;

        #region Types internes
        private enum ChunkState { Building, Built, Applying, Active }

        private sealed class TerrainChunkView
        {
            public GameObject Go;
            public Terrain Terrain;
            public TerrainData Data;
            public TerrainCollider Collider;
            public ulong PaletteKey = ulong.MaxValue;               // palette de textures actuellement sur ce TerrainData
            public bool HasTrees, HasDetails;                       // ce TerrainData contient de la végétation à effacer avant réutilisation
            public bool ColliderOn, ShadowsOn = true;
            public UnityEngine.Rendering.ShadowCastingMode ShadowMode;   // mode d'ombre d'origine du terrain
            public float PixelError = -1f;
            public GameObject WaterGo;                              // eau douce du chunk (enfant du terrain)
            public Mesh WaterMesh;
        }

        private sealed class ChunkEntry
        {
            public Vector2Int Coord;
            public ChunkState State;
            public int Version;
            public ChunkBuildResult Result;
            public TerrainChunkView View;
            public bool Visible;
            public int Stage, DetailCursor;
            public bool JobInFlight;        // un calcul est en cours pour ce chunk
            public bool JobVegetation;      // ce calcul inclut la végétation
            public bool Upgrading;          // le chunk est déjà actif : on lui ajoute seulement la végétation
            public bool HasVegetation;      // la végétation du chunk est en place
        }

        private readonly struct JobResult
        {
            public readonly Vector2Int Coord;
            public readonly int Version;
            public readonly ChunkBuildResult Result;
            public readonly bool Ok;
            public JobResult(Vector2Int coord, int version, ChunkBuildResult result, bool ok) { Coord = coord; Version = version; Result = result; Ok = ok; }
        }

        private struct QueueItem { public Vector2Int Coord; public int Dist2; public bool Vegetation; public bool Upgrade; }
        #endregion

        #region Réglages
        [Header("Monde")]
        [SerializeField] private ProceduralWorldSettings settings;
        [Tooltip("Le joueur ou la caméra. Vide = Camera.main.")]
        [SerializeField] private Transform target;
        [SerializeField] private bool generateOnStart = true;

        public ProceduralWorldSettings Settings => settings;
        public Transform Target => target;
        [Tooltip("Coché : une graine différente à chaque lancement (le monde change à chaque Play). Décoché : la graine du ProceduralWorldSettings.")]
        [SerializeField] private bool randomSeedEachPlay = true;
        #endregion

        #region État
        private const int MaxColliderBakesPerFrame = 1;       // un collider activé = un calcul de physique : un seul par image
        private const float UpgradePenalty = 10000f;          // les nouveaux chunks passent avant les ajouts de végétation

        /// <summary>Graine réellement utilisée par le monde en cours.</summary>
        public int CurrentSeed { get; private set; }

        private WorldModel _model;
        private ChunkBuilder _builder;
        private CancellationTokenSource _cts;
        private ConcurrentQueue<JobResult> _finished;
        private readonly Dictionary<Vector2Int, ChunkEntry> _entries = new Dictionary<Vector2Int, ChunkEntry>();
        private readonly List<ChunkEntry> _toApply = new List<ChunkEntry>();
        private readonly List<QueueItem> _queue = new List<QueueItem>(256);
        private readonly List<Vector2Int> _scratchKeys = new List<Vector2Int>(256);
        private readonly Stack<TerrainChunkView> _freeViews = new Stack<TerrainChunkView>();
        private readonly Dictionary<ulong, TerrainLayer[]> _paletteCache = new Dictionary<ulong, TerrainLayer[]>();
        private static readonly Comparison<QueueItem> ByDistance = (a, b) => a.Dist2.CompareTo(b.Dist2);

        private int[,] _emptyDetail;
        private Vector2Int _center = new Vector2Int(int.MinValue, int.MinValue);
        private int _queueHead, _running, _nextVersion;
        private int _vegR2, _shadowR2, _colliderBakes;
        private bool _initialized, _wantsVegetation, _ringsDirty;
        #endregion

        #region API publique
        public event Action<Vector2Int> ChunkActivated;
        public event Action<Vector2Int> ChunkDeactivated;

        public WorldModel Model => _model;
        public int ActiveChunkCount { get; private set; }

        /// <summary>Travail restant (calculs en cours ou en attente + chunks à envoyer au terrain) : utile pour un écran de chargement.</summary>
        public int PendingWork => (_queue.Count - _queueHead) + _running + _toApply.Count;

        /// <summary>Altitude (m) en un point du monde, sans attendre le chunk : utile pour placer le joueur, un village, un donjon.</summary>
        public float SampleHeight(double worldX, double worldZ) => _model != null ? _model.SampleHeightMeters(worldX, worldZ) : 0f;

        /// <summary>Biome dominant en un point du monde (difficulté, quêtes, ambiance).</summary>
        public BiomeDefinition GetBiomeAt(double worldX, double worldZ) => _model != null ? _model.GetBiomeAt(worldX, worldZ) : null;

        public bool IsChunkActive(Vector2Int coord) => _entries.TryGetValue(coord, out ChunkEntry e) && e.State == ChunkState.Active;

        /// <summary>Vrai quand tous les chunks dans "radiusChunks" autour de la position sont prêts (attendre avant de lâcher le joueur).</summary>
        /// <summary>
        /// Cherche en spirale, autour de "from", un point sur terre ferme (au moins "minAboveSea" m au-dessus de la mer, hors eau
        /// douce). Le calcul ne génère aucun chunk. Faux si rien n'est trouvé dans "maxRadius" mètres.
        /// </summary>
        public bool TryFindDryLand(Vector3 from, float minAboveSea, float maxRadius, out Vector3 position)
        {
            position = from;
            if (_model == null) return false;
            const float step = 40f;
            if (_model.IsDryLand(from.x, from.z, minAboveSea)) return true;
            for (float r = step; r <= maxRadius; r += step)
            {
                int samples = Mathf.Max(8, Mathf.CeilToInt(2f * Mathf.PI * r / step));
                for (int i = 0; i < samples; i++)
                {
                    float a = i * Mathf.PI * 2f / samples;
                    double x = from.x + Mathf.Cos(a) * r, z = from.z + Mathf.Sin(a) * r;
                    if (!_model.IsDryLand(x, z, minAboveSea)) continue;
                    position = new Vector3((float)x, from.y, (float)z);
                    return true;
                }
            }
            return false;
        }

        public bool IsAreaReady(Vector3 worldPosition, int radiusChunks = 1)
        {
            if (!_initialized) return false;
            Vector2Int c = WorldToChunk(worldPosition);
            for (int dz = -radiusChunks; dz <= radiusChunks; dz++)
                for (int dx = -radiusChunks; dx <= radiusChunks; dx++)
                    if (!IsChunkActive(new Vector2Int(c.x + dx, c.y + dz))) return false;
            return true;
        }

        public Vector2Int WorldToChunk(Vector3 p)
        {
            float s = settings.chunkSize;
            return new Vector2Int(Mathf.FloorToInt(p.x / s), Mathf.FloorToInt(p.z / s));
        }

        /// <summary>Recalcule tout le monde (après un changement de graine ou de réglage).</summary>
        [ContextMenu("Régénérer tout")]
        public void RegenerateAll()
        {
            if (!Application.isPlaying) return;
            Shutdown();
            Initialize();
        }
        #endregion

        #region Cycle de vie Unity
        private void Start()
        {
            if (generateOnStart) Initialize();
            if (settings != null && settings.distanceFog && GetComponent<ProceduralDistanceFog>() == null)
                gameObject.AddComponent<ProceduralDistanceFog>().Configure(settings);
        }

        private void OnDestroy() => Shutdown();

        private void Update()
        {
            if (!_initialized) return;
            _colliderBakes = 0;

            Vector2Int center = WorldToChunk(target != null ? target.position : transform.position);
            if (center != _center) { _center = center; Refresh(); }

            CollectFinishedJobs();
            StartJobs();
            ApplyWithinBudget();
            UpdateRings();
        }
        #endregion

        #region Initialisation
        private void Initialize()
        {
            if (settings == null) { Debug.LogError("[EasyTerrain.Procedural] Aucun ProceduralWorldSettings assigné.", this); return; }
            if (target == null && Camera.main != null) target = Camera.main.transform;
            if (target == null) Debug.LogWarning("[EasyTerrain.Procedural] Pas de cible : le monde se charge autour de ce GameObject.", this);

            int seed = randomSeedEachPlay ? new System.Random(System.Environment.TickCount ^ System.Guid.NewGuid().GetHashCode()).Next(1, int.MaxValue) : settings.seed;
            _model = new WorldModel(settings, seed);
            CurrentSeed = seed;
            Debug.Log("[EasyTerrain.Procedural] Graine du monde : " + seed, this);
            _builder = new ChunkBuilder(_model);
            _cts = new CancellationTokenSource();
            _finished = new ConcurrentQueue<JobResult>();
            _running = 0;
            _center = new Vector2Int(int.MinValue, int.MinValue);

            int vegRadius = Mathf.Min(settings.VegetationRadiusChunks, settings.viewDistanceChunks);
            _vegR2 = vegRadius * vegRadius;
            _shadowR2 = settings.shadowRadiusChunks * settings.shadowRadiusChunks;
            _wantsVegetation = _model.WantsVegetation;
            _emptyDetail = new int[_model.DetailRes, _model.DetailRes];
            _paletteCache.Clear();
            _ringsDirty = true;

            _initialized = true;
        }

        private void Shutdown()
        {
            if (!_initialized) return;
            _initialized = false;

            _cts?.Cancel();                     // les calculs en cours s'arrêtent à la prochaine ligne
            _cts?.Dispose();
            _cts = null;
            foreach (ChunkEntry e in _entries.Values)
                if (e.View != null) DestroyView(e.View);
            while (_freeViews.Count > 0) DestroyView(_freeViews.Pop());

            _entries.Clear(); _toApply.Clear(); _queue.Clear(); _queueHead = 0;
            _paletteCache.Clear();
            ActiveChunkCount = 0;
        }

        private static void DestroyView(TerrainChunkView v)
        {
            if (v.WaterMesh != null) Destroy(v.WaterMesh);
            if (v.Go != null) Destroy(v.Go);
            if (v.Data != null) Destroy(v.Data);
        }
        #endregion

        #region Streaming
        private bool InVegetationRange(Vector2Int c)
        {
            int dx = c.x - _center.x, dz = c.y - _center.y;
            return dx * dx + dz * dz <= _vegR2;
        }

        /// <summary>Un chunk actif sans végétation qui entre dans l'anneau de végétation doit recevoir ses arbres et son herbe.</summary>
        private bool NeedsUpgrade(ChunkEntry e) =>
            _wantsVegetation && e.State == ChunkState.Active && !e.HasVegetation && !e.JobInFlight && !e.Upgrading;

        /// <summary>Appelé quand la cible change de chunk : décharge ce qui est trop loin, prépare la file des chunks à charger.</summary>
        private void Refresh()
        {
            int radius = settings.viewDistanceChunks;
            int keep = radius + settings.unloadMarginChunks;
            int keep2 = keep * keep;

            _scratchKeys.Clear();
            foreach (KeyValuePair<Vector2Int, ChunkEntry> kv in _entries)
            {
                int dx = kv.Key.x - _center.x, dz = kv.Key.y - _center.y;
                if (dx * dx + dz * dz > keep2) _scratchKeys.Add(kv.Key);
            }
            for (int i = 0; i < _scratchKeys.Count; i++) Unload(_entries[_scratchKeys[i]]);

            _queue.Clear(); _queueHead = 0;
            int r2 = radius * radius;
            for (int dz = -radius; dz <= radius; dz++)
            {
                for (int dx = -radius; dx <= radius; dx++)
                {
                    int d2 = dx * dx + dz * dz;
                    if (d2 > r2) continue;
                    var c = new Vector2Int(_center.x + dx, _center.y + dz);
                    bool inVegetation = _wantsVegetation && d2 <= _vegR2;

                    if (_entries.TryGetValue(c, out ChunkEntry existing))
                    {
                        if (inVegetation && NeedsUpgrade(existing))
                            _queue.Add(new QueueItem { Coord = c, Dist2 = d2, Vegetation = true, Upgrade = true });
                        continue;
                    }
                    _queue.Add(new QueueItem { Coord = c, Dist2 = d2, Vegetation = inVegetation });
                }
            }
            _queue.Sort(ByDistance);
            _ringsDirty = true;
        }

        private void StartJobs()
        {
            int max = settings.maxParallelJobs;
            while (_running < max && _queueHead < _queue.Count)
            {
                QueueItem item = _queue[_queueHead++];
                Vector2Int c = item.Coord;
                ChunkEntry entry;

                if (item.Upgrade)
                {
                    if (!_entries.TryGetValue(c, out entry) || !NeedsUpgrade(entry)) continue;
                    entry.Upgrading = true;
                }
                else
                {
                    if (_entries.ContainsKey(c)) continue;
                    entry = new ChunkEntry { Coord = c, State = ChunkState.Building };
                    _entries[c] = entry;
                }

                entry.Version = ++_nextVersion;
                entry.JobInFlight = true;
                entry.JobVegetation = item.Vegetation;
                _running++;

                ChunkBuilder builder = _builder;
                ConcurrentQueue<JobResult> queue = _finished;
                CancellationToken token = _cts.Token;
                ChunkBuildResult buffers = builder.Rent();
                int version = entry.Version;
                bool vegetation = item.Vegetation;

                Task.Run(() =>
                {
                    try
                    {
                        builder.Build(buffers, c, vegetation, token);
                        queue.Enqueue(new JobResult(c, version, buffers, true));
                    }
                    catch (OperationCanceledException)
                    {
                        queue.Enqueue(new JobResult(c, version, buffers, false));
                    }
                    catch (Exception ex)
                    {
                        Debug.LogException(ex);
                        queue.Enqueue(new JobResult(c, version, buffers, false));
                    }
                });
            }
        }

        private void CollectFinishedJobs()
        {
            while (_finished.TryDequeue(out JobResult jr))
            {
                _running--;
                bool known = _entries.TryGetValue(jr.Coord, out ChunkEntry e) && e.Version == jr.Version && e.JobInFlight;

                if (!jr.Ok || !known)
                {
                    if (jr.Result != null) jr.Result.Owner.Return(jr.Result);
                    if (known)
                    {
                        e.JobInFlight = false;
                        if (e.Upgrading) e.Upgrading = false;          // ajout de végétation raté : le chunk reste actif tel quel
                        else _entries.Remove(jr.Coord);                // échec : sera redemandé au prochain Refresh
                    }
                    continue;
                }

                e.JobInFlight = false;
                e.Result = jr.Result;
                if (e.Upgrading) { e.Stage = 2; e.DetailCursor = 0; }  // relief et textures déjà en place : on saute aux arbres
                else e.State = ChunkState.Built;
                _toApply.Add(e);
            }
        }

        private void Unload(ChunkEntry e)
        {
            _toApply.Remove(e);
            if (e.Result != null) { e.Result.Owner.Return(e.Result); e.Result = null; }

            bool wasVisible = e.Visible;
            if (e.State == ChunkState.Active && wasVisible) { ActiveChunkCount--; }
            if (e.View != null)
            {
                if (e.View.ColliderOn) { e.View.Collider.enabled = false; e.View.ColliderOn = false; }
                e.View.Go.SetActive(false);
                _freeViews.Push(e.View);
                e.View = null;
            }
            e.Visible = false;
            _entries.Remove(e.Coord);                          // un calcul encore en cours sera ignoré (version inconnue)

            if (wasVisible)
            {
                RelinkAround(e.Coord);
                ChunkDeactivated?.Invoke(e.Coord);
            }
        }
        #endregion

        #region Application sur le thread principal
        private void ApplyWithinBudget()
        {
            if (_toApply.Count == 0) return;

            var sw = Stopwatch.StartNew();
            double budget = settings.applyBudgetMs;
            do
            {
                ChunkEntry e = NextToApply();
                if (e == null) return;
                if (e.State == ChunkState.Built) e.State = ChunkState.Applying;
                if (ApplyStep(e)) _toApply.Remove(e);
            }
            while (_toApply.Count > 0 && sw.Elapsed.TotalMilliseconds < budget);
        }

        private ChunkEntry NextToApply()
        {
            ChunkEntry best = null; float bestScore = float.MaxValue;
            for (int i = 0; i < _toApply.Count; i++)
            {
                ChunkEntry c = _toApply[i];
                int dx = c.Coord.x - _center.x, dz = c.Coord.y - _center.y;
                float score = dx * dx + dz * dz + (c.Upgrading ? UpgradePenalty : 0f);
                if (score < bestScore) { bestScore = score; best = c; }
            }
            return best;
        }

        /// <summary>Une étape (relief, textures, arbres, une couche d'herbe...) par appel : le coût est réparti sur plusieurs images.</summary>
        private bool ApplyStep(ChunkEntry e)
        {
            ChunkBuildResult r = e.Result;
            switch (e.Stage)
            {
                case 0:
                    e.View = RentView();
                    e.View.Go.name = "Chunk " + e.Coord.x + "_" + e.Coord.y;
                    e.View.Go.transform.position = new Vector3(e.Coord.x * settings.chunkSize, 0f, e.Coord.y * settings.chunkSize);
                    e.View.Data.SetHeights(0, 0, r.Heights);
                    ApplyWater(e.View, r);
                    e.Stage = 1;
                    return false;

                case 1:
                    ApplyTextures(e.View, r);
                    e.Stage = 2;
                    return false;

                case 2:
                    ApplyTrees(e, r);
                    e.Stage = 3;
                    e.DetailCursor = 0;
                    return false;

                case 3:
                    if (ApplyDetailStep(e, r)) e.Stage = 4;
                    return false;

                default:
                    if (e.Upgrading)
                    {
                        // Chunk déjà visible : seule la végétation vient d'arriver.
                        e.Upgrading = false;
                        e.HasVegetation = true;
                    }
                    else
                    {
                        e.HasVegetation = e.JobVegetation || !_wantsVegetation;
                        ApplyRing(e, true);                              // collider / ombres / précision AVANT l'activation : un seul calcul physique
                        // Le terrain n'est montré qu'une fois complet : pas d'arbres ou d'herbe d'un ancien chunk qui clignotent.
                        e.View.Go.SetActive(true);
                        e.Visible = true;
                        RelinkAround(e.Coord);
                        e.State = ChunkState.Active;
                        ActiveChunkCount++;
                        ChunkActivated?.Invoke(e.Coord);

                        // Le joueur a pu se rapprocher pendant le calcul : on complète la végétation si besoin.
                        if (InVegetationRange(e.Coord) && NeedsUpgrade(e))
                            _queue.Add(new QueueItem { Coord = e.Coord, Dist2 = 0, Vegetation = true, Upgrade = true });
                    }
                    r.Owner.Return(r);
                    e.Result = null;
                    return true;
            }
        }

        /// <summary>Texture du chunk : palette locale (4 couches max) puis alphamaps. Le tableau de couches n'est changé que si la palette change.</summary>
        private void ApplyTextures(TerrainChunkView v, ChunkBuildResult r)
        {
            if (_model.Layers.Length == 0) return;

            if (v.PaletteKey != r.PaletteKey)
            {
                if (!_model.UsePalette)
                {
                    v.Data.terrainLayers = _model.Layers;
                }
                else
                {
                    if (!_paletteCache.TryGetValue(r.PaletteKey, out TerrainLayer[] layers))
                    {
                        layers = new TerrainLayer[r.Palette.Length];
                        for (int k = 0; k < layers.Length; k++) layers[k] = _model.Layers[r.Palette[k]];
                        _paletteCache[r.PaletteKey] = layers;
                    }
                    v.Data.terrainLayers = layers;                       // avant SetAlphamaps : le nombre de canaux doit correspondre
                }
                v.PaletteKey = r.PaletteKey;
            }
            v.Data.SetAlphamaps(0, 0, r.Packed);
        }

        private void ApplyTrees(ChunkEntry e, ChunkBuildResult r)
        {
            if (!_model.GenerateTrees || _model.TreePrototypes.Length == 0) return;
            TerrainChunkView v = e.View;

            if (e.JobVegetation)
            {
                v.Data.SetTreeInstances(r.TreeArray, false);             // y déjà normalisé : pas de recalage sur le relief
                v.HasTrees = r.TreeArray.Length > 0;
            }
            else if (v.HasTrees)
            {
                v.Data.SetTreeInstances(Array.Empty<TreeInstance>(), false);   // vue recyclée : efface les arbres de l'ancien chunk
                v.HasTrees = false;
            }
        }

        /// <summary>Une couche d'herbe par appel. Renvoie vrai quand toutes les couches sont traitées.</summary>
        private bool ApplyDetailStep(ChunkEntry e, ChunkBuildResult r)
        {
            TerrainChunkView v = e.View;
            if (!_model.GenerateDetails || _model.DetailPrototypes.Length == 0) return true;
            if (!e.JobVegetation && !v.HasDetails) return true;           // rien à poser, rien à effacer

            if (e.DetailCursor >= r.Details.Length)
            {
                v.HasDetails = e.JobVegetation;
                return true;
            }

            if (e.JobVegetation) v.Data.SetDetailLayer(0, 0, e.DetailCursor, r.Details[e.DetailCursor]);
            else v.Data.SetDetailLayer(0, 0, e.DetailCursor, _emptyDetail);   // vue recyclée : efface l'herbe de l'ancien chunk
            e.DetailCursor++;
            return false;
        }

        private TerrainChunkView RentView()
        {
            if (_freeViews.Count > 0) return _freeViews.Pop();

            var data = new TerrainData { name = "ProceduralChunk" };
            data.heightmapResolution = _model.HeightRes;                 // avant "size"
            data.alphamapResolution = _model.AlphaRes;
            data.baseMapResolution = settings.baseMapResolution;
            data.SetDetailResolution(_model.DetailRes, _model.DetailPerPatch);
            data.size = new Vector3(_model.ChunkSize, _model.WorldHeight, _model.ChunkSize);
            data.treePrototypes = _model.TreePrototypes;
            data.detailPrototypes = _model.DetailPrototypes;
            // Les couches (terrainLayers) sont posées chunk par chunk : voir ApplyTextures.

            GameObject go = Terrain.CreateTerrainGameObject(data);       // Terrain + TerrainCollider
            go.transform.SetParent(transform, true);
            go.SetActive(false);

            Terrain t = go.GetComponent<Terrain>();
            t.drawInstanced = true;
            t.allowAutoConnect = false;                                  // les voisins sont reliés à la main (RelinkAround)
            t.basemapDistance = settings.basemapDistance;
            t.treeDistance = settings.treeDistance;
            t.treeBillboardDistance = settings.treeBillboardDistance;
            t.treeCrossFadeLength = settings.treeCrossFadeLength;
            t.treeMaximumFullLODCount = settings.maxFullLodTrees;
            t.detailObjectDistance = settings.detailObjectDistance;
            t.detailObjectDensity = settings.detailObjectDensity;
            if (settings.disableReflectionProbes) t.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
            if (settings.terrainMaterial != null) t.materialTemplate = settings.terrainMaterial;

            TerrainCollider collider = go.GetComponent<TerrainCollider>();
            if (collider != null) collider.enabled = false;              // activé seulement près du joueur (voir ApplyRing)

            return new TerrainChunkView
            {
                Go = go, Terrain = t, Data = data, Collider = collider,
                ShadowMode = t.shadowCastingMode,
                ShadowsOn = t.shadowCastingMode != UnityEngine.Rendering.ShadowCastingMode.Off
            };
        }

        /// <summary>Pose (ou masque) le maillage d'eau douce du chunk : rivières et lacs.</summary>
        private void ApplyWater(TerrainChunkView v, ChunkBuildResult r)
        {
            if (freshWaterMaterial == null || !r.HasWater)
            {
                if (v.WaterGo != null) v.WaterGo.SetActive(false);
                return;
            }
            if (v.WaterGo == null)
            {
                v.WaterGo = new GameObject("Water");
                v.WaterGo.transform.SetParent(v.Go.transform, false);
                v.WaterMesh = new Mesh { name = "ChunkWater", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
                v.WaterMesh.MarkDynamic();
                v.WaterGo.AddComponent<MeshFilter>().sharedMesh = v.WaterMesh;
                var mr = v.WaterGo.AddComponent<MeshRenderer>();
                mr.sharedMaterial = freshWaterMaterial;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
            }
            Mesh m = v.WaterMesh;
            m.Clear();
            m.SetVertices(r.WaterVertices, 0, r.WaterVertexCount);
            m.SetColors(r.WaterColors, 0, r.WaterVertexCount);
            m.SetIndices(r.WaterIndices, 0, r.WaterIndexCount, MeshTopology.Triangles, 0, false);
            float cs = _model.ChunkSize, wh = _model.WorldHeight;
            m.bounds = new Bounds(new Vector3(cs * 0.5f, wh * 0.5f, cs * 0.5f), new Vector3(cs, wh, cs));
            v.WaterGo.SetActive(true);
        }

        /// <summary>Relie un chunk et ses 4 voisins visibles (LOD et normales sans couture).</summary>
        private void RelinkAround(Vector2Int c)
        {
            Relink(c);
            Relink(new Vector2Int(c.x - 1, c.y));
            Relink(new Vector2Int(c.x + 1, c.y));
            Relink(new Vector2Int(c.x, c.y - 1));
            Relink(new Vector2Int(c.x, c.y + 1));
        }

        private void Relink(Vector2Int c)
        {
            if (!_entries.TryGetValue(c, out ChunkEntry e) || !e.Visible || e.View == null) return;
            e.View.Terrain.SetNeighbors(
                VisibleTerrain(new Vector2Int(c.x - 1, c.y)),   // gauche
                VisibleTerrain(new Vector2Int(c.x, c.y + 1)),   // haut
                VisibleTerrain(new Vector2Int(c.x + 1, c.y)),   // droite
                VisibleTerrain(new Vector2Int(c.x, c.y - 1)));  // bas
        }

        private Terrain VisibleTerrain(Vector2Int c) =>
            _entries.TryGetValue(c, out ChunkEntry e) && e.Visible && e.View != null ? e.View.Terrain : null;
        #endregion

        #region Anneaux de qualité (collider, ombres, précision du relief)
        /// <summary>Quand la cible change de chunk, réapplique les anneaux aux chunks actifs. Les colliders sont activés au compte-gouttes.</summary>
        private void UpdateRings()
        {
            if (!_ringsDirty) return;
            _ringsDirty = false;
            foreach (ChunkEntry e in _entries.Values)
                if (e.Visible && e.View != null) ApplyRing(e, false);
        }

        private void ApplyRing(ChunkEntry e, bool initial)
        {
            TerrainChunkView v = e.View;
            int dx = e.Coord.x - _center.x, dz = e.Coord.y - _center.y;
            int d2 = dx * dx + dz * dz;

            // Collider : hystérésis d'un chunk pour ne pas activer / couper en boucle à la frontière.
            if (v.Collider != null)
            {
                int colR = settings.colliderRadiusChunks;
                bool wantCollider = v.ColliderOn ? d2 <= (colR + 1) * (colR + 1) : d2 <= colR * colR;
                if (wantCollider != v.ColliderOn)
                {
                    if (!wantCollider || initial || _colliderBakes < MaxColliderBakesPerFrame)
                    {
                        v.Collider.enabled = wantCollider;
                        v.ColliderOn = wantCollider;
                        if (wantCollider) _colliderBakes++;
                    }
                    else
                    {
                        _ringsDirty = true;                              // pas de budget ce tour-ci : on réessaie à l'image suivante
                    }
                }
            }

            // Ombres projetées par le terrain : seulement près du joueur.
            bool wantShadows = d2 <= _shadowR2;
            if (wantShadows != v.ShadowsOn)
            {
                v.Terrain.shadowCastingMode = wantShadows ? v.ShadowMode : UnityEngine.Rendering.ShadowCastingMode.Off;
                v.ShadowsOn = wantShadows;
            }

            // Précision du relief : fine près du joueur, grossière au loin.
            float near = settings.qualityNearChunks;
            float t = Mathf.Clamp01((Mathf.Sqrt(d2) - near) / Mathf.Max(1f, settings.viewDistanceChunks - near));
            float pixelError = Mathf.Lerp(settings.heightmapPixelError, settings.farPixelError, t);
            if (Mathf.Abs(pixelError - v.PixelError) > 0.25f)
            {
                v.Terrain.heightmapPixelError = pixelError;
                v.PixelError = pixelError;
            }
        }
        #endregion

        #region Debug
        private void OnDrawGizmosSelected()
        {
            if (!Application.isPlaying || settings == null) return;
            float s = settings.chunkSize;
            foreach (ChunkEntry e in _entries.Values)
            {
                Gizmos.color = e.State == ChunkState.Active ? (e.HasVegetation ? new Color(0.3f, 1f, 0.4f, 0.6f) : new Color(0.6f, 0.9f, 0.5f, 0.35f))
                             : e.State == ChunkState.Building ? new Color(1f, 0.8f, 0.2f, 0.6f)
                             : new Color(0.3f, 0.7f, 1f, 0.6f);
                Gizmos.DrawWireCube(new Vector3((e.Coord.x + 0.5f) * s, 0f, (e.Coord.y + 0.5f) * s), new Vector3(s, 1f, s));
            }
        }
        #endregion
    }
}
