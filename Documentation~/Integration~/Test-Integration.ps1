#requires -Version 7.0
[CmdletBinding(DefaultParameterSetName = 'Graph')]
param(
    [Parameter(Mandatory, ParameterSetName = 'Graph')]
    [string] $ProjectPath,
    [Parameter(Mandatory, ParameterSetName = 'Baseline')]
    [string] $TestResults,
    [Parameter(ParameterSetName = 'Baseline')]
    [string] $ExpectedCases
)

$ErrorActionPreference = 'Stop'
$coreName = 'com.ikargames.core'

if ($PSCmdlet.ParameterSetName -eq 'Baseline') {
    $expected = @(Get-Content -LiteralPath (Join-Path $PSScriptRoot 'v2-expected-editmode.txt'))
    if ($expected.Count -ne 85) {
        throw 'The v2 baseline must list 85 cases.'
    }
    # The optional file lists additional NUnit fullnames, one per line.
    if ($ExpectedCases) {
        $expected += Get-Content -LiteralPath $ExpectedCases
    }
    $expectedNames = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    foreach ($name in $expected) {
        if ([string]::IsNullOrWhiteSpace($name) -or !$expectedNames.Add($name)) {
            throw "Expected cases contain a blank line or duplicate name: '$name'."
        }
    }

    [xml] $report = Get-Content -LiteralPath $TestResults -Raw
    $tests = @($report.SelectNodes('/test-run//test-case'))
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
    if ($report.'test-run'.result -cne 'Passed' -or @($tests | Where-Object result -CNE 'Passed').Count -ne 0) {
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

$assemblyPaths = @('Core.asmdef', 'Domain/Core.Domain.asmdef')
if ($manifest.testables -ccontains $coreName) {
    $assemblyPaths += 'Tests/EditMode/Core.Tests.EditMode.asmdef'
}
$assemblyGraph = Import-Csv -LiteralPath (Join-Path $ProjectPath 'Artifacts/editor-assemblies.tsv') -Delimiter ([char]9)
foreach ($relativePath in $assemblyPaths) {
    $assemblyDefinition = Get-Content -LiteralPath (Join-Path $corePackage.resolvedPath $relativePath) -Raw | ConvertFrom-Json
    $assembly = $assemblyGraph | Where-Object name -CEQ $assemblyDefinition.name
    if (!$assembly -or $assembly.asmdef -cne "Packages/$coreName/$relativePath") {
        throw "Unity did not compile $relativePath from the registered Core package."
    }
    foreach ($reference in $assemblyDefinition.references) {
        if ($reference -cnotin ($assembly.assemblyReferences -split ',')) {
            throw "The compiled $($assembly.name) graph is missing assembly $reference."
        }
    }
    foreach ($reference in $assemblyDefinition.precompiledReferences) {
        if ($reference -cnotin ($assembly.compiledReferences -split ',')) {
            throw "The compiled $($assembly.name) graph is missing plug-in $reference."
        }
    }
}

"Verified $($manifest.dependencies.Count) project roots, $($packageManifest.dependencies.Count) direct Core dependencies, $($locked.Count) locked packages and $($assemblyPaths.Count) compiled Core assembly definitions."
