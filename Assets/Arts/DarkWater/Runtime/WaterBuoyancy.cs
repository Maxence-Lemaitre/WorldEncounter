using UnityEngine;

namespace DarkWater
{
    /// <summary>
    /// Fait flotter un Rigidbody sur les vagues (mêmes formules que le shader).
    /// Place des points de flottaison (coins d'une barque, bassin d'un personnage...).
    /// Sans point : le pivot de l'objet est utilisé.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public sealed class WaterBuoyancy : MonoBehaviour
    {
        [SerializeField] private Transform[] floatPoints;
        [Tooltip("Accélération vers le haut quand un point est totalement immergé (9.81 = équilibre).")]
        [SerializeField, Min(0f)] private float buoyancy = 18f;
        [Tooltip("Profondeur (m) à laquelle la poussée est maximale.")]
        [SerializeField, Min(0.05f)] private float fullSubmergeDepth = 0.6f;
        [SerializeField, Min(0f)] private float waterLinearDamping = 1.2f;
        [SerializeField, Min(0f)] private float waterAngularDamping = 1.5f;

        private Rigidbody _rb;
        private float _airLinearDamping;
        private float _airAngularDamping;

        /// <summary>Fraction de points sous l'eau (0..1), utile pour le gameplay / les sons.</summary>
        public float SubmergedFraction { get; private set; }

        private void Awake()
        {
            _rb = GetComponent<Rigidbody>();
            _airLinearDamping = _rb.linearDamping;
            _airAngularDamping = _rb.angularDamping;
        }

        private void FixedUpdate()
        {
            WaterSurface water = WaterSurface.Instance;
            if (water == null) return;

            int count = floatPoints != null && floatPoints.Length > 0 ? floatPoints.Length : 1;
            int submerged = 0;
            for (int i = 0; i < count; i++)
            {
                Vector3 p = floatPoints != null && floatPoints.Length > 0 ? floatPoints[i].position : transform.position;
                float depth = water.SampleHeight(p.x, p.z) - p.y;
                if (depth <= 0f) continue;
                submerged++;
                float push = buoyancy * Mathf.Clamp01(depth / fullSubmergeDepth) / count;
                _rb.AddForceAtPosition(Vector3.up * push, p, ForceMode.Acceleration);
            }

            SubmergedFraction = (float)submerged / count;
            _rb.linearDamping = Mathf.Lerp(_airLinearDamping, waterLinearDamping, SubmergedFraction);
            _rb.angularDamping = Mathf.Lerp(_airAngularDamping, waterAngularDamping, SubmergedFraction);
        }
    }
}
