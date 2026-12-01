param(
  [Parameter(Mandatory)][string]$QaRoot,
  [Parameter(Mandatory)][string]$BaselineOutput,
  [Parameter(Mandatory)][string]$CurrentOutput,
  [int]$Port=27985,
  [string[]]$Variants=@('A','B','B','A','A','B')
)
$ErrorActionPreference='Stop'
$qa=(Resolve-Path -LiteralPath $QaRoot).Path
if(!(Test-Path -LiteralPath "$qa/ranks-perf-qa.marker")){throw 'Only a disposable marked QA directory is supported'}
$exe=[IO.Path]::GetFullPath("$qa/game/bin/win64/cs2.exe")
if(Get-CimInstance Win32_Process | Where-Object ExecutablePath -eq $exe){throw 'QA executable is already running'}
if((Get-NetTCPConnection -LocalPort $Port -State Listen -ErrorAction SilentlyContinue) -or (Get-NetUDPEndpoint -LocalPort $Port -ErrorAction SilentlyContinue)){throw 'LAN port already occupied'}
$css="$qa/game/csgo/addons/counterstrikesharp"
New-Item -ItemType Directory -Force "$qa/results" | Out-Null
$env:SteamAppId='730';$env:SteamGameId='730'
foreach($index in 0..($Variants.Count-1)) {
  $variant=$Variants[$index]
  $output=if($variant -eq 'A'){$BaselineOutput}else{$CurrentOutput}
  Copy-Item "$output/Ranks.dll","$output/Ranks.deps.json" "$css/plugins/Ranks" -Force
  $result="$css/plugins/RankQa/results.json"
  if(Test-Path -LiteralPath $result){Move-Item -LiteralPath $result -Destination "$qa/results/previous.json" -Force}
  $p=Start-Process $exe -WindowStyle Hidden -WorkingDirectory (Split-Path $exe) -PassThru -RedirectStandardOutput "$qa/results/$index-$variant-out.log" -RedirectStandardError "$qa/results/$index-$variant-err.log" -ArgumentList @('-multirun','-insecure','-condebug','-console','-dev','-novid','-windowed','-w','960','-h','540','-nosound','-ip','127.0.0.1','-port',"$Port",'+sv_lan','1','+sv_hibernate_when_empty','0','+bot_quota','0','+bot_stop','1','+fps_max','120','+map','de_mirage')
  $p.Id | Set-Content "$qa/lan.pid"
  if(!$p.WaitForExit(55000)) {
    if($p.Path -ne $exe){throw 'Unexpected QA process path'}
    Stop-Process -Id $p.Id
    $p.WaitForExit(5000) | Out-Null
  }
  if(!(Test-Path -LiteralPath $result)){throw "No native samples for $index/$variant"}
  Move-Item -LiteralPath $result -Destination "$qa/results/$index-$variant.json" -Force
  $data=Get-Content "$qa/results/$index-$variant.json" -Raw | ConvertFrom-Json
  if($data.outcome -ne 'ok'){throw "Native probe failed: $($data.outcome)"}
  Write-Output "Completed native ${index}/${variant}: $($data.samples.Count) measurements"
}
