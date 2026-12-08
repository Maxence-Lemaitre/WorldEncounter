using UnityEngine;

namespace WorldEncounter.Characters
{
    [CreateAssetMenu(menuName = "WorldEncounter/Personnage/Objet")]
    public class ItemDefinition : Definition
    {
        [SerializeField] private Sprite icon;
        [SerializeField] private ItemRarity rarity;
        [Min(1), SerializeField] private int stackLimit = 1;
        [SerializeField] private GameObject visualPrefab;

        public Sprite Icon => icon;
        public ItemRarity Rarity => rarity;
        public virtual int StackLimit => Mathf.Max(1, stackLimit);
        public GameObject VisualPrefab => visualPrefab;
    }
}
