#requires -Version 7.0
[CmdletBinding(DefaultParameterSetName = 'Local')]
param(
    [Parameter(Mandatory)]
    [string] $ProjectPath,
    [Parameter(Mandatory)]
    [string] $ZenjectPath,
    [string] $DOTweenPath,
    [switch] $WithTestables,
    [switch] $WithAudio,
    [switch] $WithHapticsProbe,
    [Parameter(ParameterSetName = 'Local')]
    [string] $CorePath = (Join-Path $PSScriptRoot '../..'),
    [Parameter(Mandatory, ParameterSetName = 'Git')]
    [ValidatePattern('^[A-Za-z0-9][A-Za-z0-9._/-]*$')]
    [string] $CoreGitRevision
)

$ErrorActionPreference = 'Stop'

function Get-AbsolutePath([string] $Path) {
    $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Path)
}

function Assert-Outside([string] $Path, [string] $Directory) {
    $relativePath = [IO.Path]::GetRelativePath($Directory, $Path)
    if ($relativePath -ne '..' -and
        !$relativePath.StartsWith('..' + [IO.Path]::DirectorySeparatorChar) -and
        ![IO.Path]::IsPathRooted($relativePath)) {
        throw "ProjectPath must be outside $Directory"
    }
}

function Copy-Plugin([string] $Source, [string] $Name) {
    $pluginDestination = Join-Path $project "Assets/Plugins/$Name"
    Copy-Item -LiteralPath $Source -Destination $pluginDestination -Recurse
    if (Test-Path -LiteralPath "$Source.meta" -PathType Leaf) {
        Copy-Item -LiteralPath "$Source.meta" -Destination "$pluginDestination.meta"
    }
}

$project = Get-AbsolutePath $ProjectPath
$repository = Get-AbsolutePath (Join-Path $PSScriptRoot '../..')
Assert-Outside $project $repository
if (Test-Path -LiteralPath $project) {
    throw "ProjectPath must be a new directory: $project"
}

$zenject = Get-AbsolutePath $ZenjectPath
Assert-Outside $project $zenject
if (!(Get-ChildItem -LiteralPath $zenject -Filter 'Zenject.asmdef' -File -Recurse)) {
    throw "ZenjectPath must contain the configured Zenject distribution: $zenject"
}

if ($DOTweenPath) {
    $dotween = Get-AbsolutePath $DOTweenPath
    Assert-Outside $project $dotween
    if (!(Test-Path -LiteralPath (Join-Path $dotween 'DOTween.dll') -PathType Leaf) -or
        !(Get-ChildItem -LiteralPath $dotween -Filter 'DOTween.Modules.asmdef' -File -Recurse)) {
        throw "DOTweenPath must contain DOTween.dll and DOTween.Modules.asmdef: $dotween"
    }
}

if ($PSCmdlet.ParameterSetName -eq 'Git') {
    $packageReference = "https://github.com/IKaRus8/IkarGamesCore.git#$CoreGitRevision"
} else {
    $core = Get-AbsolutePath $CorePath
    Assert-Outside $project $core
    $package = Get-Content -LiteralPath (Join-Path $core 'package.json') -Raw | ConvertFrom-Json
    if ($package.name -cne 'com.ikargames.core') {
        throw "CorePath must point to the com.ikargames.core package: $core"
    }
    $packageReference = 'file:' + $core.Replace('\', '/')
}

$manifest = [ordered]@{
    dependencies = [ordered]@{ 'com.ikargames.core' = $packageReference }
    scopedRegistries = @([ordered]@{
        name = 'OpenUPM'
        url = 'https://package.openupm.com'
        scopes = @('com.cysharp.unitask')
    })
}
if ($DOTweenPath) {
    $manifest.scopedRegistries[0].scopes += 'com.neuecc.unirx'
}
if ($DOTweenPath -or $WithAudio) {
    $manifest.dependencies['com.unity.modules.audio'] = '1.0.0'
}
if ($WithHapticsProbe) {
    $manifest.dependencies['com.unity.modules.androidjni'] = '1.0.0'
    $manifest.dependencies['com.unity.modules.imgui'] = '1.0.0'
}
if ($WithTestables) {
    $manifest.dependencies['com.unity.test-framework'] = '1.9.0'
    $manifest['testables'] = @('com.ikargames.core')
}

foreach ($directory in 'Assets/Editor', 'Assets/Plugins', 'Packages', 'ProjectSettings', 'Artifacts') {
    [void][IO.Directory]::CreateDirectory((Join-Path $project $directory))
}

$manifest | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $project 'Packages/manifest.json') -Encoding utf8NoBOM
@(
    'm_EditorVersion: 6000.7.1f1'
    'm_EditorVersionWithRevision: 6000.7.1f1 (d6f3d73be958)'
) | Set-Content -LiteralPath (Join-Path $project 'ProjectSettings/ProjectVersion.txt') -Encoding utf8NoBOM
$editorTemplate = Join-Path $PSScriptRoot 'CoreIntegrationChecks.cs.txt'
Copy-Item -LiteralPath $editorTemplate -Destination (Join-Path $project 'Assets/Editor/CoreIntegrationChecks.cs')
if ($WithHapticsProbe) {
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'HapticsProbe.cs.txt') -Destination (Join-Path $project 'Assets/HapticsProbe.cs')
}
Copy-Plugin $zenject 'Zenject'
if ($DOTweenPath) {
    Copy-Plugin $dotween 'DOTween'
}

Write-Output $project
