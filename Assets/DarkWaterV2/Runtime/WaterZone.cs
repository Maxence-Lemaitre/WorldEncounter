using System.Collections.Generic;
using UnityEngine;

namespace DarkWater
{
    /// <summary>
    /// Zone d'eau locale : change couleur, vase, lueur, écume et hauteur des vagues dans un volume
    /// (boîte ou ellipse, orientée selon la rotation Y de l'objet). Les bords sont adoucis.
    /// Utilisation : marais, lac maudit, mare de sang, eaux spectrales...
    /// Les zones se superposent (priorité la plus haute par-dessus). 8 zones actives max (les plus proches de la caméra).
    /// </summary>
    [ExecuteAlways, DisallowMultipleComponent]
    public sealed class WaterZone : MonoBehaviour
    {
        public enum ZoneShape { Box, Ellipse }

        private static readonly List<WaterZone> ActiveZones = new List<WaterZone>(16);
        public static IReadOnlyList<WaterZone> Active => ActiveZones;

        [Header("Forme")]
        [SerializeField] private ZoneShape shape = ZoneShape.Ellipse;
        [Tooltip("Taille complète en mètres (X, Z).")]
        [SerializeField] private Vector2 size = new Vector2(80f, 80f);
        [Tooltip("Largeur du bord adouci, en fraction de la zone (0.05 = net, 1 = dégradé jusqu'au centre).")]
        [SerializeField, Range(0.02f, 1f)] private float blend = 0.35f;
        [SerializeField] private int priority = 0;
        [Tooltip("0 = zone éteinte, 1 = pleine. Utile pour faire apparaître une malédiction (voir FadeTo).")]
        [SerializeField, Range(0f, 1f)] private float intensity = 1f;

        [Header("Eau")]
        [SerializeField] private Color shallowColor = new Color(0.13f, 0.15f, 0.06f, 1f);
        [SerializeField] private Color deepColor = new Color(0.02f, 0.035f, 0.015f, 1f);
        [Tooltip("Vase : 0 = eau claire, 1 = opaque.")]
        [SerializeField, Range(0f, 1f)] private float murk = 0.8f;
        [SerializeField, Min(0f)] private float foamMultiplier = 0.7f;
        [Tooltip("Multiplie la hauteur des vagues (0.3 = presque plat).")]
        [SerializeField, Min(0f)] private float waveScale = 0.35f;

        [Header("Lueur")]
        [SerializeField] private Color glowColor = new Color(0.45f, 1f, 0.25f, 1f);
        [SerializeField, Min(0f)] private float glowIntensity = 0.9f;

        private float _fadeFrom, _fadeTo, _fadeDuration, _fadeElapsed;
        private bool _fading;

        public float Intensity { get => intensity; set => intensity = Mathf.Clamp01(value); }
        public int Priority => priority;

        public void FadeTo(float target, float seconds)
        {
            if (seconds <= 0.01f) { intensity = Mathf.Clamp01(target); _fading = false; return; }
            _fadeFrom = intensity; _fadeTo = Mathf.Clamp01(target);
            _fadeDuration = seconds; _fadeElapsed = 0f; _fading = true;
        }

        private void OnEnable() { if (!ActiveZones.Contains(this)) ActiveZones.Add(this); }
        private void OnDisable() { ActiveZones.Remove(this); }

        private void Update()
        {
            if (!_fading || !Application.isPlaying) return;
            _fadeElapsed += Time.deltaTime;
            intensity = Mathf.Lerp(_fadeFrom, _fadeTo, Mathf.SmoothStep(0f, 1f, _fadeElapsed / _fadeDuration));
            if (_fadeElapsed >= _fadeDuration) _fading = false;
        }

        // ------------------------------------------------------------------ données pour le shader

        public void Pack(int index, Vector4[] shapeArr, Vector4[] paramArr, Vector4[] shallowArr,
                         Vector4[] deepArr, Vector4[] miscArr, Vector4[] glowArr)
        {
            Vector3 p = transform.position;
            float yaw = transform.eulerAngles.y * Mathf.Deg2Rad;
            shapeArr[index] = new Vector4(p.x, p.z, Mathf.Max(size.x * 0.5f, 0.01f), Mathf.Max(size.y * 0.5f, 0.01f));
            paramArr[index] = new Vector4(Mathf.Cos(yaw), Mathf.Sin(yaw), blend, shape == ZoneShape.Ellipse ? 1f : 0f);
            shallowArr[index] = shallowColor;
            deepArr[index] = deepColor;
            miscArr[index] = new Vector4(1f / (1f + murk * 8f), foamMultiplier, waveScale, intensity);
            Vector3 g = new Vector3(glowColor.r, glowColor.g, glowColor.b) * glowIntensity;
            glowArr[index] = new Vector4(g.x, g.y, g.z, 0f);
        }

        /// <summary>Même formule que ZoneInfluence du shader (pour la flottaison). 0..1.</summary>
        public float Influence(float x, float z)
        {
            Vector3 p = transform.position;
            float yaw = transform.eulerAngles.y * Mathf.Deg2Rad;
            float c = Mathf.Cos(yaw), s = Mathf.Sin(yaw);
            float dx = x - p.x, dz = z - p.z;
            float lx = (dx * c - dz * s) / Mathf.Max(size.x * 0.5f, 0.01f);
            float lz = (dx * s + dz * c) / Mathf.Max(size.y * 0.5f, 0.01f);
            float dist = shape == ZoneShape.Ellipse ? Mathf.Sqrt(lx * lx + lz * lz) : Mathf.Max(Mathf.Abs(lx), Mathf.Abs(lz));
            float w = Mathf.Clamp01((1f - dist) / Mathf.Max(blend, 1e-3f));
            return w * w * (3f - 2f * w) * intensity;
        }

        public float WaveScale => waveScale;

        // ------------------------------------------------------------------ presets (clic droit sur le composant)

        [ContextMenu("Preset : Marais maudit")]
        private void PresetSwamp()
        {
            shallowColor = new Color(0.13f, 0.15f, 0.06f, 1f); deepColor = new Color(0.02f, 0.035f, 0.015f, 1f);
            murk = 0.85f; foamMultiplier = 0.6f; waveScale = 0.3f;
            glowColor = new Color(0.45f, 1f, 0.25f, 1f); glowIntensity = 0.9f;
        }

        [ContextMenu("Preset : Lac maudit")]
        private void PresetCursedLake()
        {
            shallowColor = new Color(0.05f, 0.08f, 0.12f, 1f); deepColor = new Color(0.004f, 0.008f, 0.02f, 1f);
            murk = 0.35f; foamMultiplier = 0.8f; waveScale = 0.6f;
            glowColor = new Color(0.4f, 0.5f, 1f, 1f); glowIntensity = 0.7f;
        }

        [ContextMenu("Preset : Eaux spectrales")]
        private void PresetSpectral()
        {
            shallowColor = new Color(0.03f, 0.12f, 0.16f, 1f); deepColor = new Color(0.002f, 0.006f, 0.02f, 1f);
            murk = 0.1f; foamMultiplier = 0.8f; waveScale = 0.8f;
            glowColor = new Color(0.25f, 0.85f, 1f, 1f); glowIntensity = 2.2f;
        }

        [ContextMenu("Preset : Mare de sang")]
        private void PresetBlood()
        {
            shallowColor = new Color(0.22f, 0.02f, 0.02f, 1f); deepColor = new Color(0.06f, 0.003f, 0.005f, 1f);
            murk = 0.7f; foamMultiplier = 0.5f; waveScale = 0.35f;
            glowColor = new Color(1f, 0.1f, 0.05f, 1f); glowIntensity = 0.5f;
        }

        [ContextMenu("Preset : Eau toxique")]
        private void PresetToxic()
        {
            shallowColor = new Color(0.12f, 0.22f, 0.04f, 1f); deepColor = new Color(0.03f, 0.07f, 0.01f, 1f);
            murk = 0.6f; foamMultiplier = 1.2f; waveScale = 0.5f;
            glowColor = new Color(0.6f, 1f, 0.1f, 1f); glowIntensity = 1.6f;
        }

#if UNITY_EDITOR
        private void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(shallowColor.r + 0.2f, shallowColor.g + 0.4f, shallowColor.b + 0.2f, 0.9f);
            Matrix4x4 old = Gizmos.matrix;
            Gizmos.matrix = Matrix4x4.TRS(transform.position, Quaternion.Euler(0f, transform.eulerAngles.y, 0f), Vector3.one);
            if (shape == ZoneShape.Box) Gizmos.DrawWireCube(Vector3.zero, new Vector3(size.x, 0.2f, size.y));
            else
            {
                const int seg = 48;
                Vector3 prev = new Vector3(size.x * 0.5f, 0f, 0f);
                for (int i = 1; i <= seg; i++)
                {
                    float a = i * Mathf.PI * 2f / seg;
                    Vector3 next = new Vector3(Mathf.Cos(a) * size.x * 0.5f, 0f, Mathf.Sin(a) * size.y * 0.5f);
                    Gizmos.DrawLine(prev, next);
                    prev = next;
                }
            }
            Gizmos.matrix = old;
        }
#endif
    }
}
