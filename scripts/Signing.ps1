#requires -Version 7.2
# Signing checks only. No private keys or changes to Windows trust settings.
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if (!$IsWindows) { throw 'Use Windows PowerShell Core on a GitHub-hosted Windows runner.' }

function Get-ArkImageHash([string]$File) {
    # Ask Windows for the catalog hash of the PE image, independently of the embedded signature.
    if (!('ArkLiteSigning.ImageHash' -as [type])) {
        Add-Type -TypeDefinition @"
using System;
using System.IO;
using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace ArkLiteSigning {
    public static class ImageHash {
        [DllImport("wintrust.dll", ExactSpelling=true, CharSet=CharSet.Unicode, SetLastError=true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        static extern bool CryptCATAdminAcquireContext2(out IntPtr context, IntPtr subsystem,
            string algorithm, IntPtr policy, uint flags);
        [DllImport("wintrust.dll", ExactSpelling=true, SetLastError=true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        static extern bool CryptCATAdminCalcHashFromFileHandle2(IntPtr context, SafeFileHandle file,
            ref uint size, [Out] byte[] hash, uint flags);
        [DllImport("wintrust.dll", ExactSpelling=true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        static extern bool CryptCATAdminReleaseContext(IntPtr context, uint flags);

        public static string Read(string path) {
            using var stream = File.OpenRead(path);
            if (!CryptCATAdminAcquireContext2(out var ctx, IntPtr.Zero, "SHA256", IntPtr.Zero, 0))
                throw new Win32Exception(Marshal.GetLastWin32Error());
            try {
                uint length = 32;
                var hash = new byte[length];
                if (!CryptCATAdminCalcHashFromFileHandle2(ctx, stream.SafeFileHandle, ref length, hash, 0))
                    throw new Win32Exception(Marshal.GetLastWin32Error());
                if (length != hash.Length) throw new InvalidDataException("Expected SHA-256");
                return Convert.ToHexString(hash);
            } finally { CryptCATAdminReleaseContext(ctx, 0); }
        }
    }
}
"@
    }
    return [ArkLiteSigning.ImageHash]::Read((Get-Item -LiteralPath $File).FullName)
}

function Assert-ArkPublisher([string]$File, [string]$ExpectedSignerSha256) {
    if ($ExpectedSignerSha256 -notmatch '\A[a-fA-F0-9]{64}\z') { throw 'Specify the approved signing certificate SHA-256.' }
    $signature = Get-AuthenticodeSignature -LiteralPath $File
    if ($signature.Status -ne 'Valid' -or $signature.SignatureType -ne 'Authenticode') {
        throw "No trusted embedded Authenticode signature ($($signature.Status))."
    }
    if (!$signature.TimeStamperCertificate) { throw 'Missing timestamp.' }
    $hash = $signature.SignerCertificate.GetCertHashString([Security.Cryptography.HashAlgorithmName]::SHA256)
    if ($hash -ne $ExpectedSignerSha256) { throw 'Unexpected signing certificate.' }
    $sdk = Join-Path ${env:ProgramFiles(x86)} 'Windows Kits\10\bin'
    $tool = Get-ChildItem -Path "$sdk\10.*\x64\signtool.exe" -File |
        Sort-Object { [version]$_.Directory.Parent.Name } -Descending | Select-Object -First 1
    if (!$tool) { throw 'Missing Windows SDK SignTool.' }
    & $tool.FullName verify /pa /all /tw /q $File | Out-Host
    if ($LASTEXITCODE -ne 0) { throw 'SignTool rejected the signature or timestamp.' }
}

function Get-ArkPackage([string]$Directory, [string]$Revision) {
    if ($Revision -cnotmatch '\A[0-9a-f]{40}\z') { throw 'Expected a full Git commit SHA.' }
    $names = @('ArkLite.exe','ArkLite-Source.zip','BUILD.txt','START HERE - English.txt',
        'THIRD-PARTY-NOTICES.txt','Как установить.txt')
    $entries = @(Get-ChildItem -LiteralPath $Directory -Force)
    if ($entries.Count -ne 7 -or ($entries | Where-Object {
        $_.PSIsContainer -or $_.LinkType -or ($_.Name -cnotin $names -and $_.Name -cne 'SHA256SUMS.txt')
    })) { throw 'Unexpected files in the Windows package.' }
    $sums = @(Get-Content -LiteralPath (Join-Path $Directory 'SHA256SUMS.txt'))
    if ($sums.Count -ne $names.Count) { throw 'Expected six checksums.' }
    foreach ($name in $names) {
        $actual = (Get-FileHash -LiteralPath (Join-Path $Directory $name) -Algorithm SHA256).Hash
        if ($sums -cnotcontains "$actual  $name") { throw "Package checksum mismatch for $name." }
    }
    if ((Get-Content -LiteralPath (Join-Path $Directory 'BUILD.txt')) -cnotcontains "Source revision  $Revision") {
        throw 'Unexpected source revision.'
    }
    $version = ([xml](Get-Content -Raw -LiteralPath (Join-Path $PSScriptRoot '../ArkLite/ArkLite.csproj'))).Project.PropertyGroup.Version
    if ($version -cnotmatch '\A([0-9]{1,4}\.[0-9]{1,4}\.[0-9]{1,4})(?:-beta\.[1-9][0-9]{0,3})?\z') { throw 'Unexpected version.' }
    $number = $Matches[1] + '.0'
    $exe = Get-Item -LiteralPath (Join-Path $Directory 'ArkLite.exe')
    $v = $exe.VersionInfo
    if ($v.ProductName -cne 'ARK Lite' -or $v.OriginalFilename -cne 'ArkLite.dll' -or $v.CompanyName -cne 'ArkLite' -or
        $v.ProductVersion -cne "$version+$Revision" -or $v.FileVersion -cne $number) {
        throw 'Windows metadata does not match the source version and commit.'
    }
    [pscustomobject]@{ File=$exe.FullName; ProductVersion=$v.ProductVersion; FileVersion=$number
        ImageHash=(Get-ArkImageHash $exe.FullName); Version=$version }
}
