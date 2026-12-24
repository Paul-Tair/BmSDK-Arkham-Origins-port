# BmSDK-AO setup: installs or removes BmSDK for Batman: Arkham Origins (Steam build).
# Started by Install.bat / Uninstall.bat in the folder above this one.
#
# What it does when installing:
#   1. finds the game (Steam's own records, or a folder you pick);
#   2. checks that BatmanOrigins.exe is the build BmSDK-AO was made for;
#   3. backs up any file it would replace (for example another dinput8.dll);
#   4. copies files\Binaries\Win32\* into <game>\SinglePlayer\Binaries\Win32\ and checks each copy;
#   5. writes an install record (Binaries\Win32\BmSDK-AO.install.json) that the uninstaller uses.
# Uninstalling removes exactly the files in that record and puts the backed-up files back.
# Nothing outside the game's SinglePlayer folder is changed.

param(
    [ValidateSet('Install', 'Uninstall')]
    [string]$Action = 'Install',
    [string]$GamePath = '',
    [switch]$Elevated
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version 2.0

$PackageName    = 'BmSDK-AO'
$PackageVersion = '1.0.0'
$ExpectedStamp  = [uint32]0x53597942          # BatmanOrigins.exe, Steam build of 24 April 2014
$SteamAppId     = '209000'
$RecordRelPath  = 'Binaries\Win32\BmSDK-AO.install.json'
$BackupRelRoot  = '_BmSDK-AO-backup'
$PackageRoot    = Split-Path -Parent $PSScriptRoot
$PayloadRoot    = Join-Path $PackageRoot 'files'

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

function Get-PeTimeStamp([string]$exe) {
    $stream = [System.IO.File]::Open($exe, [System.IO.FileMode]::Open, [System.IO.FileAccess]::Read, [System.IO.FileShare]::ReadWrite)
    try {
        $reader = New-Object System.IO.BinaryReader($stream)
        $stream.Position = 0x3C
        $peOffset = $reader.ReadInt32()
        $stream.Position = $peOffset + 8
        return $reader.ReadUInt32()
    } finally {
        $stream.Dispose()
    }
}

function Test-Writable([string]$folder) {
    try {
        $probe = Join-Path $folder ('.bmsdk-ao-write-test-' + [guid]::NewGuid().ToString('N') + '.tmp')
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

# A list read back from an install record (also copes with Windows PowerShell 5.1 writing an
# array as {"value": [...], "Count": n})
function As-List($value) {
    if ($null -eq $value) { return @() }
    if ($value -is [System.Management.Automation.PSCustomObject] -and $value.PSObject.Properties.Name -contains 'value') {
        return @($value.value)
    }
    return @($value)
}

function Get-PayloadFiles {
    $base = (Resolve-Path -LiteralPath $PayloadRoot).ProviderPath.TrimEnd('\')
    $list = New-Object System.Collections.Generic.List[string]
    foreach ($file in (Get-ChildItem -LiteralPath $base -Recurse -File)) {
        $list.Add($file.FullName.Substring($base.Length + 1))
    }
    return $list
}

# Plain values only: Windows PowerShell 5.1 cannot build a [pscustomobject]@{...} that contains a
# typed array cast ("Argument types do not match"), so the record is an ordered dictionary of plain
# arrays. ConvertTo-Json writes it the same way.
function ConvertTo-PlainArray($items) {
    $list = New-Object System.Collections.ArrayList
    foreach ($item in $items) { if ($null -ne $item) { [void]$list.Add($item) } }
    return ,($list.ToArray())
}

function New-InstallRecord([string]$singlePlayer, $files, $backups, $createdFolders, $alreadyThere, [string]$state) {
    $record = New-Object System.Collections.Specialized.OrderedDictionary
    $record.Add('package', $PackageName)
    $record.Add('version', $PackageVersion)
    $record.Add('state', $state)
    $record.Add('installedAt', (Get-Date).ToString('s'))
    $record.Add('gameFolder', $singlePlayer)
    $record.Add('files', (ConvertTo-PlainArray $files))
    $record.Add('backups', (ConvertTo-PlainArray $backups))
    $record.Add('createdFolders', (ConvertTo-PlainArray $createdFolders))
    $record.Add('alreadyThere', (ConvertTo-PlainArray $alreadyThere))
    return $record
}

function New-BackupEntry([string]$file, [string]$backup) {
    $entry = New-Object System.Collections.Specialized.OrderedDictionary
    $entry.Add('file', $file)
    $entry.Add('backup', $backup)
    return $entry
}

function Remove-EmptyFolders([string]$singlePlayer, $relativeFolders) {
    $sorted = @($relativeFolders | Sort-Object { $_.Length } -Descending)
    foreach ($relative in $sorted) {
        $full = Join-Path $singlePlayer $relative
        if ((Test-Path -LiteralPath $full -PathType Container) -and -not (Get-ChildItem -LiteralPath $full -Force | Select-Object -First 1)) {
            Remove-Item -LiteralPath $full -Force
        }
    }
}

# ------------------------------------------------------------------ install

function Install-Package([string]$singlePlayer) {
    if (-not (Test-Path -LiteralPath (Join-Path $PayloadRoot 'Binaries\Win32\sdk\BmSDK.dll') -PathType Leaf)) {
        Fail 'The files folder next to this installer is missing or incomplete.'
        Say '   Extract the whole download first (right-click the zip > Extract All), then run Install.bat'
        Say '   from the extracted BmSDK-AO folder.'
        Finish 1
    }

    Step 'Checking the game version'
    $exe = Join-Path $singlePlayer 'Binaries\Win32\BatmanOrigins.exe'
    $stamp = Get-PeTimeStamp $exe
    if ($stamp -eq $ExpectedStamp) {
        Good ('BatmanOrigins.exe is the Steam build BmSDK-AO was made for (0x{0:X8}).' -f $stamp)
    } else {
        Warn ('BatmanOrigins.exe is a different build (0x{0:X8}, expected 0x{1:X8}).' -f $stamp, $ExpectedStamp)
        Warn 'BmSDK-AO only knows the Steam build; with this one it will most likely not start, or crash.'
        if (-not (Ask-YesNo 'Install anyway?' $false)) { Say '   Stopped. Nothing was changed.'; Finish 1 }
    }

    $win32 = Join-Path $singlePlayer 'Binaries\Win32'
    if (-not (Test-Writable $win32)) {
        if ($Elevated) { Fail "Can't write to $win32 even as administrator."; Finish 1 }
        Restart-AsAdmin $singlePlayer
    }

    Step 'Checking for other loaders'
    foreach ($dll in (Get-ChildItem -LiteralPath $win32 -Filter '*.dll' -File)) {
        if ($dll.Name -ieq 'dinput8.dll') { continue }
        $description = ''
        try { $description = $dll.VersionInfo.FileDescription } catch { }
        if ($description -eq 'Ultimate ASI Loader') {
            Warn "$($dll.Name) is another copy of Ultimate ASI Loader. With two loaders BmSDK can start twice and crash."
            Warn "If you have problems, remove one of them (BmSDK-AO uses dinput8.dll)."
        }
    }
    Good 'Done.'

    $recordPath = Join-Path $singlePlayer $RecordRelPath
    $previous = Read-Record $recordPath
    $previousFiles = @()
    $backups = New-Object System.Collections.Generic.List[object]
    $createdFolders = New-Object System.Collections.Generic.List[string]
    $alreadyThere = New-Object System.Collections.Generic.List[string]
    if ($previous) {
        Say "   An earlier BmSDK-AO install ($($previous.version)) is there; it will be updated or completed."
        $previousFiles = @(As-List $previous.files)
        foreach ($b in (As-List $previous.backups)) { if ($b) { $backups.Add($b) } }
        foreach ($f in (As-List $previous.createdFolders)) { if ($f) { $createdFolders.Add([string]$f) } }
        if ($previous.PSObject.Properties.Name -contains 'alreadyThere') {
            foreach ($f in (As-List $previous.alreadyThere)) { if ($f) { $alreadyThere.Add([string]$f) } }
        }
    }

    $files = Get-PayloadFiles
    $stampText = Get-Date -Format 'yyyyMMdd-HHmmss'
    $backupRoot = Join-Path $singlePlayer (Join-Path $BackupRelRoot $stampText)

    Step 'Looking at what is already there'
    foreach ($relative in $files) {
        $source = Join-Path $PayloadRoot $relative
        $target = Join-Path $singlePlayer $relative

        # Every folder this install creates, so the uninstaller can remove it again if it is empty
        $walk = Split-Path -Parent $target
        while ($walk -and -not (Test-Path -LiteralPath $walk)) {
            $rel = $walk.Substring($singlePlayer.Length + 1)
            if (-not $createdFolders.Contains($rel)) { $createdFolders.Add($rel) }
            $walk = Split-Path -Parent $walk
        }

        # A file that is not ours: if it is exactly the same as ours (for example the same Ultimate ASI
        # Loader, put there by another mod), it is noted so that uninstalling leaves it in place;
        # otherwise it is backed up before it is replaced.
        if ((Test-Path -LiteralPath $target -PathType Leaf) -and ($previousFiles -notcontains $relative)) {
            if ((Get-Sha256 $target) -eq (Get-Sha256 $source)) {
                if (-not $alreadyThere.Contains($relative)) { $alreadyThere.Add($relative) }
            } else {
                $backup = Join-Path $backupRoot $relative
                New-Item -ItemType Directory -Path (Split-Path -Parent $backup) -Force | Out-Null
                Copy-Item -LiteralPath $target -Destination $backup -Force
                $backups.Add((New-BackupEntry $relative ($backup.Substring($singlePlayer.Length + 1))))
                Warn "Backed up your existing $relative"
            }
        }
    }
    Good 'Done.'

    # The record is written before copying (and again at the end), so that if copying stops half-way,
    # running Install.bat or Uninstall.bat again still knows which files are BmSDK-AO's.
    Write-Record $recordPath (New-InstallRecord $singlePlayer $files $backups $createdFolders $alreadyThere 'incomplete')

    Step "Copying $($files.Count) files into $win32"
    $done = 0
    foreach ($relative in $files) {
        $source = Join-Path $PayloadRoot $relative
        $target = Join-Path $singlePlayer $relative
        $folder = Split-Path -Parent $target
        if (-not (Test-Path -LiteralPath $folder)) { New-Item -ItemType Directory -Path $folder -Force | Out-Null }
        Copy-Item -LiteralPath $source -Destination $target -Force
        try { Unblock-File -LiteralPath $target } catch { }
        $done++
        if ($done % 20 -eq 0 -or $done -eq $files.Count) {
            Write-Progress -Activity 'Copying BmSDK-AO' -Status "$done of $($files.Count)" -PercentComplete (100 * $done / $files.Count)
        }
    }
    Write-Progress -Activity 'Copying BmSDK-AO' -Completed

    # Files of an earlier version that this version no longer has
    foreach ($old in $previousFiles) {
        if ($files -notcontains $old) {
            $oldPath = Join-Path $singlePlayer $old
            if (Test-Path -LiteralPath $oldPath -PathType Leaf) { Remove-Item -LiteralPath $oldPath -Force }
        }
    }

    Step 'Checking the copies'
    $bad = 0
    foreach ($relative in $files) {
        if ((Get-Sha256 (Join-Path $PayloadRoot $relative)) -ne (Get-Sha256 (Join-Path $singlePlayer $relative))) {
            Warn "Different after copying: $relative"
            $bad++
        }
    }
    if ($bad -gt 0) { Fail "$bad files did not copy correctly. Run Install.bat again."; Finish 1 }
    Good "All $($files.Count) files are in place."

    Write-Record $recordPath (New-InstallRecord $singlePlayer $files $backups $createdFolders $alreadyThere 'complete')
    Good "Install record written: $RecordRelPath"

    Step 'Finished'
    Good "BmSDK-AO $PackageVersion is installed in $win32"
    if ($backups.Count -gt 0) { Say "   Your replaced files are kept in $(Join-Path $singlePlayer $BackupRelRoot); Uninstall.bat puts them back." }
    Say '   BmSDK starts with the game. Its log is Binaries\Win32\BmSDK.log.'
    Say '   To check it works, see "Check that it works" in README.md.'
    Finish 0
}

# ------------------------------------------------------------------ uninstall

function Uninstall-Package([string]$singlePlayer) {
    $win32 = Join-Path $singlePlayer 'Binaries\Win32'
    if (-not (Test-Writable $win32)) {
        if ($Elevated) { Fail "Can't write to $win32 even as administrator."; Finish 1 }
        Restart-AsAdmin $singlePlayer
    }

    $recordPath = Join-Path $singlePlayer $RecordRelPath
    $record = Read-Record $recordPath
    $files = @()
    $backups = @()
    $createdFolders = @()
    $alreadyThere = @()
    if ($record) {
        Say "   Found the install record of BmSDK-AO $($record.version)."
        $files = @(As-List $record.files)
        $backups = @(As-List $record.backups)
        $createdFolders = @(As-List $record.createdFolders)
        if ($record.PSObject.Properties.Name -contains 'alreadyThere') { $alreadyThere = @(As-List $record.alreadyThere) }
    } else {
        Warn 'No install record was found (BmSDK-AO was installed by hand, or the record was deleted).'
        Say '   The uninstaller can remove the files BmSDK-AO consists of, by name:'
        Say '     Binaries\Win32\dinput8.dll, Binaries\Win32\plugins\BmSDK.Host.asi and the Binaries\Win32\sdk folder.'
        Warn 'dinput8.dll is also used by other mods (it is Ultimate ASI Loader). Keep it if another mod needs it.'
        if (-not (Ask-YesNo 'Remove BmSDK.Host.asi and the sdk folder?' $true)) { Say '   Stopped. Nothing was changed.'; Finish 1 }
        $files = @(Get-PayloadFiles | Where-Object { $_ -ine 'Binaries\Win32\dinput8.dll' })
        if (Ask-YesNo 'Also remove dinput8.dll?' $false) { $files += 'Binaries\Win32\dinput8.dll' }
        $createdFolders = @('Binaries\Win32\sdk', 'Binaries\Win32\plugins')
        foreach ($f in $files) {
            $parent = Split-Path -Parent $f
            if ($parent -like 'Binaries\Win32\sdk\*' -and $createdFolders -notcontains $parent) { $createdFolders += $parent }
        }
    }

    Step 'Removing BmSDK-AO files'
    $removed = 0
    foreach ($relative in $files) {
        if ($alreadyThere -contains $relative) {
            Say "   Kept $relative (it was there before BmSDK-AO was installed)."
            continue
        }
        $path = Join-Path $singlePlayer $relative
        if (Test-Path -LiteralPath $path -PathType Leaf) { Remove-Item -LiteralPath $path -Force; $removed++ }
    }
    Good "Removed $removed files."

    if ($backups.Count -gt 0) {
        Step 'Putting back the files the install replaced'
        foreach ($b in $backups) {
            if (-not $b) { continue }
            $from = Join-Path $singlePlayer $b.backup
            $to = Join-Path $singlePlayer $b.file
            if (Test-Path -LiteralPath $from -PathType Leaf) {
                New-Item -ItemType Directory -Path (Split-Path -Parent $to) -Force | Out-Null
                Move-Item -LiteralPath $from -Destination $to -Force
                Good "Restored $($b.file)"
            } else {
                Warn "The backup of $($b.file) is missing ($($b.backup))."
            }
        }
    }

    Remove-EmptyFolders $singlePlayer $createdFolders
    $backupFolder = Join-Path $singlePlayer $BackupRelRoot
    if (Test-Path -LiteralPath $backupFolder) {
        $leftFiles = @(Get-ChildItem -LiteralPath $backupFolder -Recurse -File)
        if ($leftFiles.Count -eq 0) { Remove-Item -LiteralPath $backupFolder -Recurse -Force }
    }
    if (Test-Path -LiteralPath $recordPath -PathType Leaf) { Remove-Item -LiteralPath $recordPath -Force }

    $logs = @('BmSDK.log', 'BmSDK.Host.log') | ForEach-Object { Join-Path $win32 $_ } | Where-Object { Test-Path -LiteralPath $_ -PathType Leaf }
    if (@($logs).Count -gt 0) {
        if (Ask-YesNo 'Also delete BmSDK''s log files (BmSDK.log, BmSDK.Host.log)?' $true) {
            foreach ($log in $logs) { Remove-Item -LiteralPath $log -Force }
            Good 'Log files deleted.'
        }
    }

    Step 'Finished'
    Good 'BmSDK-AO is removed.'
    $scripts = Join-Path $singlePlayer 'BMGame\Scripts'
    $mods = Join-Path $singlePlayer 'BMGame\Mods'
    if ((Test-Path -LiteralPath $scripts) -or (Test-Path -LiteralPath $mods)) {
        Say '   Your BMGame\Scripts and BMGame\Mods folders were left alone. Without BmSDK they do nothing;'
        Say '   mods installed there have their own uninstallers (or can simply be deleted).'
    }
    Finish 0
}

# ------------------------------------------------------------------ main

try {
    Write-Host ''
    Write-Host "BmSDK-AO $PackageVersion - BmSDK for Batman: Arkham Origins - $Action" -ForegroundColor White
    Step 'Finding Batman: Arkham Origins'
    $singlePlayer = Select-Game
    if (-not $singlePlayer) {
        Fail 'No Arkham Origins folder was chosen (it must contain SinglePlayer\Binaries\Win32\BatmanOrigins.exe).'
        Finish 1
    }
    Good "Game folder: $singlePlayer"
    Wait-GameClosed
    if ($Action -eq 'Install') { Install-Package $singlePlayer } else { Uninstall-Package $singlePlayer }
} catch {
    Fail "Something went wrong: $($_.Exception.Message)"
    Say "   At: $($_.InvocationInfo.PositionMessage)"
    Say '   The setup stopped here. You can run it again; it carries on from where it stopped.'
    Finish 1
}
