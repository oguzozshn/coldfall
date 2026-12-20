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

## First-Party Authored Visual Assets

- **Zombie Rig, Blendshapes, Four Clothing Sets & Three Locomotion Sets:** `Assets/Art/Characters/Zombie/` (hand-authored for Coldfall; zero third-party character assets, per 7.12 rule 5).
- **First-Person Arms, Held Melee Weapons, Firearms, Antifungal Vials & Barricade Planks:** `Assets/Art/FirstPerson/` and `Assets/Art/Weapons/`.
- **Master Trim Sheets & Custom URP Shaders (`SeasonTrimLit`, `ZombieFungalLit`):** `Assets/Art/Textures/` and `Assets/Art/Shaders/`.
