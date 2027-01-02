#requires -Version 7.0
[CmdletBinding(DefaultParameterSetName = 'Graph')]
param(
    [Parameter(Mandatory, ParameterSetName = 'Graph')]
    [string] $ProjectPath,
    [Parameter(ParameterSetName = 'Graph')]
    [switch] $WithAudio,
    [Parameter(Mandatory, ParameterSetName = 'Baseline')]
    [string] $TestResults,
    [Parameter(ParameterSetName = 'Baseline')]
    [ValidateNotNullOrEmpty()]
    [string] $ExpectedCases = (Join-Path $PSScriptRoot 'current-editmode.txt')
)

$ErrorActionPreference = 'Stop'
$coreName = 'com.ikargames.core'

if ($PSCmdlet.ParameterSetName -eq 'Baseline') {
    $expected = @(Get-Content -LiteralPath $ExpectedCases)
    if ($expected.Count -eq 0) {
        throw 'The expected Edit Mode case list is empty.'
    }
    $expectedNames = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    foreach ($name in $expected) {
        if ([string]::IsNullOrWhiteSpace($name) -or !$expectedNames.Add($name)) {
            throw "Expected cases contain a blank line or duplicate name: '$name'."
        }
    }

    [xml] $report = Get-Content -LiteralPath $TestResults -Raw
    $tests = @($report.SelectNodes('/test-run//test-case'))
    if ($tests.Count -eq 0) {
        throw 'The NUnit report does not contain Edit Mode cases.'
    }
    $actualNames = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    foreach ($test in $tests) {
        $name = $test.GetAttribute('fullname')
        if ([string]::IsNullOrWhiteSpace($name) -or !$actualNames.Add($name)) {
            throw "The NUnit report contains a blank or duplicate fullname: '$name'."
        }
    }

    if (!$expectedNames.SetEquals($actualNames)) {
        $expected | Where-Object { !$actualNames.Contains($_) } | ForEach-Object { Write-Host "Missing: $_" }
        $actualNames | Where-Object { !$expectedNames.Contains($_) } | ForEach-Object { Write-Host "Unexpected: $_" }
        throw 'The NUnit report does not match the expected Edit Mode cases.'
    }
    if ($report.DocumentElement.GetAttribute('result') -cne 'Passed' -or
        @($tests | Where-Object { $_.GetAttribute('result') -cne 'Passed' }).Count -ne 0) {
        throw 'The NUnit report contains cases that did not pass.'
    }

    "$($tests.Count)/$($expectedNames.Count) expected Edit Mode cases passed."
    return
}

function Read-ProjectJson([string] $RelativePath) {
    Get-Content -LiteralPath (Join-Path $ProjectPath $RelativePath) -Raw | ConvertFrom-Json -AsHashtable
}

$manifest = Read-ProjectJson 'Packages/manifest.json'
$locked = (Read-ProjectJson 'Packages/packages-lock.json').dependencies
$registered = @{}
Import-Csv -LiteralPath (Join-Path $ProjectPath 'Artifacts/registered-packages.tsv') -Delimiter ([char]9) |
    ForEach-Object { $registered.Add($_.name, $_) }

if (!$manifest.dependencies.Contains($coreName) -or !$locked.Contains($coreName) -or !$registered.ContainsKey($coreName)) {
    throw 'Core must be declared in the project manifest, resolved in the lock, and registered by Unity.'
}

$coreEntry = $locked[$coreName]
$corePackage = $registered[$coreName]
$packageManifest = Get-Content -LiteralPath (Join-Path $corePackage.resolvedPath 'package.json') -Raw | ConvertFrom-Json -AsHashtable
if ($packageManifest.name -cne $coreName -or $packageManifest.version -cne $corePackage.version) {
    throw "The registered Core package does not match its package.json: $($corePackage.resolvedPath)"
}
if ($manifest.dependencies[$coreName] -match '#([0-9a-f]{40})$' -and $coreEntry.hash -ne $Matches[1]) {
    throw "The resolved Core git SHA does not match the project manifest: $($coreEntry.hash)"
}

foreach ($direct in $manifest.dependencies.GetEnumerator()) {
    if (!$locked.Contains($direct.Key) -or $locked[$direct.Key].depth -ne 0 -or
        $locked[$direct.Key].version -cne $direct.Value) {
        throw "The lock does not match the manifest root dependency: $($direct.Key)"
    }
}

if ($coreEntry.dependencies.Count -ne $packageManifest.dependencies.Count) {
    throw "The count of Core's declared dependencies differs between its manifest and the lock."
}
foreach ($dependency in $packageManifest.dependencies.GetEnumerator()) {
    if ($coreEntry.dependencies[$dependency.Key] -cne $dependency.Value) {
        throw "The lock does not record Core's declared dependency $($dependency.Key) at $($dependency.Value)."
    }
}

foreach ($package in $locked.GetEnumerator()) {
    $resolved = $registered[$package.Key]
    if (!$resolved -or $resolved.source -ne $package.Value.source) {
        throw "Unity did not register $($package.Key) from its locked source $($package.Value.source)."
    }
    if ($resolved.source -in 'BuiltIn', 'Registry' -and $resolved.version -cne $package.Value.version) {
        throw "The registered $($package.Key) version $($resolved.version) differs from lock $($package.Value.version)."
    }
    foreach ($dependency in $package.Value.dependencies.Keys) {
        if (!$locked.Contains($dependency)) {
            throw "The dependency $dependency of $($package.Key) is missing from the lock."
        }
    }
}

$v2AssemblyPaths = @(
    'Core.asmdef',
    'Domain/Core.Domain.asmdef',
    'FolderStructureGenerator/FolderStructureGenerator.asmdef',
    'FolderStructureGenerator/Editor/FolderStructureGenerator.Editor.asmdef',
    'Tests/EditMode/Core.Tests.EditMode.asmdef'
)
$modularAssemblyPaths = @(
    'Audio/Core.Audio.asmdef',
    'Tests/Audio/Core.Audio.Tests.asmdef',
    'Currencies/Core.Currencies.Unity.asmdef',
    'Domain/Currencies/Core.Currencies.asmdef',
    'Domain/EffectSystem/Core.EffectSystem.asmdef',
    'Domain/Inventory/Core.Inventory.asmdef',
    'Domain/ModifierSystem/Core.ModifierSystem.asmdef',
    'Domain/Purchase/Core.Purchase.asmdef',
    'Domain/Resources/Core.Resources.asmdef',
    'Domain/Rewards/Core.Rewards.asmdef',
    'Domain/Saves/Core.Saves.Json.asmdef',
    'Domain/Saves/Interfaces/Core.Saves.Api.asmdef',
    'Events/Core.Events.asmdef',
    'Initialization/Core.Initialization.asmdef',
    'Pools/Core.Pools.asmdef',
    'ResourceLoader/Core.ResourceLoader.asmdef',
    'Saves/Core.Saves.Unity.asmdef',
    'ScreenManager/Core.ScreenManager.asmdef',
    'Utilities/Core.Utilities.asmdef'
)
$testAssemblyPaths = @('Tests/EditMode/Core.Tests.EditMode.asmdef', 'Tests/Audio/Core.Audio.Tests.asmdef')
$editorAssemblyPath = 'FolderStructureGenerator/Editor/FolderStructureGenerator.Editor.asmdef'
$withTestables = $manifest.testables -ccontains $coreName
$actualPaths = @(Get-ChildItem -LiteralPath $corePackage.resolvedPath -Filter '*.asmdef' -File -Recurse |
    ForEach-Object { [IO.Path]::GetRelativePath($corePackage.resolvedPath, $_.FullName).Replace('\', '/') } |
    Where-Object { $_ -cnotmatch '(^|/)[^/]+~/' })
$assemblyPaths = $v2AssemblyPaths
if (@($actualPaths | Where-Object { $_ -cnotin $v2AssemblyPaths }).Count -gt 0) {
    $assemblyPaths += $modularAssemblyPaths
}
$missingPaths = @($assemblyPaths | Where-Object { $_ -cnotin $actualPaths })
$unexpectedPaths = @($actualPaths | Where-Object { $_ -cnotin $assemblyPaths })
if ($missingPaths.Count -gt 0 -or $unexpectedPaths.Count -gt 0) {
    throw "Core package assembly definitions: missing [$($missingPaths -join ', ')]; unexpected [$($unexpectedPaths -join ', ')]."
}

$currentProfile = $assemblyPaths -ccontains 'Utilities/Core.Utilities.asmdef'
if ($currentProfile) {
    if ($WithAudio -and ($manifest.dependencies['com.unity.modules.audio'] -cne '1.0.0' -or
        $packageManifest.dependencies.Contains('com.unity.modules.audio'))) {
        throw 'Only the consumer should declare com.unity.modules.audio 1.0.0 for the optional audio profile.'
    }
    foreach ($required in 'com.cysharp.unitask', 'com.unity.addressables',
        'com.unity.modules.uielements', 'com.unity.nuget.newtonsoft-json') {
        if (!$packageManifest.dependencies.Contains($required)) {
            throw "Core must keep its direct dependency on $required."
        }
    }

    foreach ($removed in 'com.neuecc.unirx', 'com.unity.ugui', 'com.unity.textmeshpro',
        'com.demigiant.dotween', 'com.unity.modules.audio', 'com.unity.modules.physics2d',
        'com.unity.modules.unitywebrequestwww') {
        if ($WithAudio -and $removed -ceq 'com.unity.modules.audio') { continue }
        if ($manifest.dependencies.Contains($removed) -or $packageManifest.dependencies.Contains($removed) -or
            $locked.Contains($removed) -or $registered.ContainsKey($removed)) {
            throw "The clean project includes removed dependency $removed."
        }
    }

    if ($manifest.scopedRegistries.scopes -ccontains 'com.neuecc.unirx') {
        throw 'The clean project must omit the archived UniRx registry scope.'
    }

    $dotweenDll = Get-ChildItem -LiteralPath (Join-Path $ProjectPath 'Assets') -Filter 'DOTween.dll' -File -Recurse -Force |
        Select-Object -First 1
    if ($dotweenDll) {
        throw "The clean project includes the removed DOTween plug-in at $($dotweenDll.FullName)."
    }
}

foreach ($target in 'editor', 'player') {
    $assemblyGraph = Import-Csv -LiteralPath (Join-Path $ProjectPath "Artifacts/$target-assemblies.tsv") -Delimiter ([char]9)
    if ($currentProfile) {
        $removedAssemblies = '^(UniRx|UnityEngine\.UI|Unity\.TextMeshPro|DOTween)(\.|$)'
        foreach ($assembly in $assemblyGraph) {
            $references = @($assembly.name) + ($assembly.assemblyReferences -split ',') + ($assembly.compiledReferences -split ',')
            $unexpected = @($references | Where-Object { $_ -cmatch $removedAssemblies } | Select-Object -Unique)
            if ($unexpected.Count -ne 0) {
                throw "The clean $target graph includes removed dependencies in $($assembly.name): $($unexpected -join ', ')."
            }
        }
    }
    $expectedPaths = @($assemblyPaths | Where-Object {
        ($WithAudio -or $_ -cnotlike '*/Core.Audio.*') -and
        ($_ -cnotin $testAssemblyPaths -or ($target -eq 'editor' -and $withTestables)) -and
        ($_ -cne $editorAssemblyPath -or $target -eq 'editor')
    })
    $expectedNames = @($expectedPaths | ForEach-Object { [IO.Path]::GetFileNameWithoutExtension($_) })
    $expectedAssetPaths = @($expectedPaths | ForEach-Object { "Packages/$coreName/$_" })
    foreach ($assembly in $assemblyGraph) {
        if ($assembly.name -cmatch '^Core(\.|$)' -or $assembly.asmdef -clike "Packages/$coreName/*") {
            if ($assembly.name -cnotin $expectedNames -or $assembly.asmdef -cnotin $expectedAssetPaths) {
                throw "$target unexpectedly includes $($assembly.name) at $($assembly.asmdef)."
            }
        }
    }

    foreach ($relativePath in $expectedPaths) {
        $assemblyDefinition = Get-Content -LiteralPath (Join-Path $corePackage.resolvedPath $relativePath) -Raw | ConvertFrom-Json
        $expectedName = [IO.Path]::GetFileNameWithoutExtension($relativePath)
        if ($assemblyDefinition.name -cne $expectedName) {
            throw "$relativePath must declare the $expectedName assembly."
        }
        $matchesForAssembly = @($assemblyGraph | Where-Object name -CEQ $expectedName)
        if ($matchesForAssembly.Count -ne 1 -or $matchesForAssembly[0].asmdef -cne "Packages/$coreName/$relativePath") {
            throw "Unity did not compile $relativePath from the registered Core package for $target."
        }

        $assembly = $matchesForAssembly[0]
        $actualReferences = $assembly.assemblyReferences -split ','
        $actualBinaries = $assembly.compiledReferences -split ','
        foreach ($reference in $assemblyDefinition.references) {
            if ($reference -cnotin $actualReferences) {
                throw "The $target $($assembly.name) graph is missing assembly $reference."
            }
        }
        foreach ($reference in $assemblyDefinition.precompiledReferences) {
            if ($reference -cnotin $actualBinaries) {
                throw "The $target $($assembly.name) graph is missing plug-in $reference."
            }
        }
        foreach ($reference in $actualReferences) {
            if ($reference -cmatch '^Core(\.|$)' -and $reference -cnotin $assemblyDefinition.references) {
                throw "The $target $($assembly.name) graph has an undeclared Core dependency: $reference."
            }
        }

        if ($relativePath.StartsWith('Domain/', [StringComparison]::Ordinal)) {
            if (!$assemblyDefinition.noEngineReferences -or !$assemblyDefinition.overrideReferences) {
                throw "$relativePath must disable Unity engine references and opt in to precompiled references."
            }
            $engineReferences = @($actualBinaries | Where-Object { $_ -cmatch '^UnityEngine\.|^UnityEditor(?:\.dll$|\..+Module\.dll$)' })
            if ($engineReferences.Count -ne 0) {
                throw "The $target $($assembly.name) graph references Unity: $($engineReferences -join ', ')."
            }
        }
    }
}

"Verified $($manifest.dependencies.Count) project roots, $($packageManifest.dependencies.Count) direct Core dependencies, $($locked.Count) locked packages and $($assemblyPaths.Count) Core assembly definitions against the Editor and Player graphs."
