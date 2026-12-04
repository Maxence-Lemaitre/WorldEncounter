using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace EasyTerrain.EditorTools
{
    /// <summary>
    /// Undo complet d'un TerrainData. Enregistrer seulement le TerrainData ne suffit pas : les alphamaps (textures peintes)
    /// sont des Texture2D séparées, absentes de son Undo -> Ctrl+Z ne défaisait pas les coups de pinceau texture.
    /// </summary>
    public static class TerrainUndo
    {
        private static readonly List<Object> buffer = new List<Object>();

        public static void Register(TerrainData data, string name)
        {
            if (data == null) return;
            buffer.Clear();
            buffer.Add(data);
            Texture2D[] alphamaps = data.alphamapTextures;
            if (alphamaps != null)
                for (int i = 0; i < alphamaps.Length; i++)
                    if (alphamaps[i] != null) buffer.Add(alphamaps[i]);
            Undo.RegisterCompleteObjectUndo(buffer.ToArray(), name);
            buffer.Clear();
        }

        /// <summary>À appeler après un Undo/Redo : resynchronise la heightmap GPU, le collider et le rendu.</summary>
        public static void Refresh(Terrain terrain)
        {
            if (terrain == null || terrain.terrainData == null) return;
            terrain.terrainData.SyncHeightmap();
            terrain.Flush();
            SceneView.RepaintAll();
        }
    }
}
