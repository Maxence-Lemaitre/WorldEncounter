# Easy Terrain

Outil d'édition de terrain pour Unity 6 (URP) : création, relief, textures, végétation, pinceaux et shader anti-répétition, dans une seule fenêtre.

## Installation
1. Importer le package. Dossier créé : `Assets/EasyTerrain`.
2. Projet en **Universal Render Pipeline** (requis pour l'onglet Anti-répétition).
3. Menu **Tools > Easy Terrain > Ouvrir**.

## Contenu
- `Editor/` : fenêtre, pinceaux, génération de relief, peinture auto des textures, végétation.
- `Runtime/EasyTerrainProfile.cs` : profil (ScriptableObject) qui décrit les règles de peinture et de végétation.
- `Shaders/` : shader `EasyTerrain/TerrainAntiTile` et matériau `Terrain_AntiTile` (casse la répétition des textures).

## Prise en main
1. Créer un profil : *Create > Easy Terrain > Profil* (ou depuis la fenêtre).
2. Onglet **Terrain** : créer un terrain, puis « tout générer depuis le profil ».
3. Onglets **Relief**, **Textures**, **Végétation** : retouches et peinture automatique.
4. Onglet **Pinceau** : sculpter et peindre dans la Scene (Undo pris en charge).
5. Onglet **Anti-répétition** : appliquer le matériau au terrain et régler la force par couche.

## Compatibilité
Unity 6 ou supérieur, Universal Render Pipeline. Éditeur uniquement (aucun code embarqué dans les builds, hors le profil).

## Support
Voir la page du produit sur l'Asset Store.
