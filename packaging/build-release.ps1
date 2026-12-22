param([string]$Version = '0.2.0')
$ErrorActionPreference = 'Stop'
$projectRoot = Split-Path -Parent $PSScriptRoot
$project = Join-Path $projectRoot 'APODWallpaper\APODWallpaper.csproj'
if ($Version -ne ([xml](Get-Content -Raw -LiteralPath $project)).Project.PropertyGroup.Version) {
    throw 'Build version must match APODWallpaper.csproj.'
}
$publish = Join-Path $projectRoot "publish/$([guid]::NewGuid())"
$compiler = @(
    (Join-Path $env:LOCALAPPDATA 'Programs\Inno Setup 6\ISCC.exe'),
    (Join-Path $env:USERPROFILE 'AppData\Local\Programs\Inno Setup 6\ISCC.exe'),
    'C:\Program Files (x86)\Inno Setup 6\ISCC.exe',
    'C:\Program Files\Inno Setup 6\ISCC.exe'
) | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
if (-not $compiler) { throw 'Inno Setup 6 is required to build the installer.' }
dotnet publish $project -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true -p:Version=$Version -o $publish
if ($LASTEXITCODE -ne 0) { throw 'dotnet publish failed.' }
& $compiler "/DAppVersion=$Version" "/DPublishDir=$publish" (Join-Path $PSScriptRoot 'APODWallpaper.iss')
if ($LASTEXITCODE -ne 0) { throw 'Inno Setup compilation failed.' }
