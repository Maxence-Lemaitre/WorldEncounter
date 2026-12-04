using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace EasyTerrain.EditorTools
{
    /// <summary>
    /// Fenêtre unique : Tools > Easy Terrain > Ouvrir.
    /// Quatre onglets, dans l'ordre où on travaille :
    ///
    /// ├── Démarrer  : 1 terrain, 2 relief, 3 appliquer le biome
    /// ├── Pinceau   : outil actif (catégorie > outil), réglages, palette de vignettes
    /// ├── Biome     : le profil en cartes (textures / arbres / feuillage / herbe), glisser-déposer
    /// └── Retouches : lisser / éroder / aplatir tout le terrain, anti-répétition
    ///
    /// L'interrupteur du pinceau Scene est toujours visible en haut.
    /// </summary>
    public sealed class EasyTerrainWindow : EditorWindow
    {
        private const int TabStart = 0, TabBrush = 1, TabBiome = 2, TabTouchUp = 3;
        private static readonly string[] TabNames = { "1. Démarrer", "2. Pinceau", "3. Biome", "4. Retouches" };
        private static readonly string[] BiomeKinds = { "Textures", "Arbres", "Feuillage", "Herbe" };

        private static readonly string[] BrushCategories = { "Relief", "Texture", "Arbres", "Feuillage", "Herbe" };
        private static readonly BrushMode[][] CategoryModes =
        {
            new[] { BrushMode.Raise, BrushMode.Lower, BrushMode.Smooth, BrushMode.Flatten },
            new[] { BrushMode.PaintTexture, BrushMode.Overlay },
            new[] { BrushMode.AddTrees, BrushMode.EraseTrees },
            new[] { BrushMode.AddFoliage, BrushMode.EraseFoliage },
            new[] { BrushMode.AddGrass, BrushMode.EraseGrass }
        };
        private static readonly string[][] CategoryModeLabels =
        {
            new[] { "Monter", "Creuser", "Lisser", "Aplatir" },
            new[] { "Peindre", "Taches" },
            new[] { "Planter", "Effacer" },
            new[] { "Planter", "Effacer" },
            new[] { "Planter", "Effacer" }
        };

        private enum RuleKind { Layer, Tree, Foliage, Detail }

        [SerializeField] private Terrain targetTerrain;
        [SerializeField] private EasyTerrainProfile profile;
        [SerializeField] private int tab;
        [SerializeField] private int biomeKind;
        [SerializeField] private bool brushEnabled;
        [SerializeField] private bool foldCreate, foldGenerate;
        [SerializeField] private TerrainCreateSettings create = new TerrainCreateSettings();
        [SerializeField] private GeneratorSettings generator = new GeneratorSettings();
        [SerializeField] private BrushSettings brush = new BrushSettings();

        [SerializeField] private Texture2D newNormal;
        [SerializeField] private float newTileSize = 10f;

        [SerializeField] private int smoothIterations = 2;
        [SerializeField] private int erosionIterations = 8;
        [SerializeField] private float talusDegrees = 38f;
        [SerializeField] private float flattenMeters = 10f;

        private SerializedObject self;
        private SerializedObject profileObject;
        private Vector2 scroll;
        private EasyTerrainBrush brushTool;
        private GUIStyle dropStyle, paletteStyle, hintStyle;
        private readonly HashSet<string> advancedOpen = new HashSet<string>();

        [MenuItem("Tools/Easy Terrain/Ouvrir")]
        public static void Open()
        {
            var window = GetWindow<EasyTerrainWindow>("Easy Terrain");
            window.minSize = new Vector2(380f, 460f);
        }

        #region Cycle de vie
        private void OnEnable()
        {
            brushTool = new EasyTerrainBrush(() => targetTerrain, () => profile, () => brush);
            brushTool.SettingsChanged += Repaint;
            if (brushEnabled) brushTool.Attach();
            Selection.selectionChanged += OnSelectionChanged;
            OnSelectionChanged();
        }

        private void OnDisable()
        {
            Selection.selectionChanged -= OnSelectionChanged;
            if (brushTool != null)
            {
                brushTool.SettingsChanged -= Repaint;
                brushTool.Detach();
            }
        }

        private void OnSelectionChanged()
        {
            if (Selection.activeGameObject != null && Selection.activeGameObject.TryGetComponent(out Terrain selected))
            {
                targetTerrain = selected;
                Repaint();
            }
        }
        #endregion

        private void OnGUI()
        {
            self = self ?? new SerializedObject(this);
            self.Update();
            EnsureStyles();

            DrawHeader();
            tab = Mathf.Clamp(tab, 0, TabNames.Length - 1);
            tab = GUILayout.Toolbar(tab, TabNames, GUILayout.Height(26f));
            EditorGUILayout.Space(4f);

            scroll = EditorGUILayout.BeginScrollView(scroll);
            switch (tab)
            {
                case TabStart: DrawStartTab(); break;
                case TabBrush: DrawBrushTab(); break;
                case TabBiome: DrawBiomeTab(); break;
                case TabTouchUp: DrawTouchUpTab(); break;
            }
            EditorGUILayout.EndScrollView();

            self.ApplyModifiedProperties();
        }

        private void EnsureStyles()
        {
            if (dropStyle == null)
                dropStyle = new GUIStyle(EditorStyles.helpBox) { alignment = TextAnchor.MiddleCenter, fontSize = 11, wordWrap = true };
            if (hintStyle == null)
                hintStyle = new GUIStyle(EditorStyles.miniLabel) { wordWrap = true };
            if (paletteStyle == null)
                paletteStyle = new GUIStyle(GUI.skin.button)
                {
                    imagePosition = ImagePosition.ImageAbove,
                    fixedWidth = 74f,
                    fixedHeight = 78f,
                    fontSize = 9,
                    clipping = TextClipping.Clip,
                    padding = new RectOffset(2, 2, 3, 2)
                };
        }

        private static void Section(string title)
        {
            EditorGUILayout.Space(6f);
            EditorGUILayout.LabelField(title, EditorStyles.boldLabel);
        }

        #region En-tête (toujours visible)
        private void DrawHeader()
        {
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            targetTerrain = (Terrain)EditorGUILayout.ObjectField(new GUIContent("Terrain", "Le terrain à modifier (sélectionner un terrain dans la hiérarchie le choisit aussi)."), targetTerrain, typeof(Terrain), true);

            EditorGUILayout.BeginHorizontal();
            profile = (EasyTerrainProfile)EditorGUILayout.ObjectField(new GUIContent("Biome (profil)", "Le profil contient tes textures, arbres, feuillage et herbe. Réutilisable sur plusieurs terrains."), profile, typeof(EasyTerrainProfile), false);
            if (GUILayout.Button("Nouveau", GUILayout.Width(64f))) CreateProfile();
            EditorGUILayout.EndHorizontal();

            Color previous = GUI.backgroundColor;
            GUI.backgroundColor = brushEnabled ? new Color(0.5f, 0.95f, 0.55f) : previous;
            bool wanted = GUILayout.Toggle(brushEnabled,
                brushEnabled ? "●  Pinceau ACTIF : clique-glisse sur le terrain  (Alt = tourner la vue)" : "○  Pinceau désactivé : clique ici pour l'activer",
                "Button", GUILayout.Height(28f));
            GUI.backgroundColor = previous;
            SetBrushEnabled(wanted);
            EditorGUILayout.EndVertical();
        }

        private void SetBrushEnabled(bool enabled)
        {
            if (enabled == brushEnabled) return;
            brushEnabled = enabled;
            if (brushEnabled) brushTool.Attach(); else brushTool.Detach();
        }

        private void CreateProfile()
        {
            LayerFactory.EnsureFolder(LayerFactory.RootFolder);
            var created = CreateInstance<EasyTerrainProfile>();
            string path = AssetDatabase.GenerateUniqueAssetPath(LayerFactory.RootFolder + "/EasyTerrainProfile.asset");
            AssetDatabase.CreateAsset(created, path);
            AssetDatabase.SaveAssets();
            profile = created;
            profileObject = null;
            EditorGUIUtility.PingObject(created);
        }

        private bool RequireTerrain()
        {
            if (targetTerrain != null) return true;
            EditorGUILayout.HelpBox("Aucun terrain : sélectionne-en un dans la hiérarchie, ou crée-en un dans l'onglet « 1. Démarrer ».", MessageType.Info);
            return false;
        }

        private bool RequireProfile()
        {
            if (profile != null) return true;
            EditorGUILayout.HelpBox("Aucun biome : clique sur « Nouveau » en haut pour créer un profil, ou glisses-en un existant dans le champ « Biome ».", MessageType.Info);
            return false;
        }

        private SerializedObject ProfileObject()
        {
            if (profileObject == null || profileObject.targetObject != profile) profileObject = new SerializedObject(profile);
            profileObject.Update();
            return profileObject;
        }
        #endregion

        #region Onglet 1 : Démarrer
        private void DrawStartTab()
        {
            Section("Étape 1 : le terrain");
            if (targetTerrain == null)
            {
                EditorGUILayout.HelpBox("Crée un terrain, ou sélectionne un terrain existant dans la hiérarchie.", MessageType.None);
                DrawCreateForm();
            }
            else
            {
                EditorGUILayout.HelpBox("Terrain actif : " + targetTerrain.name, MessageType.None);
                foldCreate = EditorGUILayout.Foldout(foldCreate, "Créer un autre terrain", true);
                if (foldCreate) DrawCreateForm();
            }

            Section("Étape 2 : le relief (optionnel)");
            if (targetTerrain == null)
            {
                EditorGUILayout.HelpBox("Il faut d'abord un terrain.", MessageType.None);
            }
            else
            {
                EditorGUILayout.HelpBox("Génère des collines ou des montagnes d'un coup. Sinon, sculpte à la main avec le pinceau (onglet 2).", MessageType.None);
                foldGenerate = EditorGUILayout.Foldout(foldGenerate, "Générer un relief automatiquement", true);
                if (foldGenerate)
                {
                    EditorGUILayout.PropertyField(self.FindProperty("generator"), true);
                    if (GUILayout.Button("Générer le relief"))
                    {
                        Undo.RegisterCompleteObjectUndo(targetTerrain.terrainData, "Générer relief");
                        TerrainGenerator.Generate(targetTerrain, generator);
                    }
                }
            }

            Section("Étape 3 : le biome");
            EditorGUILayout.HelpBox(
                "Dans l'onglet « 3. Biome », glisse tes textures, arbres, feuillage et herbe. " +
                "Ensuite ce bouton les répartit sur tout le terrain (selon l'altitude, la pente et les textures). " +
                "Tu peux ensuite retoucher à la main avec le pinceau.", MessageType.None);
            using (new EditorGUI.DisabledScope(targetTerrain == null || profile == null))
            {
                if (GUILayout.Button("Appliquer le biome au terrain", GUILayout.Height(30f)))
                {
                    SplatOps.AutoPaint(targetTerrain, profile);
                    VegetationOps.ScatterTrees(targetTerrain, profile);
                    VegetationOps.ScatterFoliage(targetTerrain, profile);
                    VegetationOps.ScatterDetails(targetTerrain, profile);
                    targetTerrain.Flush();
                }
            }
            if (targetTerrain == null || profile == null)
                EditorGUILayout.HelpBox("Le bouton s'active quand un terrain ET un biome sont choisis en haut.", MessageType.None);
        }

        private void DrawCreateForm()
        {
            EditorGUILayout.PropertyField(self.FindProperty("create"), true);
            if (GUILayout.Button("Créer le terrain")) targetTerrain = TerrainFactory.Create(create);
        }
        #endregion

        #region Onglet 2 : Pinceau
        private void DrawBrushTab()
        {
            if (!RequireTerrain()) return;
            if (!brushEnabled)
                EditorGUILayout.HelpBox("Le pinceau est désactivé : clique sur le gros bouton en haut pour pouvoir peindre sur le terrain.", MessageType.Warning);

            // 1. Que veux-tu faire ?
            Section("Outil");
            int category = CategoryOf(brush.mode);
            int newCategory = GUILayout.Toolbar(category, BrushCategories, GUILayout.Height(26f));
            if (newCategory != category) brush.mode = CategoryModes[newCategory][0];
            category = newCategory;

            BrushMode[] modes = CategoryModes[category];
            int modeIndex = Mathf.Max(0, Array.IndexOf(modes, brush.mode));
            modeIndex = GUILayout.Toolbar(modeIndex, CategoryModeLabels[category]);
            brush.mode = modes[modeIndex];
            EditorGUILayout.LabelField(ModeHint(brush.mode), hintStyle);

            // 2. Taille et force.
            Section("Taille");
            brush.radius = EditorGUILayout.Slider(new GUIContent("Rayon (m)", "Raccourci dans la Scene : touches [ et ]"), brush.radius, 1f, 80f);
            bool placesObjects = brush.mode == BrushMode.AddTrees || brush.mode == BrushMode.AddFoliage;
            bool erasesObjects = brush.mode == BrushMode.EraseTrees || brush.mode == BrushMode.EraseFoliage;
            if (placesObjects) brush.treesPerStroke = EditorGUILayout.IntSlider(new GUIContent("Quantité par coup", "Nombre d'objets plantés à chaque pas du pinceau."), brush.treesPerStroke, 1, 30);
            else if (!erasesObjects) brush.strength = EditorGUILayout.Slider(new GUIContent("Force", "Intensité de l'effet à chaque pas du pinceau."), brush.strength, 0.02f, 1f);

            // 3. Réglages propres à l'outil.
            switch (brush.mode)
            {
                case BrushMode.Flatten:
                    Section("Hauteur");
                    brush.flattenHeight = EditorGUILayout.FloatField(new GUIContent("Hauteur cible (m)", "0 = la hauteur du point où tu cliques."), brush.flattenHeight);
                    break;

                case BrushMode.PaintTexture:
                    DrawTextureChoice("Texture à peindre");
                    Section("Casser la répétition");
                    brush.breakRepetition = EditorGUILayout.ToggleLeft(new GUIContent("Mélanger une variante en taches", "Même texture à une autre échelle, posée par taches : masque le motif qui se répète."), brush.breakRepetition);
                    if (brush.breakRepetition)
                    {
                        brush.breakScale = EditorGUILayout.Slider("Taille des taches (m)", brush.breakScale, 0.5f, 60f);
                        brush.breakAmount = EditorGUILayout.Slider("Quantité", brush.breakAmount, 0f, 1f);
                        brush.breakSharpness = EditorGUILayout.Slider("Netteté des bords", brush.breakSharpness, 0f, 1f);
                        brush.breakTileScale = EditorGUILayout.Slider("Échelle de la variante", brush.breakTileScale, 0.1f, 3f);
                        brush.breakSeed = EditorGUILayout.IntField("Graine", brush.breakSeed);
                    }
                    break;

                case BrushMode.Overlay:
                    DrawTextureChoice("Texture à poser en taches");
                    Section("Taches");
                    brush.overlayScale = EditorGUILayout.Slider("Taille des taches (m)", brush.overlayScale, 0.5f, 60f);
                    brush.overlayAmount = EditorGUILayout.Slider("Quantité", brush.overlayAmount, 0f, 1f);
                    brush.overlaySharpness = EditorGUILayout.Slider("Netteté des bords", brush.overlaySharpness, 0f, 1f);
                    brush.overlaySeed = EditorGUILayout.IntField("Graine", brush.overlaySeed);
                    break;

                case BrushMode.AddTrees:
                    brush.treeRuleIndex = RulePalette("Arbre à planter", profile != null ? profile.trees : null, brush.treeRuleIndex, r => r.label, r => r.prefab);
                    break;

                case BrushMode.AddFoliage:
                    brush.foliageRuleIndex = RulePalette("Feuillage à planter", profile != null ? profile.foliage : null, brush.foliageRuleIndex, r => r.label, r => r.prefab);
                    break;

                case BrushMode.AddGrass:
                    brush.detailRuleIndex = RulePalette("Herbe à planter", profile != null ? profile.details : null, brush.detailRuleIndex, r => r.label,
                        r => r.useMesh ? (Object)r.prefab : r.texture);
                    break;
            }
        }

        private static string ModeHint(BrushMode mode)
        {
            switch (mode)
            {
                case BrushMode.Raise: return "Clique-glisse pour faire monter le relief sous le cercle.";
                case BrushMode.Lower: return "Clique-glisse pour creuser le relief.";
                case BrushMode.Smooth: return "Adoucit les bosses et les creux.";
                case BrushMode.Flatten: return "Nivelle le terrain à une hauteur fixe (utile pour un village ou un chemin).";
                case BrushMode.PaintTexture: return "Peint la texture choisie. Les autres textures s'effacent en douceur en dessous.";
                case BrushMode.Overlay: return "Pose la texture en taches par-dessus l'existant, sans tout recouvrir.";
                case BrushMode.AddTrees: return "Plante des arbres au hasard dans le cercle.";
                case BrushMode.EraseTrees: return "Efface les arbres sous le cercle (le feuillage est épargné).";
                case BrushMode.AddFoliage: return "Plante des buissons, fougères, plantes au hasard dans le cercle.";
                case BrushMode.EraseFoliage: return "Efface uniquement le feuillage sous le cercle (les arbres sont épargnés).";
                case BrushMode.AddGrass: return "Peint de l'herbe. Elle ne s'affiche qu'à moins de « Detail Distance » du Terrain (100 m par défaut).";
                case BrushMode.EraseGrass: return "Efface l'herbe sous le cercle.";
                default: return "";
            }
        }

        private static int CategoryOf(BrushMode mode)
        {
            for (int c = 0; c < CategoryModes.Length; c++)
                if (Array.IndexOf(CategoryModes[c], mode) >= 0) return c;
            return 0;
        }

        // Choix de la texture : vignettes des couches du terrain + zone pour en ajouter une.
        private void DrawTextureChoice(string title)
        {
            Section(title);
            TerrainLayer[] layers = targetTerrain.terrainData.terrainLayers;
            if (layers.Length == 0)
            {
                EditorGUILayout.HelpBox("Le terrain n'a encore aucune texture : glisse-en une dans la zone ci-dessous.", MessageType.Warning);
            }
            else
            {
                brush.layerIndex = PaletteGrid(layers.Length, brush.layerIndex,
                    i => layers[i] != null ? layers[i].name : "(vide)",
                    i => layers[i] != null ? layers[i].diffuseTexture : null);
            }

            DropZone("Glisse une texture ici pour l'ajouter au terrain\net la sélectionner", o => o is Texture2D, AddOwnTextures);
            newTileSize = EditorGUILayout.FloatField(new GUIContent("Taille de tuile (m)", "Largeur réelle que couvre la texture avant de se répéter."), newTileSize);
        }

        // Grille de vignettes cliquables (aperçu du prefab / de la texture).
        private int RulePalette<T>(string title, List<T> rules, int current, Func<T, string> nameOf, Func<T, Object> assetOf)
        {
            Section(title);
            if (rules == null || rules.Count == 0)
            {
                EditorGUILayout.HelpBox("Aucun objet dans le biome : glisse tes prefabs dans l'onglet « 3. Biome ».", MessageType.Warning);
                return 0;
            }
            return PaletteGrid(rules.Count, current, i => nameOf(rules[i]), i => assetOf(rules[i]));
        }

        private int PaletteGrid(int count, int current, Func<int, string> nameOf, Func<int, Object> assetOf)
        {
            current = Mathf.Clamp(current, 0, count - 1);
            var contents = new GUIContent[count];
            bool loading = false;
            for (int i = 0; i < count; i++)
            {
                Object asset = assetOf(i);
                Texture preview = null;
                if (asset != null)
                {
                    preview = AssetPreview.GetAssetPreview(asset);
                    if (preview == null)
                    {
                        loading |= AssetPreview.IsLoadingAssetPreview(asset.GetEntityId());
                        preview = AssetPreview.GetMiniThumbnail(asset);
                    }
                }
                string name = nameOf(i);
                contents[i] = new GUIContent(name, preview, name);
            }
            int columns = Mathf.Max(1, Mathf.FloorToInt((position.width - 28f) / 78f));
            int selected = GUILayout.SelectionGrid(current, contents, columns, paletteStyle);
            if (loading) Repaint();
            return selected;
        }

        private void AddOwnTextures(Object[] objects)
        {
            if (targetTerrain == null) return;
            foreach (Object o in objects)
            {
                var albedo = (Texture2D)o;
                TerrainLayer layer = LayerFactory.Create(albedo, newNormal, null, newTileSize);
                int index = SplatOps.AddLayerToTerrain(targetTerrain, layer);
                if (index >= 0) brush.layerIndex = index;

                if (profile != null)
                {
                    // Poids 0 : la règle sert seulement à garder la couche sur le terrain lors d'une peinture auto.
                    Undo.RecordObject(profile, "Ajouter texture");
                    profile.layers.Add(new LayerRule { label = albedo.name, layer = layer, weight = 0f, breakRepetition = false });
                    EditorUtility.SetDirty(profile);
                }
            }
        }
        #endregion

        #region Onglet 3 : Biome
        private void DrawBiomeTab()
        {
            if (!RequireProfile()) return;
            SerializedObject so = ProfileObject();

            biomeKind = GUILayout.Toolbar(biomeKind, BiomeKinds, GUILayout.Height(26f));
            EditorGUILayout.Space(2f);

            switch (biomeKind)
            {
                case 0:
                    EditorGUILayout.HelpBox("Chaque texture a des règles : à quelle altitude, sur quelle pente, avec quelles taches. La « Peinture automatique » les applique.", MessageType.None);
                    DropZone("Glisse tes TEXTURES ici (image d'albedo)", o => o is Texture2D, AddLayerRules);
                    DrawTileSizeRow();
                    DrawRuleCards(so.FindProperty("layers"), RuleKind.Layer);
                    EditorGUILayout.PropertyField(so.FindProperty("seed"), new GUIContent("Graine aléatoire", "Change-la pour obtenir une autre répartition avec les mêmes réglages."));
                    break;
                case 1:
                    EditorGUILayout.HelpBox("Arbres : gros, espacés. Chaque règle dit combien en mettre par hectare (100 x 100 m) et où.", MessageType.None);
                    DropZone("Glisse tes prefabs d'ARBRES ici", IsPrefab, objs => AddTreeRules(profile.trees, objs, false));
                    DrawRuleCards(so.FindProperty("trees"), RuleKind.Tree);
                    break;
                case 2:
                    EditorGUILayout.HelpBox("Feuillage : buissons, fougères, plantes. Posés comme des arbres mais serrés, petits et en bosquets.", MessageType.None);
                    DropZone("Glisse tes prefabs de FEUILLAGE ici", IsPrefab, objs => AddTreeRules(profile.foliage, objs, true));
                    DrawRuleCards(so.FindProperty("foliage"), RuleKind.Foliage);
                    break;
                default:
                    EditorGUILayout.HelpBox("Herbe : petits éléments très nombreux. Prefab (maillage 3D) ou texture (billboard). Visible seulement près de la caméra.", MessageType.None);
                    DropZone("Glisse des PREFABS (maillage) ou des TEXTURES (billboard) ici", o => IsPrefab(o) || o is Texture2D, AddDetailRules);
                    DrawRuleCards(so.FindProperty("details"), RuleKind.Detail);
                    break;
            }
            so.ApplyModifiedProperties();

            DrawBiomeActions();
        }

        private void DrawTileSizeRow()
        {
            EditorGUILayout.BeginHorizontal();
            newTileSize = EditorGUILayout.FloatField(new GUIContent("Taille de tuile (m)", "Largeur réelle que couvre la texture avant de se répéter."), newTileSize);
            EditorGUILayout.EndHorizontal();
            newNormal = (Texture2D)EditorGUILayout.ObjectField(new GUIContent("Normale (optionnel)", "Normal map appliquée aux prochaines textures ajoutées."), newNormal, typeof(Texture2D), false);
        }

        private void DrawBiomeActions()
        {
            Section("Sur le terrain");
            if (!RequireTerrain()) return;

            switch (biomeKind)
            {
                case 0:
                    if (GUILayout.Button("Ajouter ces textures au terrain (sans repeindre)"))
                    {
                        int added = SplatOps.SyncProfileLayers(targetTerrain, profile);
                        Debug.Log("[EasyTerrain] " + added + " couche(s) ajoutée(s) au terrain. Elles sont disponibles dans le pinceau.");
                    }
                    if (GUILayout.Button("Peinture automatique de tout le terrain")) SplatOps.AutoPaint(targetTerrain, profile);
                    if (GUILayout.Button("Recréer les variantes anti-répétition"))
                    {
                        SplatOps.ResetVariants(profile);
                        SplatOps.AutoPaint(targetTerrain, profile);
                    }
                    break;
                case 1:
                    EditorGUILayout.HelpBox("Fais la peinture automatique des textures AVANT : les règles « Seulement sur la texture » en dépendent.", MessageType.None);
                    EditorGUILayout.BeginHorizontal();
                    if (GUILayout.Button("Disperser les arbres")) VegetationOps.ScatterTrees(targetTerrain, profile);
                    if (GUILayout.Button("Effacer les arbres")) VegetationOps.ClearTrees(targetTerrain, profile, false);
                    EditorGUILayout.EndHorizontal();
                    break;
                case 2:
                    EditorGUILayout.HelpBox("Disperser le feuillage ne touche pas aux arbres, et inversement.", MessageType.None);
                    EditorGUILayout.BeginHorizontal();
                    if (GUILayout.Button("Disperser le feuillage")) VegetationOps.ScatterFoliage(targetTerrain, profile);
                    if (GUILayout.Button("Effacer le feuillage")) VegetationOps.ClearTrees(targetTerrain, profile, true);
                    EditorGUILayout.EndHorizontal();
                    break;
                default:
                    EditorGUILayout.BeginHorizontal();
                    if (GUILayout.Button("Disperser l'herbe")) VegetationOps.ScatterDetails(targetTerrain, profile);
                    if (GUILayout.Button("Effacer l'herbe")) VegetationOps.ClearDetails(targetTerrain);
                    EditorGUILayout.EndHorizontal();
                    break;
            }
        }

        #region Cartes de règles
        private void DrawRuleCards(SerializedProperty list, RuleKind kind)
        {
            if (list.arraySize == 0)
                EditorGUILayout.HelpBox("Vide pour l'instant : glisse des éléments dans la zone ci-dessus.", MessageType.None);

            int remove = -1;
            for (int i = 0; i < list.arraySize; i++)
            {
                SerializedProperty el = list.GetArrayElementAtIndex(i);
                Object asset = PreviewAssetOf(el, kind);

                EditorGUILayout.BeginVertical(EditorStyles.helpBox);
                EditorGUILayout.BeginHorizontal();

                Texture preview = asset != null ? (AssetPreview.GetAssetPreview(asset) ?? AssetPreview.GetMiniThumbnail(asset)) : null;
                GUILayout.Label(preview, GUILayout.Width(48f), GUILayout.Height(48f));
                if (asset != null && AssetPreview.IsLoadingAssetPreview(asset.GetEntityId())) Repaint();

                EditorGUILayout.BeginVertical();
                EditorGUILayout.PropertyField(el.FindPropertyRelative("label"), GUIContent.none);
                EditorGUILayout.BeginHorizontal();
                el.isExpanded = EditorGUILayout.Foldout(el.isExpanded, "Réglages", true);
                GUILayout.FlexibleSpace();
                if (GUILayout.Button(new GUIContent("Peindre", "Active le pinceau avec cet élément."), GUILayout.Width(60f))) PaintWith(kind, i, el);
                if (GUILayout.Button(new GUIContent("✕", "Supprimer cette règle."), GUILayout.Width(24f))) remove = i;
                EditorGUILayout.EndHorizontal();
                EditorGUILayout.EndVertical();

                EditorGUILayout.EndHorizontal();

                if (el.isExpanded) DrawRuleBody(el, kind, kind + "#" + i);
                EditorGUILayout.EndVertical();
            }
            if (remove >= 0) list.DeleteArrayElementAtIndex(remove);
        }

        private static Object PreviewAssetOf(SerializedProperty el, RuleKind kind)
        {
            switch (kind)
            {
                case RuleKind.Layer:
                    return el.FindPropertyRelative("layer").objectReferenceValue is TerrainLayer layer ? layer.diffuseTexture : null;
                case RuleKind.Detail:
                    return el.FindPropertyRelative("useMesh").boolValue
                        ? el.FindPropertyRelative("prefab").objectReferenceValue
                        : el.FindPropertyRelative("texture").objectReferenceValue;
                default:
                    return el.FindPropertyRelative("prefab").objectReferenceValue;
            }
        }

        // Réglages simples d'abord ; le reste est dans "Options avancées".
        private void DrawRuleBody(SerializedProperty el, RuleKind kind, string key)
        {
            EditorGUI.indentLevel++;
            switch (kind)
            {
                case RuleKind.Layer:
                    Prop(el, "layer", "Texture");
                    Prop(el, "weight", "Présence", "0 = n'apparaît jamais, 1 = présence normale.");
                    Prop(el, "heightRange", "Altitude min / max (m)", "Au-dessus de la base du terrain.");
                    Prop(el, "slopeRange", "Pente min / max (°)", "0 = plat, 90 = falaise.");
                    if (Advanced(key))
                    {
                        Prop(el, "heightFalloff", "Douceur altitude (m)", "Largeur de la transition aux limites d'altitude.");
                        Prop(el, "slopeFalloff", "Douceur pente (°)", "Largeur de la transition aux limites de pente.");
                        Prop(el, "noiseScale", "Taille des taches (m)", "Variation naturelle de la présence.");
                        Prop(el, "noiseAmount", "Quantité de taches");
                        EditorGUILayout.LabelField("Casser la répétition", EditorStyles.miniBoldLabel);
                        Prop(el, "breakRepetition", "Activer", "Mélange une variante de la texture par taches pour masquer le motif répétitif.");
                        Prop(el, "variantLayer", "Autre texture (optionnel)", "Vide = variante auto de la même texture. Mets-en une autre pour la poser sur la première.");
                        Prop(el, "variantTileScale", "Échelle de la variante");
                        Prop(el, "breakupNoiseScale", "Taille des taches (m)");
                        Prop(el, "breakupAmount", "Quantité");
                        Prop(el, "breakupSharpness", "Netteté des bords");
                    }
                    break;

                case RuleKind.Tree:
                case RuleKind.Foliage:
                    Prop(el, "prefab", "Prefab");
                    Prop(el, "treesPerHectare", "Quantité par hectare", "Un hectare = 100 x 100 m.");
                    Prop(el, "minSpacing", "Distance min entre deux (m)", "Évite que les objets se chevauchent.");
                    Prop(el, "scaleRange", "Taille min / max (x)", "Multiplicateur de taille tiré au hasard.");
                    Prop(el, "maxSlope", "Pente max (°)", "Pas d'objet sur les pentes plus raides.");
                    Prop(el, "onlyOnLayer", "Seulement sur la texture", "Vide = partout. Sinon uniquement là où cette texture domine.");
                    if (Advanced(key))
                    {
                        Prop(el, "minLayerWeight", "Présence min de la texture", "Seuil de la texture ci-dessus (0 à 1).");
                        Prop(el, "heightRange", "Altitude min / max (m)");
                        Prop(el, "colorVariation", "Variation de teinte");
                        Prop(el, "clumping", "Bosquets", "0 = répartition uniforme, 1 = groupés en bosquets.");
                        Prop(el, "clumpScale", "Taille des bosquets (m)");
                    }
                    break;

                default:
                    Prop(el, "useMesh", "Maillage 3D", "Coché : prefab. Décoché : texture (billboard).");
                    if (el.FindPropertyRelative("useMesh").boolValue) Prop(el, "prefab", "Prefab");
                    else Prop(el, "texture", "Texture");
                    Prop(el, "density", "Densité", "Nombre d'éléments par case de détail (1 à 16).");
                    Prop(el, "widthRange", "Largeur min / max (m)");
                    Prop(el, "heightRange", "Hauteur min / max (m)");
                    Prop(el, "maxSlope", "Pente max (°)");
                    Prop(el, "onlyOnLayer", "Seulement sur la texture", "Vide = partout.");
                    if (Advanced(key))
                    {
                        Prop(el, "healthyColor", "Couleur saine");
                        Prop(el, "dryColor", "Couleur sèche");
                        Prop(el, "altitudeRange", "Altitude min / max (m)");
                        Prop(el, "clumping", "Bosquets", "0 = uniforme, 1 = par touffes.");
                        Prop(el, "clumpScale", "Taille des touffes (m)");
                    }
                    break;
            }
            EditorGUI.indentLevel--;
        }

        private bool Advanced(string key)
        {
            bool open = advancedOpen.Contains(key);
            bool now = EditorGUILayout.Foldout(open, "Options avancées", true);
            if (now != open)
            {
                if (now) advancedOpen.Add(key); else advancedOpen.Remove(key);
            }
            return now;
        }

        private static void Prop(SerializedProperty el, string name, string label, string tooltip = null)
        {
            SerializedProperty p = el.FindPropertyRelative(name);
            if (p != null) EditorGUILayout.PropertyField(p, new GUIContent(label, tooltip), true);
        }

        // Active le pinceau directement sur l'élément choisi et bascule sur l'onglet Pinceau.
        private void PaintWith(RuleKind kind, int ruleIndex, SerializedProperty el)
        {
            switch (kind)
            {
                case RuleKind.Layer:
                    if (targetTerrain == null || !(el.FindPropertyRelative("layer").objectReferenceValue is TerrainLayer layer))
                    {
                        EditorUtility.DisplayDialog("Easy Terrain", "Il faut un terrain et une texture dans cette règle.", "OK");
                        return;
                    }
                    int index = SplatOps.AddLayerToTerrain(targetTerrain, layer);
                    if (index < 0) return;
                    brush.layerIndex = index;
                    brush.mode = BrushMode.PaintTexture;
                    break;
                case RuleKind.Tree: brush.mode = BrushMode.AddTrees; brush.treeRuleIndex = ruleIndex; break;
                case RuleKind.Foliage: brush.mode = BrushMode.AddFoliage; brush.foliageRuleIndex = ruleIndex; break;
                case RuleKind.Detail: brush.mode = BrushMode.AddGrass; brush.detailRuleIndex = ruleIndex; break;
            }
            SetBrushEnabled(true);
            tab = TabBrush;
            GUIUtility.ExitGUI();
        }
        #endregion

        #region Glisser-déposer
        private static bool IsPrefab(Object o) => o is GameObject && EditorUtility.IsPersistent(o);

        // Les créations sont différées (delayCall) pour ne pas modifier les listes en plein dessin de l'interface.
        private void DropZone(string text, Func<Object, bool> accept, Action<Object[]> onDrop)
        {
            Rect rect = GUILayoutUtility.GetRect(0f, 48f, GUILayout.ExpandWidth(true));
            GUI.Box(rect, text, dropStyle);

            Event e = Event.current;
            if (!rect.Contains(e.mousePosition)) return;
            if (e.type != EventType.DragUpdated && e.type != EventType.DragPerform) return;

            Object[] accepted = DragAndDrop.objectReferences.Where(accept).ToArray();
            DragAndDrop.visualMode = accepted.Length > 0 ? DragAndDropVisualMode.Copy : DragAndDropVisualMode.Rejected;
            if (e.type == EventType.DragPerform && accepted.Length > 0)
            {
                DragAndDrop.AcceptDrag();
                EditorApplication.delayCall += () =>
                {
                    onDrop(accepted);
                    if (profile != null) EditorUtility.SetDirty(profile);
                    profileObject = null;
                    Repaint();
                };
            }
            e.Use();
        }

        private void AddLayerRules(Object[] objects)
        {
            if (profile == null) return;
            Undo.RecordObject(profile, "Ajouter des textures");
            foreach (Object o in objects)
            {
                var albedo = (Texture2D)o;
                TerrainLayer layer = LayerFactory.Create(albedo, newNormal, null, newTileSize);
                profile.layers.Add(new LayerRule { label = albedo.name, layer = layer });
                if (targetTerrain != null) SplatOps.AddLayerToTerrain(targetTerrain, layer);   // disponible tout de suite dans le pinceau
            }
        }

        private void AddTreeRules(List<TreeRule> rules, Object[] objects, bool foliage)
        {
            if (profile == null) return;
            Undo.RecordObject(profile, foliage ? "Ajouter du feuillage" : "Ajouter des arbres");
            foreach (Object o in objects)
            {
                var rule = new TreeRule { label = o.name, prefab = (GameObject)o };
                if (foliage)
                {
                    rule.treesPerHectare = 400f;
                    rule.minSpacing = 1.2f;
                    rule.maxSlope = 40f;
                    rule.scaleRange = new Vector2(0.7f, 1.3f);
                    rule.colorVariation = 0.2f;
                    rule.clumping = 0.7f;
                    rule.clumpScale = 18f;
                }
                rules.Add(rule);
            }
        }

        private void AddDetailRules(Object[] objects)
        {
            if (profile == null) return;
            Undo.RecordObject(profile, "Ajouter de l'herbe");
            foreach (Object o in objects)
            {
                if (o is Texture2D tex) profile.details.Add(new DetailRule { label = tex.name, useMesh = false, texture = tex });
                else profile.details.Add(new DetailRule { label = o.name, useMesh = true, prefab = (GameObject)o });
            }
        }
        #endregion
        #endregion

        #region Onglet 4 : Retouches
        private void DrawTouchUpTab()
        {
            if (!RequireTerrain()) return;

            Section("Relief : retouches sur tout le terrain");
            EditorGUILayout.HelpBox("Ces boutons modifient tout le terrain. Ctrl+Z pour annuler. Après un changement de relief, relance « Appliquer le biome » (onglet 1).", MessageType.None);

            smoothIterations = EditorGUILayout.IntSlider(new GUIContent("Passes", "Plus de passes = plus lisse."), smoothIterations, 1, 10);
            if (GUILayout.Button("Lisser tout le terrain")) RunGlobal("Lisser", () => TerrainGenerator.Smooth(targetTerrain, smoothIterations));

            EditorGUILayout.Space(4f);
            erosionIterations = EditorGUILayout.IntSlider("Passes d'érosion", erosionIterations, 1, 60);
            talusDegrees = EditorGUILayout.Slider(new GUIContent("Angle de talus (°)", "Les pentes plus raides s'éboulent."), talusDegrees, 10f, 70f);
            if (GUILayout.Button("Éroder (éboulis sur les pentes raides)")) RunGlobal("Éroder", () => TerrainGenerator.ErodeThermal(targetTerrain, erosionIterations, talusDegrees));

            EditorGUILayout.Space(4f);
            flattenMeters = EditorGUILayout.FloatField("Hauteur (m)", flattenMeters);
            if (GUILayout.Button("Aplatir tout le terrain à cette hauteur")) RunGlobal("Aplatir", () => TerrainGenerator.Flatten(targetTerrain, flattenMeters));

            Section("Textures : anti-répétition");
            AntiTilePanel.Draw(targetTerrain);
        }

        private void RunGlobal(string label, Action action)
        {
            Undo.RegisterCompleteObjectUndo(targetTerrain.terrainData, label);
            action();
            targetTerrain.terrainData.SyncHeightmap();
        }
        #endregion
    }
}
