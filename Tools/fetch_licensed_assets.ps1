# Downloads the CC0 licensed models and PBR textures used by Coldfall (see CREDITS.md).
# Models land in Assets/Art/Licensed (imported by glTFast); raw textures land in
# Library/ColdfallLicensedRaw and are luminance-clamped into Assets/Art/Textures/PBR by
# Coldfall.Editor.Art.LicensedAssetIntegrator.
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
$root = Split-Path -Parent $PSScriptRoot
$licensed = Join-Path $root 'Assets/Art/Licensed'
$rawTex = Join-Path $root 'Library/ColdfallLicensedRaw/Textures'
New-Item -ItemType Directory -Force -Path $licensed, $rawTex | Out-Null

function Get-File([string]$url, [string]$dest) {
    if (Test-Path $dest) { return }
    New-Item -ItemType Directory -Force -Path (Split-Path -Parent $dest) | Out-Null
    Invoke-WebRequest -Uri $url -OutFile $dest -UseBasicParsing
    Write-Output ("  + " + $dest.Substring($root.Length + 1))
}

# 1. Poly Haven PBR textures (CC0): albedo + OpenGL normal, 1k.
$textures = 'brown_mud_leaves_01', 'asphalt_02', 'weathered_plank_siding', 'weathered_brown_planks',
            'concrete_layers_02', 'corrugated_iron_02', 'rusty_metal_02', 'bark_brown_02',
            'roof_slates_02', 'red_brick_03'
foreach ($id in $textures) {
    $files = Invoke-RestMethod -Uri "https://api.polyhaven.com/files/$id"
    Get-File $files.Diffuse.'1k'.jpg.url (Join-Path $rawTex "${id}_diff.jpg")
    Get-File $files.nor_gl.'1k'.jpg.url (Join-Path $rawTex "${id}_nor.jpg")
}

# 2. Poly Haven hero weapon models (CC0), glTF 1k with textures.
$models = 'crowbar_01', 'hatchet', 'sledgehammer_01', 'wooden_axe'
foreach ($id in $models) {
    $files = Invoke-RestMethod -Uri "https://api.polyhaven.com/files/$id"
    $g = $files.gltf.'1k'.gltf
    $dir = Join-Path $licensed "PolyHaven/Models/$id"
    Get-File $g.url (Join-Path $dir "$id.gltf")
    foreach ($inc in $g.include.PSObject.Properties) {
        Get-File $inc.Value.url (Join-Path $dir $inc.Name)
    }
}

# 3. Quaternius (CC0) buildings and survival weapons via the public showcase mirror.
$q = 'https://raw.githubusercontent.com/trebeljahr/quaternius-showcase/main/public/glb/'
$buildings = '1Story_GableRoof_Mat', '2Story_GableRoof_Mat', '1Story_Mat', '2Story_Mat',
             '2Story_Sidehouse_Mat', '1Story_Sign_Mat', '2Story_Wide_Mat'
foreach ($b in $buildings) { Get-File ($q + "buildings_pack_3/$b.glb") (Join-Path $licensed "Quaternius/Buildings/$b.glb") }
foreach ($w in 'Shotgun_1', 'Knife') { Get-File ($q + "survival_pack/$w.glb") (Join-Path $licensed "Quaternius/Survival/$w.glb") }

# 4. Adult-proportioned rigged + animated Zombie (CC-BY 3.0, bachosoftdesign, poly.pizza/m/xqEzosAVYX).
Get-File 'https://static.poly.pizza/8181fd4f-facb-4b10-83c3-43852fd69376.glb' (Join-Path $licensed 'Bachosoft/Characters/BachosoftZombie.glb')

Write-Output 'Licensed asset fetch complete.'
