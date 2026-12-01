# SpriteForge installer.
#   (no switch)  link this folder into ComfyUI custom_nodes as a junction, then list model files
#   -Check       only list model files (present / missing, size)
#   -Download    download missing model files (ask the user first: about 29 GB)
#   -Force       re-point an existing junction at this folder
# Usage: powershell -ExecutionPolicy Bypass -File Tools/SpriteForge/install.ps1 [-Check] [-Download] [-Force]
param(
    [string]$ComfyRoot = (Join-Path $env:LOCALAPPDATA 'Comfy-Desktop\ComfyUI-Installs\ComfyUI\ComfyUI'),
    [string]$ModelsRoot = (Join-Path $env:LOCALAPPDATA 'Comfy-Desktop\ComfyUI-Shared\models'),
    [switch]$Check,
    [switch]$Download,
    [switch]$Force
)
$ErrorActionPreference = 'Stop'

function Install-Junction {
    $customNodes = Join-Path $ComfyRoot 'custom_nodes'
    if (-not (Test-Path $customNodes)) { throw "custom_nodes not found: $customNodes" }
    $link = Join-Path $customNodes 'ComfyUI-SpriteForge'
    $target = $PSScriptRoot
    if (Test-Path $link) {
        $item = Get-Item $link -Force
        if ($item.LinkType -ne 'Junction' -and $item.LinkType -ne 'SymbolicLink') {
            throw "$link exists and is not a junction; leaving it untouched"
        }
        $current = [string]$item.Target
        if ($current -ne $target) {
            if (-not $Force) {
                Write-Host "Existing junction: $link -> $current"
                Write-Host "Run with -Force to point it at $target"
                return
            }
            cmd /c rmdir "$link" | Out-Null
            New-Item -ItemType Junction -Path $link -Target $target | Out-Null
        }
    } else {
        New-Item -ItemType Junction -Path $link -Target $target | Out-Null
    }
    Write-Host ("ComfyUI-SpriteForge -> " + [string](Get-Item $link -Force).Target)
}

function Get-Models {
    $models = Get-Content (Join-Path $PSScriptRoot 'models.json') -Raw | ConvertFrom-Json
    foreach ($m in $models) {
        $path = Join-Path (Join-Path $ModelsRoot $m.folder) $m.name
        $m | Add-Member -NotePropertyName path -NotePropertyValue $path
        $m | Add-Member -NotePropertyName present -NotePropertyValue (Test-Path $path)
    }
    return $models
}

function Show-Models($models) {
    $models | Format-Table -AutoSize @{L='file'; E={$_.name}}, @{L='folder'; E={$_.folder}},
        @{L='GB'; E={[math]::Round($_.bytes / 1GB, 2)}}, @{L='status'; E={if ($_.present) {'present'} else {'missing'}}} | Out-String | Write-Host
    $missing = @($models | Where-Object { -not $_.present })
    $gb = [math]::Round((($missing | Measure-Object -Property bytes -Sum).Sum) / 1GB, 2)
    Write-Host "Missing: $($missing.Count) file(s), $gb GB"
}

function Get-MissingModels($models) {
    # All missing files download at once (hidden windows, below-normal priority, resumable .part files).
    $jobs = @()
    foreach ($m in ($models | Where-Object { -not $_.present })) {
        New-Item -ItemType Directory -Force -Path (Split-Path $m.path) | Out-Null
        $part = "$($m.path).part"
        Write-Host "Downloading $($m.name) ..."
        $curlArgs = @('-sS', '-L', '--fail', '--retry', '5', '-C', '-', '-o', "`"$part`"", $m.url)
        $p = Start-Process -FilePath 'curl.exe' -ArgumentList $curlArgs -WindowStyle Hidden -PassThru
        $null = $p.Handle  # keep the handle so ExitCode is available after exit
        try { $p.PriorityClass = 'BelowNormal' } catch {}
        $jobs += [pscustomobject]@{ model = $m; part = $part; process = $p }
    }
    $failed = @()
    foreach ($j in $jobs) {
        $j.process.WaitForExit()
        $size = if (Test-Path $j.part) { (Get-Item $j.part).Length } else { 0 }
        if ($j.process.ExitCode -ne 0 -or $size -ne [int64]$j.model.bytes) {
            $failed += "$($j.model.name) (exit $($j.process.ExitCode), $size / $($j.model.bytes) bytes)"
            continue
        }
        Move-Item -Force $j.part $j.model.path
        Write-Host "Done $($j.model.name)"
    }
    if ($failed.Count) { throw ("Download failed; rerun -Download to resume: " + ($failed -join '; ')) }
}

if (-not $Check -and -not $Download) { Install-Junction }
$models = Get-Models
if ($Download) {
    Get-MissingModels $models
    $models = Get-Models
}
Show-Models $models
