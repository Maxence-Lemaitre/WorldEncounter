using System;
using UnityEditor;
using UnityEngine;

namespace EasyTerrain.EditorTools
{
    /// <summary>
    /// Pinceau unique dans la Scene : relief, textures, overlay, herbe, arbres.
    /// Reçoit ses données par délégués (terrain, profil, réglages) : aucune dépendance directe à la fenêtre.
    ///
    /// SceneView.duringSceneGui -> raycast heightmap -> opération selon BrushMode
    /// </summary>
    public sealed class EasyTerrainBrush
    {
        private const double TreeStrokeInterval = 0.12;

        private readonly Func<Terrain> getTerrain;
        private readonly Func<EasyTerrainProfile> getProfile;
        private readonly Func<BrushSettings> getSettings;

        private bool attached;
        private bool stroking;
        private float strokeFlattenHeight;
        private double lastTreeTime;
        private TerrainLayer cachedSource, cachedVariant;
        private float cachedScale;

        public EasyTerrainBrush(Func<Terrain> getTerrain, Func<EasyTerrainProfile> getProfile, Func<BrushSettings> getSettings)
        {
            this.getTerrain = getTerrain;
            this.getProfile = getProfile;
            this.getSettings = getSettings;
        }

        public bool IsAttached => attached;

        /// <summary>Levé quand le pinceau modifie ses réglages (raccourcis clavier) : la fenêtre se redessine.</summary>
        public event Action SettingsChanged;

        public void Attach()
        {
            if (attached) return;
            SceneView.duringSceneGui += OnSceneGui;
            Undo.undoRedoPerformed += OnUndoRedo;
            attached = true;
            SceneView.RepaintAll();
        }

        public void Detach()
        {
            if (!attached) return;
            SceneView.duringSceneGui -= OnSceneGui;
            Undo.undoRedoPerformed -= OnUndoRedo;
            attached = false;
            stroking = false;
            SceneView.RepaintAll();
        }

        private void OnUndoRedo() => TerrainUndo.Refresh(getTerrain());

        private void OnSceneGui(SceneView view)
        {
            Terrain terrain = getTerrain();
            BrushSettings settings = getSettings();
            if (terrain == null || settings == null) return;

            Event e = Event.current;
            int controlId = GUIUtility.GetControlID(FocusType.Passive);
            if (e.type == EventType.Layout) HandleUtility.AddDefaultControl(controlId);
            if (e.alt) return;                                      // navigation Scene intacte

            // [ et ] : rayon du pinceau (la fenêtre se met à jour au prochain repaint).
            if (e.type == EventType.KeyDown && (e.keyCode == KeyCode.LeftBracket || e.keyCode == KeyCode.RightBracket))
            {
                settings.radius = Mathf.Clamp(settings.radius * (e.keyCode == KeyCode.RightBracket ? 1.15f : 1f / 1.15f), 1f, 80f);
                SettingsChanged?.Invoke();
                e.Use();
                view.Repaint();
                return;
            }

            Ray ray = HandleUtility.GUIPointToWorldRay(e.mousePosition);
            if (!TerrainRaycaster.TryHit(terrain, ray, out Vector3 hit)) return;

            if (e.type == EventType.Repaint)
            {
                DrawCursor(terrain, hit, settings);
                DrawGrassDistanceHint(view, terrain, hit, settings);
            }
            if (e.type == EventType.MouseMove) view.Repaint();

            if (e.button != 0) return;

            switch (e.type)
            {
                case EventType.MouseDown:
                    if (HandleUtility.nearestControl != controlId) return;
                    GUIUtility.hotControl = controlId;
                    BeginStroke(terrain, settings, hit);
                    Apply(terrain, settings, hit);
                    e.Use();
                    break;

                case EventType.MouseDrag:
                    if (GUIUtility.hotControl != controlId) return;
                    Apply(terrain, settings, hit);
                    e.Use();
                    view.Repaint();
                    break;

                case EventType.MouseUp:
                    if (GUIUtility.hotControl != controlId) return;
                    GUIUtility.hotControl = 0;
                    EndStroke(terrain, settings);
                    e.Use();
                    break;
            }
        }

        #region Coup de pinceau
        private void BeginStroke(Terrain terrain, BrushSettings s, Vector3 hit)
        {
            stroking = true;
            lastTreeTime = 0;
            Undo.IncrementCurrentGroup();                           // un coup de pinceau (clic -> relâché) = une étape d'Undo
            TerrainUndo.Register(terrain.terrainData, "Easy Terrain : " + s.mode);

            Vector3 origin = terrain.transform.position;
            strokeFlattenHeight = s.flattenHeight > 0f ? s.flattenHeight : hit.y - origin.y;
        }

        private void EndStroke(Terrain terrain, BrushSettings s)
        {
            if (!stroking) return;
            stroking = false;
            if (s.mode <= BrushMode.Flatten) HeightBrushOps.Finish(terrain);
            terrain.Flush();
            EditorUtility.SetDirty(terrain.terrainData);
        }

        private void Apply(Terrain terrain, BrushSettings s, Vector3 hit)
        {
            EasyTerrainProfile profile = getProfile();

            switch (s.mode)
            {
                case BrushMode.Raise:
                    PaintHeight(terrain, hit, s, HeightBrushKind.Raise, 0f); break;
                case BrushMode.Lower:
                    PaintHeight(terrain, hit, s, HeightBrushKind.Lower, 0f); break;
                case BrushMode.Smooth:
                    PaintHeight(terrain, hit, s, HeightBrushKind.Smooth, 0f); break;
                case BrushMode.Flatten:
                    PaintHeight(terrain, hit, s, HeightBrushKind.Flatten, strokeFlattenHeight); break;

                case BrushMode.PaintTexture:
                    PaintTexture(terrain, s, hit); break;
                case BrushMode.Overlay:
                    PaintSplat(terrain, hit, s.radius, s.strength, s.layerIndex,
                        new MaskParams { Scale = s.overlayScale, Amount = s.overlayAmount, Sharpness = s.overlaySharpness, Seed = s.overlaySeed });
                    break;

                case BrushMode.AddGrass:
                    if (TryGetRule(profile != null ? profile.details : null, s.detailRuleIndex, out DetailRule detail))
                        VegetationOps.PaintDetail(terrain, hit, EffectiveRadius(terrain, s), s.strength, detail, false);
                    break;
                case BrushMode.EraseGrass:
                    VegetationOps.PaintDetail(terrain, hit, EffectiveRadius(terrain, s), Mathf.Max(s.strength, 0.5f), null, true);
                    break;

                case BrushMode.AddTrees:
                    if (EditorApplication.timeSinceStartup - lastTreeTime < TreeStrokeInterval) break;
                    lastTreeTime = EditorApplication.timeSinceStartup;
                    if (TryGetRule(profile != null ? profile.trees : null, s.treeRuleIndex, out TreeRule tree))
                        VegetationOps.PlaceTrees(terrain, hit, s.radius, tree, s.treesPerStroke);
                    break;
                case BrushMode.EraseTrees:
                    VegetationOps.EraseTrees(terrain, hit, s.radius, profile, false); break;

                case BrushMode.AddFoliage:
                    if (EditorApplication.timeSinceStartup - lastTreeTime < TreeStrokeInterval) break;
                    lastTreeTime = EditorApplication.timeSinceStartup;
                    if (TryGetRule(profile != null ? profile.foliage : null, s.foliageRuleIndex, out TreeRule leaf))
                        VegetationOps.PlaceTrees(terrain, hit, s.radius, leaf, s.treesPerStroke);
                    break;
                case BrushMode.EraseFoliage:
                    VegetationOps.EraseTrees(terrain, hit, s.radius, profile, true); break;
            }
        }

        // GPU (PaintContext) quand le shader est disponible, sinon repli sur les anciens pinceaux CPU.
        private static void PaintHeight(Terrain terrain, Vector3 hit, BrushSettings s, HeightBrushKind kind, float flattenHeight)
        {
            if (GpuBrushOps.Available) GpuBrushOps.PaintHeight(terrain, hit, s.radius, s.strength, kind, flattenHeight);
            else HeightBrushOps.Apply(terrain, hit, s.radius, s.strength, kind, flattenHeight);
        }

        private static void PaintSplat(Terrain terrain, Vector3 hit, float radius, float strength, int layerIndex, MaskParams? mask)
        {
            TerrainLayer[] layers = terrain.terrainData.terrainLayers;
            if (GpuBrushOps.Available && layerIndex >= 0 && layerIndex < layers.Length && layers[layerIndex] != null)
                GpuBrushOps.PaintLayer(terrain, hit, radius, strength, layers[layerIndex], mask);
            else
                SplatOps.Paint(terrain, hit, radius, strength, layerIndex, mask);
        }

        // Peinture simple ; avec "casser la répétition" : la couche, puis sa variante posée en taches par-dessus.
        private void PaintTexture(Terrain terrain, BrushSettings s, Vector3 hit)
        {
            PaintSplat(terrain, hit, s.radius, s.strength, s.layerIndex, null);
            if (!s.breakRepetition) return;

            TerrainLayer[] layers = terrain.terrainData.terrainLayers;
            if (s.layerIndex < 0 || s.layerIndex >= layers.Length) return;
            TerrainLayer source = layers[s.layerIndex];
            if (source == null) return;

            if (source != cachedSource || !Mathf.Approximately(s.breakTileScale, cachedScale))
            {
                cachedVariant = LayerFactory.GetOrCreateBreakVariant(source, s.breakTileScale);
                cachedSource = source;
                cachedScale = s.breakTileScale;
            }
            if (cachedVariant == null || cachedVariant == source) return;

            int variantIndex = SplatOps.AddLayerToTerrain(terrain, cachedVariant);
            if (variantIndex < 0) return;
            PaintSplat(terrain, hit, s.radius, s.strength, variantIndex,
                new MaskParams { Scale = s.breakScale, Amount = s.breakAmount, Sharpness = s.breakSharpness, Seed = s.breakSeed });
        }

        private static bool TryGetRule<T>(System.Collections.Generic.List<T> list, int index, out T rule) where T : class
        {
            rule = null;
            if (list == null || index < 0 || index >= list.Count) return false;
            rule = list[index];
            return rule != null;
        }
        #endregion

        #region Curseur
        // L'herbe (détails) n'est dessinée qu'à moins de "Detail Distance" de la caméra : trop loin, on peint sans rien voir.
        private static void DrawGrassDistanceHint(SceneView view, Terrain terrain, Vector3 hit, BrushSettings s)
        {
            if (s.mode != BrushMode.AddGrass && s.mode != BrushMode.EraseGrass) return;
            float distance = Vector3.Distance(view.camera.transform.position, hit);
            float limit = terrain.detailObjectDistance;
            if (distance <= limit) return;

            var style = new GUIStyle(EditorStyles.boldLabel) { normal = { textColor = new Color(1f, 0.75f, 0.2f) } };
            Handles.Label(hit + Vector3.up * 2f,
                "L'herbe ne s'affiche qu'à " + Mathf.RoundToInt(limit) + " m de la caméra (là : " + Mathf.RoundToInt(distance) + " m).\n" +
                "Approche-toi, ou augmente « Detail Distance » du Terrain (max 250).", style);
        }

        // L'herbe vit dans une grille de cases (souvent ~1 m) : sous ~3 cases de rayon, un coup tombe sur presque rien.
        // Le cercle affiché et le rayon réellement utilisé sont donc relevés à ce minimum.
        private static float EffectiveRadius(Terrain terrain, BrushSettings s)
        {
            if (s.mode != BrushMode.AddGrass && s.mode != BrushMode.EraseGrass) return s.radius;
            TerrainData data = terrain.terrainData;
            float cell = data.size.x / Mathf.Max(1, data.detailWidth - 1);
            return Mathf.Max(s.radius, cell * 3f);
        }

        private static void DrawCursor(Terrain terrain, Vector3 hit, BrushSettings s)
        {
            Color color = ModeColor(s.mode);
            Handles.color = color;
            float radius = EffectiveRadius(terrain, s);
            DrawProjectedCircle(terrain, hit, radius);
            Handles.color = new Color(color.r, color.g, color.b, 0.45f);
            DrawProjectedCircle(terrain, hit, radius * 0.5f);
        }

        // Cercle posé sur le relief (suit la hauteur du terrain).
        private static void DrawProjectedCircle(Terrain terrain, Vector3 center, float radius)
        {
            const int segments = 48;
            TerrainData data = terrain.terrainData;
            Vector3 origin = terrain.transform.position;
            var points = new Vector3[segments + 1];
            for (int i = 0; i <= segments; i++)
            {
                float a = i / (float)segments * Mathf.PI * 2f;
                float x = center.x + Mathf.Cos(a) * radius;
                float z = center.z + Mathf.Sin(a) * radius;
                float nx = Mathf.Clamp01((x - origin.x) / data.size.x);
                float nz = Mathf.Clamp01((z - origin.z) / data.size.z);
                points[i] = new Vector3(x, origin.y + data.GetInterpolatedHeight(nx, nz) + 0.15f, z);
            }
            Handles.DrawPolyLine(points);
        }

        private static Color ModeColor(BrushMode mode)
        {
            switch (mode)
            {
                case BrushMode.Raise: return new Color(0.4f, 1f, 0.5f);
                case BrushMode.Lower: return new Color(1f, 0.5f, 0.35f);
                case BrushMode.Smooth: return new Color(0.5f, 0.8f, 1f);
                case BrushMode.Flatten: return new Color(1f, 0.9f, 0.4f);
                case BrushMode.PaintTexture: return new Color(0.8f, 0.6f, 1f);
                case BrushMode.Overlay: return new Color(1f, 0.55f, 0.9f);
                case BrushMode.AddGrass: return new Color(0.5f, 1f, 0.3f);
                case BrushMode.AddTrees: return new Color(0.2f, 0.8f, 0.4f);
                case BrushMode.AddFoliage: return new Color(0.7f, 1f, 0.5f);
                default: return new Color(1f, 0.3f, 0.3f);
            }
        }
        #endregion
    }
}
