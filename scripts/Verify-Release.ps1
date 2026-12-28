#requires -Version 7.2
# Verify one 2.6 Beta 1 download without executing it or extracting its contents.
[CmdletBinding()]
param(
    [Parameter(Mandatory, Position=0)][string]$Path,
    [switch]$Online
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$release = '0bf37c154b9c6f899477c252aa3b9fa36eba1dd0'
$verifier = '6079cdb2c37b78943150a3bd8bb57b7a9a12741f'
$type = 'https://github.com/TogenTN/ARK-Lite/blob/main/SIGNING.md#release-match-v1'
$expected = [ordered]@{
    'ARK-Lite-2.6-Windows-x64.zip' = '5cda00ad46e02463a3024c8368fb9655cd923835b7a20b0af56448faf5efe533'
    'ArkLite.exe' = 'a685be566056500ac5184d4f1d0798fa136a652fa8846d87021a8b471a9205c7'
}
$file = Get-Item -LiteralPath $Path
if ($file -isnot [IO.FileInfo]) { throw 'Choose the release ZIP or ArkLite.exe.' }
$digest = (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
$name = @($expected.Keys | Where-Object { $expected[$_] -ceq $digest })
if ($name.Count -ne 1) { throw 'File differs from both published 2.6 Beta 1 files. Do not run it.' }

$gh = (Get-Command gh -CommandType Application -ErrorAction Stop | Select-Object -First 1).Source
$bundle = Join-Path $PSScriptRoot '../docs/verification/ark-lite-2.6.sigstore.json'
$temp = $null
try {
    if ($Online) {
        # Look up the public digest only. Filter the custom predicate locally.
        $uri = "https://api.github.com/repos/TogenTN/ARK-Lite/attestations/sha256:$digest"
        $response = Invoke-RestMethod -Uri $uri -Headers @{ Accept='application/vnd.github+json' } -TimeoutSec 45
        $matchesForRelease = @(
            foreach ($item in $response.attestations) {
                if ($item.repository_id -ne 1514361216) { continue }
                $envelope = $item.bundle.dsseEnvelope
                $claim = [Text.Encoding]::UTF8.GetString([Convert]::FromBase64String($envelope.payload)) | ConvertFrom-Json
                if ($claim.predicateType -ceq $type) { $item.bundle | ConvertTo-Json -Depth 64 -Compress }
            }
        )
        if (!$matchesForRelease.Count) { throw 'No release statement in the official repository.' }
        $pathForBundle = Join-Path ([IO.Path]::GetTempPath()) ([IO.Path]::GetRandomFileName() + '.jsonl')
        $stream = [IO.File]::Open($pathForBundle, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write)
        $temp = $pathForBundle
        try {
            $bytes = [Text.Encoding]::UTF8.GetBytes(($matchesForRelease -join [char]10) + [char]10)
            $stream.Write($bytes, 0, $bytes.Length)
        } finally { $stream.Dispose() }
        $bundle = $temp
    }
    $options = @(
        'attestation', 'verify', $file.FullName, '--bundle', $bundle, '--repo', 'TogenTN/ARK-Lite',
        '--predicate-type', $type, '--deny-self-hosted-runners', '--source-ref', 'refs/heads/main',
        '--source-digest', $verifier, '--signer-workflow', 'TogenTN/ARK-Lite/.github/workflows/build.yml',
        '--format', 'json'
    )
    $json = & $gh @options
    if ($LASTEXITCODE -ne 0) { throw 'GitHub CLI could not validate the signature.' }
    $verified = @($json | ConvertFrom-Json)
    if ($verified.Count -ne 1) { throw 'Expected exactly one verified signature.' }
    $result = $verified[0].verificationResult
    $statement = $result.statement
    $predicate = $statement.predicate
    $cert = $result.signature.certificate
    if ($cert.sourceRepositoryIdentifier -cne '1514361216' -or
        $cert.sourceRepositoryOwnerIdentifier -cne '259055915' -or
        $cert.runInvocationURI -cne 'https://github.com/TogenTN/ARK-Lite/actions/runs/52379769510/attempts/1' -or
        $statement.predicateType -cne $type -or $statement.subject.Count -ne 2 -or
        $predicate.source.repository -cne 'https://github.com/TogenTN/ARK-Lite' -or
        $predicate.source.commit -cne $release -or $predicate.build.runId -ne 52366868418 -or
        $predicate.build.runAttempt -ne 1 -or $predicate.build.artifactId -ne 18080231500 -or
        $predicate.build.workflow -cne '.github/workflows/build.yml' -or
        $predicate.release.tag -cne 'v2.6.0-beta.1' -or $predicate.release.releaseId -ne 501356229 -or
        $predicate.release.assetId -ne 960414741 -or $predicate.release.name -cne $expected.Keys[0] -or
        $predicate.release.sha256 -cne $expected[$expected.Keys[0]] -or
        $predicate.member.name -cne 'ArkLite.exe' -or $predicate.member.sha256 -cne $expected['ArkLite.exe']) {
        throw 'The proof refers to a different build or release.'
    }
    foreach ($key in $expected.Keys) {
        $subject = @($statement.subject | Where-Object { $_.name -ceq $key })
        if ($subject.Count -ne 1 -or $subject[0].digest.sha256 -cne $expected[$key]) {
            throw "Wrong signed subject for $key."
        }
    }
    Write-Host "Verified GitHub signature and original build for $($name[0]) ($digest)."
    Write-Host 'Windows publisher signature for this release: none.'
} finally {
    if ($temp) { [IO.File]::Delete($temp) }
}
