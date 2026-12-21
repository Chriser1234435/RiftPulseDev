$ErrorActionPreference='Stop'
$root='C:\Users\chris\Documents\RiftPulse Audio Worktree'
$out=Join-Path $root 'public\downloads'
New-Item -ItemType Directory -Force -Path $out | Out-Null
$utf8=New-Object System.Text.UTF8Encoding($false)

$targets=@(
 @{Dir='quest';Label='1.40.8';PackageVersion='1.40.8_7379'},
 @{Dir='quest-1.45.3';Label='1.45.3';PackageVersion='1.45.3_30054'}
)

foreach($target in $targets){
 $dir=Join-Path $root ('mods\'+$target.Dir)
 $build=Join-Path $dir 'build'
 $staging=Join-Path $root ('dist\quest-modular-'+$target.Label+'-0.7.9')
 if(Test-Path $staging){Remove-Item $staging -Recurse -Force}
 New-Item -ItemType Directory -Force -Path $staging | Out-Null

 # Keep the existing Quest Core mod ID stable for upgrades; Core's native binary has its own filename.
 $modPath=Join-Path $dir 'mod.json'
 $core=Get-Content $modPath -Raw | ConvertFrom-Json
 $core.name='RiftPulse'
 $core.id='riftpulse'
 $core.id='riftpulse'
 $core.version='0.7.9'
 $core.packageVersion=$target.PackageVersion
 $core.modFiles=@('libriftpulse.so')
 $core.description="RiftPulse Core dependency for Beat Saber Quest $($target.Label). Provides the single menu, secure device pairing, shared feed transport and module discovery."
 [IO.File]::WriteAllText($modPath, ($core | ConvertTo-Json -Depth 20), $utf8)

 foreach($qpmName in @('qpm.json','qpm.shared.json')){
  $qpmPath=Join-Path $dir $qpmName
  if(-not (Test-Path $qpmPath)){continue}
  $qpm=Get-Content $qpmPath -Raw | ConvertFrom-Json
  $info=if($qpm.info){$qpm.info}else{$qpm.config.info}
  $info.name='RiftPulse'
  $info.id='riftpulse'
  $info.version='0.7.9'
  $info.additionalData.overrideSoName='libriftpulse.so'
  [IO.File]::WriteAllText($qpmPath, ($qpm | ConvertTo-Json -Depth 40), $utf8)
 }

 $coreStage=Join-Path $staging 'core'
 New-Item -ItemType Directory -Force -Path $coreStage | Out-Null
 Copy-Item $modPath (Join-Path $coreStage 'mod.json') -Force
 $coreSo=Join-Path $build 'libriftpulse.so'
 if(-not (Test-Path $coreSo)){throw "$($target.Label) Core binary missing: $coreSo"}
 Copy-Item $coreSo $coreStage -Force

 $coreQmod=Join-Path $out "RiftPulse-Quest-$($target.Label)-Core-0.7.9.qmod"
 $tmpZip=Join-Path $staging 'core.zip'
 Compress-Archive -Path (Join-Path $coreStage '*') -DestinationPath $tmpZip -CompressionLevel Optimal
 if(Test-Path $coreQmod){Remove-Item $coreQmod -Force}
 Move-Item $tmpZip $coreQmod -Force

 foreach($module in @(
  @{Key='chat';Name='RiftPulse Chat';Id='riftpulse-chat';Binary='libriftpulse-chat.so'},
  @{Key='bsr';Name='RiftPulse Song Requests';Id='riftpulse-bsr';Binary='libriftpulse-bsr.so'},
  @{Key='audio';Name='RiftPulse Audio';Id='riftpulse-audio';Binary='libriftpulse-audio.so'}
 )){
  $manifestPath=Join-Path $dir ("modules\"+$module.Key+'.mod.json')
  if(-not (Test-Path $manifestPath)){throw "$($target.Label) $($module.Key) module manifest missing"}
  $manifest=Get-Content $manifestPath -Raw | ConvertFrom-Json
  $manifest.name=$module.Name
  $manifest.id=$module.Id
  $manifest.version='0.7.9'
  $manifest.packageVersion=$target.PackageVersion
  $manifest.dependencies=@(@{
   id='riftpulse'
   version='^0.7.9'
   downloadIfMissing="https://app.riftpulse.me/downloads/RiftPulse-Quest-$($target.Label)-Core-0.7.9.qmod"
  })
  $manifest.modFiles=@($module.Binary)
  $manifestPath | Out-Null
  $moduleStage=Join-Path $staging $module.Key
  New-Item -ItemType Directory -Force -Path $moduleStage | Out-Null
  [IO.File]::WriteAllText((Join-Path $moduleStage 'mod.json'), ($manifest | ConvertTo-Json -Depth 12), $utf8)
  $binary=Join-Path $build $module.Binary
  if(-not (Test-Path $binary)){throw "$($target.Label) $($module.Key) module binary missing: $binary"}
  Copy-Item $binary $moduleStage -Force

  $moduleQmod=Join-Path $out "RiftPulse-Quest-$($target.Label)-$($module.Key.ToUpper())-0.7.9.qmod"
  $moduleZip=Join-Path $staging ($module.Key+'.zip')
  Compress-Archive -Path (Join-Path $moduleStage '*') -DestinationPath $moduleZip -CompressionLevel Optimal
  if(Test-Path $moduleQmod){Remove-Item $moduleQmod -Force}
  Move-Item $moduleZip $moduleQmod -Force
  Write-Output "$([IO.Path]::GetFileName($moduleQmod)): $((Get-Item $moduleQmod).Length) bytes"
 }

 # Combined download contains the four independent QMODs, not a merged runtime.
 $bundleRoot=Join-Path $staging 'RiftPulse Modular Install'
 New-Item -ItemType Directory -Force -Path $bundleRoot | Out-Null
 $moduleFiles=@(
  $coreQmod,
  (Join-Path $out "RiftPulse-Quest-$($target.Label)-CHAT-0.7.9.qmod"),
  (Join-Path $out "RiftPulse-Quest-$($target.Label)-BSR-0.7.9.qmod"),
  (Join-Path $out "RiftPulse-Quest-$($target.Label)-AUDIO-0.7.9.qmod")
 )
 foreach($file in $moduleFiles){Copy-Item $file $bundleRoot -Force}
 $readme=@"
RIFTPULSE QUEST MODULAR INSTALL - $($target.Label) - v0.7.9

Install RiftPulse Core first. Then install any optional modules you use:
- CHAT: combined Twitch, TikTok and YouTube chat display.
- BSR: song-request queue and controls.
- AUDIO: in-game Text-to-Speech and Sound Alerts.

The RiftPulse hub displays only modules that successfully load. A missing module does not create its panel or run its feature loop.
Core owns the single RiftPulse menu, pairing, shared settings and feed transport. Optional module QMODs require Core 0.7.9.
Install the .qmod files individually with QuestPatcher or your normal Quest mod manager. Do not install two copies of the same module.
Existing Beat Saber UserData/RiftPulse configuration is preserved.
"@
 [IO.File]::WriteAllText((Join-Path $bundleRoot 'README.txt'),$readme,$utf8)
 $bundleZip=Join-Path $out "RiftPulse-Quest-$($target.Label)-Modular-0.7.9.zip"
 if(Test-Path $bundleZip){Remove-Item $bundleZip -Force}
 Compress-Archive -Path (Join-Path $bundleRoot '*') -DestinationPath $bundleZip -CompressionLevel Optimal

 # Validate archives as ZIP containers and confirm each library/manifest pair is at archive root.
 foreach($file in $moduleFiles){
  $zip=[IO.Compression.ZipFile]::OpenRead($file)
  try {
   $entry=$zip.GetEntry('mod.json')
   if(-not $entry){throw "QMOD missing root mod.json: $file"}
   $stream=$entry.Open()
   try {
    $first=New-Object byte[] 3
    $read=$stream.Read($first,0,3)
    if($read -ge 3 -and $first[0] -eq 0xEF -and $first[1] -eq 0xBB -and $first[2] -eq 0xBF) {
     throw "QMOD manifest has UTF-8 BOM; MBF JSON parser rejects it: $file"
    }
   } finally { $stream.Dispose() }
  } finally { $zip.Dispose() }
  $entries=@(& tar -tf $file)
  if($LASTEXITCODE -ne 0){throw "QMOD archive inspection failed: $file"}
  if($entries -notcontains 'mod.json'){throw "QMOD missing mod.json: $file"}
 }
 $bundleEntries=@(& tar -tf $bundleZip)
 if($LASTEXITCODE -ne 0){throw "Bundle ZIP inspection failed: $bundleZip"}
 foreach($file in $moduleFiles){
  if($bundleEntries -notcontains [IO.Path]::GetFileName($file)){throw "Bundle ZIP missing $file"}
 }
 if($target.Label -eq '1.40.8'){ Copy-Item $coreQmod (Join-Path $out 'RiftPulse.Quest.qmod') -Force }
 if($target.Label -eq '1.45.3'){ Copy-Item $coreQmod (Join-Path $out 'RiftPulse.Quest-1.45.3.qmod') -Force }
 Write-Output "Core: $([IO.Path]::GetFileName($coreQmod)) / SHA256 $((Get-FileHash $coreQmod -Algorithm SHA256).Hash)"
 Write-Output "Bundle: $([IO.Path]::GetFileName($bundleZip)) / $((Get-Item $bundleZip).Length) bytes"
}
Write-Output 'Quest modular QMOD packaging and ZIP validation completed.'
