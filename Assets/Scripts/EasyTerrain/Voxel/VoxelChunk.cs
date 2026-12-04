using UnityEngine;

namespace EasyTerrain.Voxel
{
    /// <summary>Un chunk affiché : MeshFilter + MeshRenderer (+ MeshCollider près du joueur). Références mises en cache une fois.</summary>
    [DisallowMultipleComponent]
    public sealed class VoxelChunk : MonoBehaviour
    {
        private MeshFilter _filter;
        private MeshRenderer _renderer;
        private MeshCollider _collider;
        private Mesh _mesh;

        public Mesh Mesh => _mesh;
        public Vector3Int Coord { get; private set; }
        /// <summary>Le MeshCollider utilise la version actuelle du maillage (cuite par VoxelColliderBaker).</summary>
        public bool ColliderReady { get; private set; }
        /// <summary>Un collider est en file de cuisson pour ce chunk.</summary>
        public bool ColliderQueued { get; set; }

        public void Initialize(Material material)
        {
            _filter = gameObject.AddComponent<MeshFilter>();
            _renderer = gameObject.AddComponent<MeshRenderer>();
            _renderer.sharedMaterial = material;
            _renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            _mesh = new Mesh { name = "VoxelChunkMesh" };
            _mesh.MarkDynamic();
            _filter.sharedMesh = _mesh;
            gameObject.SetActive(false);
        }

        public void Place(Vector3Int coord, Vector3 worldOrigin)
        {
            Coord = coord;
            transform.position = worldOrigin;
        }

        public void Show() => gameObject.SetActive(true);

        public void Hide()
        {
            InvalidateCollider();
            ColliderQueued = false;
            gameObject.SetActive(false);
        }

        /// <summary>À appeler avant de modifier le maillage : le collider cuit n'est plus valable.</summary>
        public void InvalidateCollider()
        {
            ColliderReady = false;
            if (_collider != null)
            {
                _collider.enabled = false;
                _collider.sharedMesh = null;
            }
        }

        /// <summary>Branche le collider sur le maillage déjà cuit (Physics.BakeMesh) : pas de cuisson sur le thread principal.</summary>
        public void EnableCollider()
        {
            if (_collider == null) _collider = gameObject.AddComponent<MeshCollider>();
            _collider.sharedMesh = _mesh;
            _collider.enabled = true;
            ColliderReady = true;
        }

        public void Release()
        {
            if (_mesh != null) Destroy(_mesh);
            Destroy(gameObject);
        }
    }
}
