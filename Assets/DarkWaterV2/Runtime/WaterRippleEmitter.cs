using System.Collections.Generic;
using UnityEngine;

namespace DarkWater
{
    /// <summary>
    /// Fait des ondulations / sillages / éclaboussures quand cet objet bouge à la surface de l'eau
    /// (joueur, barque, créature, objet qui tombe). Nécessite WaterRipples sur l'Ocean.
    /// </summary>
    public sealed class WaterRippleEmitter : MonoBehaviour
    {
        private static readonly List<WaterRippleEmitter> ActiveEmitters = new List<WaterRippleEmitter>(16);
        public static IReadOnlyList<WaterRippleEmitter> Active => ActiveEmitters;

        [Tooltip("Rayon de l'ondulation en mètres.")]
        [SerializeField, Min(0.05f)] private float radius = 0.8f;
        [Tooltip("Force par m/s de vitesse.")]
        [SerializeField, Min(0f)] private float strengthPerSpeed = 0.06f;
        [Tooltip("Force constante tant que l'objet touche l'eau (bouée, créature immobile qui respire...).")]
        [SerializeField, Min(0f)] private float idleStrength = 0f;
        [Tooltip("L'objet émet seulement si son Y est à moins de cette distance de la surface.")]
        [SerializeField, Min(0.01f)] private float contactHeight = 0.6f;
        [SerializeField, Min(0f)] private float maxStrength = 0.6f;

        private Vector3 _lastPos;
        private bool _hasLast;

        private void OnEnable() { ActiveEmitters.Add(this); _hasLast = false; }
        private void OnDisable() { ActiveEmitters.Remove(this); }

        /// <summary>Appelé une fois par frame par WaterRipples. Retourne false si rien à émettre.</summary>
        public bool TryGetImpulse(WaterSurface water, float deltaTime, out Vector3 position, out float outRadius, out float strength)
        {
            position = transform.position;
            outRadius = radius;
            strength = 0f;

            float speed = 0f;
            if (_hasLast && deltaTime > 1e-4f) speed = (position - _lastPos).magnitude / deltaTime;
            _lastPos = position;
            _hasLast = true;

            float surfaceY = water.SampleHeight(position.x, position.z);
            if (Mathf.Abs(position.y - surfaceY) > contactHeight) return false;

            strength = Mathf.Min(speed * strengthPerSpeed + idleStrength, maxStrength);
            return strength > 0.002f;
        }
    }
}
