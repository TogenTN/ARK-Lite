# Read-only folder inventory. Does not launch ARK, contact Steam or change files.
[CmdletBinding()]
param([Parameter(Mandatory, Position=0)][string]$GamePath)
$ErrorActionPreference = 'Stop'
$game = Get-Item -LiteralPath $GamePath -Force
if (-not $game.PSIsContainer -or $game.FullName -notmatch '^[a-zA-Z]:\\' -or
    ($game.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
    -not [IO.Directory]::Exists((Join-Path $game.FullName 'ShooterGame'))) {
    throw 'Choose a local ARK folder containing ShooterGame. Links are not supported.'
}

if (-not ('ArkInventory.Folder' -as [type])) {
    Add-Type -TypeDefinition @"
using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using System.ComponentModel;

namespace ArkInventory {
    public class Folder {
        [DllImport("kernel32.dll", ExactSpelling=true, CharSet=CharSet.Unicode, SetLastError=true)]
        static extern uint GetCompressedFileSizeW(string path, out uint high);
        [DllImport("kernel32.dll", ExactSpelling=true, CharSet=CharSet.Unicode, SetLastError=true)]
        static extern bool GetDiskFreeSpaceW(string root, out uint sectors, out uint bytes,
                                            out uint freeClusters, out uint totalClusters);
        public long Files, SkippedLinks, Errors, LogicalBytes, EstimatedPlainBytes, DiskBytes;
        public int ClusterBytes;
        public long SavedBytes { get { return EstimatedPlainBytes - DiskBytes; } }
        public double SavedPercent {
            get { return EstimatedPlainBytes == 0 ? 0 : Math.Round(100.0 * SavedBytes / EstimatedPlainBytes, 2); }
        }
        long Round(long value) { return (value + ClusterBytes - 1) / ClusterBytes * ClusterBytes; }
        void Read(FileInfo file) {
            uint high;
            uint low = GetCompressedFileSizeW(@"\\?\" + file.FullName, out high);
            if (low == uint.MaxValue && Marshal.GetLastWin32Error() != 0) { Errors++; return; }
            long length = file.Length;
            Files++;
            LogicalBytes += length;
            EstimatedPlainBytes += Round(length);
            DiskBytes += Round(((long)high << 32) | low);
        }
        public static Folder Scan(string root) {
            uint sectors, bytes, free, total;
            if (!GetDiskFreeSpaceW(Path.GetPathRoot(root), out sectors, out bytes, out free, out total))
                throw new Win32Exception(Marshal.GetLastWin32Error());
            var result = new Folder { ClusterBytes = checked((int)(sectors * bytes)) };
            var pending = new Stack<DirectoryInfo>();
            pending.Push(new DirectoryInfo(root));
            while (pending.Count > 0) {
                try {
                    foreach (var item in pending.Pop().EnumerateFileSystemInfos()) {
                        if ((item.Attributes & FileAttributes.ReparsePoint) != 0) { result.SkippedLinks++; continue; }
                        if (item is DirectoryInfo) pending.Push((DirectoryInfo)item);
                        else result.Read((FileInfo)item);
                    }
                } catch (IOException) { result.Errors++; }
                  catch (UnauthorizedAccessException) { result.Errors++; }
            }
            return result;
        }
    }
}
"@
}
$report = [ArkInventory.Folder]::Scan($game.FullName)
if ($report.Errors -or $report.SkippedLinks) {
    Write-Warning 'Partial inventory. Check Errors and SkippedLinks before comparing totals.'
}
$report | Select-Object Files, Errors, SkippedLinks, ClusterBytes, LogicalBytes, EstimatedPlainBytes, DiskBytes,
    SavedBytes, SavedPercent, @{n='EstimatedPlainGB';e={[math]::Round($_.EstimatedPlainBytes/1e9,2)}},
    @{n='DiskGB';e={[math]::Round($_.DiskBytes/1e9,2)}}, @{n='SavedGB';e={[math]::Round($_.SavedBytes/1e9,2)}}
