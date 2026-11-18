# SpriteForge installer: links this folder into ComfyUI custom_nodes as a directory junction.
# Usage: powershell -ExecutionPolicy Bypass -File Tools/SpriteForge/install.ps1 [-Force]
param(
    [string]$ComfyRoot = (Join-Path $env:LOCALAPPDATA 'Comfy-Desktop\ComfyUI-Installs\ComfyUI\ComfyUI'),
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

Install-Junction
