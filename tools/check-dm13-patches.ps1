[CmdletBinding()]
param([string]$CoreRoot='E:/tmp/4ill-dm13-ranks',[string]$DeathmatchRoot='E:/tmp/4ill-dm13')
$ErrorActionPreference='Stop'
$repo=Split-Path $PSScriptRoot -Parent
$stage=Join-Path ([System.IO.Path]::GetTempPath()) ('ranks-dm13-patch-'+[guid]::NewGuid().ToString('N'))
foreach($spec in @(@('core',$CoreRoot,'dm13-core-hud-v1.patch'),@('deathmatch',$DeathmatchRoot,'dm13-deathmatch-promotion-owner.patch'))){
 $target=Join-Path $stage $spec[0]
 New-Item $target -ItemType Directory -Force | Out-Null
 $patch=Join-Path $repo ('compatibility/'+$spec[2])
 # Copy only existing files named by the patch; new /dev/null files must stay absent.
 foreach($line in Get-Content $patch){
  if($line -match '^--- a/(.+)$'){
   $relative=$Matches[1];$dest=Join-Path $target $relative
   New-Item (Split-Path $dest -Parent) -ItemType Directory -Force | Out-Null
   Copy-Item (Join-Path $spec[1] $relative) $dest
  }
 }
 & git -C $target apply --check $patch
 if($LASTEXITCODE){throw "Patch no longer matches $($spec[0])"}
 Write-Output "PASS $($spec[2]) on fresh source copies"
}
Write-Output "Check-only copies: $stage"
