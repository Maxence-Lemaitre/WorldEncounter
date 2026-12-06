# DarkWater — eau URP dark fantasy (Unity 6)

Océan infini qui suit la caméra, vagues de Gerstner, profondeur et réfraction, caustiques,
écume de rivage et de crêtes, reflets, lueur spectrale, flottaison, brouillard sous-marin.

## Installation (2 minutes)
1. Copie le dossier `DarkWater` dans `Assets/`.
2. Menu **Tools > DarkWater > 1 - Activer Depth + Opaque Texture (URP)**
   (sinon : URP Asset > Depth Texture + Opaque Texture cochés). Obligatoire : sans ça, pas de profondeur ni de réfraction.
3. Menu **Tools > DarkWater > 2 - Créer l'océan dans la scène**. Crée le matériau, 4 profils et l'objet `Ocean`.
4. Règle le **Y de `Ocean`** sur ton niveau de la mer. Caméra : **Far Clip Plane 3000+**.
5. Monde procédural EasyTerrain : ajoute `WaterProceduralBinder` sur `Ocean`, glisse ton `ProceduralWorldSettings`
   (Y = seaLevel x worldHeight).

## Structure
```
DarkWater
├── Shaders/DarkWaterOcean.shader   DarkWater/Ocean
├── Textures/                       normales A/B, écume, caustiques (tileables)
├── Runtime/
│   ├── WaterSurface      matériau + état + horloge globale (_DarkWaterTime)
│   ├── WaterClipmap      océan infini (8 niveaux, maille 0.5 m -> 64 m)
│   ├── WaterState / WaterProfile / WaterPresets   ambiances
│   ├── WaterMoodBlender  fondu entre profils
│   ├── GerstnerWaves     mêmes vagues côté CPU
│   ├── WaterBuoyancy     flottaison Rigidbody
│   ├── UnderwaterFog     brouillard sous l'eau (sur la caméra)
│   └── WaterProceduralBinder
└── Editor/                         import des textures + menu de setup
```

## Utilisation
- **Changer d'ambiance** : `GetComponent<WaterMoodBlender>().TransitionTo(profile, 8f);`
  Profils : Mer sombre, Marais maudit, Tempête, Mer spectrale (menu clic droit sur un profil pour reset).
- **Flotter** : `WaterBuoyancy` sur un objet avec Rigidbody (+ points de flottaison aux coins).
- **Sous l'eau** : `UnderwaterFog` sur la caméra.
- **Couleur** : `shallowColor` (peu profond) -> `deepColor` ; `crestColor` teinte le haut des vagues ;
  `absorptionDepth` = profondeur de transition, `clarity` = visibilité du fond.
- **Écume** : rivage automatique (lit le depth buffer, suit le relief) ; crêtes via `crestFoamThreshold`.
- **Lueur spectrale** : `glowIntensity` > 0 (veines lumineuses dans les eaux profondes).

## Limites / points d'attention
- Shader et scripts **non testés dans Unity** (pas de compilateur ici). Envoie-moi les erreurs de Console.
- Le Y du transform = niveau de la mer ; la mer ne suit pas un terrain qui bouge.
- Les rivières demandent un mesh dédié (le clipmap est un plan) : à faire ensuite.
- Pas d'ombres reçues sur l'eau depuis les cascades > 1 (ombres du soleil principal seulement).
- Régénérer les textures : `python Docs/gen_water_textures.py <dossier_sortie>` (numpy + Pillow).
