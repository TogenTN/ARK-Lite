#requires -Version 7.2
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Directory,
    [Parameter(Mandatory)][string]$Revision,
    [switch]$SigningRequested
)
. (Join-Path $PSScriptRoot 'Signing.ps1')
$package = Get-ArkPackage $Directory $Revision
$xml = [xml](Get-Content -LiteralPath (Join-Path $PSScriptRoot '../signing/ArkLite.xml') -Raw)
$root = $xml.DocumentElement
$pe = $root.'zip-file'.'pe-file'
if ($root.NamespaceURI -cne 'http://signpath.io/artifact-configuration/v1' -or
    $root.'zip-file'.ChildNodes.Count -ne 1 -or $pe.path -cne 'ArkLite.exe' -or
    $pe.'product-name' -cne 'ARK Lite' -or $pe.'original-filename' -cne 'ArkLite.dll' -or
    $pe.'company-name' -cne 'ArkLite' -or $pe.'product-version' -cne '${productVersion}' -or
    $pe.'file-version' -cne '${fileVersion}' -or $pe.ChildNodes.Count -ne 1 -or
    $pe.FirstChild.LocalName -cne 'authenticode-sign') {
    throw 'Expected an artifact configuration for ArkLite.exe only.'
}
if ((Get-AuthenticodeSignature -LiteralPath $package.File).Status -ne 'NotSigned') {
    throw 'Expected a freshly built unsigned executable.'
}
try {
    Assert-ArkPublisher $package.File ('0' * 64)
    throw 'Unexpected success for an unsigned executable.'
} catch {
    if ($_.Exception.Message -notlike 'No trusted embedded*') { throw }
    Write-Host 'The Windows signature check correctly rejects the unsigned build.'
}
if ($SigningRequested) {
    $license = Join-Path $PSScriptRoot '../LICENSE'
    if (!(Test-Path -LiteralPath $license -PathType Leaf) -or !(Get-Content -LiteralPath $license -Raw).Trim()) {
        throw 'A reviewed project LICENSE is required before a signing request.'
    }
    if ($env:SIGNPATH_ENABLED -cne 'true') { throw 'SignPath requests are disabled.' }
}
if ($env:GITHUB_OUTPUT) {
    @("product_version=$($package.ProductVersion)", "file_version=$($package.FileVersion)",
      "image_hash=$($package.ImageHash)") | Add-Content -LiteralPath $env:GITHUB_OUTPUT -Encoding utf8
}
Write-Host "Verified ARK Lite $($package.ProductVersion) and all six package checksums."
