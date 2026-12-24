<#
.SYNOPSIS
Dumps one PostgreSQL database on this server with pg_dump (custom format).

.DESCRIPTION
Runs on the server: from Task Scheduler every night, and from deploy-to-iis.ps1 before each deploy.
Writes backup-<db>-<UTC time>[-<label>].dump. copy-db-back.ps1 moves the files to another machine.
Restore: pg_restore --clean --if-exists -d <db> <file>
#>
param(
    [Parameter(Mandatory = $true)] [string]$DbName,
    [Parameter(Mandatory = $true)] [string]$DbUser,
    [string]$DbPassword,                         # empty: pg_dump uses the account's pgpass.conf
    [int]$DbPort = 5432,
    [string]$BackupFolder = 'C:\_db-back',
    [string]$Label
)

$ErrorActionPreference = 'Stop'

$pgDump = Get-Command pg_dump.exe -ErrorAction SilentlyContinue | Select-Object -First 1 -ExpandProperty Source
if (-not $pgDump) {
    # Newest installed version: an older pg_dump refuses to dump a newer server.
    $pgDump = Get-ChildItem 'C:\Program Files\PostgreSQL\*\bin\pg_dump.exe' -ErrorAction SilentlyContinue |
        Sort-Object { [int]($_.Directory.Parent.Name -replace '\D.*$', '') } -Descending |
        Select-Object -First 1 -ExpandProperty FullName
}
if (-not $pgDump) { throw 'pg_dump.exe not found on PATH or under C:\Program Files\PostgreSQL.' }

New-Item -ItemType Directory -Force -Path $BackupFolder | Out-Null
$stamp = (Get-Date).ToUniversalTime().ToString('yyyyMMddTHHmmssZ')
$suffix = if ($Label) { "-$Label" } else { '' }
$file = Join-Path $BackupFolder "backup-$DbName-$stamp$suffix.dump"

try {
    if ($DbPassword) { $env:PGPASSWORD = $DbPassword }
    & $pgDump --host=localhost --port=$DbPort --username=$DbUser --no-password --format=custom --file=$file $DbName
    if ($LASTEXITCODE -ne 0) { throw "pg_dump failed with exit code $LASTEXITCODE" }
} catch {
    Remove-Item $file -Force -ErrorAction SilentlyContinue
    throw
} finally {
    $env:PGPASSWORD = $null
}
Write-Output ("Dumped {0} to {1} ({2:N1} MB)" -f $DbName, $file, ((Get-Item $file).Length / 1MB))
