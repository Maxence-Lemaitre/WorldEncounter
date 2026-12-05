using EasyTerrain.Procedural;
using UnityEngine;

namespace EasyTerrain.Water
{
    /// <summary>
    /// Surface d'eau infinie du monde procédural : un grand plan à la hauteur de la mer qui suit la cible,
    /// calé sur une grille pour que les vagues ne "glissent" pas quand on avance.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ProceduralWaterSurface : MonoBehaviour
    {
        #region Réglages
        [SerializeField] private ProceduralTerrainStreamer streamer;
        [Tooltip("Matériau d'eau (shader EasyTerrain/ProceduralWater).")]
        [SerializeField] private Material waterMaterial;
        [Tooltip("Demi-côté du plan en mètres. 0 = automatique : couvre toute la distance d'affichage du terrain.")]
        [SerializeField] private float halfSize = 0f;
        [Tooltip("Décalage vertical par rapport au niveau de la mer (m), pour éviter le scintillement avec le sable.")]
        [SerializeField] private float heightOffset = 0f;
        #endregion

        private Transform _plane;
        private Transform _followed;

        private void Start()
        {
            if (streamer == null) streamer = FindAnyObjectByType<ProceduralTerrainStreamer>();
            if (streamer == null || streamer.Settings == null)
            {
                Debug.LogError("[ProceduralWaterSurface] Aucun ProceduralTerrainStreamer ou réglages introuvables.", this);
                enabled = false;
                return;
            }

            float radius = halfSize > 0f
                ? halfSize
                : (streamer.Settings.viewDistanceChunks + 1) * streamer.Settings.chunkSize * 1.5f;

            var go = new GameObject("WaterPlane");
            go.transform.SetParent(transform, false);
            go.hideFlags = HideFlags.DontSave;
            var mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = BuildQuad(radius);
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = waterMaterial;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            _plane = go.transform;
        }

        private void LateUpdate()
        {
            if (_plane == null) return;
            if (_followed == null) _followed = streamer.Target != null ? streamer.Target : (Camera.main != null ? Camera.main.transform : null);

            Vector3 p = _followed != null ? _followed.position : Vector3.zero;
            const float grid = 32f;
            float x = Mathf.Round(p.x / grid) * grid, z = Mathf.Round(p.z / grid) * grid;
            float y = streamer.Settings.seaLevel * streamer.Settings.worldHeight + heightOffset;
            _plane.position = new Vector3(x, y, z);
        }

        private static Mesh BuildQuad(float r)
        {
            var mesh = new Mesh { name = "WaterQuad" };
            mesh.vertices = new[] { new Vector3(-r, 0, -r), new Vector3(-r, 0, r), new Vector3(r, 0, r), new Vector3(r, 0, -r) };
            mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            mesh.normals = new[] { Vector3.up, Vector3.up, Vector3.up, Vector3.up };
            mesh.bounds = new Bounds(Vector3.zero, new Vector3(r * 2f, 4f, r * 2f));
            return mesh;
        }
    }
}
