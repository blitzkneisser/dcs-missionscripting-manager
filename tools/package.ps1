# Packages a release into dist\ (run after build.cmd; used by "build.cmd setup" and by the GitHub Actions workflow):
#   MissionScriptingManager.exe                   standalone exe
#   MissionScriptingManager-<ver>-portable.zip    exe + blocks + README in one folder
#   MissionScriptingManager-Setup-<ver>.exe       Inno Setup installer (skipped with -NoSetup)
#   manifest.json                                 version, SHA256 of the downloads, block list (read by the app's update check)
# -UpdateHashes only rewrites the SHA256 values in an existing dist\manifest.json (after files in dist\ were replaced
# by signed copies, see .github\workflows\release.yml).
param([switch]$NoSetup, [switch]$UpdateHashes, [string]$Iscc = "")
$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
Set-Location $root
$repo = "blitzkneisser/dcs-missionscripting-manager"

$m = Select-String -Path "src\Version.cs" -Pattern 'const string Version = "([^"]+)"'
if (-not $m) { throw "Version not found in src\Version.cs" }
$ver = $m.Matches[0].Groups[1].Value
$tag = "v$ver"
if (-not (Test-Path "MissionScriptingManager.exe")) { throw "MissionScriptingManager.exe missing, run build.cmd first" }

if ($UpdateHashes) {
    $mf = Join-Path $root "dist\manifest.json"
    $j = Get-Content $mf -Raw | ConvertFrom-Json
    foreach ($k in "exe", "zip", "setup") {
        if ($j.$k) { $j.$k.sha256 = (Get-FileHash -Algorithm SHA256 -LiteralPath (Join-Path $root ("dist\" + ($j.$k.url -split "/")[-1]))).Hash.ToLowerInvariant() }
    }
    [IO.File]::WriteAllText($mf, ($j | ConvertTo-Json -Depth 5), (New-Object Text.UTF8Encoding $false))
    "manifest.json hashes updated"; return
}

function Get-Sha256([string]$path) { (Get-FileHash -Algorithm SHA256 -LiteralPath $path).Hash.ToLowerInvariant() }
function Get-GitBlobSha([byte[]]$data) {
    $head = [Text.Encoding]::ASCII.GetBytes("blob $($data.Length)`0")
    $sha1 = [Security.Cryptography.SHA1]::Create()
    $all = New-Object byte[] ($head.Length + $data.Length)
    [Array]::Copy($head, $all, $head.Length); [Array]::Copy($data, 0, $all, $head.Length, $data.Length)
    (($sha1.ComputeHash($all) | ForEach-Object { $_.ToString("x2") }) -join "")
}

$dist = Join-Path $root "dist"
if (Test-Path $dist) { Remove-Item -Recurse -Force $dist }
$stage = Join-Path $dist "stage\MissionScriptingManager"
New-Item -ItemType Directory -Force (Join-Path $stage "blocks") | Out-Null

# shipped.state: every version each block ever had in the repo, so the app can tell an untouched shipped
# block (may be updated) from one the user edited (left alone). Falls back to the current files without git.
$git = Get-Command git -ErrorAction SilentlyContinue
$lines = @("# blocks shipped with this release: file=git blob sha of every version in the repo")
$blocks = @()
foreach ($f in Get-ChildItem "blocks\*.lua" | Sort-Object Name) {
    $cur = Get-GitBlobSha ([IO.File]::ReadAllBytes($f.FullName))
    $shas = @($cur)
    if ($git) {
        foreach ($c in (& git log --format=%H -- "blocks/$($f.Name)")) {
            $s = (& git rev-parse "${c}:blocks/$($f.Name)" 2>$null)
            if ($LASTEXITCODE -eq 0 -and $s -and ($shas -notcontains $s)) { $shas += $s }
        }
    }
    $lines += "$($f.Name)=$($shas -join ',')"
    $blocks += [ordered]@{ file = $f.Name; sha = $cur; url = "https://raw.githubusercontent.com/$repo/main/blocks/$($f.Name)" }
    Copy-Item $f.FullName (Join-Path $stage "blocks")
}
[IO.File]::WriteAllLines((Join-Path $stage "shipped.state"), [string[]]$lines)
Copy-Item "MissionScriptingManager.exe", "README.md", "LICENSE" $stage

# standalone exe and portable zip
Copy-Item "MissionScriptingManager.exe" $dist
$zip = Join-Path $dist "MissionScriptingManager-$ver-portable.zip"
Compress-Archive -Path (Join-Path $dist "stage\MissionScriptingManager") -DestinationPath $zip

$base = "https://github.com/$repo/releases/download/$tag"
$manifest = [ordered]@{
    version = $ver
    tag     = $tag
    exe     = [ordered]@{ url = "$base/MissionScriptingManager.exe"; sha256 = (Get-Sha256 "$dist\MissionScriptingManager.exe") }
    zip     = [ordered]@{ url = "$base/MissionScriptingManager-$ver-portable.zip"; sha256 = (Get-Sha256 $zip) }
}

if (-not $NoSetup) {
    if (-not $Iscc) {
        foreach ($p in @("$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe", "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe", "$env:ProgramFiles\Inno Setup 6\ISCC.exe")) {
            if (Test-Path $p) { $Iscc = $p; break }
        }
    }
    if (-not $Iscc) { throw "Inno Setup 6 not found (winget install JRSoftware.InnoSetup), or use -NoSetup" }
    & $Iscc /Q "/DMyAppVersion=$ver" "/DStageDir=$stage" "installer\MissionScriptingManager.iss"
    if ($LASTEXITCODE -ne 0) { throw "ISCC failed" }
    $setup = "$dist\MissionScriptingManager-Setup-$ver.exe"
    $manifest.setup = [ordered]@{ url = "$base/MissionScriptingManager-Setup-$ver.exe"; sha256 = (Get-Sha256 $setup) }
}
$manifest.blocks = $blocks
[IO.File]::WriteAllText("$dist\manifest.json", ($manifest | ConvertTo-Json -Depth 5), (New-Object Text.UTF8Encoding $false))
Remove-Item -Recurse -Force (Join-Path $dist "stage")
Get-ChildItem $dist | ForEach-Object { "{0,-48} {1,10:N0} bytes" -f $_.Name, $_.Length }
