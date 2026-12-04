# Terrain procédural infini (module EasyTerrain.Procedural)

Dossier à placer dans `Runtime/` d'EasyTerrain : `.../EasyTerrain/Runtime/Procedural/`.
**Pas de fichier .asmdef** dans ce dossier : il se compile avec `EasyTerrainProfile` (qui est dans `Runtime/`).

## Mise en place

1. `Create > Easy Terrain/Procedural/Réglages du monde` : un asset `WorldSettings`.
2. `Create > Easy Terrain/Procedural/Biome` : un asset par biome. Tu y mets son climat (température, humidité), sa rareté,
   et un **EasyTerrainProfile** (layers, trees, foliage, details) : tout ce que ton outil fabrique déjà.
3. Glisse les biomes dans la liste `Biomes` de WorldSettings (le premier sert de secours).
4. Crée un GameObject vide à l'origine, ajoute `ProceduralTerrainStreamer`, assigne `WorldSettings` et le joueur (`Target`).
5. Lance la scène. Après un changement de réglage : clic droit sur le composant > `Régénérer tout`.

## Schéma du rendu

```
Joueur (chunk central)
│
├── anneau collider       (1 chunk)   TerrainCollider actif, 1 activation par image
├── anneau ombres         (2 chunks)  le terrain projette des ombres
├── anneau végétation     (auto)      arbres + feuillage + herbe générés (≈ distance d'affichage + 1 chunk)
└── anneau d'affichage    (5 chunks)  relief + textures seulement ; précision du relief décroissante
```

## Ce qui est optimisé pour le rendu

| Optimisation | Effet |
|---|---|
| Palette locale : 4 textures par chunk (`Max Layers Per Chunk`) | une seule passe de rendu par chunk au lieu d'une passe par groupe de 4 couches |
| Basemap à 150 m + résolution 128 | le terrain lointain n'utilise qu'une texture pré-mélangée |
| Précision du relief variable (4 près, 24 loin) | beaucoup moins de triangles au loin |
| Végétation limitée à l'anneau végétation | pas d'arbres ni d'herbe générés, ni envoyés au terrain, hors de portée de vue |
| Patchs d'herbe de 32 + densité 0.8 | moins d'appels de rendu pour l'herbe |
| Ombres du terrain limitées à 2 chunks | moins de passes d'ombre |
| Colliders limités à 1 chunk | pas de calcul de physique pour les chunks lointains |
| Reflection Probes coupées sur le terrain | un passage de rendu en moins |
| Instancing, pas d'auto-connect | rendu instancié, pas de scan des voisins par Unity |
| Heightmap 129 (un échantillon / 2 m), alphamap 128 | calcul 4x plus rapide et mémoire divisée par 4 par rapport à 257 / 256 |

## Réglages à connaître

- **Max Layers Per Chunk = 4** : le plus rapide. Un biome avec 3 règles de texture + variantes anti-répétition dépasse 4 couches :
  les moins présentes sont retirées du chunk. Pour garder la qualité, mets `Break Repetition` sur 1 ou 2 règles seulement par profil.
  8 = deux passes. 0 = désactivé.
- **Vegetation Radius Chunks = 0** : automatique, calculé depuis `Tree Distance` et `Detail Object Distance`.
- **Heightmap Resolution** : 129 par défaut. Passe à 257 si tu veux plus de détail (4x plus cher).
- Un asset `WorldSettings` créé avec une ancienne version garde ses anciennes valeurs : mets les nouvelles à la main.

## Foliage

La liste `foliage` du profil (buissons, fougères...) est posée comme les arbres, avec un plafond séparé (`Max Foliage Per Chunk`).
Donne un LOD / billboard à ces prefabs : sans LOD, le feuillage coûte cher.

## API

- `SampleHeight(x, z)` : altitude sans attendre le chunk (placer le joueur, un village).
- `GetBiomeAt(x, z)` : biome dominant (ambiance, difficulté, quêtes).
- `IsAreaReady(position, rayon)` : attendre avant de lâcher le joueur.
- `PendingWork` : travail restant (écran de chargement).
- Événements `ChunkActivated` / `ChunkDeactivated`.
- `Gizmos` (streamer sélectionné) : vert = chunk avec végétation, vert pâle = relief seul, jaune = en calcul.

## Limites connues

- Les textures lointaines d'un chunk peuvent différer légèrement de celles du voisin quand les deux n'ont pas la même palette.
- Pas d'eau (océan, lacs, rivières) pour l'instant : le relief descend sous `Sea Level` sans plan d'eau.
- Le module n'a pas été compilé dans Unity au moment de l'écriture : envoie les erreurs de Console s'il y en a.
