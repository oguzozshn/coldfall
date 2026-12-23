# COLDFALL — Third-Party Asset Credits

Maintained at import time as required by [docs/07-art-direction.md](docs/07-art-direction.md), section 7.12:
only commercial-use licences are permitted, imported world meshes are stripped of pack materials and
re-assigned to Coldfall's season-aware trim sheets (`20–70%` clamped albedo luminance), and all
characters, first-person arms, held weapons, shaders, trim sheets, and animations are authored
directly for Coldfall.

## World, Prop, Vehicle, and Particle Assets

| Pack | Author | Licence | Location in Repository | Treatment |
|---|---|---|---|---|
| **Nature Kit (2.1)** | Kenney (`www.kenney.nl`) | [CC0 1.0 Universal (Public Domain)](https://creativecommons.org/publicdomain/zero/1.0/) | `Assets/Art/Packs/Nature/` | Re-materialled to Coldfall autumn/winter palette & `SeasonTrimLit` shader |
| **Furniture Kit** | Kenney (`www.kenney.nl`) | [CC0 1.0 Universal (Public Domain)](https://creativecommons.org/publicdomain/zero/1.0/) | `Assets/Art/Packs/Furniture/` | Re-materialled to `trim_wood` / `trim_metal` sheets (`20–70%` luminance) |
| **Car Kit (1.4)** | Kenney (`www.kenney.nl`) | [CC0 1.0 Universal (Public Domain)](https://creativecommons.org/publicdomain/zero/1.0/) | `Assets/Art/Packs/Vehicles/` | Pickup truck and fairground-gate EMS truck, re-materialled to `trim_metal` |
| **Graveyard Kit (3.0)** | Kenney (`www.kenney.nl`) | [CC0 1.0 Universal (Public Domain)](https://creativecommons.org/publicdomain/zero/1.0/) | `Assets/Art/Packs/Street/` | Streetlight, iron fences, lantern, and wood debris props only (no character meshes imported); re-materialled |
| **Particle Pack (1.1)** | Kenney (`www.kenney.nl`) | [CC0 1.0 Universal (Public Domain)](https://creativecommons.org/publicdomain/zero/1.0/) | `Assets/Art/Packs/Particles/` | Alpha masks tinted by Coldfall `#9FB08A` spore, `#E08A2E` fire, and `#7A2B22` blood decal materials |
| **PBR Texture Set (`brown_mud_leaves_01`, `asphalt_02`, `weathered_plank_siding`, `weathered_brown_planks`, `concrete_layers_02`, `corrugated_iron_02`, `rusty_metal_02`, `bark_brown_02`, `roof_slates_02`, `red_brick_03`)** | Poly Haven (`polyhaven.com`) | [CC0 1.0 Universal (Public Domain)](https://creativecommons.org/publicdomain/zero/1.0/) | `Assets/Art/Textures/PBR/` | Albedo clamped to `20–70%` luminance + OpenGL normal maps bound to `SeasonTrimLit` triplanar materials |
| **Hero Tools & Melee Weapons (`crowbar_01`, `hatchet`, `sledgehammer_01`, `wooden_axe`)** | Poly Haven (`polyhaven.com`) | [CC0 1.0 Universal (Public Domain)](https://creativecommons.org/publicdomain/zero/1.0/) | `Assets/Art/Licensed/PolyHaven/Models/` | Fitted into existing `Weapon_*.prefab` assets (GUIDs preserved) |
| **Buildings Pack 3 (7 town houses & shops)** | Quaternius (`quaternius.com` via public showcase mirror) | [CC0 1.0 Universal (Public Domain)](https://creativecommons.org/publicdomain/zero/1.0/) | `Assets/Art/Licensed/Quaternius/Buildings/` | Re-materialled to Coldfall triplanar PBR materials as `Assets/Art/Prefabs/Valley/Town/*.prefab` |
| **Survival Pack (`Shotgun_1`, `Knife`)** | Quaternius (`quaternius.com` via public showcase mirror) | [CC0 1.0 Universal (Public Domain)](https://creativecommons.org/publicdomain/zero/1.0/) | `Assets/Art/Licensed/Quaternius/Survival/` | Fitted into `Weapon_Shotgun.prefab` and `Weapon_KitchenKnife.prefab` |
| **Zombie (Rigged & Animated)** | bachosoftdesign (`poly.pizza/m/xqEzosAVYX`) | [CC-BY 3.0](https://creativecommons.org/licenses/by/3.0/) | `Assets/Art/Licensed/Bachosoft/Characters/` | Desaturated & luminance-clamped atlas, re-materialled to `ZombieFungalLit` with 4 clothing tints inside `Zombie.prefab` (see amended 7.12 Rule 5) |

## First-Party Authored Visual Assets

- **Fallback Zombie Rig, Blendshapes, Four Clothing Sets & Three Locomotion Sets:** `Assets/Art/Characters/Zombie/` (retained for rig/blendshape validation tests and fallback).
- **First-Person Arms, Held Melee/Firearm Prefabs, Antifungal Vials & Barricade Planks:** `Assets/Art/FirstPerson/` and `Assets/Art/Weapons/`.
- **Master Trim Sheets & Custom URP Shaders (`SeasonTrimLit`, `ZombieFungalLit`):** `Assets/Art/Textures/` and `Assets/Art/Shaders/`.
