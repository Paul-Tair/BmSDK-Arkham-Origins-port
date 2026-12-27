# Arkham Origins Split-Screen setup: installs or removes the split-screen co-op mod.
# Started by Install.bat / Uninstall.bat in the folder above this one.
#
# The mod is a BmSDK mod: a folder with a settings file (mod.toml) and C# scripts that BmSDK compiles
# when the game starts. BmSDK-AO must be installed first (it is a separate download).
#
# What it does when installing:
#   1. finds the game (Steam's own records, or a folder you pick) and checks that BmSDK-AO is there;
#   2. moves older loose copies of this mod's scripts out of BMGame\Scripts (they would run twice);
#   3. copies the mod to <game>\SinglePlayer\BMGame\Mods\ArkhamOriginsSplitScreen\, keeping your
#      settings file if you already have one, and checks each copy;
#   4. writes an install record in that folder, which the uninstaller uses.
# Uninstalling removes the mod's folder. Nothing outside the game's SinglePlayer folder is changed.

param(
    [ValidateSet('Install', 'Uninstall')]
    [string]$Action = 'Install',
    [string]$GamePath = '',
    [switch]$Elevated
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version 2.0

$PackageName    = 'Arkham Origins Split-Screen'
$PackageVersion = '1.1.0'
$ModFolderName  = 'ArkhamOriginsSplitScreen'
$ModDisplayName = 'Arkham Origins Split-Screen'      # the name = line of mod.toml
$SteamAppId     = '209000'
$RecordName     = 'install-record.json'
$OldScriptsRel  = 'BMGame\_SplitScreen-old-scripts'
$PackageRoot    = Split-Path -Parent $PSScriptRoot
$PayloadRoot    = Join-Path $PackageRoot ('files\' + $ModFolderName)

# The BmSDK-AO builds this release was tested with (BmSDK.dll; BmSDK.Host.asi of 1.0.0 and of 1.0.1)
$TestedBmSdkDll  = '36499672B913BEC0389BB909DE759BEF76055594AA6E6CC1E91C5B676FAFEE9A'
$TestedBmSdkHost = @(
    '25C9D9F9D2DCDB66C92083E7653EEEFAEA43FEB15B8A03AB1364C6B44E142574',
    '9A6F53CC3CB8057C8C6ECFF04989E0A1EAA092CC91DA7F64D75F4E4AC74308B9'
)

# ------------------------------------------------------------------ messages

function Say([string]$text)  { Write-Host $text }
function Step([string]$text) { Write-Host ''; Write-Host "== $text" -ForegroundColor Cyan }
function Good([string]$text) { Write-Host "   OK  $text" -ForegroundColor Green }
function Warn([string]$text) { Write-Host "   !   $text" -ForegroundColor Yellow }
function Fail([string]$text) { Write-Host ''; Write-Host "   X   $text" -ForegroundColor Red }

function Ask-YesNo([string]$question, [bool]$default) {
    $hint = 'y/N'
    if ($default) { $hint = 'Y/n' }
    while ($true) {
        $answer = Read-Host "   $question [$hint]"
        if ($null -eq $answer) { $answer = '' }
        $answer = $answer.Trim().ToLowerInvariant()
        if ($answer -eq '') { return $default }
        if ($answer -eq 'y' -or $answer -eq 'yes') { return $true }
        if ($answer -eq 'n' -or $answer -eq 'no') { return $false }
        Say '   Please type y or n.'
    }
}

function Finish([int]$code) {
    if ($Elevated) {
        Write-Host ''
        Read-Host 'Press Enter to close this window' | Out-Null
    }
    exit $code
}

# ------------------------------------------------------------------ finding the game

function Test-OriginsFolder([string]$singlePlayer) {
    if (-not $singlePlayer) { return $false }
    $exe = Join-Path $singlePlayer 'Binaries\Win32\BatmanOrigins.exe'
    $game = Join-Path $singlePlayer 'BMGame'
    return (Test-Path -LiteralPath $exe -PathType Leaf) -and (Test-Path -LiteralPath $game -PathType Container)
}

# Accepts the game folder, its SinglePlayer folder, Binaries, Win32 or the exe itself
function Resolve-SinglePlayer([string]$path) {
    if (-not $path) { return $null }
    $path = $path.Trim().Trim('"').TrimEnd('\')
    if (-not $path) { return $null }
    try {
        if (Test-Path -LiteralPath $path -PathType Leaf) { $path = Split-Path -Parent $path }
        if (-not (Test-Path -LiteralPath $path -PathType Container)) { return $null }
        $current = (Resolve-Path -LiteralPath $path).ProviderPath.TrimEnd('\')
    } catch {
        return $null
    }
    for ($i = 0; $i -lt 5 -and $current; $i++) {
        if (Test-OriginsFolder $current) { return $current }
        $child = Join-Path $current 'SinglePlayer'
        if (Test-OriginsFolder $child) { return $child }
        $current = Split-Path -Parent $current
    }
    return $null
}

function Get-SteamLibraries {
    $roots = New-Object System.Collections.Generic.List[string]
    $keys = @(
        @('HKCU:\Software\Valve\Steam', 'SteamPath'),
        @('HKLM:\SOFTWARE\WOW6432Node\Valve\Steam', 'InstallPath'),
        @('HKLM:\SOFTWARE\Valve\Steam', 'InstallPath')
    )
    foreach ($key in $keys) {
        try {
            $value = (Get-ItemProperty -LiteralPath $key[0] -Name $key[1] -ErrorAction Stop).($key[1])
            if ($value) { $roots.Add(($value -replace '/', '\').TrimEnd('\')) }
        } catch { }
    }
    $libraries = New-Object System.Collections.Generic.List[string]
    foreach ($root in $roots) {
        if (-not $libraries.Contains($root)) { $libraries.Add($root) }
        $vdf = Join-Path $root 'steamapps\libraryfolders.vdf'
        if (-not (Test-Path -LiteralPath $vdf -PathType Leaf)) { continue }
        try { $text = [System.IO.File]::ReadAllText($vdf) } catch { continue }
        $found = [regex]::Matches($text, '"(?:path|\d+)"\s+"([^"]+)"')
        foreach ($match in $found) {
            $library = $match.Groups[1].Value -replace '\\\\', '\'
            if ($library -notmatch ':') { continue }
            $library = $library.TrimEnd('\')
            if (-not $libraries.Contains($library)) { $libraries.Add($library) }
        }
    }
    return $libraries
}

function Find-OriginsInstalls {
    $results = New-Object System.Collections.Generic.List[string]
    foreach ($library in (Get-SteamLibraries)) {
        $candidates = New-Object System.Collections.Generic.List[string]
        $manifest = Join-Path $library ("steamapps\appmanifest_$SteamAppId.acf")
        if (Test-Path -LiteralPath $manifest -PathType Leaf) {
            try {
                $match = [regex]::Match([System.IO.File]::ReadAllText($manifest), '"installdir"\s+"([^"]+)"')
                if ($match.Success) { $candidates.Add((Join-Path $library ('steamapps\common\' + $match.Groups[1].Value))) }
            } catch { }
        }
        $candidates.Add((Join-Path $library 'steamapps\common\Batman Arkham Origins'))
        foreach ($candidate in $candidates) {
            $singlePlayer = Join-Path $candidate 'SinglePlayer'
            if ((Test-OriginsFolder $singlePlayer) -and -not $results.Contains($singlePlayer)) { $results.Add($singlePlayer) }
        }
    }
    return $results
}

function Pick-FolderByHand {
    Say ''
    Say '   Choose your "Batman Arkham Origins" game folder in the window that opens.'
    Say '   (In Steam: right-click the game > Manage > Browse local files shows where it is.)'
    $chosen = $null
    try {
        Add-Type -AssemblyName System.Windows.Forms
        $dialog = New-Object System.Windows.Forms.FolderBrowserDialog
        $dialog.Description = 'Choose the "Batman Arkham Origins" game folder'
        $dialog.ShowNewFolderButton = $false
        if ($dialog.ShowDialog() -eq [System.Windows.Forms.DialogResult]::OK) { $chosen = $dialog.SelectedPath }
    } catch { }
    if (-not $chosen) {
        $chosen = Read-Host '   Or paste the folder path here (leave empty to stop)'
    }
    return (Resolve-SinglePlayer $chosen)
}

function Select-Game {
    if ($GamePath) {
        $resolved = Resolve-SinglePlayer $GamePath
        if (-not $resolved) { Fail "Arkham Origins was not found at: $GamePath" }
        return $resolved
    }
    $installs = @(Find-OriginsInstalls)
    if ($installs.Count -eq 1) {
        Say "   Found: $($installs[0])"
        if (Ask-YesNo 'Use this game folder?' $true) { return $installs[0] }
        return (Pick-FolderByHand)
    }
    if ($installs.Count -gt 1) {
        Say '   Found more than one copy of the game:'
        for ($i = 0; $i -lt $installs.Count; $i++) { Say ("     {0}. {1}" -f ($i + 1), $installs[$i]) }
        $answer = Read-Host '   Type the number of the one to use (or press Enter to pick a folder yourself)'
        $number = 0
        if ([int]::TryParse(("" + $answer).Trim(), [ref]$number) -and $number -ge 1 -and $number -le $installs.Count) {
            return $installs[$number - 1]
        }
        return (Pick-FolderByHand)
    }
    Say '   The game was not found in your Steam libraries.'
    return (Pick-FolderByHand)
}

# ------------------------------------------------------------------ helpers

function Test-Writable([string]$folder) {
    try {
        $probe = Join-Path $folder ('.splitscreen-write-test-' + [guid]::NewGuid().ToString('N') + '.tmp')
        [System.IO.File]::WriteAllText($probe, 'test')
        Remove-Item -LiteralPath $probe -Force
        return $true
    } catch {
        return $false
    }
}

function Restart-AsAdmin([string]$singlePlayer) {
    Say ''
    Say '   Windows needs administrator permission to change files in this game folder.'
    Say '   A permission prompt will appear; the setup then carries on in a new window.'
    $arguments = '-NoProfile -ExecutionPolicy Bypass -File "{0}" -Action {1} -GamePath "{2}" -Elevated' -f $PSCommandPath, $Action, $singlePlayer
    try {
        $process = Start-Process -FilePath 'powershell.exe' -ArgumentList $arguments -Verb RunAs -Wait -PassThru
        exit $process.ExitCode
    } catch {
        Fail 'Administrator permission was not given, so nothing was changed.'
        Finish 1
    }
}

function Wait-GameClosed {
    while (Get-Process -Name 'BatmanOrigins' -ErrorAction SilentlyContinue) {
        Warn 'Batman: Arkham Origins is running. Close the game first.'
        $answer = Read-Host '   Press Enter when the game is closed (or type q to stop)'
        if (("" + $answer).Trim().ToLowerInvariant() -eq 'q') { Say '   Stopped. Nothing was changed.'; Finish 1 }
    }
}

function Get-Sha256([string]$path) {
    return (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash
}

function Write-Record([string]$path, $record) {
    $json = $record | ConvertTo-Json -Depth 6
    [System.IO.File]::WriteAllText($path, $json, (New-Object System.Text.UTF8Encoding($false)))
}

function Read-Record([string]$path) {
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { return $null }
    try { return ([System.IO.File]::ReadAllText($path) | ConvertFrom-Json) } catch { return $null }
}

# The characters of players 2, 3 and 4 as written in a mod.toml (pairs of quoted texts after "players =")
function Get-PlayersText([string]$tomlPath) {
    try {
        $lines = [System.IO.File]::ReadAllLines($tomlPath) | Where-Object { $_ -notmatch '^\s*#' }
        $text = $lines -join "`n"
        $at = [regex]::Match($text, '(?im)^\s*players\s*=')
        if (-not $at.Success) { return 'not set (all Batman)' }
        $rest = $text.Substring($at.Index + $at.Length)
        $end = [regex]::Match($rest, '(?m)^\s*\]')
        if ($end.Success) { $rest = $rest.Substring(0, $end.Index) }
        $values = [regex]::Matches($rest, '"([^"\n]*)"')
        if ($values.Count -eq 0) { return 'not set (all Batman)' }
        $parts = @()
        for ($i = 0; $i + 1 -lt $values.Count -and $parts.Count -lt 3; $i += 2) {
            $suit = $values[$i + 1].Groups[1].Value
            if (-not $suit) { $suit = 'Std' }
            $parts += "player $($parts.Count + 2) $($values[$i].Groups[1].Value) $suit"
        }
        if ($parts.Count -eq 0) { return 'not set (all Batman)' }
        return ($parts -join ', ')
    } catch {
        return 'could not be read'
    }
}

# Moves a file to $destinationRoot, keeping its path below $baseFolder
function Move-Aside([string]$file, [string]$baseFolder, [string]$destinationRoot) {
    $relative = $file.Substring($baseFolder.TrimEnd('\').Length + 1)
    $destination = Join-Path $destinationRoot $relative
    New-Item -ItemType Directory -Path (Split-Path -Parent $destination) -Force | Out-Null
    Move-Item -LiteralPath $file -Destination $destination -Force
    return $relative
}

# ------------------------------------------------------------------ install

function Install-Mod([string]$singlePlayer) {
    if (-not (Test-Path -LiteralPath (Join-Path $PayloadRoot 'scripts\AO_SplitTest.cs') -PathType Leaf)) {
        Fail 'The files folder next to this installer is missing or incomplete.'
        Say '   Extract the whole download first (right-click the zip > Extract All), then run Install.bat'
        Say '   from the extracted ArkhamOrigins-SplitScreen folder.'
        Finish 1
    }

    Step 'Checking that BmSDK-AO is installed'
    $win32 = Join-Path $singlePlayer 'Binaries\Win32'
    $bmsdkDll = Join-Path $win32 'sdk\BmSDK.dll'
    $bmsdkHost = Join-Path $win32 'plugins\BmSDK.Host.asi'
    $loader = Join-Path $win32 'dinput8.dll'
    $missing = @()
    foreach ($needed in @($bmsdkDll, $bmsdkHost, $loader)) {
        if (-not (Test-Path -LiteralPath $needed -PathType Leaf)) { $missing += $needed.Substring($singlePlayer.Length + 1) }
    }
    if ($missing.Count -gt 0) {
        Fail 'BmSDK-AO is not installed in this game folder. Missing:'
        foreach ($m in $missing) { Say "      $m" }
        Say '   Install BmSDK-AO first (its own download: run Install.bat in the BmSDK-AO folder),'
        Say '   then run this Install.bat again.'
        Finish 1
    }
    $bmsdkRecord = Read-Record (Join-Path $win32 'BmSDK-AO.install.json')
    if ($bmsdkRecord) { Good "BmSDK-AO $($bmsdkRecord.version) is installed." } else { Good 'BmSDK is installed (by hand).' }
    if ((Get-Sha256 $bmsdkDll) -ne $TestedBmSdkDll -or $TestedBmSdkHost -notcontains (Get-Sha256 $bmsdkHost)) {
        Warn "This BmSDK build is not one this release of the mod was tested with (BmSDK-AO 1.0.0 or 1.0.1)."
        Warn 'If the mod does not load, check BmSDK.log, or install BmSDK-AO 1.0.1.'
    }

    $bmGame = Join-Path $singlePlayer 'BMGame'
    if (-not (Test-Writable $bmGame)) {
        if ($Elevated) { Fail "Can't write to $bmGame even as administrator."; Finish 1 }
        Restart-AsAdmin $singlePlayer
    }

    $stampText = Get-Date -Format 'yyyyMMdd-HHmmss'
    $asideRoot = Join-Path $singlePlayer (Join-Path $OldScriptsRel $stampText)

    # Older copies of this mod's scripts in BMGame\Scripts (how the mod was installed during testing).
    # BmSDK compiles every .cs file in that folder and its subfolders, so they would run a second time.
    Step 'Looking for older copies in BMGame\Scripts'
    $scriptsFolder = Join-Path $bmGame 'Scripts'
    $looseScripts = @()
    $looseToml = $null
    if (Test-Path -LiteralPath $scriptsFolder -PathType Container) {
        $looseScripts = @(Get-ChildItem -LiteralPath $scriptsFolder -Recurse -File -Filter 'AO_*.cs')
        $tomlCandidate = Join-Path $scriptsFolder 'mod.toml'
        if ((Test-Path -LiteralPath $tomlCandidate -PathType Leaf) -and ([System.IO.File]::ReadAllText($tomlCandidate) -match [regex]::Escape($ModDisplayName))) {
            $looseToml = $tomlCandidate
        }
    }
    if ($looseScripts.Count -gt 0 -or $looseToml) {
        Warn "Found $($looseScripts.Count) older script files of this mod (AO_*.cs) in BMGame\Scripts."
        Say  '   They would run a second time next to the new install, so they must be moved out.'
        Say  "   They go to $asideRoot (nothing is deleted)."
        if (-not (Ask-YesNo 'Move them there now?' $true)) {
            Say '   Stopped. Nothing was changed. (Move or delete BMGame\Scripts\AO_*.cs yourself, then try again.)'
            Finish 1
        }
        foreach ($file in $looseScripts) { Move-Aside $file.FullName $scriptsFolder (Join-Path $asideRoot 'Scripts') | Out-Null }
        if ($looseToml) {
            Say "   Your old settings had: $(Get-PlayersText $looseToml)"
            Move-Aside $looseToml $scriptsFolder (Join-Path $asideRoot 'Scripts') | Out-Null
        }
        Good 'Moved.'
    } else {
        Good 'None found.'
    }

    Step "Copying the mod to BMGame\Mods\$ModFolderName"
    $modsFolder = Join-Path $bmGame 'Mods'
    $createdModsFolder = $false
    if (-not (Test-Path -LiteralPath $modsFolder -PathType Container)) {
        New-Item -ItemType Directory -Path $modsFolder -Force | Out-Null
        $createdModsFolder = $true
    }
    $modFolder = Join-Path $modsFolder $ModFolderName
    $recordPath = Join-Path $modFolder $RecordName
    $previous = Read-Record $recordPath
    if ($previous) {
        Say "   Version $($previous.version) is installed; it will be updated."
        if ($previous.PSObject.Properties.Name -contains 'createdModsFolder' -and $previous.createdModsFolder) { $createdModsFolder = $true }
    }
    $modScripts = Join-Path $modFolder 'scripts'
    New-Item -ItemType Directory -Path $modScripts -Force | Out-Null

    # Scripts in the mod's folder that this version does not have (an older version, or added by
    # hand) would be compiled with the new ones: move them aside.
    $payloadScripts = @(Get-ChildItem -LiteralPath (Join-Path $PayloadRoot 'scripts') -File -Filter '*.cs' | ForEach-Object { $_.Name })
    foreach ($existing in @(Get-ChildItem -LiteralPath $modScripts -Recurse -File -Filter '*.cs')) {
        if ($payloadScripts -notcontains $existing.Name -or $existing.DirectoryName.TrimEnd('\') -ne $modScripts.TrimEnd('\')) {
            $moved = Move-Aside $existing.FullName $modFolder (Join-Path $asideRoot $ModFolderName)
            Warn "Moved $moved aside (not part of this version)."
        }
    }

    $copied = New-Object System.Collections.Generic.List[string]
    foreach ($name in $payloadScripts) {
        $target = Join-Path $modScripts $name
        Copy-Item -LiteralPath (Join-Path (Join-Path $PayloadRoot 'scripts') $name) -Destination $target -Force
        try { Unblock-File -LiteralPath $target } catch { }
        $copied.Add("scripts\$name")
    }

    $tomlTarget = Join-Path $modFolder 'mod.toml'
    $keptSettings = $false
    if (Test-Path -LiteralPath $tomlTarget -PathType Leaf) {
        $keptSettings = $true
        Good "Kept your settings file mod.toml ($(Get-PlayersText $tomlTarget))."
    } else {
        Copy-Item -LiteralPath (Join-Path $PayloadRoot 'mod.toml') -Destination $tomlTarget -Force
        try { Unblock-File -LiteralPath $tomlTarget } catch { }
    }

    Step 'Checking the copies'
    $bad = 0
    foreach ($name in $payloadScripts) {
        if ((Get-Sha256 (Join-Path (Join-Path $PayloadRoot 'scripts') $name)) -ne (Get-Sha256 (Join-Path $modScripts $name))) {
            Warn "Different after copying: scripts\$name"
            $bad++
        }
    }
    if ($bad -gt 0) { Fail "$bad files did not copy correctly. Run Install.bat again."; Finish 1 }
    Good "All $($payloadScripts.Count) scripts are in place."

    # Plain values only: Windows PowerShell 5.1 cannot build a [pscustomobject]@{...} that contains a
    # typed array cast ("Argument types do not match").
    $record = New-Object System.Collections.Specialized.OrderedDictionary
    $record.Add('package', $PackageName)
    $record.Add('version', $PackageVersion)
    $record.Add('installedAt', (Get-Date).ToString('s'))
    $record.Add('gameFolder', $singlePlayer)
    $record.Add('files', $copied.ToArray())
    $record.Add('createdModsFolder', $createdModsFolder)
    Write-Record $recordPath $record

    Step 'Optional: other characters'
    $dlc = Join-Path $singlePlayer 'DLC'
    $cooked = Join-Path $bmGame 'CookedPCConsole'
    $optional = @(
        @{ Name = 'Robin (Robin mod by DarkSheep)'; File = 'Playable_Robin_SF.upk' },
        @{ Name = 'the Joker (Play As The Joker mod by DarkSheep)'; File = 'Playable_Cash2_SF.upk' }
    )
    foreach ($character in $optional) {
        $found = $null
        foreach ($folder in @($dlc, $cooked)) {
            if (-not $found -and (Test-Path -LiteralPath $folder -PathType Container)) {
                $found = Get-ChildItem -LiteralPath $folder -Recurse -File -Filter $character.File -ErrorAction SilentlyContinue | Select-Object -First 1
            }
        }
        if ($found) {
            Good "$($character.Name) is available."
        } else {
            Say "   $($character.Name) is not installed. That is fine: it is only needed to play as that character."
        }
    }

    Step 'Finished'
    Good "$PackageName $PackageVersion is installed in $modFolder"
    if (-not $keptSettings) { Say '   Players 2, 3 and 4 are Batman. To choose their characters: at the main menu, Options > Split-screen.' }
    if (Test-Path -LiteralPath $asideRoot) { Say "   Older files were moved to $asideRoot" }
    Say '   To play: connect one controller per player, start the game, and at the main menu press G on'
    Say '   the keyboard once for each extra player (up to 4 players). See README.md for the keys.'
    Finish 0
}

# ------------------------------------------------------------------ uninstall

function Uninstall-Mod([string]$singlePlayer) {
    $bmGame = Join-Path $singlePlayer 'BMGame'
    if (-not (Test-Writable $bmGame)) {
        if ($Elevated) { Fail "Can't write to $bmGame even as administrator."; Finish 1 }
        Restart-AsAdmin $singlePlayer
    }

    $modsFolder = Join-Path $bmGame 'Mods'
    $modFolder = Join-Path $modsFolder $ModFolderName
    if (-not (Test-Path -LiteralPath $modFolder -PathType Container)) {
        Warn "The mod is not installed in this game folder ($modFolder is not there)."
    } else {
        $record = Read-Record (Join-Path $modFolder $RecordName)
        $createdModsFolder = $false
        if ($record -and $record.PSObject.Properties.Name -contains 'createdModsFolder') { $createdModsFolder = [bool]$record.createdModsFolder }

        Step "Removing BMGame\Mods\$ModFolderName"
        $others = @(Get-ChildItem -LiteralPath $modFolder -Recurse -File | Where-Object {
            $_.Name -ne $RecordName -and $_.Name -ne 'mod.toml' -and -not ($_.Name -like 'AO_*.cs' -and $_.DirectoryName.TrimEnd('\') -eq (Join-Path $modFolder 'scripts'))
        })
        if ($others.Count -gt 0) {
            Warn 'The mod folder also holds files that are not part of the mod:'
            foreach ($o in $others) { Say "      $($o.FullName.Substring($modFolder.Length + 1))" }
            if (-not (Ask-YesNo 'Delete the whole mod folder anyway?' $false)) { Say '   Stopped. Nothing was changed.'; Finish 1 }
        }
        Remove-Item -LiteralPath $modFolder -Recurse -Force
        Good 'Mod folder removed (scripts and settings file).'

        if ($createdModsFolder -and (Test-Path -LiteralPath $modsFolder) -and -not (Get-ChildItem -LiteralPath $modsFolder -Force | Select-Object -First 1)) {
            Remove-Item -LiteralPath $modsFolder -Force
            Good 'Removed the empty BMGame\Mods folder the install had created.'
        }
    }

    $watchdog = Join-Path $singlePlayer 'Binaries\Win32\AO_Watchdog.log'
    if (Test-Path -LiteralPath $watchdog -PathType Leaf) {
        if (Ask-YesNo 'Also delete the mod''s log file (Binaries\Win32\AO_Watchdog.log)?' $true) {
            Remove-Item -LiteralPath $watchdog -Force
            Good 'Log file deleted.'
        }
    }

    $aside = Join-Path $singlePlayer $OldScriptsRel
    Step 'Finished'
    Good "$PackageName is removed. BmSDK-AO itself is still installed (it has its own Uninstall.bat)."
    if (Test-Path -LiteralPath $aside) { Say "   Older script files moved aside by the installer are still in $aside (delete it if you don't need them)." }
    Finish 0
}

# ------------------------------------------------------------------ main

try {
    Write-Host ''
    Write-Host "$PackageName $PackageVersion - $Action" -ForegroundColor White
    Step 'Finding Batman: Arkham Origins'
    $singlePlayer = Select-Game
    if (-not $singlePlayer) {
        Fail 'No Arkham Origins folder was chosen (it must contain SinglePlayer\Binaries\Win32\BatmanOrigins.exe).'
        Finish 1
    }
    Good "Game folder: $singlePlayer"
    Wait-GameClosed
    if ($Action -eq 'Install') { Install-Mod $singlePlayer } else { Uninstall-Mod $singlePlayer }
} catch {
    Fail "Something went wrong: $($_.Exception.Message)"
    Say "   At: $($_.InvocationInfo.PositionMessage)"
    Say '   You can run the setup again; it carries on from where it stopped.'
    Finish 1
}
