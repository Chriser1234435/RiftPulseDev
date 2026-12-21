$ErrorActionPreference = 'Stop'
$root = 'C:\Users\chris\Documents\RiftPulse Audio Worktree'
$version = '0.8.4'
$pcvr = Join-Path $root 'mods\pcvr'
$out = Join-Path $root 'public\downloads'
$bin = Join-Path $pcvr 'bin\Release\net472'
$factoryPath = Join-Path $pcvr 'RiftPulseTextureFactory.cs'
$factorySource = Get-Content $factoryPath -Raw
$tintStart = $factorySource.IndexOf('public static void ApplyTintedColor')
$materialStart = $factorySource.IndexOf('public static void ApplyUiMaterial(')
$materialEnd = $factorySource.IndexOf('public static void ApplyUiMaterialToSubtree')
if ($tintStart -lt 0 -or $materialStart -lt 0 -or $materialEnd -lt $materialStart) { throw 'PCVR shared UI texture factory could not be validated.' }
$tintSource = $factorySource.Substring($tintStart, $materialStart - $tintStart)
$materialSource = $factorySource.Substring($materialStart, $materialEnd - $materialStart)
if (-not $factorySource.Contains('Resources.FindObjectsOfTypeAll<Material>()') -or
    -not $factorySource.Contains('candidate.name, "UINoGlow"') -or
    $factorySource.Contains('Shader.Find("UI/Default")')) {
  throw 'Refusing to package PCVR without Beat Saber native UINoGlow material.'
}
if (-not $tintSource.Contains('imageView.color0 = color') -or
    -not $tintSource.Contains('imageView.color1 = color') -or
    $tintSource.Contains('imageView.color0 = Color.white') -or
    $tintSource.Contains('imageView.color1 = Color.white') -or
    $materialSource -match 'color0\s*=|color1\s*=') {
  throw 'Refusing to package PCVR: HMUI panel tint regression detected.'
}
$stage = Join-Path $root "dist\pcvr-$version"
$plugins = Join-Path $stage 'Plugins'
New-Item -ItemType Directory -Force -Path $out | Out-Null
if (Test-Path $stage) { Remove-Item $stage -Recurse -Force }
New-Item -ItemType Directory -Force -Path $plugins | Out-Null

$specs = @(
  @{ Key='Core'; Assembly='RiftPulse.Pcvr'; Manifest=(Join-Path $pcvr 'manifest.json') },
  @{ Key='Chat'; Assembly='RiftPulse.Pcvr.Chat'; Manifest=(Join-Path $pcvr 'RiftPulse.Pcvr.Chat.manifest.json') },
  @{ Key='BSR'; Assembly='RiftPulse.Pcvr.Bsr'; Manifest=(Join-Path $pcvr 'RiftPulse.Pcvr.Bsr.manifest.json') },
  @{ Key='Audio'; Assembly='RiftPulse.Pcvr.Audio'; Manifest=(Join-Path $pcvr 'RiftPulse.Pcvr.Audio.manifest.json') }
)

foreach ($spec in $specs) {
  $dll = Join-Path $bin ($spec.Assembly + '.dll')
  if (-not (Test-Path $dll)) { throw "Missing build output: $dll" }
  $sourceManifest = Get-Content $spec.Manifest -Raw | ConvertFrom-Json
  if ($sourceManifest.version -ne $version) { throw "$($spec.Key) source manifest version is $($sourceManifest.version), expected $version." }

  # Every plugin assembly embeds its own BSIPA manifest. Validate the embedded
  # resource and never copy loose sidecar manifests into Plugins or ZIP roots.
  $assembly = [Reflection.Assembly]::LoadFile($dll)
  $resourceName = $spec.Assembly + '.manifest.json'
  if (@($assembly.GetManifestResourceNames()) -notcontains $resourceName) {
    throw "$($spec.Key) DLL is missing its embedded BSIPA manifest '$resourceName'."
  }
  $manifestStream = $assembly.GetManifestResourceStream($resourceName)
  try {
    $reader = New-Object IO.StreamReader($manifestStream)
    try { $embeddedManifest = $reader.ReadToEnd() | ConvertFrom-Json }
    finally { $reader.Dispose() }
  } finally { if ($manifestStream) { $manifestStream.Dispose() } }
  if ($embeddedManifest.version -ne $version) {
    throw "$($spec.Key) embedded manifest version is $($embeddedManifest.version), expected $version."
  }

  Copy-Item $dll (Join-Path $plugins ([IO.Path]::GetFileName($dll))) -Force
  Copy-Item $dll (Join-Path $out ($spec.Assembly + '.dll')) -Force
}

# System.Speech is not part of Beat Saber’s Managed folder. Ship the framework
# assembly next to the Audio plugin so Mono can resolve it in the plugin folder.
$systemSpeech = Join-Path $bin 'System.Speech.dll'
if (-not (Test-Path $systemSpeech)) { throw 'System.Speech.dll was not copied to the Audio build output.' }
Copy-Item $systemSpeech (Join-Path $plugins 'System.Speech.dll') -Force
Copy-Item $systemSpeech (Join-Path $out 'System.Speech.dll') -Force

$readme = @"
RIFTPULSE PCVR $version - MODULAR INSTALL

Supported game: Beat Saber PCVR 1.40.8

Plugins contains:
- RiftPulse.Pcvr.dll       - Core (required; BSIPA manifest embedded in DLL)
- RiftPulse.Pcvr.Chat.dll  - Live Chat
- RiftPulse.Pcvr.Bsr.dll   - Song Requests
- RiftPulse.Pcvr.Audio.dll - Audio & Events
- System.Speech.dll        - Windows speech synthesis dependency for Audio & Events

All four plugin assemblies embed their own BSIPA manifest. The Audio module's
System.Speech.dll dependency is included beside the plugin. There are no loose
manifest sidecars in this package. Do not add separate manifest.json or
.manifest.json files to Plugins; duplicate metadata can prevent a plugin entry point from loading.

EASY INSTALL - COPY THE PLUGINS FOLDER
1. Fully close Beat Saber.
2. Open this ZIP file and copy its Plugins folder.
3. Paste Plugins into the Beat Saber 1.40.8 game folder containing Beat Saber.exe.
4. If Windows asks, choose Merge folders and Replace the existing RiftPulse DLL files.
5. Launch Beat Saber. RiftPulse appears in the Mods panel.
PERFORMANCE:
- Chat state reconciliation runs only when enabled state changes.
- Unchanged feed and queue snapshots do not rebuild the complete UI.
- Chat font discovery is cached.
- Chat and BSR floating screens are repositioned across lobby/gameplay transitions rather than rebuilt.

Your UserData\RiftPulse account, pairing, and configuration files are preserved.
"@
[IO.File]::WriteAllText((Join-Path $stage 'README.txt'), $readme, (New-Object System.Text.UTF8Encoding($false)))
[IO.File]::WriteAllText((Join-Path $out 'PCVR-README.txt'), $readme, (New-Object System.Text.UTF8Encoding($false)))

$bundle = Join-Path $out "RiftPulse-PCVR-$version-Bundle.zip"
$alias = Join-Path $out "RiftPulse.Pcvr-$version.zip"
foreach ($path in @($bundle,$alias)) { if (Test-Path $path) { Remove-Item $path -Force } }
Compress-Archive -Path (Join-Path $stage '*') -DestinationPath $bundle -CompressionLevel Optimal
Copy-Item $bundle $alias -Force
Copy-Item $bundle (Join-Path $out 'RiftPulse.Pcvr.zip') -Force

foreach ($spec in $specs) {
  $individual = Join-Path $out ("RiftPulse.Pcvr-" + $spec.Key + "-$version.zip")
  if (Test-Path $individual) { Remove-Item $individual -Force }
  $tmp = Join-Path $root "dist\pcvr-single-$($spec.Key)-$version"
  if (Test-Path $tmp) { Remove-Item $tmp -Recurse -Force }
  New-Item -ItemType Directory -Force -Path (Join-Path $tmp 'Plugins') | Out-Null
  Copy-Item (Join-Path $bin ($spec.Assembly + '.dll')) (Join-Path (Join-Path $tmp 'Plugins') ($spec.Assembly + '.dll')) -Force
  if ($spec.Key -eq 'Audio') {
    Copy-Item $systemSpeech (Join-Path (Join-Path $tmp 'Plugins') 'System.Speech.dll') -Force
  }
  $moduleReadme = @"
RIFTPULSE PCVR $version - $($spec.Key)
Beat Saber PCVR 1.40.8

INSTALL
1. Close Beat Saber.
2. Copy the Plugins folder from this ZIP.
3. Paste it into the Beat Saber folder containing Beat Saber.exe.
4. Choose Merge/Replace if Windows asks.
5. Launch Beat Saber.

This ZIP contains $($spec.Assembly).dll$(if ($spec.Key -eq 'Audio') { ' and System.Speech.dll (the Windows speech synthesis dependency).' } else { '.' })
RiftPulse Core is required. For the complete Core + Chat + Song Requests + Audio setup, use RiftPulse.Pcvr-$version.zip.
"@
  [IO.File]::WriteAllText((Join-Path $tmp 'README.txt'), $moduleReadme, (New-Object System.Text.UTF8Encoding($false)))
  Compress-Archive -Path (Join-Path $tmp '*') -DestinationPath $individual -CompressionLevel Optimal
}

$names = @(& tar -tf $bundle)
if ($LASTEXITCODE -ne 0) { throw 'Could not inspect the generated PCVR bundle.' }
foreach ($name in @('Plugins/RiftPulse.Pcvr.dll','Plugins/RiftPulse.Pcvr.Chat.dll','Plugins/RiftPulse.Pcvr.Bsr.dll','Plugins/RiftPulse.Pcvr.Audio.dll','Plugins/System.Speech.dll')) {
  if ($names -notcontains $name) { throw "Bundle missing $name" }
}
$looseManifests = @($names | Where-Object { $_ -match '(^|/)manifest\.json$|\.manifest\.json$|RiftPulseManifest\.json$' })
if ($looseManifests.Count -gt 0) {
  throw "Bundle contains loose manifest files; every assembly must use its embedded BSIPA metadata: $($looseManifests -join ', ')"
}

Write-Output "PCVR $version bundle verified: $bundle"
Write-Output "Bundle SHA256: $((Get-FileHash $bundle -Algorithm SHA256).Hash)"
Write-Output "Alias SHA256: $((Get-FileHash $alias -Algorithm SHA256).Hash)"
