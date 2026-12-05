using UnityEngine;

namespace EasyTerrain.Procedural
{
    public enum BiomeRarity { Commun = 0, PeuCommun = 1, Rare = 2, Epique = 3, Legendaire = 4 }

    /// <summary>Forme de relief proposée par ApplyPreset.</summary>
    public enum ReliefStyle { Hills = 0, Mountains = 1, Plateaus = 2, Dunes = 3 }

    /// <summary>
    /// Un biome du monde : où il apparaît (climat + rareté), quel relief il donne, et quel EasyTerrainProfile
    /// décrit ses textures, arbres et herbe.
    ///
    /// BiomeDefinition
    /// ├── climat   (température / humidité) -> où il pousse
    /// ├── rareté   (seuil global)           -> à quel point il est rare
    /// ├── relief   (décalage, amplitude)    -> forme du terrain
    /// └── profile  (EasyTerrainProfile)     -> couches, arbres, herbe (outil EasyTerrain)
    /// </summary>
    [CreateAssetMenu(menuName = "Easy Terrain/Procedural/Biome", fileName = "Biome")]
    public sealed class BiomeDefinition : ScriptableObject
    {
        public string displayName = "Biome";
        public BiomeRarity rarity = BiomeRarity.Commun;

        [Header("Climat (0 = froid / sec, 1 = chaud / humide)")]
        public Vector2 temperatureRange = new Vector2(0.3f, 0.7f);
        public Vector2 humidityRange = new Vector2(0.3f, 0.7f);
        [Tooltip("Largeur de la transition vers les biomes voisins (en unités de climat).")]
        [Range(0.02f, 0.5f)] public float climateFalloff = 0.12f;

        [Header("Relief")]
        [Tooltip("Décalage d'altitude, en fraction de la hauteur du monde.")]
        [Range(-0.1f, 0.3f)] public float heightOffset = 0f;
        [Tooltip("Multiplie l'amplitude des collines et des montagnes.")]
        [Range(0f, 3f)] public float amplitude = 1f;
        [Tooltip("0 = collines rondes, 1 = crêtes et arêtes.")]
        [Range(0f, 1f)] public float ridgedMix = 0.1f;

        [Tooltip("Style utilisé par ApplyPreset (clic droit sur le composant > Appliquer le préréglage de relief).")]
        public ReliefStyle reliefStyle = ReliefStyle.Hills;

        [Header("Îles côtières")]
        [Tooltip("Coché : ce biome ne dépend pas du climat. Il couvre uniquement les îles générées dans la mer près des côtes (réglages 'Îles côtières' du ProceduralWorldSettings). Un seul biome par monde.")]
        public bool isIslandBiome;

        [Header("Apparence (outil EasyTerrain)")]
        public EasyTerrainProfile profile;

        /// <summary>
        /// Règle heightOffset / amplitude / ridgedMix selon le style, pour un monde de 512 m de haut.
        /// Ne touche ni au climat, ni à la rareté, ni au profil.
        /// </summary>
        public void ApplyPreset(ReliefStyle style)
        {
            reliefStyle = style;
            switch (style)
            {
                case ReliefStyle.Hills:     heightOffset = 0f;    amplitude = 0.55f; ridgedMix = 0.05f; break;
                case ReliefStyle.Mountains: heightOffset = 0.04f; amplitude = 1.0f;  ridgedMix = 0.7f;  break;
                case ReliefStyle.Plateaus:  heightOffset = 0.06f; amplitude = 0.45f; ridgedMix = 0.25f; break;
                case ReliefStyle.Dunes:     heightOffset = 0f;    amplitude = 0.3f;  ridgedMix = 0.15f; break;
            }
        }

        [ContextMenu("Appliquer le préréglage de relief")]
        private void ApplyCurrentPreset() => ApplyPreset(reliefStyle);
    }
}
