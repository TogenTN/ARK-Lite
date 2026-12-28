#requires -Version 7.2
# Produces a new candidate directory only. Never updates an existing GitHub release.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$TestedDirectory,
    [Parameter(Mandatory)][string]$ReturnedDirectory,
    [Parameter(Mandatory)][string]$Destination,
    [Parameter(Mandatory)][string]$Revision,
    [Parameter(Mandatory)][string]$ExpectedImageHash,
    [Parameter(Mandatory)][string]$ExpectedSignerSha256
)
. (Join-Path $PSScriptRoot 'Signing.ps1')
$TestedDirectory = (Get-Item -LiteralPath $TestedDirectory).FullName
$original = Get-ArkPackage $TestedDirectory $Revision
if ($original.ImageHash -ne $ExpectedImageHash) { throw 'Original build identity mismatch.' }
$items = @(Get-ChildItem -LiteralPath $ReturnedDirectory -Force)
if ($items.Count -ne 1 -or $items[0].PSIsContainer -or $items[0].LinkType -or $items[0].Name -cne 'ArkLite.exe') {
    throw 'The signing service must return exactly one ArkLite.exe.'
}
$exe = $items[0].FullName
Assert-ArkPublisher $exe $ExpectedSignerSha256
if ((Get-ArkImageHash $exe) -ne $original.ImageHash) { throw 'Signed image differs from the tested build.' }
if (Test-Path -LiteralPath $Destination) { throw 'Select an unused destination.' }
$out = (New-Item -ItemType Directory -Path $Destination -ErrorAction Stop).FullName
foreach ($name in @('ArkLite-Source.zip','THIRD-PARTY-NOTICES.txt','BUILD.txt')) {
    [IO.File]::Copy((Join-Path $TestedDirectory $name), (Join-Path $out $name))
}
[IO.File]::Copy($exe, (Join-Path $out 'ArkLite.exe'))
$guides = @{
    'START HERE - English.txt' = @('This is an unsigned beta.', 'Windows publisher signature verified during packaging.')
    'Как установить.txt' = @('Это бета без цифровой подписи.', 'Подпись издателя Windows проверена при сборке.')
}
foreach ($name in $guides.Keys) {
    $text = [IO.File]::ReadAllText((Join-Path $TestedDirectory $name))
    $before, $after = $guides[$name]
    if (!$text.Contains($before)) { throw "Review the signing notice in $name." }
    [IO.File]::WriteAllText((Join-Path $out $name), $text.Replace($before, $after))
}
$lines = Get-ChildItem -LiteralPath $out -File | Sort-Object Name | ForEach-Object {
    "$((Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash)  $($_.Name)"
}
$lines | Set-Content -LiteralPath (Join-Path $out 'SHA256SUMS.txt') -Encoding utf8
$candidate = Get-ArkPackage $out $Revision
Assert-ArkPublisher $candidate.File $ExpectedSignerSha256
if ($candidate.ImageHash -ne $original.ImageHash) { throw 'Final image identity mismatch.' }
Write-Host "Verified candidate $($candidate.ProductVersion), timestamp, certificate and package checksums."
