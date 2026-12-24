<#
.SYNOPSIS
Moves database dumps from the server to this machine over WinRM, verified by SHA256.
#>
param(
    [Parameter(Mandatory = $true)] [string]$ServerName,
    [Parameter(Mandatory = $true)] [string]$Username,
    [Parameter(Mandatory = $true)] [string]$Password,
    [Parameter(Mandatory = $true)] [string]$DbName,
    [string]$RemoteBackupFolder = 'C:\_db-back',
    [string]$LocalBackupFolder = 'C:\_db-back',
    # Size of each piece pulled over WinRM. Copy-Item -FromSession streams a whole file through the
    # remote shell and fails with "An internal error occurred" once backups outgrow the shell's quota.
    [int]$ChunkSizeMB = 4,
    # How much one remote session transfers before it is closed and a fresh one is opened.
    # Every Invoke-Command leaves memory behind in the remote host process (wsmprovhost) that a GC there
    # does not reclaim, and WinRM kills that process once it passes MaxMemoryPerShellMB: a single session
    # died after 37-46 MB, whatever the chunk size. Keep this well below that.
    [int]$SessionBudgetMB = 16,
    # A file written to more recently than this may still be open by the dump job: leave it for the next run.
    [int]$MinAgeMinutes = 30,
    # A retry resumes from what the previous attempt already wrote.
    [int]$MaxAttempts = 3
)

# Windows PowerShell 5.1 (the pipeline sets pwsh: false) - keep this script 5.1-compatible.
$ErrorActionPreference = 'Stop'

New-Item -ItemType Directory -Force -Path $localBackupFolder | Out-Null

$secpasswd = ConvertTo-SecureString $Password -AsPlainText -Force
$credentials = [System.Management.Automation.PSCredential]::new($Username, $secpasswd)

# Allow skipping cert checks
$sessionOption = New-PSSessionOption -SkipCACheck -SkipCNCheck -SkipRevocationCheck

function New-BackupSession {
    $s = New-PSSession -ComputerName $ServerName -Credential $credentials -Port 5986 -UseSSL -Authentication Basic -SessionOption $sessionOption
    if (-not $s) {
        throw "Failed to create a secure PSSession to $ServerName"
    }
    $s
}

# Pulls a remote file into "$LocalPath.partial", opening a fresh session every $BudgetBytes so no remote
# host process lives long enough to hit its memory quota. An existing .partial is resumed, not restarted:
# backups are immutable once older than $MinAgeMinutes, and the SHA256 check afterwards catches a bad resume.
function Copy-RemoteFileChunked {
    param(
        [string]$RemotePath,
        [string]$LocalPath,
        [long]$Length,
        [int]$ChunkBytes,
        [long]$BudgetBytes
    )

    $partial = "$LocalPath.partial"
    $offset = [long]0
    if (Test-Path $partial) {
        $offset = (Get-Item $partial).Length
        if ($offset -gt $Length) { $offset = 0 }
    }
    $mode = if ($offset -gt 0) { [System.IO.FileMode]::Append } else { [System.IO.FileMode]::Create }
    if ($offset -gt 0) {
        Write-Output ("  resuming {0} at {1:N1} MB" -f [System.IO.Path]::GetFileName($RemotePath), ($offset / 1MB))
    }

    $out = [System.IO.File]::Open($partial, $mode, [System.IO.FileAccess]::Write, [System.IO.FileShare]::None)
    $s = $null
    try {
        $sessionBytes = [long]0
        while ($offset -lt $Length) {
            if (-not $s -or $sessionBytes -ge $BudgetBytes) {
                if ($s) { Remove-PSSession $s -ErrorAction SilentlyContinue }
                $s = New-BackupSession
                $sessionBytes = 0
            }

            $want = [int][Math]::Min([long]$ChunkBytes, $Length - $offset)
            $b64 = Invoke-Command -Session $s -ArgumentList $RemotePath, $offset, $want -ScriptBlock {
                param($path, $off, $count)
                $fs = [System.IO.File]::Open($path, [System.IO.FileMode]::Open, [System.IO.FileAccess]::Read, [System.IO.FileShare]::ReadWrite)
                try {
                    [void]$fs.Seek($off, [System.IO.SeekOrigin]::Begin)
                    $buf = New-Object byte[] $count
                    $total = 0
                    while ($total -lt $count) {
                        $n = $fs.Read($buf, $total, $count - $total)
                        if ($n -eq 0) { break }
                        $total += $n
                    }
                    [Convert]::ToBase64String($buf, 0, $total)
                } finally { $fs.Dispose() }
            }
            $bytes = [Convert]::FromBase64String($b64)
            if ($bytes.Length -eq 0) {
                throw "Remote file ended at $offset of $Length bytes - did it shrink during the copy?"
            }
            $out.Write($bytes, 0, $bytes.Length)
            $out.Flush()
            $offset += $bytes.Length
            $sessionBytes += $bytes.Length
        }
    } finally {
        $out.Dispose()
        if ($s) { Remove-PSSession $s -ErrorAction SilentlyContinue }
    }

    Move-Item -Path $partial -Destination $LocalPath -Force
}

function Copy-BackupFile {
    param($File, [string]$LocalPath)

    Copy-RemoteFileChunked -RemotePath $File.FullName -LocalPath $LocalPath -Length $File.Length -ChunkBytes ($ChunkSizeMB * 1MB) -BudgetBytes ($SessionBudgetMB * 1MB)

    # The remote copy is deleted below, so prove the local one is whole first - in a session of its own,
    # so the check never runs in a host process the copy already filled up.
    $s = New-BackupSession
    try {
        $remoteHash = Invoke-Command -Session $s -ArgumentList $File.FullName -ScriptBlock {
            param($path) (Get-FileHash -Path $path -Algorithm SHA256).Hash
        }
        $localHash = (Get-FileHash -Path $LocalPath -Algorithm SHA256).Hash
        if ($remoteHash -ne $localHash) {
            # A bad resume or a corrupted piece: start the next attempt from scratch.
            Remove-Item -Path $LocalPath -Force -ErrorAction SilentlyContinue
            throw "SHA256 mismatch (remote $remoteHash, local $localHash)"
        }
        Write-Output "Copied $($File.FullName) to $LocalPath (SHA256 verified)"

        Invoke-Command -Session $s -ArgumentList $File.FullName -ScriptBlock {
            param($path) Remove-Item -Path $path -Force
        }
        Write-Output "Removed $($File.FullName)"
    }
    finally {
        Remove-PSSession $s -ErrorAction SilentlyContinue
    }
}

$session = New-BackupSession
Write-Output "Secure PSSession established!"

$failed = @()
try {
    $files = @(Invoke-Command -Session $session -ArgumentList $RemoteBackupFolder, $DbName -ScriptBlock {
        param($folder, $db)
        $now = (Get-Date).ToUniversalTime()
        Get-ChildItem (Join-Path $folder "backup-$db-*") -File | ForEach-Object {
            [pscustomobject]@{
                FullName   = $_.FullName
                Length     = $_.Length
                AgeMinutes = ($now - $_.LastWriteTimeUtc).TotalMinutes
            }
        }
    })

    Write-Output "Found $($files.Count) backup file(s) on $ServerName"
    foreach ($f in $files) {
        Write-Output ("  {0}  {1:N1} MB  modified {2:N0} min ago" -f $f.FullName, ($f.Length / 1MB), $f.AgeMinutes)
    }
}
finally {
    Remove-PSSession $session -ErrorAction SilentlyContinue
}

foreach ($f in $files) {
    $filename = [System.IO.Path]::GetFileName($f.FullName)
    $localPath = Join-Path $localBackupFolder $filename

    if ($f.AgeMinutes -lt $MinAgeMinutes) {
        Write-Output "Skipping ${filename}: modified $([int]$f.AgeMinutes) min ago, may still be written"
        continue
    }

    $done = $false
    for ($attempt = 1; $attempt -le $MaxAttempts -and -not $done; $attempt++) {
        try {
            Copy-BackupFile -File $f -LocalPath $localPath
            $done = $true
        }
        catch {
            Write-Warning "Attempt $attempt of $MaxAttempts failed on ${filename}: $($_.Exception.Message)"
            if ($attempt -lt $MaxAttempts) { Start-Sleep -Seconds 15 }
        }
    }
    if (-not $done) { $failed += $filename }
}

if ($failed.Count -gt 0) {
    throw "Could not copy $($failed.Count) file(s), left on the server: $($failed -join ', ')"
}
