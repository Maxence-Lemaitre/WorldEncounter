using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;

namespace WorldEncounter.Characters
{
    public sealed partial class CharacterPanel : MonoBehaviour
    {
        private static readonly EquipmentSlot[] Slots = (EquipmentSlot[])Enum.GetValues(typeof(EquipmentSlot));
        private static readonly Key[] Shortcuts = { Key.Digit1, Key.Digit2, Key.Digit3, Key.Digit4, Key.Digit5, Key.Digit6, Key.Digit7, Key.Digit8 };
        private static readonly Color Ink = new Color(0.055f, 0.08f, 0.11f, 0.97f);
        private static readonly Color Accent = new Color(0.44f, 0.87f, 0.82f);
        private readonly string[] hotbar = new string[8];
        private CombatSandbox sandbox;
        private Character character;
        private CharacterState state;
        private int selectedItem = -1;
        private int selectedTree;
        private string selectedNode;
        private bool movingItem;
        private Vector2 inventoryScroll, statsScroll;
        private string status;
        private float statusUntil;
        private string savePath;
        private GUIStyle heading, faint, center, text, small, wrap, targetLabel;

        public bool IsOpen { get; private set; }

        public void Initialize(CombatSandbox scene)
        {
            sandbox = scene;
            character = scene.Character;
            savePath = Path.Combine(Application.persistentDataPath, "CombatsAndPlayer", "personnage.json");
            character.StateReplaced += BindState;
            BindState();
        }

        private void OnDestroy()
        {
            if (character != null) character.StateReplaced -= BindState;
            UnbindState();
        }

        private void BindState()
        {
            UnbindState();
            state = character.State;
            selectedItem = -1;
            movingItem = false;
            state.Abilities.AbilityGranted += OnAbilityChanged;
            state.Abilities.AbilityRevoked += OnAbilityChanged;
            state.Equipment.EquipmentChanged += RefreshHotbar;
            state.SkillTree.SkillNodeChanged += OnNodeChanged;
            RefreshHotbar();
        }

        private void UnbindState()
        {
            if (state == null) return;
            state.Abilities.AbilityGranted -= OnAbilityChanged;
            state.Abilities.AbilityRevoked -= OnAbilityChanged;
            state.Equipment.EquipmentChanged -= RefreshHotbar;
            state.SkillTree.SkillNodeChanged -= OnNodeChanged;
        }

        private void OnAbilityChanged(string id) => RefreshHotbar();
        private void OnNodeChanged(string id, int rank) => RefreshHotbar();

        private void RefreshHotbar()
        {
            Array.Clear(hotbar, 0, hotbar.Length);
            var unplaced = new List<string>();
            foreach (string id in state.Abilities.Available)
            {
                if (character.Ability(id) == null) continue;
                int index = state.Abilities.SuggestedSlot(id) - 1;
                if (index >= 0 && index < hotbar.Length && hotbar[index] == null) hotbar[index] = id;
                else unplaced.Add(id);
            }

            foreach (string id in unplaced)
            {
                int index = Array.IndexOf(hotbar, null);
                if (index < 0) break;
                hotbar[index] = id;
            }
        }

        public void Toggle()
        {
            IsOpen = !IsOpen;
            sandbox.SetCursor(IsOpen);
        }

        public void HandleShortcuts(Keyboard keyboard)
        {
            for (int i = 0; i < hotbar.Length; i++)
                if (keyboard[Shortcuts[i]].wasPressedThisFrame) Cast(hotbar[i]);
        }

        private void Cast(string id)
        {
            if (id == null) return;
            AbilityDefinition ability = character.Ability(id);
            Report(character.TryCast(id, character.Caster.Aim(ability)), ability.DisplayName);
        }

        private void Report(Result result, string success)
        {
            status = result switch
            {
                Result.Success => success,
                Result.Full => "Inventaire plein ou pile complète.",
                Result.Empty => "Emplacement vide.",
                Result.Incompatible => "Objet incompatible avec cet emplacement.",
                Result.Requirements => "Prérequis incomplets ou objet unique déjà équipé.",
                Result.Busy => "Action en cours ou personnage hors combat.",
                Result.NotGranted => "Compétence indisponible.",
                Result.Cooldown => "Compétence en recharge.",
                Result.InsufficientResource => "Ressource insuffisante.",
                Result.InvalidTarget => "Visée invalide. Pour la téléportation, viser un sol libre à portée.",
                Result.InsufficientPoints => "Pas assez de points de compétence.",
                Result.MaxRank => "Rang maximum atteint.",
                Result.DependentNode => "Un autre nœud dépend de ce rang.",
                Result.FileMissing => "Aucune sauvegarde de test.",
                Result.InvalidSave => "Sauvegarde incompatible ou endommagée.",
                Result.FileError => "Accès au fichier de sauvegarde impossible.",
                _ => "Action indisponible."
            };
            statusUntil = Time.unscaledTime + 4f;
        }

        private void OnGUI()
        {
            if (state == null) return;
            EnsureStyles();

            if (!IsOpen) DrawTargets();
            Matrix4x4 original = GUI.matrix;
            const float width = 1260f;
            const float height = 730f;
            float scale = Mathf.Min(Screen.width / width, Screen.height / height);
            GUI.matrix = Matrix4x4.TRS(new Vector3((Screen.width - width * scale) * 0.5f,
                (Screen.height - height * scale) * 0.5f, 0f), Quaternion.identity, new Vector3(scale, scale, 1f));

            DrawResources();
            if (IsOpen) DrawMenu();
            else
            {
                GUI.Label(new Rect(610, 346, 40, 38), "+", center);
                GUI.Label(new Rect(22, 107, 1180, 24), "ZQSD / WASD   Déplacement      Souris   Visée      Espace   Saut      Tab / Clic molette   Personnage      T   Encaisser 20 dégâts      H   Réinitialiser les jauges et les cibles", faint);
                if (!sandbox.Body.IsAlive) GUI.Label(new Rect(365, 312, 530, 50), "Hors combat · H pour récupérer", center);
            }
            DrawHotbar();
            if (Time.unscaledTime < statusUntil)
                GUI.Label(new Rect(250, 608, 760, 27), status, center);

            GUI.matrix = original;
        }

        private void EnsureStyles()
        {
            if (heading != null) return;
            heading = new GUIStyle(GUI.skin.label) { fontSize = 21, fontStyle = FontStyle.Bold };
            faint = new GUIStyle(GUI.skin.label) { fontSize = 14, normal = { textColor = new Color(0.79f, 0.85f, 0.88f) } };
            center = new GUIStyle(GUI.skin.label) { fontSize = 18, alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
            text = new GUIStyle(GUI.skin.label) { fontSize = 14, normal = { textColor = Color.white } };
            small = new GUIStyle(text) { fontSize = 12 };
            wrap = new GUIStyle(text) { wordWrap = true };
            targetLabel = new GUIStyle(small) { alignment = TextAnchor.MiddleCenter };
        }

        private void DrawTargets()
        {
            foreach (CombatBody target in sandbox.Targets)
            {
                Vector3 point = sandbox.View.WorldToScreenPoint(target.transform.position + Vector3.up * 1.36f);
                if (point.z <= 0f) continue;
                float y = Screen.height - point.y;
                Fill(new Rect(point.x - 47, y, 94, 8), Ink);
                Fill(new Rect(point.x - 46, y + 1, 92 * Mathf.Clamp01(target.CurrentHealth / target.MaxHealth), 6),
                    target.IsBurning ? new Color(1f, 0.44f, 0.2f) : Accent);
                GUI.Label(new Rect(point.x - 50, y - 20, 100, 19),
                    target.IsBurning ? "Brûlure" : target.IsAlive ? Mathf.CeilToInt(target.CurrentHealth).ToString() : "Hors combat", targetLabel);
            }
        }

        private void DrawResources()
        {
            Fill(new Rect(18, 15, 522, 86), Ink);
            GUI.Label(new Rect(31, 22, 490, 26),
                "CombatsAndPlayer   ·   Niveau " + state.Level + "   ·   Bouclier " + sandbox.Body.Barrier.ToString("0.#") +
                (sandbox.Body.IsInvulnerable ? "   ·   Invulnérable" : ""), text);
            int i = 0;
            foreach (StatDefinition resource in character.Definition.Resources)
            {
                ResourcePool pool = resource == null ? null : state.Resource(resource.Id);
                if (pool == null || i >= 3) continue;
                float x = 33 + i++ * 168;
                GUI.Label(new Rect(x, 50, 154, 22), resource.DisplayName + "  " + pool.Current.ToString("0") + "/" + pool.Maximum.ToString("0"), small);
                Fill(new Rect(x, 77, 148, 5), new Color(0.19f, 0.31f, 0.38f));
                Fill(new Rect(x, 77, 148 * (pool.Maximum > 0f ? pool.Current / pool.Maximum : 0f), 5), Accent);
            }
        }

        private void DrawHotbar()
        {
            Fill(new Rect(18, 643, 1224, 69), Ink);
            const int slotWidth = 147;
            for (int i = 0; i < hotbar.Length; i++)
            {
                string id = hotbar[i];
                AbilityDefinition ability = character.Ability(id);
                Rect area = new Rect(27 + i * 151, 653, slotWidth, 47);
                if (ability == null)
                {
                    Fill(area, new Color(0.11f, 0.16f, 0.2f));
                    GUI.Label(area, (i + 1).ToString(), center);
                    continue;
                }
                float time = state.Abilities.Runtime(id)?.Remaining(Time.time) ?? 0f;
                string detail = time > 0 ? time.ToString("0.0") + " s" :
                    ability.Cost > 0 ? ability.Cost.ToString("0") + " " + ResourceName(ability.CostResourceId) : "Prête";
                string caption = (i + 1) + "   " + ability.DisplayName + "\n" + detail;
                if (IsOpen)
                {
                    if (GUI.Button(area, caption)) Cast(id);
                }
                else
                {
                    Fill(area, new Color(0.15f, 0.26f, 0.29f));
                    GUI.Label(new Rect(area.x + 7, area.y + 2, area.width - 14, area.height), caption, text);
                }
            }
        }

        private string ResourceName(string id)
        {
            foreach (StatDefinition resource in character.Definition.Resources)
                if (resource != null && resource.Id == id) return resource.DisplayName.ToLowerInvariant();
            return "";
        }

        private static void Fill(Rect area, Color color)
        {
            Color original = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(area, Texture2D.whiteTexture);
            GUI.color = original;
        }
    }
}
