param([switch]$SkipBuild)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$version = '0.6.6'
$project = Join-Path $root 'mods\pcvr\RiftPulse.Pcvr.csproj'
$manifestPath = Join-Path $root 'mods\pcvr\manifest.json'
$built = Join-Path $root 'mods\pcvr\bin\Release\net472\RiftPulse.Pcvr.dll'
$downloads = Join-Path $root 'public\downloads'
# Remove obsolete loose metadata and packages that can cause duplicate manifest discovery.
foreach ($legacyFile in @('manifest.json', 'RiftPulse.Pcvr.manifest.json', 'RiftPulse.Pcvr-0.1.14.zip', 'RiftPulse.Pcvr-0.1.15.zip', 'RiftPulse.Pcvr-0.1.16.zip', 'RiftPulse.Pcvr-0.1.17.zip', 'RiftPulse.Pcvr-0.1.18.zip', 'RiftPulse.Pcvr-0.1.19.zip')) {
    $legacyPath = Join-Path $downloads $legacyFile
    if (Test-Path $legacyPath) { Remove-Item $legacyPath -Force }
}
$install = 'C:\Users\chris\BSManager\BSInstances\1.40.8\Plugins'

# Build the exact source that will be packaged. SkipBuild is a guarded
# packaging-only path for when the game holds the intermediate compiler output
# open; it accepts only a prebuilt DLL whose embedded product version matches
# the package manifest version.
if ($SkipBuild) {
    if (-not (Test-Path $built)) { throw 'Cannot skip PCVR build: the Release DLL is missing.' }
    $fileInfo = [Diagnostics.FileVersionInfo]::GetVersionInfo($built)
    if ([string]::IsNullOrWhiteSpace($fileInfo.ProductVersion) -or
        -not $fileInfo.ProductVersion.StartsWith($version, [StringComparison]::Ordinal)) {
        throw "Cannot skip PCVR build: DLL ProductVersion '$($fileInfo.ProductVersion)' does not match $version."
    }
    Write-Output "Using prebuilt PCVR DLL $($fileInfo.ProductVersion)."
} else {
    dotnet build $project -c Release -p:UseSharedCompilation=false
    if ($LASTEXITCODE -ne 0) { throw 'PCVR build failed.' }
}

$manifest = Get-Content $manifestPath -Raw | ConvertFrom-Json
if ($manifest.version -ne $version) { throw "Manifest version $($manifest.version) does not match $version." }

# Reject malformed XML before packaging any embedded BSML. In particular, a raw
# ampersand in visible text (for example "AUDIO & EVENTS") breaks EntityName parsing.
foreach ($viewFile in Get-ChildItem (Join-Path $root 'mods\pcvr') -File -Filter '*.bsml') {
    try {
        [xml](Get-Content $viewFile.FullName -Raw) | Out-Null
    } catch {
        throw "Invalid BSML XML in $($viewFile.Name): $($_.Exception.Message)"
    }
}

# Validate the current multi-view BSML surface against its controller.
$bsmlPath = Join-Path $root 'mods\pcvr\pairing.bsml'
$controllerPath = Join-Path $root 'mods\pcvr\RiftPulseFlowCoordinator.cs'
$bsmlText = Get-Content $bsmlPath -Raw
$controllerText = Get-Content $controllerPath -Raw
foreach ($componentId in @('riftPulseRoot', 'pairingCodeText', 'statusText', 'accountPlanStatusText', 'premiumRefreshButton', 'connectButton', 'chatToggleButton', 'bsrToggleButton', 'audioOpenButton', 'settingsButton', 'mainTitleText', 'deviceLinkColumn', 'moduleHub', 'moduleCards', 'chatModuleCard', 'bsrModuleCard', 'audioModuleCard')) {
    if ($bsmlText -notmatch ('id="' + [regex]::Escape($componentId) + '"')) {
        throw "BSML component ID missing: $componentId"
    }
    if ($controllerText -notmatch ('UIComponent\("' + [regex]::Escape($componentId) + '"\)')) {
        throw "Controller has no UIComponent binding for: $componentId"
    }
}
if (([regex]::Matches($bsmlText, 'bg="round-rect-panel"')).Count -ne 2 -or
    $bsmlText.Contains('poweredByPanel') -or $bsmlText.Contains('POWERED BY') -or $bsmlText.Contains('INFORMATION')) {
    throw 'PCVR main menu must use exactly two curved panels: Device Link and the module hub.'
}
if (-not $bsmlText.StartsWith('<bg background="round-rect-panel" background-color="#07111DE8">') -or
    $controllerText.Contains('TintDarkPanel') -or
    $controllerText.Contains('ApplyPanelBackgrounds')) {
    throw 'PCVR dashboard must use the native dark BSML root background without replacing HMUI surfaces.'
}
$textureFactoryPath = Join-Path $root 'mods\pcvr\RiftPulseTextureFactory.cs'
$textureFactoryText = Get-Content $textureFactoryPath -Raw
if (-not $textureFactoryText.Contains('Resources.FindObjectsOfTypeAll<Material>()') -or
    -not $textureFactoryText.Contains('candidate.name, "UINoGlow"') -or
    -not $textureFactoryText.Contains('image.material = material') -or
    $textureFactoryText.Contains('Shader.Find("UI/Default")')) {
    throw 'PCVR custom Images must use Beat Saber built-in UINoGlow material.'
}
$configPath = Join-Path $root 'mods\pcvr\RiftPulsePcvrConfig.cs'
$projectText = Get-Content $project -Raw
if (-not (Test-Path $configPath) -or -not $projectText.Contains('RiftPulsePcvrConfig.cs')) {
    throw 'PCVR config.json store is missing from the compiled project.'
}
$configSource = Get-Content $configPath -Raw
if (-not $configSource.Contains('ReadValues(fileName)') -or
    -not $configSource.Contains('StringSplitOptions.RemoveEmptyEntries') -or
    -not $configSource.Contains('pcvr-bsr-panel-pose-v3.txt') -or
    -not $configSource.Contains('JsonConvert.SerializeObject') -or
    -not $configSource.Contains('JsonConvert.DeserializeObject') -or
    -not $configSource.Contains('MigrateLegacyFiles();') -or
    -not $configSource.Contains('RiftPulseUnityValueConverter') -or
    -not $configSource.Contains('ConfigJsonSettings')) {
    throw 'BSR legacy pose migration must support the whitespace-delimited pose format.'
}
foreach ($settingsFile in @('chatsettings.bsml', 'bsrsettings.bsml')) {
    $settingsText = Get-Content (Join-Path $root ('mods\pcvr\' + $settingsFile)) -Raw
    if ($settingsText.Contains('<scrollable-settings-container') -or
        -not $settingsText.Contains('vertical-fit="PreferredSize"') -or
        -not $settingsText.Contains('config.json') -or
        $settingsText -match 'value="(?:panel|bsr-panel)-[xyz]"|value="(?:chat-panel|bsr-panel)-rotation-[xyz]"') {
        throw "Settings page $settingsFile must remain a compact, config-backed single-screen layout without manual XYZ/rotation controls."
    }
}
$audioSettingsText = Get-Content (Join-Path $root 'mods\pcvr\audioSettings.bsml') -Raw
if (-not $audioSettingsText.Contains('<scrollable-settings-container') -or
    -not $audioSettingsText.Contains('</scrollable-settings-container>')) {
    throw "Audio settings must retain BSML's native scrollable curved container."
}
if (-not $controllerText.Contains('RiftPulseSettingsLayout.Apply(_settingsRoot)') -or
    -not $controllerText.Contains('root.GetComponentInParent<ScrollRect>()')) {
    throw 'PCVR settings pages must apply layout sizing to the native BSML curved scroll container.'
}
$queueSourcePath = Join-Path $root 'mods\pcvr\RiftPulseSongRequestPanel.cs'
$queueSource = Get-Content $queueSourcePath -Raw
if (-not $queueSource.Contains('JObject.Parse(payload)') -or
    -not $queueSource.Contains('root["settings"]?.Value<bool?>("queueOpen")') -or
    -not $queueSource.Contains('ParseRequestItems(root["requests"]') -or
    -not $queueSource.Contains('Always render the request rows first') -or
    -not $queueSource.Contains('_queueScroll.verticalNormalizedPosition = 0f')) {
    throw 'PCVR BSR queue reader must parse the API response and render/scroll to incoming requests.'
}
if (-not $configSource.Contains('_data.bsrInGame.position = _data.bsrLobby.position')) {
    throw 'Legacy shared BSR placement must migrate into both saved placement profiles.'
}
$chatPanelSource = Get-Content (Join-Path $root 'mods\pcvr\RiftPulseChatPanel.cs') -Raw
if (-not $queueSource.Contains('PersistDraggedPose(force: true)') -or
    -not $chatPanelSource.Contains('SavePlacement(force: true)')) {
    throw 'PCVR floating panel poses must flush on shutdown.'
}
if ($queueSource.Contains('_selectedIndex = start;') -or
    -not $queueSource.Contains('QUEUE CLOSED  /  OPEN QUEUE TO ACCEPT REQUESTS')) {
    throw 'BSR queue selection or open/closed status behavior is invalid.'
}$pluginSource = Get-Content (Join-Path $root 'mods\pcvr\Plugin.cs') -Raw
if (-not $pluginSource.Contains('AddComponent<RiftPulseModuleSettingsWatcher>()') -or
    -not $pluginSource.Contains('ActivePairingView?.PollAccountSettingsIfDue()') -or
    -not $controllerText.Contains('Time.realtimeSinceStartup + 3f')) {
    throw 'Running-game module settings sync watcher is missing.'
}
$audioSource = Get-Content (Join-Path $root 'mods\pcvr\RiftPulseAudioRuntime.cs') -Raw
if (-not $audioSource.Contains('_nextConfigRefreshAt = Time.realtimeSinceStartup + 5f;') -or
    -not $controllerText.Contains('RiftPulseAudioRuntime.RefreshNow()')) {
    throw 'Audio module settings refresh is too slow or is not triggered immediately.'
}
if ($queueSource.Contains([char]0xFFFD) -or -not $queueSource.Contains('_panelHeight * 0.17f')) {
    throw 'BSR detail pane contains corrupted labels or overlapping text geometry.'
}$moduleSettingsPath = Join-Path $root 'mods\pcvr\moduleSettings.bsml'
$moduleSettingsText = Get-Content $moduleSettingsPath -Raw
$moduleActions = @('toggle-chat-module','configure-chat-module','recenter-chat-module','toggle-bsr-module','configure-bsr-module','open-bsr-queue','recenter-bsr-module','toggle-audio-module','open-audio-settings')
foreach ($actionId in $moduleActions) {
    if ($moduleSettingsText -notmatch ('on-click="' + [regex]::Escape($actionId) + '"') -or
        $controllerText -notmatch ('UIAction\("' + [regex]::Escape($actionId) + '"\)')) {
        throw "Module hub action is missing or unbound: $actionId"
    }
}
$chatSettingsBsmlPath = Join-Path $root 'mods\pcvr\chatsettings.bsml'
$chatSettingsText = Get-Content $chatSettingsBsmlPath -Raw
if ($chatSettingsText -notmatch 'value="panel-width"' -or $chatSettingsText -notmatch 'value="panel-height"' -or
    $chatSettingsText -match 'value="panel-[xyz]"|value="chat-panel-rotation-[xyz]"') {
    throw 'Chat settings must expose size controls while keeping spatial coordinates in config.json.'
}
$chatActions = @('edit-lobby-profile','edit-game-profile','move-chat-panel','chat-text-small','chat-text-normal','chat-text-big','open-twitch-color-picker','open-tiktok-color-picker','open-youtube-color-picker','toggle-name-color-mode')
foreach ($actionId in $chatActions) {
    if ($chatSettingsText -notmatch ('on-click="' + [regex]::Escape($actionId) + '"') -or
        $controllerText -notmatch ('UIAction\("' + [regex]::Escape($actionId) + '"\)')) {
        throw "Chat settings action is missing or unbound: $actionId"
    }
}
$bsrSettingsBsmlPath = Join-Path $root 'mods\pcvr\bsrsettings.bsml'
$bsrSettingsText = Get-Content $bsrSettingsBsmlPath -Raw
$bsrActions = @('save-bsr-settings', 'open-bsr-panel', 'recenter-bsr-panel', 'bsr-edit-lobby-profile', 'bsr-edit-game-profile')
foreach ($actionId in $bsrActions) {
    if ($bsrSettingsText -notmatch ('on-click="' + [regex]::Escape($actionId) + '"') -or
        $controllerText -notmatch ('UIAction\("' + [regex]::Escape($actionId) + '"\)')) {
        throw "BSR settings action is missing or unbound: $actionId"
    }
}

$bsrSettingsBsmlPath = Join-Path $root 'mods\pcvr\bsrsettings.bsml'
$bsrSettingsText = Get-Content $bsrSettingsBsmlPath -Raw
if ($bsrSettingsText -notmatch 'on-click="recenter-bsr-panel"' -or
    $controllerText -notmatch 'UIAction\("recenter-bsr-panel"\)') {
    throw 'BSR settings recenter action is not bound to its controller.'
}

$moduleSettingsPath = Join-Path $root 'mods\pcvr\moduleSettings.bsml'
$moduleSettingsText = Get-Content $moduleSettingsPath -Raw
$moduleActions = @('toggle-chat-module','configure-chat-module','recenter-chat-module','toggle-bsr-module','configure-bsr-module','open-bsr-queue','recenter-bsr-module','toggle-audio-module','open-audio-settings')
foreach ($actionId in $moduleActions) {
    if ($moduleSettingsText -notmatch ('on-click="' + [regex]::Escape($actionId) + '"') -or
        $controllerText -notmatch ('UIAction\("' + [regex]::Escape($actionId) + '"\)')) {
        throw "Module hub action is missing or unbound: $actionId"
    }
}
$chatSettingsBsmlPath = Join-Path $root 'mods\pcvr\chatsettings.bsml'
$chatSettingsText = Get-Content $chatSettingsBsmlPath -Raw
if ($chatSettingsText -notmatch 'value="panel-width"' -or $chatSettingsText -notmatch 'value="panel-height"' -or
    $chatSettingsText -match 'value="panel-[xyz]"|value="chat-panel-rotation-[xyz]"') {
    throw 'Chat settings must expose size controls while keeping spatial coordinates in config.json.'
}

if (-not $configSource.Contains('ObjectCreationHandling = ObjectCreationHandling.Replace') -or
    -not $configSource.Contains('seenModerationKeys') -or
    -not $configSource.Contains('File.Replace(temp, path, null)') -or
    -not $configSource.Contains('internal static void SaveChatState') -or
    -not $configSource.Contains('NormalizeVector3') -or
    -not $configSource.Contains('NormalizePanel') -or
    -not $chatPanelSource.Contains('SaveChatState(')) {
    throw 'PCVR config replacement, de-duplication, atomic save, or chat-state persistence is missing.'
}
if (-not $configSource.Contains('new Vector3(0f, 4.1f, 3.5f)') -or -not $configSource.Contains('new Vector3(0f, 4.2f, 5.8f)') -or -not $configSource.Contains('new Vector3(325f, 0f, 0f)')) {
    throw 'BeatSaberPlus-compatible chat defaults are missing.'
}
if (-not $configSource.Contains('public Vector2 ChatSize') -or
    -not $configSource.Contains('public Vector3 MenuChatPosition') -or
    -not $configSource.Contains('public Vector3 PlayingChatPosition') -or
    -not $configSource.Contains('public bool ShowViewerCount') -or
    -not $configSource.Contains('public List<string> ModerationKeys')) {
    throw 'RiftPulse chat config is missing requested schema properties.'
}
if (-not $configSource.Contains('chat.PlayingChatPosition = position') -or
    -not $configSource.Contains('chat.MenuChatPosition = position') -or
    -not $chatPanelSource.Contains('SavePlacementProfile();')) {
    throw 'RiftPulse chat position persistence is not connected to the requested schema.'
}

$chatModuleSettingsPath = Join-Path $root 'mods\pcvr\chatmodulesettings.bsml'
$chatModuleSettingsText = Get-Content $chatModuleSettingsPath -Raw
if ($chatModuleSettingsText -match 'chat-module-rotation-[xyz]' -or
    -not $chatModuleSettingsText.Contains('config.json')) {
    throw 'Chat module placement must be stored in config.json without rotation sliders.'
}
$bsrSettingsBsmlPath = Join-Path $root 'mods\pcvr\bsrsettings.bsml'
$bsrSettingsText = Get-Content $bsrSettingsBsmlPath -Raw
foreach ($settingValue in @('bsr-command', 'bsr-cooldown', 'bsr-queue-limit', 'bsr-panel-width', 'bsr-panel-height')) {
    if ($bsrSettingsText -notmatch ('value="' + [regex]::Escape($settingValue) + '"')) {
        throw "BSR settings input missing value binding: $settingValue"
    }
    if ($controllerText -notmatch ('UIValue\("' + [regex]::Escape($settingValue) + '"\)')) {
        throw "BSR settings controller missing UIValue: $settingValue"
    }
}
if ($bsrSettingsText -notmatch 'on-click="save-bsr-settings"' -or
    $controllerText -notmatch 'UIAction\("save-bsr-settings"\)') {
    throw 'BSR settings save action is not wired.'
}

if ($bsmlText -match '\{(pairing-code|status-text|chat-toggle-label|bsr-toggle-label|module-preview-status)\}') {
    throw 'BSML contains unsupported property interpolation placeholders.'
}
Copy-Item $built (Join-Path $downloads 'RiftPulse.Pcvr.dll') -Force

# BSIPA requires the plugin manifest as an embedded DLL resource. Do not ship
# a second loose manifest: it can be installed into Plugins and shadow the DLL.
$assembly = [Reflection.Assembly]::LoadFile($built)
$resources = @($assembly.GetManifestResourceNames())
if (-not ($resources -contains 'RiftPulse.Pcvr.manifest.json')) {
    throw "Embedded BSIPA manifest missing. Found: $($resources -join ', ')"
}
if (-not ($resources -contains 'RiftPulse.Pcvr.pairing.bsml')) {
    throw "Embedded pairing BSML missing. Found: $($resources -join ', ')"
}
if (-not ($resources -contains 'RiftPulse.Pcvr.bsrsettings.bsml')) {
    throw "Embedded BSR settings BSML missing."
}
if (-not ($resources -contains 'RiftPulse.Pcvr.chatsettings.bsml')) {
    throw "Embedded chat display settings BSML missing. Found: $($resources -join ', ')"
}
if (-not ($resources -contains 'RiftPulse.Pcvr.chatmodulesettings.bsml')) {
    throw "Embedded chat module settings BSML missing. Found: $($resources -join ', ')"
}

# The ZIP mirrors the Beat Saber game root. It contains only the plugin DLL
# under Plugins and its README; there is intentionally no loose manifest.json.
$stage = Join-Path $root "dist\pcvr-package-$version"
if (Test-Path $stage) { Remove-Item $stage -Recurse -Force }
New-Item -ItemType Directory -Path (Join-Path $stage 'Plugins') -Force | Out-Null
Copy-Item $built (Join-Path $stage 'Plugins\RiftPulse.Pcvr.dll') -Force
Copy-Item (Join-Path $downloads 'PCVR-README.txt') (Join-Path $stage 'README.txt') -Force

$versionedZip = Join-Path $downloads "RiftPulse.Pcvr-$version.zip"
$stableZip = Join-Path $downloads 'RiftPulse.Pcvr.zip'
foreach ($zip in @($versionedZip, $stableZip)) {
    if (Test-Path $zip) { Remove-Item $zip -Force }
}
Compress-Archive -Path (Join-Path $stage '*') -DestinationPath $versionedZip -CompressionLevel Optimal
Copy-Item $versionedZip $stableZip -Force

$installedDll = Join-Path $install 'RiftPulse.Pcvr.dll'
$localInstallVerified = $false
$builtHash = (Get-FileHash $built -Algorithm SHA256).Hash
try {
    # Move aside only old RiftPulse manifests. Leave unrelated files untouched.
    foreach ($name in @('manifest.json', 'RiftPulse.Pcvr.manifest', 'RiftPulse.Pcvr.manifest.json')) {
        $sidecar = Join-Path $install $name
        if (Test-Path $sidecar) {
            $belongsToRiftPulse = $false
            try {
                $candidate = Get-Content $sidecar -Raw | ConvertFrom-Json
                $belongsToRiftPulse = $candidate.id -eq 'RiftPulse.Pcvr'
            } catch { }
            if ($belongsToRiftPulse) {
                $backup = "$sidecar.disabled-backup-$version"
                if (Test-Path $backup) { Remove-Item $backup -Force }
                Move-Item $sidecar $backup -Force
            }
        }
    }

    # Install the same DLL that is in the ZIP; retain a rollback copy.
    if (Test-Path $installedDll) {
        Copy-Item $installedDll "$installedDll.backup-before-$version" -Force
    }
    Copy-Item $built $installedDll -Force
    $installedHash = (Get-FileHash $installedDll -Algorithm SHA256).Hash
    if ($builtHash -ne $installedHash) { throw 'Installed DLL hash differs from build output.' }
    $localInstallVerified = $true
} catch {
    # A running Beat Saber process can lock the DLL. The versioned ZIP has
    # already been built; do not misreport a valid package as a failed build.
    Write-Warning "Local install skipped; close Beat Saber and rerun to install. $($_.Exception.Message)"
}

# Verify archive structure and reject all external manifest files.
$entries = @(& tar -tf $versionedZip)
if ($LASTEXITCODE -ne 0) { throw 'Could not inspect PCVR ZIP.' }
if ($entries -notcontains 'Plugins/RiftPulse.Pcvr.dll') { throw 'ZIP Plugins DLL missing.' }
if ($entries -notcontains 'README.txt') { throw 'ZIP README missing.' }
if ($entries | Where-Object { $_ -match '(^|/)manifest\.json$|RiftPulse\.Pcvr\.manifest' }) {
    throw 'ZIP contains a loose manifest; BSIPA manifest must remain embedded in the DLL.'
}

if ($localInstallVerified) {
    Write-Output "PCVR $version build and package verified; local install completed."
} else {
    Write-Output "PCVR $version build and package verified; local install skipped because the DLL was locked."
}
Write-Output "DLL SHA256: $builtHash"
Write-Output "ZIP SHA256: $((Get-FileHash $versionedZip -Algorithm SHA256).Hash)"
Write-Output "ZIP entries: $($entries -join ', ')"
Write-Output "Embedded resources: $($resources -join ', ')"
