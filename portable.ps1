<#
Builds the portable version of the game with both editors into the folder "Portable". It contains .NET and runs
without any installation. The 3D view of the stadium becomes a package of its own, once it is exported from Godot to
Floodlight.Godot/Export/win and /linux. It is unpacked into the folder of the game.

  pwsh portable.ps1 -Linux     the same for Linux (x64), as tar.gz
  pwsh portable.ps1            for everybody: invented names only, no songs without a known license
  pwsh portable.ps1 -Private   for testers only: with the databases, pictures and songs of this computer. Never publish it!
  pwsh portable.ps1 -Update    the same without the imported databases and pictures, to copy over an own private version
#>
param([switch]$Private, [switch]$Update, [switch]$NoZip, [switch]$Linux)

$ErrorActionPreference = 'Stop'
# For a private copy that already has the databases: without them and their thousands of pictures
if ($Update) { $Private = $true; $NoZip = $true }
Add-Type -AssemblyName System.Formats.Tar
$root = $PSScriptRoot
$output = Join-Path $root 'Portable'
$version = ([xml](Get-Content (Join-Path $root 'Floodlight/Floodlight.csproj'))).SelectSingleNode('//Version').InnerText
# What the player sees in the main folder. Everything else goes into the folder of the libraries
$programs = [ordered]@{ 'Floodlight.Desktop' = 'Floodlight'; 'Floodlight.Editor' = 'Datenbank-Editor'; 'Floodlight.StyleEditor' = 'Stil-Editor' }
$libraries = 'Programm'

function Copy-DataFile([string]$relative, [string]$target) {
    $destination = Join-Path $target $relative
    New-Item -ItemType Directory -Force (Split-Path $destination) | Out-Null
    Copy-Item -LiteralPath (Join-Path $root $relative) -Destination $destination
}

function Copy-Data([string]$target) {
    # Only files of the repository, so no saves, settings or private pictures get in
    $files = git -C $root -c core.quotepath=off ls-files Data | Where-Object { Test-Path -LiteralPath (Join-Path $root $_) }
    foreach ($file in $files) { Copy-DataFile $file $target }

    foreach ($file in Get-ChildItem (Join-Path $root 'Data/Sounds') -Recurse -File) { Copy-DataFile ([IO.Path]::GetRelativePath($root, $file.FullName)) $target }

    # The files in the repository are empty, the real clubs are only on this computer
    if ($Private) {
        Get-ChildItem (Join-Path $root 'Data/User/World') -Filter *.json -ErrorAction SilentlyContinue | Copy-Item -Destination (Join-Path $target 'Data/World')
    }
    if ($Update) { return }
    if ($Private) {
        # Into the old places: the game moves them to Data/User and never overwrites anything of the tester
        $folders = [ordered]@{ 'Data/User/DataBase' = 'Data/DataBase/Worlds'; 'Data/DataBase/Worlds' = 'Data/DataBase/Worlds'; 'Data/User/Clubs' = 'Data/Clubs'; 'Data/Clubs' = 'Data/Clubs' }
        foreach ($folder in $folders.Keys) {
            $path = Join-Path $root $folder
            if (-not (Test-Path $path)) { continue }
            foreach ($file in Get-ChildItem $path -Recurse -File | Where-Object { $_.Name -notmatch '\.db-(shm|wal)$|\.old$' }) {
                $destination = Join-Path $target $folders[$folder] ([IO.Path]::GetRelativePath($path, $file.FullName))
                New-Item -ItemType Directory -Force (Split-Path $destination) | Out-Null
                if (-not (Test-Path -LiteralPath $destination)) { Copy-Item -LiteralPath $file.FullName -Destination $destination }
            }
        }
    }
}

# The start program of .NET contains the name of its DLL. With a path there it starts from another folder
function New-Starter([string]$name, [string]$title, [string]$target) {
    $extension = $Linux ? '' : '.exe'
    $bytes = [IO.File]::ReadAllBytes((Join-Path $target "$libraries/$name$extension"))
    $text = [Text.Encoding]::Latin1.GetString($bytes)
    $position = $text.IndexOf("$name.dll`0", [StringComparison]::Ordinal)
    if ($position -lt 0 -or $text.IndexOf("$name.dll`0", $position + 1, [StringComparison]::Ordinal) -ge 0) { throw "$name`: the place for the path was not found." }
    $path = [Text.Encoding]::UTF8.GetBytes($libraries + ($Linux ? '/' : '\') + "$name.dll`0")
    # Only over the empty bytes that .NET keeps free for it
    for ($i = $position + "$name.dll".Length; $i -lt $position + $path.Length; $i++) { if ($bytes[$i] -ne 0) { throw "$name`: no room for the path." } }
    $path.CopyTo($bytes, $position)
    [IO.File]::WriteAllBytes((Join-Path $target "$title$extension"), $bytes)
}

function New-Zip([string]$folder, [string]$zip, [bool]$withFolder) {
    if (Test-Path $zip) { Remove-Item $zip }
    [IO.Compression.ZipFile]::CreateFromDirectory($folder, $zip, 'Optimal', $withFolder)
    Write-Host ("{0}: {1:N0} MB" -f (Split-Path $zip -Leaf), ((Get-Item $zip).Length / 1MB))
}

# A ZIP made on Windows does not know which files are programs, Linux would not start them
function New-TarGz([string]$folder, [string]$archive) {
    $file = [IO.File]::Create($archive)
    $gzip = [IO.Compression.GZipStream]::new($file, [IO.Compression.CompressionLevel]::Optimal)
    $tar = [Formats.Tar.TarWriter]::new($gzip, [Formats.Tar.TarEntryFormat]::Pax, $false)
    try {
        foreach ($item in Get-ChildItem $folder -Recurse -File) {
            $path = (Split-Path $folder -Leaf) + '/' + [IO.Path]::GetRelativePath($folder, $item.FullName).Replace('\', '/')
            $entry = [Formats.Tar.PaxTarEntry]::new([Formats.Tar.TarEntryType]::RegularFile, $path)
            # rwxr-xr-x for the programs, rw-r--r-- for the rest
            $entry.Mode = [IO.UnixFileMode]($item.Name -in (@($programs.Keys) + @($programs.Values) + 'Floodlight.Stadium3D') ? 493 : 420)
            $entry.ModificationTime = $item.LastWriteTimeUtc
            $entry.DataStream = $item.OpenRead()
            $tar.WriteEntry($entry)
            $entry.DataStream.Dispose()
        }
    }
    finally { $tar.Dispose(); $gzip.Dispose(); $file.Dispose() }
    Write-Host ("{0}: {1:N0} MB" -f (Split-Path $archive -Leaf), ((Get-Item $archive).Length / 1MB))
}

# The 3D view as a package of its own. The game looks for the folder Stadium3D
function New-Viewer {
    $viewer = Join-Path $root ('Floodlight.Godot/Export/' + ($Linux ? 'linux' : 'win'))
    if (-not (Test-Path (Join-Path $viewer '*.pck'))) { Write-Host 'The 3D view is not exported yet, no extra package.'; return }
    $folder = Join-Path $output '3D/Stadium3D'
    if (Test-Path $folder) { Remove-Item -Recurse -Force $folder }
    New-Item -ItemType Directory -Force $folder | Out-Null
    Copy-Item (Join-Path $viewer '*') $folder
    Set-Content (Join-Path $folder 'LIESMICH.txt') @'
3D-Ansicht des Stadions für Floodlight, freiwillig.

In den Ordner des Spiels entpacken, so dass dort der Ordner "Stadium3D" liegt. Danach das Spiel neu starten:
Auf der Stadionseite erscheint der Knopf "3D-Ansicht". Zum Entfernen den Ordner löschen.

Tasten: Ziehen dreht, Mausrad zoomt, V nächste Ansicht, N Tag oder Nacht, Esc schließt.

Made with Godot Engine, https://godotengine.org/license

Copyright (c) 2014-present Godot Engine contributors.
Copyright (c) 2007-2014 Juan Linietsky, Ariel Manzur.

Permission is hereby granted, free of charge, to any person obtaining a copy of this software and associated
documentation files (the "Software"), to deal in the Software without restriction, including without limitation the
rights to use, copy, modify, merge, publish, distribute, sublicense, and/or sell copies of the Software, and to permit
persons to whom the Software is furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all copies or substantial portions of the
Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE
WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR
COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR
OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.
'@
    $archive = Join-Path $output "Floodlight-$version-3D-Stadion"
    if ($Linux) { New-TarGz $folder "$archive-linux.tar.gz" } else { New-Zip $folder "$archive.zip" $true }
    Remove-Item -Recurse -Force (Split-Path $folder)
}

New-Item -ItemType Directory -Force $output | Out-Null
$name = "Floodlight-$version" + ($Linux ? '-linux' : '') + ($Update ? '-update' : $Private ? '-privat' : '')
$target = Join-Path $output $name
if (Test-Path $target) {
    # Somebody may have played in there
    if ((Test-Path (Join-Path $target 'Data/User')) -or (Test-Path (Join-Path $target 'Data/Saves'))) { throw "$target contains saves. Move them away or delete the folder first." }
    Remove-Item -Recurse -Force $target
}
foreach ($program in $programs.Keys) {
    Write-Host $program
    dotnet publish (Join-Path $root $program) -c Release -r ($Linux ? 'linux-x64' : 'win-x64') --self-contained true `
        -p:Platform=x64 -p:DebugType=none -p:DebugSymbols=false -o (Join-Path $target $libraries) -v q --nologo -clp:ErrorsOnly
    if ($LASTEXITCODE -ne 0) { throw "$program could not be built." }
    New-Starter $program $programs[$program] $target
}
# Only for looking for mistakes, 100 MB from the drawing library
Get-ChildItem (Join-Path $target $libraries) -Filter *.pdb | Remove-Item
Copy-Data $target
Copy-Item (Join-Path $root 'LICENSE.md') $target

$warning = $Private ? "`r`nPRIVATE TESTFASSUNG mit echten Namen und Bildern. Bitte nicht weitergeben und nicht hochladen.`r`n" : ''
$readme = @"
Floodlight $version
$warning
Start: Floodlight.exe
Es muss nichts installiert werden.

Den ganzen Ordner entpacken, nicht aus der ZIP-Datei starten. Er darf nicht in "Programme" liegen,
weil das Spiel in den Unterordner Data\User schreibt.
Dort liegt alles Eigene: Spielstände, Einstellungen, Datenbanken, Wappen, Töne, Formationen und Stile.

Neue Version einspielen: im alten Ordner alles löschen außer "Data" und "Stadium3D" (falls vorhanden),
dann die neue ZIP darüber entpacken und "Ersetzen" wählen. Data\User bleibt dabei erhalten.

3D-Ansicht des Stadions (freiwillig): die Extra-ZIP "3D-Stadion" in diesen Ordner entpacken und neu starten.
Dann erscheint der Knopf "3D-Ansicht" auf der Stadionseite.

Hilfe: im Spiel F1 drücken. Sie öffnet sich im Browser und braucht kein Internet.
Ohne das Spiel: Data\Help\de\index.html doppelt anklicken.

Datenbank-Editor.exe: Datenbanken bearbeiten. Stil-Editor.exe: Aussehen ändern.
Der Ordner "Programm" wird gebraucht, dort muss man nichts anklicken.
Mitwirkende und Lizenzen der Töne stehen im Hauptmenü.
Lizenz des Spiels: LICENSE.md. Weitergeben ist erlaubt, verkaufen nicht.
"@
if ($Linux) {
    $readme = @"
Floodlight $version für Linux (64 Bit, x86). Noch ein Versuch, bisher kaum getestet.
$warning
Entpacken:  tar xzf $name.tar.gz
Starten:    cd $name && ./Floodlight

Es muss nichts installiert werden. Der Ton braucht PulseAudio oder PipeWire, das haben fast alle Systeme schon.
Ohne Ton fehlt meist die Datei libpulse-simple.so.0 (Paket libpulse0).
3D-Ansicht des Stadions (freiwillig): das Extra-Paket "3D-Stadion-linux" in diesen Ordner entpacken.
Alles Eigene (Spielstände, Einstellungen, Datenbanken, Stile) liegt in Data/User.
Neue Version einspielen: im alten Ordner alles löschen außer "Data" und "Stadium3D" (falls vorhanden),
dann das neue Paket darüber entpacken. Data/User bleibt dabei erhalten.

Hilfe: im Spiel F1 drücken oder Data/Help/de/index.html im Browser öffnen, ohne Internet.
Datenbank-Editor: Datenbanken bearbeiten. Stil-Editor: Aussehen ändern.
"@
}
Set-Content (Join-Path $target 'LIESMICH.txt') $readme
if ($NoZip) { return }
if ($Linux) { New-TarGz $target "$target.tar.gz" } else { New-Zip $target "$target.zip" $true }
New-Viewer
