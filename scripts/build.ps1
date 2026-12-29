#requires -Version 7.2
# Build from this checkout only. No ARK installation, Steam sign-in or GitHub token required.
[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
if (-not $IsWindows -or -not [Environment]::Is64BitProcess) {
    throw 'Run in 64-bit PowerShell 7 on Windows x64 with a local NTFS working tree.'
}

function Invoke-Checked([string]$File, [string[]]$Arguments) {
    & $File @Arguments
    if ($LASTEXITCODE -ne 0) { throw "$File $Arguments failed with exit code $LASTEXITCODE" }
}

$root = Split-Path -Parent $PSScriptRoot
$work = Join-Path $root ('artifacts/work/' + [guid]::NewGuid().ToString('N'))
$source = Join-Path $work 'source'
$package = Join-Path $work 'package'
$dist = Join-Path $root 'artifacts/Windows-x64'
$previousBundleDir = $env:DOTNET_BUNDLE_EXTRACT_BASE_DIR
Push-Location -LiteralPath $root
try {
    foreach ($d in @($source, $package, $dist)) { [void][IO.Directory]::CreateDirectory($d) }
    $env:DOTNET_BUNDLE_EXTRACT_BASE_DIR = Join-Path $work 'bundle'
    $revision = $env:GITHUB_SHA
    if (-not $revision) { $revision = 'local working tree' }
    $sdk = dotnet --version
    if ($LASTEXITCODE -ne 0 -or $sdk -ne (Get-Content global.json -Raw | ConvertFrom-Json).sdk.version) {
        throw 'Install the SDK version in global.json and run the script again.'
    }

    Invoke-Checked dotnet @('restore','Tests/Tests.csproj','--locked-mode')
    Invoke-Checked dotnet @('build','Tests/Tests.csproj','-c','Release','--no-restore')
    $test = Join-Path $root 'Tests/bin/Release/net10.0-windows/Tests.exe'
    Push-Location -LiteralPath $work
    try {
        # These suites only use synthetic files and preview data.
        # On the disposable Windows Server runner, the WOF filter is available
        # on the OS volume. Its separate checkout volume rejects WOF (0x80070001).
        # Generate only the synthetic compression fixture there. Never change a driver.
        $fixtureRoot = $work
        if ($env:GITHUB_ACTIONS -eq 'true' -and $env:RUNNER_ENVIRONMENT -eq 'github-hosted') {
            $fixtureRoot = Join-Path $env:LOCALAPPDATA ('Temp/ArkLite-WOF-' + [guid]::NewGuid().ToString('N'))
            [void][IO.Directory]::CreateDirectory($fixtureRoot)
        }
        Push-Location -LiteralPath $fixtureRoot
        try {
            Invoke-Checked $test @('suite23')
            Invoke-Checked $test @('suite24')
            Invoke-Checked $test @('suite25')
            Invoke-Checked $test @('suite26')
            Invoke-Checked $test @('asa26')
            Invoke-Checked $test @('room26')
            Invoke-Checked $test @('login26')
            Invoke-Checked $test @('asa27')
            Invoke-Checked $test @('patch27')
            Invoke-Checked $test @('crash27')
            Invoke-Checked $test @('safety27')
            Invoke-Checked $test @('partial27')
            Invoke-Checked $test @('auto27')
            Invoke-Checked $test @('auto-cycle27')
            Invoke-Checked $test @('auto-flow27')
            Invoke-Checked $test @('fast27')
            Invoke-Checked $test @('studio28')
            Invoke-Checked $test @('save28')
            Invoke-Checked $test @('host27')
            Invoke-Checked $test @('scenario')
        } finally { Pop-Location }
        foreach ($suite in @('ui','help28','lang')) { Invoke-Checked $test @($suite) }
        if ((Get-Item -LiteralPath 'locale-issues.txt').Length -gt 0) {
            Get-Content 'locale-issues.txt' -TotalCount 15
            throw 'Review the layout warnings.'
        }
    } finally { Pop-Location }

    $project = 'ArkLite/ArkLite.csproj'
    Invoke-Checked dotnet @('restore',$project,'-r','win-x64','--locked-mode','-p:PublishSingleFile=true')
    Invoke-Checked dotnet @('publish',$project,'-c','Release','-r','win-x64','--no-restore',
        '--self-contained','true','-p:PublishSingleFile=true','-p:EnableCompressionInSingleFile=true',
        '-p:IncludeNativeLibrariesForSelfExtract=true','-o',(Join-Path $work 'publish'))
    $exe = Join-Path $package 'ArkLite.exe'
    Copy-Item -LiteralPath (Join-Path $work 'publish/ArkLite.exe') -Destination $exe
    $check = Start-Process -FilePath $exe -ArgumentList '--self-check' -WindowStyle Hidden -Wait -PassThru
    if ($check.ExitCode -ne 0) { throw "The bundled application failed its self-check ($($check.ExitCode))." }

    # Only ship build inputs and documentation. Do not copy bin, obj, settings, logs or local saves.
    $inputs = @('global.json','NuGet.Config','LICENSE','LICENSING.md','BUILD.md','scripts/build.ps1','scripts/Measure-Ark.ps1',
        'scripts/Signing.ps1','scripts/Test-Signing.ps1','scripts/Complete-Signing.ps1',
        'scripts/Verify-Release.ps1','signing/ArkLite.xml','signing/README.md','SIGNING.md',
        'docs/verification/ark-lite-2.6.sigstore.json',
        '.github/workflows/build.yml','third-party/SteamKit-source.zip',
        'docs/en/Start.txt','docs/ru/Start.txt','docs/Ascended.md','docs/Performance.md','ArkLite/app.manifest',
        'ArkLite/Theme.xaml','ArkLite/Languages.tsv','ArkLite/Notices.txt',
        'ArkLite/ArkLite.csproj','Tests/Tests.csproj','Tests/packages.lock.json','ArkLite/packages.lock.json',
        'ArkLite/Assets/ARKLite.ico','ArkLite/Assets/Island.png','ArkLite/Assets/Dawn.png','ArkLite/Assets/Biomes.png')
    foreach ($folder in @('ArkLite','Tests')) {
        $inputs += Get-ChildItem -LiteralPath $folder -File -Filter '*.cs' | ForEach-Object { "$folder/$($_.Name)" }
    }
    foreach ($item in $inputs) {
        $target = Join-Path $source $item
        [void][IO.Directory]::CreateDirectory((Split-Path -Parent $target))
        Copy-Item -LiteralPath $item -Destination $target
    }
    [IO.Compression.ZipFile]::CreateFromDirectory($source, (Join-Path $package 'ArkLite-Source.zip'))
    Copy-Item -LiteralPath 'ArkLite/Notices.txt' -Destination (Join-Path $package 'THIRD-PARTY-NOTICES.txt')
    Copy-Item -LiteralPath 'docs/en/Start.txt' -Destination (Join-Path $package 'START HERE - English.txt')
    Copy-Item -LiteralPath 'docs/ru/Start.txt' -Destination (Join-Path $package 'Как установить.txt')
    @("ARK Lite for Windows x64", "Source revision  $revision", ".NET SDK  $sdk",
        'Build command  pwsh -File scripts/build.ps1') | Set-Content (Join-Path $package 'BUILD.txt') -Encoding utf8
    $sums = Get-ChildItem -LiteralPath $package -File | Sort-Object Name | ForEach-Object {
        "$((Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash)  $($_.Name)"
    }
    $sums | Set-Content (Join-Path $package 'SHA256SUMS.txt') -Encoding utf8
    $files = Get-ChildItem -LiteralPath $package -File
    foreach ($existing in Get-ChildItem -LiteralPath $dist -Force) {
        if ($existing.PSIsContainer -or $existing.LinkType -or $existing.Name -notin $files.Name) {
            throw "Unexpected output file. Review $dist before rebuilding."
        }
    }
    foreach ($file in $files) { Copy-Item -LiteralPath $file.FullName -Destination $dist -Force }
    $hash = (Get-FileHash -LiteralPath (Join-Path $dist 'ArkLite.exe') -Algorithm SHA256).Hash
    Write-Host "Tested ArkLite.exe SHA-256  $hash"
    if ($env:GITHUB_STEP_SUMMARY) {
        @('## Windows x64', "Source commit  $revision", '', "ArkLite.exe SHA-256  $hash", '',
          'Compression, user interface, translations and bundled application checks passed.') |
            Add-Content -LiteralPath $env:GITHUB_STEP_SUMMARY -Encoding utf8
    }
} finally {
    $env:DOTNET_BUNDLE_EXTRACT_BASE_DIR = $previousBundleDir
    Pop-Location
}
