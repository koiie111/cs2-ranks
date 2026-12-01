param([Parameter(Mandatory)][string]$QaRoot)
$ErrorActionPreference='Stop'
$qa=(Resolve-Path -LiteralPath $QaRoot).Path
if(!(Test-Path "$qa/ranks-perf-qa.marker")){throw 'Only marked disposable QA is supported'}
$driver="$qa/game/csgo/addons/counterstrikesharp/plugins/HudQa"
function Send-Qa($id,$action,$value=0) {
  @{id=$id;action=$action;value=$value}|ConvertTo-Json -Compress|Set-Content "$driver/command.json"
  $deadline=[DateTime]::UtcNow.AddSeconds(5)
  do {
    Start-Sleep -Milliseconds 100
    $ack=Get-Content "$driver/ack.json" -Raw -ErrorAction SilentlyContinue|ConvertFrom-Json
  }while($ack.Id -ne $id -and [DateTime]::UtcNow -lt $deadline)
  if($ack.Id -ne $id){throw "Driver did not acknowledge $id"}
}
Send-Qa perf-pause pause
Send-Qa perf-max setxp 100000
foreach($phase in @('baseline','closed','closed-promotion','home','stats')) {
  $start=[DateTime]::UtcNow
  $action=switch($phase){'baseline'{'baseline'};'closed-promotion'{'promotionperf'};default{'perf'}}
  $value=switch($phase){'home'{1};'stats'{2};default{0}}
  Send-Qa "perf-$phase-$($start.Ticks)" $action $value
  $path="$driver/perf-$phase.json"
  $deadline=$start.AddSeconds(45)
  do {
    Start-Sleep -Milliseconds 250
    $result=Get-Item -LiteralPath $path -ErrorAction SilentlyContinue
  }while(($null -eq $result -or $result.LastWriteTimeUtc -lt $start) -and [DateTime]::UtcNow -lt $deadline)
  if($null -eq $result -or $result.LastWriteTimeUtc -lt $start){throw "No fresh $phase result"}
  Write-Output "Completed native HUD $phase"
}
