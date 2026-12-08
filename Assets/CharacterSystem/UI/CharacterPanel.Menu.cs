using UnityEngine;

namespace WorldEncounter.Characters
{
    public sealed partial class CharacterPanel
    {
        private void DrawMenu()
        {
            Fill(new Rect(18, 123, 1224, 478), Ink);
            GUI.Label(new Rect(32, 132, 340, 32), "Personnage", heading);
            if (GUI.Button(new Rect(816, 135, 117, 28), "Sauvegarder"))
                Report(character.Save(savePath), "Personnage sauvegardé.");
            if (GUI.Button(new Rect(941, 135, 108, 28), "Charger"))
                Report(character.Load(savePath), "Personnage chargé.");
            if (GUI.Button(new Rect(1057, 135, 91, 28), "Niveau +1"))
            {
                character.LevelUp();
                Report(Result.Success, "Niveau " + state.Level + " atteint.");
            }
            if (GUI.Button(new Rect(1156, 135, 74, 28), "Fermer")) Toggle();

            DrawEquipment();
            DrawInventory();
            DrawSkillTree();
        }

        private void DrawEquipment()
        {
            GUI.Label(new Rect(32, 179, 280, 24), "Équipement", heading);
            ItemInstance selected = state.Inventory[selectedItem];
            for (int i = 0; i < Slots.Length; i++)
            {
                EquipmentSlot slot = Slots[i];
                ItemInstance item = state.Equipment[slot];
                Rect area = new Rect(34, 208 + i * 32, 303, 28);
                string name = character.Item(item?.DefinitionId)?.DisplayName ?? "Vide";
                Color original = GUI.backgroundColor;
                if (selected != null && !movingItem && state.Equipment.Accepts(selected.DefinitionId, slot))
                    GUI.backgroundColor = Accent;

                if (GUI.Button(area, SlotName(slot) + "   ·   " + name))
                {
                    if (selected != null && !movingItem)
                    {
                        Result result = character.Equip(selectedItem, slot);
                        if (result == Result.Success) selectedItem = -1;
                        Report(result, name == "Vide" ? "Objet équipé." : "Équipement remplacé.");
                    }
                    else if (!movingItem) Report(character.Unequip(slot), "Objet rangé dans le sac.");
                }

                GUI.backgroundColor = original;
            }

            GUI.Label(new Rect(32, 411, 300, 25), "Statistiques", heading);
            var view = new Rect(34, 442, 304, 140);
            var content = new Rect(0, 0, 281, Mathf.Max(138, character.Definition.Stats.Count * 21));
            statsScroll = GUI.BeginScrollView(view, statsScroll, content);
            int index = 0;
            foreach (StatDefinition stat in character.Definition.Stats)
            {
                if (stat == null) continue;
                float y = index++ * 21;
                GUI.Label(new Rect(1, y, 222, 20), stat.DisplayName, text);
                GUI.Label(new Rect(223, y, 56, 20), stat.Format(state.Stats.Get(stat.Id)), text);
            }
            GUI.EndScrollView();
        }

        private void DrawInventory()
        {
            GUI.Label(new Rect(365, 179, 370, 24), "Inventaire", heading);
            var view = new Rect(365, 207, 362, 263);
            int rows = (state.Inventory.Capacity + 1) / 2;
            var content = new Rect(0, 0, 341, Mathf.Max(259, rows * 39));
            inventoryScroll = GUI.BeginScrollView(view, inventoryScroll, content);
            for (int i = 0; i < state.Inventory.Capacity; i++)
            {
                ItemInstance entry = state.Inventory[i];
                ItemDefinition item = character.Item(entry?.DefinitionId);
                Rect area = new Rect(i % 2 * 170, i / 2 * 39, 165, 35);
                Color original = GUI.backgroundColor;
                if (i == selectedItem) GUI.backgroundColor = Accent;
                string caption = item == null ? "—" : item.DisplayName + (entry.Quantity > 1 ? " ×" + entry.Quantity : "");
                if (GUI.Button(area, caption))
                {
                    if (movingItem && selectedItem != i)
                    {
                        Report(character.MoveItem(selectedItem, i), "Inventaire réorganisé.");
                        selectedItem = -1;
                        movingItem = false;
                    }
                    else
                    {
                        selectedItem = item == null || i == selectedItem ? -1 : i;
                        movingItem = false;
                    }
                }
                GUI.backgroundColor = original;
            }
            GUI.EndScrollView();

            ItemDefinition selection = character.Item(state.Inventory[selectedItem]?.DefinitionId);
            if (selection == null)
            {
                GUI.Label(new Rect(365, 481, 360, 43), "Choisir un objet, puis un emplacement. Cliquer sur un équipement seul pour le ranger.", wrap);
                return;
            }

            GUI.Label(new Rect(365, 477, 360, 56), selection.Description, wrap);
            if (GUI.Button(new Rect(365, 543, 168, 28), movingItem ? "Annuler le déplacement" : "Déplacer / empiler"))
                movingItem = !movingItem;
            if (GUI.Button(new Rect(543, 543, 173, 28), "Annuler la sélection"))
            {
                movingItem = false;
                selectedItem = -1;
            }
        }

        private void DrawSkillTree()
        {
            GUI.Label(new Rect(750, 179, 272, 25), "Arbre de compétences", heading);
            GUI.Label(new Rect(1048, 181, 178, 25), state.SkillTree.Points + " point(s)", text);
            if (character.Definition.Trees.Count == 0) return;

            SkillTreeDefinition tree = character.Definition.Trees[selectedTree];
            if (tree == null) return;
            if (character.Definition.Trees.Count > 1 &&
                GUI.Button(new Rect(752, 210, 233, 23), tree.DisplayName + "   ›"))
            {
                selectedTree = (selectedTree + 1) % character.Definition.Trees.Count;
                selectedNode = null;
            }

            var graph = new Rect(753, 242, 471, 197);
            Fill(graph, new Color(0.10f, 0.15f, 0.19f));
            foreach (SkillNodeDefinition node in tree.Nodes)
            {
                if (node == null) continue;
                foreach (SkillRequirement parent in node.Prerequisites)
                    if (parent.node != null) DrawLine(NodeCenter(graph, parent.node), NodeCenter(graph, node));
            }

            SkillNodeDefinition selection = null;
            foreach (SkillNodeDefinition node in tree.Nodes)
            {
                if (node == null) continue;
                Vector2 position = NodeCenter(graph, node);
                Rect area = new Rect(position.x - 65, position.y - 20, 130, 40);
                Color original = GUI.backgroundColor;
                if (selectedNode == node.Id) GUI.backgroundColor = Accent;
                int rank = state.SkillTree.Rank(node.Id);
                if (GUI.Button(area, node.DisplayName + "\n" + rank + "/" + node.MaxRank)) selectedNode = node.Id;
                if (selectedNode == node.Id) selection = node;
                GUI.backgroundColor = original;
            }

            if (selection != null)
            {
                GUI.Label(new Rect(751, 447, 476, 45), selection.Description, wrap);
                if (selection.Prerequisites.Count > 0)
                {
                    string requirements = "";
                    foreach (SkillRequirement requirement in selection.Prerequisites)
                        if (requirement.node != null)
                        {
                            if (requirements.Length > 0) requirements += selection.AnyPrerequisite ? " ou " : " et ";
                            requirements += requirement.node.DisplayName + " " + requirement.rank;
                        }
                    GUI.Label(new Rect(751, 490, 473, 38), "Prérequis  " + requirements, wrap);
                }
                if (GUI.Button(new Rect(751, 543, 148, 28), "Acheter · " + selection.Cost + " pt"))
                    Report(character.Unlock(selection.Id), selection.DisplayName + " · rang " + state.SkillTree.Rank(selection.Id));
                if (GUI.Button(new Rect(908, 543, 143, 28), "Rembourser 1 rang"))
                    Report(character.RefundRank(selection.Id), "Rang remboursé.");
            }
            if (GUI.Button(new Rect(1060, 543, 164, 28), "Rembourser l’arbre"))
            {
                character.RefundAll();
                Report(Result.Success, "Tous les points dépensés ont été rendus.");
            }
        }

        private static Vector2 NodeCenter(Rect graph, SkillNodeDefinition node) =>
            new Vector2(graph.x + 68 + (graph.width - 136) * Mathf.Clamp01(node.Position.x),
                graph.y + 23 + (graph.height - 46) * Mathf.Clamp01(node.Position.y));

        private static void DrawLine(Vector2 from, Vector2 to)
        {
            Matrix4x4 original = GUI.matrix;
            Vector2 difference = to - from;
            float angle = Mathf.Atan2(difference.y, difference.x) * Mathf.Rad2Deg;
            GUI.matrix = original * Matrix4x4.TRS(from, Quaternion.Euler(0f, 0f, angle), Vector3.one);
            Fill(new Rect(0f, -1f, difference.magnitude, 2f), new Color(0.29f, 0.55f, 0.55f));
            GUI.matrix = original;
        }

        private static string SlotName(EquipmentSlot slot) => slot switch
        {
            EquipmentSlot.Head => "Casque",
            EquipmentSlot.Chest => "Armure",
            EquipmentSlot.Gloves => "Gants",
            EquipmentSlot.Boots => "Bottes",
            EquipmentSlot.MainHandLeft => "Main gauche",
            EquipmentSlot.MainHandRight => "Main droite",
            _ => slot.ToString()
        };
    }
}
