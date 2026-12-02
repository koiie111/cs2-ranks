[CmdletBinding()]
param(
 [string]$Cs2Root='E:/SteamLibrary/steamapps/common/Counter-Strike Global Offensive',
 [string]$Addon='ranks_hud_review_20261201',
 [string]$Output='',
 [string]$Validator=''
)
$ErrorActionPreference='Stop'
$repo=Split-Path $PSScriptRoot -Parent
if($Addon -notmatch '^ranks_hud_[a-z0-9_]+$'){throw 'Use a private ranks_hud_* staging addon name'}
if(!$Output){$Output=Join-Path $repo 'artifacts/ranks_hud_dir.vpk'}
$rc=Join-Path $Cs2Root 'game/bin/win64/resourcecompiler.exe'
if(!(Test-Path -LiteralPath $rc)){throw 'resourcecompiler.exe missing; install CS2 Workshop Tools'}
if ($Validator) {
 & python $Validator (Join-Path $repo 'addon')
 if ($LASTEXITCODE) {throw 'Panorama validation failed'}
}
$content=Join-Path $Cs2Root "content/csgo_addons/$Addon"
$compiled=Join-Path $Cs2Root "game/csgo_addons/$Addon"
New-Item -ItemType Directory -Path $content -Force | Out-Null
Copy-Item (Join-Path $repo 'addon/panorama') $content -Recurse -Force
Copy-Item (Join-Path $repo 'addon/materials') $content -Recurse -Force
$manifest=Get-Content (Join-Path $repo 'addon/manifest.json') -Raw | ConvertFrom-Json
foreach($file in $manifest.files){
 & $rc -i (Join-Path $content $file.source) -game (Join-Path $Cs2Root 'game/csgo') -nop4 -f
 if($LASTEXITCODE){throw "Compile failed: $($file.source)"}
 if(!(Test-Path -LiteralPath (Join-Path $compiled $file.compiled_uri))){throw "No compiled output: $($file.compiled_uri)"}
}
& python (Join-Path $PSScriptRoot 'pack_vpk.py') --compiled $compiled --out $Output
if($LASTEXITCODE){throw 'VPK packing failed (existing outputs are never overwritten)'}
& python (Join-Path $PSScriptRoot 'check_vpk.py') $Output --compiled $compiled
if($LASTEXITCODE){throw 'VPK content verification failed'}
Get-FileHash -LiteralPath $Output -Algorithm SHA256
