# Supermarket Section Models — Unity 6 / Built-in Render Pipeline

This package contains 35 low-poly OBJ models: seven section-specific designs, each with five level-color variants. Each model is an independent OBJ with an MTL file.

## Model groups
- Storage: `Storage_Tall_Shelf_L1` through `_L5`
- Butcher: `Butcher_Storage_L1` through `_L5`; `Butcher_Equipment_L1` through `_L5`
- Bakery: `Bakery_Storage_L1` through `_L5`; `Bakery_Equipment_L1` through `_L5`
- Deli: `Deli_Storage_L1` through `_L5`; `Deli_Equipment_L1` through `_L5`

## Tier colors
| Level | Color | Hex approximation |
|---:|---|---|
| 1 | Blue | `#2961B8` |
| 2 | Green | `#2E8C5C` |
| 3 | Yellow | `#E09E29` |
| 4 | Orange | `#D1511F` |
| 5 | Purple | `#7A47AD` |

The tier color is applied to the primary cabinet/shelf panels. Frames and metal components remain neutral so the level color is easy to read.

## Scale and placement
All seven designs use a 2×1 meter footprint, centered at floor level, with the front/display side facing +Z. Heights vary by model and are listed in `ModelCatalog.csv`. These are first-pass blockout assets, not photorealistic production models.

## Unity import
1. The OBJ/MTL models live in `Assets/_Models/SectionModels/`; the editor utility
   lives in `Assets/__Scripts/Editor/SupermarketSectionModelSetup.cs`.
2. Let Unity import the OBJ and MTL files. If MTL materials are not imported,
   create materials from the MTL `Kd` values or use the included editor utility.
3. Use **Tools → Supermarket Section Models → Generate Prefabs**.
4. Prefabs are created in `Assets/_Prefabs/SectionModels/` with a BoxCollider
   matching the 2×1 footprint and model height.

The utility creates tier-coloured Built-in **Standard** materials in
`Assets/_Materials/SectionModels/`, assigns them to the imported meshes, and
saves prefabs. Section assets use their own subfolders so they never overwrite
the build-mode materials or placeables.
