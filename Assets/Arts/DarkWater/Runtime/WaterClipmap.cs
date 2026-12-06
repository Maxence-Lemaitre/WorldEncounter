using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace DarkWater
{
    /// <summary>
    /// Océan infini : anneaux de mailles de plus en plus larges centrés sur la caméra.
    ///
    ///   niveau 7  ┌───────────────────────────┐   maille 64 m, portée ~2 km
    ///             │  niveau 6 ... niveau 1    │
    ///             │      ┌─────────┐          │
    ///             │      │ niveau 0│          │   maille 0.5 m, portée 16 m
    ///             │      └─────────┘          │
    ///             └───────────────────────────┘
    ///
    /// Chaque niveau est calé sur sa propre taille de maille (pas de glissement des vertices).
    /// Pense à régler la Far Clip Plane de la caméra à 3000+ pour voir l'horizon.
    /// </summary>
    [ExecuteAlways, DisallowMultipleComponent]
    [RequireComponent(typeof(WaterSurface))]
    public sealed class WaterClipmap : MonoBehaviour
    {
        private const int CellsPerSide = 64;

        [SerializeField, Range(3, 9)] private int levelCount = 8;
        [SerializeField, Min(0.1f)] private float baseCellSize = 0.5f;
        [Tooltip("Caméra suivie. Vide = Camera.main (et la caméra de la Scene view hors Play).")]
        [SerializeField] private Camera followCamera;

        private readonly List<GameObject> _levels = new List<GameObject>();
        private readonly List<MeshRenderer> _renderers = new List<MeshRenderer>();
        private Mesh _fullMesh;
        private Mesh _holeMesh;
        private WaterSurface _surface;

        private void OnEnable()
        {
            _surface = GetComponent<WaterSurface>();
            Rebuild();
        }

        private void OnDisable() => Cleanup();

        private void OnValidate()
        {
            if (isActiveAndEnabled) { Cleanup(); Rebuild(); }
        }

        private void Rebuild()
        {
            Cleanup();
            _fullMesh = BuildMesh(false);
            _holeMesh = BuildMesh(true);
            for (int i = 0; i < levelCount; i++)
            {
                var go = new GameObject("WaterLevel_" + i) { hideFlags = HideFlags.HideAndDontSave };
                go.transform.SetParent(transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = i == 0 ? _fullMesh : _holeMesh;
                var mr = go.AddComponent<MeshRenderer>();
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = false;
                mr.lightProbeUsage = LightProbeUsage.Off;
                mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
                _levels.Add(go);
                _renderers.Add(mr);
            }
        }

        private void Cleanup()
        {
            for (int i = 0; i < _levels.Count; i++) DestroySafe(_levels[i]);
            _levels.Clear();
            _renderers.Clear();
            DestroySafe(_fullMesh); _fullMesh = null;
            DestroySafe(_holeMesh); _holeMesh = null;
        }

        private static void DestroySafe(Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) Destroy(o); else DestroyImmediate(o);
        }

        private Camera ResolveCamera()
        {
            if (followCamera != null) return followCamera;
#if UNITY_EDITOR
            if (!Application.isPlaying)
            {
                SceneView sv = SceneView.lastActiveSceneView;
                if (sv != null && sv.camera != null) return sv.camera;
            }
#endif
            return Camera.main;
        }

        private void LateUpdate()
        {
            if (_levels.Count == 0) return;
            Camera cam = ResolveCamera();
            Vector3 camPos = cam != null ? cam.transform.position : transform.position;
            Material mat = _surface != null ? _surface.RuntimeMaterial : null;
            float y = transform.position.y;

            for (int i = 0; i < _levels.Count; i++)
            {
                float cell = baseCellSize * (1 << i);
                float x = Mathf.Round(camPos.x / cell) * cell;
                float z = Mathf.Round(camPos.z / cell) * cell;
                Transform t = _levels[i].transform;
                t.position = new Vector3(x, y, z);
                t.localScale = new Vector3(cell, 1f, cell);
                _renderers[i].sharedMaterial = mat;
            }
        }

        /// <summary>
        /// Grille de CellsPerSide x CellsPerSide mailles, en "unités de maille" (le transform applique l'échelle).
        /// Avec hole = true, on retire le centre (recouvert par le niveau plus fin, avec 1 maille de recouvrement).
        /// </summary>
        private static Mesh BuildMesh(bool hole)
        {
            int n = CellsPerSide;
            int vn = n + 1;
            var verts = new Vector3[vn * vn];
            for (int z = 0; z < vn; z++)
                for (int x = 0; x < vn; x++)
                    verts[z * vn + x] = new Vector3(x - n * 0.5f, 0f, z - n * 0.5f);

            float halfHole = n * 0.25f - 1f;
            var tris = new List<int>(n * n * 6);
            for (int z = 0; z < n; z++)
            {
                for (int x = 0; x < n; x++)
                {
                    if (hole)
                    {
                        float cx = x + 0.5f - n * 0.5f;
                        float cz = z + 0.5f - n * 0.5f;
                        if (Mathf.Abs(cx) < halfHole && Mathf.Abs(cz) < halfHole) continue;
                    }
                    int i0 = z * vn + x, i1 = i0 + 1, i2 = i0 + vn, i3 = i2 + 1;
                    tris.Add(i0); tris.Add(i2); tris.Add(i1);
                    tris.Add(i1); tris.Add(i2); tris.Add(i3);
                }
            }

            var mesh = new Mesh { name = hole ? "WaterClipmapRing" : "WaterClipmapFull", hideFlags = HideFlags.HideAndDontSave };
            mesh.vertices = verts;
            mesh.SetTriangles(tris, 0);
            // Grande hauteur : le déplacement vertical des vagues se fait dans le shader.
            mesh.bounds = new Bounds(Vector3.zero, new Vector3(n, 200f, n));
            return mesh;
        }
    }
}
