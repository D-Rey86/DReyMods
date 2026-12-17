# Adapted 2026-12-17 from D-Rey86/Metro2033ReduxVR v0.1.0-beta.9
# Tools/VRLauncher/ModMaintenance.ps1 (GPLv3). The host handles downloads,
# archive checks, extraction and UI. Keep the native backup and rollback protocol.
param([ValidateSet('Update','Reinstall','Uninstall')][string]$Action,
      [string]$GamePath, [string]$Expected, [string]$Target, [string]$PackagePath)
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot\StoreDiscovery.ps1"
$recordName = 'Metro2033ReduxVR.install.json'
$launcherName = 'Metro 2033 Redux VR.exe'
$preferences = 'MetroOFXR\ofxr_bridge.ini'
$gameHashes = @('183EF65212E351C55A2832C3F3C8B04616B153697913D33B1E27683163F14E15',
                '1C67EA9FB9B13B5A17440535AC547C363EE9C9A3629BCC5870ACC3829D2B5A3F')
$packageFiles = @('Install.cmd','Uninstall.cmd','Install-Metro2033ReduxVR.ps1',
    'Uninstall-Metro2033ReduxVR.ps1','StoreDiscovery.ps1','payload-manifest.json',
    'README.md','THIRD-PARTY-NOTICES.md','Licenses\3Dmigoto-GPL-3.0.txt',
    'Licenses\OpenVR-LICENSE.txt','Licenses\Vulkan-Loader-LICENSE.txt',
    'Metro2033ReduxVR-source.zip','OpenComposite-source.zip','OFXR-Bridge-source.zip')
$coreFiles = @($launcherName,'d3d11.dll','d3dx.ini','openvr_api.dll','metrovr_openxr.dll',
    'metrovr_steamvr.dll','MetroVRPractice.exe','MetroVRPracticeProfile.dll',
    'D3DCompiler_47.dll','nvapi64.dll','vulkan-1.dll','weapon_collision_shapes.bin',
    'metrovr-firing-range.dds','content_vr_market_arsenal.vfx','content_vr_market_arsenal.vfs0',
    'range.vfx','optsvr.vfx','content_vr_options.vfs0','content_vr_range.vfs0',
    'MetroOFXR\ofxr.json','MetroOFXR\XR_APILAYER_XRFrameBridge_diagnostic.dll',$preferences)

function Get-ReleaseVersion([string]$tag) {
    if ($tag -cmatch '^v0\.1\.0-test\.([1-4])$') { return [version]::new(0,0,0,[int]$Matches[1]) }
    # Numeric ordering also handles beta.10 after beta.9 and a final after all betas.
    if ($tag -cmatch '^v(0|[1-9]\d{0,5})\.(0|[1-9]\d{0,5})\.(0|[1-9]\d{0,5})(?:-beta\.([1-9]\d{0,5}))?\z') {
        $revision = if ($Matches[4]) { [int]$Matches[4] } else { [int]::MaxValue }
        return [version]::new([int]$Matches[1],[int]$Matches[2],[int]$Matches[3],$revision)
    }
}
function Assert-RelativeName([string]$name) {
    if (!$name -or $name.Length -gt 180 -or $name -match '[^a-zA-Z0-9_. \\-]' -or
        $name -match '(^|\\)(\\|$|\.| |(CON|AUX|PRN|NUL|COM\d|LPT\d)(\.|\\|$))|[. ](\\|$)') {
        throw "Unsafe archive or install path: $name"
    }
}
function Assert-NoLink([string]$path) {
    if ((Test-Path -LiteralPath $path) -and
        (([IO.File]::GetAttributes($path) -band [IO.FileAttributes]::ReparsePoint) -ne 0)) {
        throw "Linked files are not supported: $path"
    }
}
function Get-PayloadMap($manifest) {
    $map = @{}
    if ($manifest.product -cne 'Metro2033ReduxVR') { throw 'Unrecognized product.' }
    foreach ($entry in $manifest.files) {
        $key = ([string]$entry.path).Replace('/','\')
        Assert-RelativeName $key
        if ($map.ContainsKey($key) -or $entry.sha256 -notmatch '^[a-f0-9]{64}\z' -or
            $key -notmatch '^(?:(?:VisualGestures|ShaderFixes|MetroOFXR)\\.+|Metro 2033 Redux VR\.exe|MetroVRPractice\.exe|(?:d3d11|D3DCompiler_47|openvr_api|nvapi64|vulkan-1|MetroVRPracticeProfile|metrovr_(?:openxr|steamvr))\.dll|d3dx\.ini|(?:optsvr|range)\.vfx|content_vr_[a-z0-9_]+\.(?:vfx|vfs0)|metrovr-firing-range\.dds|weapon_collision_shapes\.bin)\z') {
            throw "Unexpected or duplicate payload: $key"
        }
        $map[$key] = $entry
    }
    # Older public receipts are also matched against the full embedded manifest by the host.
    $required = $coreFiles
    if ($manifest.release -match '^Metro2033ReduxVR-v0\.1\.0-test\.[1-4]$') {
        $required = @('d3d11.dll','d3dx.ini','openvr_api.dll','D3DCompiler_47.dll','nvapi64.dll')
    } elseif ($manifest.release -in @('Metro2033ReduxVR-Beta-2026-12-06-r2','v0.1.0-beta.2') -or
              $manifest.release -match '^Metro2033ReduxVR-v0\.1\.0-beta\.[3-5]$') {
        $required = $coreFiles | Where-Object { $_ -ne 'MetroVRPractice.exe' }
    }
    foreach ($key in $required) {
        if (!$map.ContainsKey($key)) { throw "Missing required payload: $key" }
    }
    return $map
}
function Read-Package([string]$destination) {
    foreach ($name in $packageFiles) {
        $file = [IO.Path]::Combine($destination,$name)
        if (![IO.File]::Exists($file) -or (Get-Item -LiteralPath $file).Length -eq 0) {
            throw "Incomplete ZIP. Missing $name in the extracted folder."
        }
    }
    $manifest = Get-Content -Raw -Encoding UTF8 -LiteralPath "$destination\payload-manifest.json" | ConvertFrom-Json
    if ($manifest.release -cne "Metro2033ReduxVR-$Target" -or
        $manifest.supportedGame.metroExeSha256 -ne $gameHashes[0] -or
        $manifest.supportedGame.gogMetroExeSha256 -ne $gameHashes[1]) { throw 'Wrong release or game version in ZIP.' }
    $map = Get-PayloadMap $manifest
    foreach ($name in $map.Keys) {
        $file = [IO.Path]::Combine($destination,'Payload',$name)
        if (![IO.File]::Exists($file) -or (Get-Item -LiteralPath $file).Length -ne $map[$name].bytes -or
            (Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash -ne $map[$name].sha256) {
            throw "Incomplete or damaged extracted payload: $name"
        }
    }
    return $manifest
}

function Read-Installation([string]$folder, [switch]$Full) {
    $folder = [IO.Path]::GetFullPath($folder)
    $file = Join-Path $folder $recordName
    if (![IO.File]::Exists($file)) { throw 'No installer record. Use the manual installation guide.' }
    Assert-NoLink $file
    $record = Get-Content -LiteralPath $file -Raw -Encoding UTF8 | ConvertFrom-Json
    $tag = $record.release -creplace '^Metro2033ReduxVR-',''
    if ($record.release -ceq 'Metro2033ReduxVR-Beta-2026-12-06-r2') { $tag = 'v0.1.0-beta.1' }
    if (!(Get-ReleaseVersion $tag) -or
        $record.gamePath -ne $folder -or $record.gameExeSha256 -notin $gameHashes) {
        throw 'Local or unrecognized build. Automatic changes are disabled.'
    }
    $map = Get-PayloadMap $record
    $check = if ($Full) { $map.Keys } else { $launcherName; 'd3d11.dll' }
    foreach ($name in $check) {
        $path = [IO.Path]::Combine($folder,$name)
        Assert-NoLink $path
        if ($name -eq $preferences) { continue }
        if (![IO.File]::Exists($path)) {
            if ($name -eq $launcherName) { throw 'Missing launcher.' }
            continue # Permit repair of missing files.
        }
        if ((Get-FileHash -LiteralPath $path).Hash -ne $map[$name].sha256) {
            throw "Local changes detected in $name. Automatic changes are disabled."
        }
    }
    if ($Full) {
        if ((Get-FileHash -LiteralPath "$folder\metro.exe").Hash -ne $record.gameExeSha256) {
            throw 'The installed game version has changed.'
        }
        $backup = [IO.Path]::GetFullPath($record.backupDirectory)
        if ([IO.Path]::GetDirectoryName($backup) -ne "$folder\Metro2033ReduxVR_Backups" -or
            [IO.Path]::GetFileName($backup) -notmatch '^\d{8}-\d{6}(-\d+)?$') { throw 'Unexpected backup location.' }
        Assert-NoLink "$folder\Metro2033ReduxVR_Backups"
        Assert-NoLink $backup
        foreach ($name in $map.Keys) {
            if ($map[$name].existedBefore -and ![IO.File]::Exists("$backup\$name")) {
                throw "Missing original backup for $name."
            }
        }
        if ($tag -eq 'v0.1.0-test.1') {
            if ($record.qualitySetting.configPath -cne 'user.cfg' -or $record.graphicsSettings) { throw 'Unexpected test profile path.' }
            Assert-NoLink "$folder\user.cfg"
            return $record
        }
        $cfg = [IO.Path]::GetFullPath($record.graphicsSettings.configPath)
        if ($record.graphicsSettings.configPath -ne $cfg) { throw 'Invalid profile path.' }
        $base = [IO.Path]::Combine($env:LOCALAPPDATA,'4A Games','Metro 2033')
        if (!$cfg.StartsWith("$base\",[StringComparison]::OrdinalIgnoreCase) -or
            $cfg.Substring($base.Length+1) -notmatch '^([a-z0-9_-]+\\)?user\.cfg\z') {
            throw 'The recorded graphics profile needs manual verification.'
        }
        Assert-NoLink $base
        Assert-NoLink ([IO.Path]::GetDirectoryName($cfg))
        Assert-NoLink $cfg
    }
    return $record
}
function Assert-PayloadTree([string]$folder, $names) {
    $folder = [IO.Path]::GetFullPath($folder)
    $checked = @{}
    foreach ($name in $names) {
        $item = [IO.Path]::Combine($folder,$name)
        while ($item -ne $folder -and !$checked.ContainsKey($item)) {
            Assert-NoLink $item
            $checked[$item] = $true
            $item = [IO.Path]::GetDirectoryName($item)
        }
    }
}
function Copy-Checked([string]$from, [string]$to) {
    $null = [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($to))
    [IO.File]::Copy($from,$to,$true)
    if ((Get-FileHash -LiteralPath $from).Hash -ne (Get-FileHash -LiteralPath $to).Hash) {
        throw "Backup verification failed for $from"
    }
}
function Invoke-InstallerScript([string]$script, [hashtable]$arguments) {
    # Run in a separate PowerShell process so the existing scripts retain their
    # exit semantics. Both scripts receive the same explicit game folder.
    $options = foreach ($key in $arguments.Keys) {
        "-$key"
        if ($arguments[$key] -isnot [bool]) { $arguments[$key] }
    }
    $messages = & "$env:SystemRoot\System32\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -NonInteractive -ExecutionPolicy Bypass -File $script @options
    if ($LASTEXITCODE) { throw (($messages | Select-Object -Last 4) -join ' ') }
}
function Get-MostRecentSteamProfileId {
    $text = Read-SteamVdf $SteamRoot 'config\loginusers.vdf'
    if (-not $text) { return $null }
    $accounts = @([regex]::Matches(
        $text,
        '(?ms)^\s*"(?<id>[0-9]{17})"\s*\{(?<body>.*?)^\s*\}'))
    if ($accounts.Count -eq 0) { return $null }
    $selected = @($accounts | Where-Object {
        $_.Groups['body'].Value -match '(?m)^\s*"MostRecent"\s*"1"\s*$'
    })
    if ($selected.Count -eq 1) {
        $steamId = $selected[0].Groups['id'].Value
    }
    elseif ($accounts.Count -eq 1) {
        $steamId = $accounts[0].Groups['id'].Value
    }
    else {
        return $null
    }

    try { return ([Convert]::ToUInt64($steamId, 10)).ToString('x') }
    catch { return $null }
}

function Invoke-Transaction([string]$folder, [string]$oldTag, [string]$package, $manifest) {
    if ((Test-MetroProcessRunning) -or (Get-Process -Name 'Metro 2033 Redux VR','MetroVRPractice' -ErrorAction SilentlyContinue)) { throw 'Close Metro before changing the installation.' }
    $folder = [IO.Path]::GetFullPath($folder)
    $old = Read-Installation $folder -Full
    $expectedRelease = switch ($oldTag) {
        'v0.1.0-beta.1' { 'Metro2033ReduxVR-Beta-2026-12-06-r2' }
        'v0.1.0-beta.2' { 'v0.1.0-beta.2' }
        default { "Metro2033ReduxVR-$oldTag" }
    }
    if ($old.release -cne $expectedRelease) { throw 'Installation changed. Reopen the launcher.' }
    $previous = Get-PayloadMap $old
    $next = if ($manifest) { Get-PayloadMap $manifest } else { @{} }
    $names = @(@($previous.Keys) + @($next.Keys) | Sort-Object -Unique)
    Assert-PayloadTree $folder $names
    Assert-PayloadTree $old.backupDirectory $previous.Keys
    $cfg = if ($oldTag -eq 'v0.1.0-test.1') { "$folder\user.cfg" } else { [string]$old.graphicsSettings.configPath }
    # Test 1 used a game-local config. Back it up independently when
    # migrating to the Steam profile used by the public betas.
    $migrateProfile = $oldTag -eq 'v0.1.0-test.1' -and $manifest
    if ($migrateProfile) {
        $base = [IO.Path]::Combine($env:LOCALAPPDATA,'4A Games','Metro 2033')
        Assert-NoLink $base
        $SteamRoot = (Get-ItemProperty 'HKCU:\Software\Valve\Steam' -ErrorAction SilentlyContinue).SteamPath
        $profileId = Get-MostRecentSteamProfileId
        $profiles = @(Get-ChildItem -LiteralPath $base -Directory | Where-Object {
            $_.Name -match '^[a-z0-9_-]+$' -and [IO.File]::Exists("$($_.FullName)\user.cfg")
        })
        if ($profiles.Count -gt 1) { $profiles = @($profiles | Where-Object Name -eq $profileId) }
        if ($profiles.Count -ne 1) { throw 'Cannot identify the Steam user.cfg. Start Legacy once with the intended account.' }
        Assert-NoLink $profiles[0].FullName
        $cfg = "$($profiles[0].FullName)\user.cfg"
        Assert-NoLink $cfg
    }
    $backup = "$folder\Metro2033ReduxVR_Backups\before-$oldTag-$([guid]::NewGuid().ToString('N'))"
    $present = @{}
    # Reject links before taking a snapshot, including the old installer's backup paths.
    Assert-NoLink $folder
    $files = @($names) + @('user.cfg',$recordName)
    if ($migrateProfile) { $files += 'game-user.cfg' }
    foreach ($name in $files) {
        $source = if ($name -eq 'user.cfg') { $cfg } elseif ($name -eq 'game-user.cfg') { "$folder\user.cfg" } else { "$folder\$name" }
        if ([IO.File]::Exists($source)) {
            Copy-Checked $source "$backup\$name"
            $present[$name] = $true
        }
    }
    $keepPreferences = $present[$preferences] -and
        (Get-FileHash -LiteralPath "$backup\$preferences").Hash -ne $previous[$preferences].sha256
    # A completed snapshot precedes any change, including the uninstall step.
    if ((Test-MetroProcessRunning) -or (Get-Process -Name 'Metro 2033 Redux VR','MetroVRPractice' -ErrorAction SilentlyContinue)) { throw 'Metro started while backing up. No files changed.' }
    try {
        Invoke-InstallerScript "$PSScriptRoot\Uninstall-Metro2033ReduxVR.ps1" @{
            GamePath=$folder; NonInteractive=$true; KeepSettings=$true
        }
        if (Test-Path -LiteralPath "$folder\$recordName") { throw 'Uninstall did not finish.' }
        foreach ($name in $previous.Keys) {
            if ($name -eq $preferences -and $keepPreferences) { continue }
            if ($previous[$name].existedBefore) {
                if ((Get-FileHash -LiteralPath "$folder\$name").Hash -ne
                    (Get-FileHash -LiteralPath "$($old.backupDirectory)\$name").Hash) { throw "Restore failed for $name" }
            } elseif ([IO.File]::Exists("$folder\$name")) { throw "A file was retained: $name" }
        }
        if ($manifest) {
            Invoke-InstallerScript "$package\Install-Metro2033ReduxVR.ps1" @{
                GamePath=$folder; NonInteractive=$true; UserConfigPath=$cfg
            }
            $record = Read-Installation $folder -Full
            if ($record.release -cne $manifest.release -or $record.sourceCommit -cne $manifest.sourceCommit) {
                throw 'Installed release did not match the download.'
            }
            foreach ($name in $next.Keys) {
                if ((Get-FileHash -LiteralPath "$folder\$name").Hash -ne $next[$name].sha256) {
                    throw "Post-install verification failed for $name."
                }
            }
            if ($keepPreferences) { Copy-Checked "$backup\$preferences" "$folder\$preferences" }
            if ($present['user.cfg']) { Copy-Checked "$backup\user.cfg" $cfg }
        }
    } catch {
        $reason = $_.Exception.Message
        $failed = @()
        foreach ($name in $files) {
            $path = if ($name -eq 'user.cfg') { $cfg } elseif ($name -eq 'game-user.cfg') { "$folder\user.cfg" } else { "$folder\$name" }
            try {
                if ($present[$name]) { Copy-Checked "$backup\$name" $path }
                elseif ([IO.File]::Exists($path)) { [IO.File]::Delete($path) }
            } catch { $failed += $name }
        }
        if ($failed.Count) { throw "Recovery incomplete for $($failed -join ', '). Backup: $backup. $reason" }
        throw "The previous installation was restored. $reason"
    }
    return $backup
}


$created = $false
$gate = [Threading.Mutex]::new($false,'Local\Metro2033ReduxVR.Maintenance',[ref]$created)
try {
    if (!$created) { throw 'Metro maintenance is already running.' }
    if (!(Get-ReleaseVersion $Expected) -or !(Get-ReleaseVersion $Target)) { throw 'Invalid release tag.' }
    if ($Action -eq 'Update') {
        if ((Get-ReleaseVersion $Target) -le (Get-ReleaseVersion $Expected)) { throw 'Select a newer release.' }
    } elseif ($Target -cne $Expected) { throw 'Installed version changed.' }
    $manifest = if ($Action -ne 'Uninstall') { Read-Package $PackagePath }
    Invoke-Transaction $GamePath $Expected $PackagePath $manifest
} finally { $gate.Dispose() }
