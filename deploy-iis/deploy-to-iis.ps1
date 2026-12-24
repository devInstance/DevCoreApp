<#
.SYNOPSIS
Deploys a published package to an IIS site on a Windows server, over WinRM (HTTPS, port 5986).

.DESCRIPTION
Order: upload -> database dump -> stop -> replace files -> write settings -> start -> health check.
Everything that can fail without touching the running site happens before the stop. A failed health
check fails the deploy; nothing is rolled back automatically (see README.md, "Rollback").

Runs on Windows PowerShell 5.1, on both sides. Secrets are parameters: pass them from secret pipeline
variables, never write them here.
#>
param(
    [Parameter(Mandatory = $true)] [string]$AppName,          # IIS site name
    [string]$AppPoolName = $AppName,
    [Parameter(Mandatory = $true)] [string]$SourcePath,       # the package .zip on the agent
    [Parameter(Mandatory = $true)] [string]$DestinationPath,  # IIS site folder; replaced on every deploy
    [Parameter(Mandatory = $true)] [string]$StoragePath,      # uploaded files; must be outside DestinationPath
    [Parameter(Mandatory = $true)] [string]$BaseUrl,          # public address, e.g. https://app.example.com

    [Parameter(Mandatory = $true)] [string]$ServerName,
    [Parameter(Mandatory = $true)] [string]$Username,
    [Parameter(Mandatory = $true)] [string]$Password,

    [Parameter(Mandatory = $true)] [string]$DbName,
    [Parameter(Mandatory = $true)] [string]$DbUser,
    [Parameter(Mandatory = $true)] [string]$DbPassword,
    [int]$DbPort = 5432,

    [Parameter(Mandatory = $true)] [string]$JwtSecret,        # signs the access tokens; at least 32 characters
    [string]$HealthSecret,                                    # enables and checks /health/ready
    [ValidateSet('Ses', 'MailKit')] [string]$EmailProvider = 'Ses',  # Ses uses the server's IAM role; no secret
    [string]$AwsRegion,                                       # Ses
    [string]$SmtpServer,                                      # MailKit
    [int]$SmtpPort = 465,
    [string]$SmtpUser,
    [string]$SmtpPassword,
    [string]$EmailFrom,

    [string]$BackupFolder = 'C:\_db-back',
    [switch]$SkipBackup,                                      # first deployment only: there is no database yet
    [int]$HealthTimeoutSeconds = 120,
    [string]$Version
)

$ErrorActionPreference = 'Stop'

if ($JwtSecret.Length -lt 32) {
    throw 'JwtSecret must be at least 32 characters.'
}
$sitePrefix = $DestinationPath.TrimEnd('\') + '\'
if (($StoragePath.TrimEnd('\') + '\').StartsWith($sitePrefix, [StringComparison]::OrdinalIgnoreCase)) {
    throw "StoragePath ($StoragePath) is inside DestinationPath, which every deploy replaces: uploads would be lost."
}

Write-Output "Deploying $AppName $(if ($Version) { $Version } else { '(no release version specified)' })"

$secpasswd = ConvertTo-SecureString $Password -AsPlainText -Force
$credentials = [System.Management.Automation.PSCredential]::new($Username, $secpasswd)

# The server's WinRM certificate is self-signed, so it is not verified. Restrict port 5986 to the agent.
$sessionOption = New-PSSessionOption -SkipCACheck -SkipCNCheck -SkipRevocationCheck -IdleTimeout 600000 -OperationTimeout 600000 -MaximumReceivedDataSizePerCommand 500MB -MaximumReceivedObjectSize 500MB

$sessionFactory = {
    New-PSSession -ComputerName $ServerName -Credential $credentials -Port 5986 -UseSSL -Authentication Basic -SessionOption $sessionOption
}
$session = & $sessionFactory
Write-Output 'Secure PSSession established.'

$zipPath = "C:\temp\$AppName-package.zip"

# Chunked upload via Invoke-Command. Avoids Copy-Item -ToSession, which is
# unreliable over WinRM for files beyond a few MB (a single network blip during
# the long-lived deserialization stream fails the whole transfer with the
# unhelpful 'An internal error occurred' message).
#
# Each chunk is its own short round-trip, and the retry loop recovers from
# transient drops.
function Send-FileChunked {
    param(
        [Parameter(Mandatory = $true)] [string] $Source,
        [Parameter(Mandatory = $true)] [string] $Destination,
        [Parameter(Mandatory = $true)] [scriptblock] $SessionFactory,    # () -> fresh PSSession
        [Parameter(Mandatory = $true)] [ref] $TargetSession,             # mutable - reconnects update this
        [int] $ChunkSize = 262144,                                        # 256 KB raw -> ~340 KB base64 on the wire
        [int] $MaxRetriesPerChunk = 3,
        [int] $ReconnectEveryNChunks = 50                                 # proactive reconnect to bound shell memory
    )

    function Get-OrReconnectSession {
        param([ref] $S, [scriptblock] $Factory)
        if (-not $S.Value -or $S.Value.State -ne 'Opened') {
            if ($S.Value) { try { Remove-PSSession $S.Value -ErrorAction SilentlyContinue } catch {} }
            $S.Value = & $Factory
            if (-not $S.Value) { throw "Failed to (re)open PSSession" }
        }
        return $S.Value
    }

    $totalBytes = (Get-Item $Source).Length
    Write-Output "Uploading $Source ($([math]::Round($totalBytes / 1MB, 2)) MB) -> $Destination"

    # Prepare the destination on the remote side: ensure parent dir exists, remove any prior file.
    $s = Get-OrReconnectSession -S $TargetSession -Factory $SessionFactory
    Invoke-Command -Session $s -ScriptBlock {
        param($dest)
        $parent = Split-Path $dest -Parent
        if (-not (Test-Path $parent)) { New-Item -ItemType Directory -Path $parent -Force | Out-Null }
        if (Test-Path $dest) { Remove-Item $dest -Force }
    } -ArgumentList $Destination

    $stream = [System.IO.File]::OpenRead($Source)
    try {
        $buffer = New-Object byte[] $ChunkSize
        $sent = 0
        $chunkIndex = 0
        while (($read = $stream.Read($buffer, 0, $buffer.Length)) -gt 0) {
            # Base64-encode locally before sending. PowerShell remoting serializes
            # byte[] as one CliXml element per byte (~8x expansion), which trips the
            # hard-coded 10 MB deserializer limit on the remote side. Strings are
            # serialized ~1:1, and base64 adds only ~33% overhead.
            $b64 = [Convert]::ToBase64String($buffer, 0, $read)

            # Proactively recycle the session every N chunks. Long-lived remote
            # runspaces accumulate memory and eventually trip MaxMemoryPerShellMB,
            # which kills the session mid-upload. Cheaper to recycle preemptively.
            if ($chunkIndex -gt 0 -and ($chunkIndex % $ReconnectEveryNChunks) -eq 0) {
                Write-Output "  recycling session after $chunkIndex chunks..."
                try { Remove-PSSession $TargetSession.Value -ErrorAction SilentlyContinue } catch {}
                $TargetSession.Value = & $SessionFactory
            }

            $attempt = 0
            while ($true) {
                try {
                    $s = Get-OrReconnectSession -S $TargetSession -Factory $SessionFactory
                    Invoke-Command -Session $s -ScriptBlock {
                        param($dest, $b64)
                        $bytes = [Convert]::FromBase64String($b64)
                        $fs = [System.IO.File]::Open($dest, [System.IO.FileMode]::Append, [System.IO.FileAccess]::Write)
                        try { $fs.Write($bytes, 0, $bytes.Length) } finally { $fs.Close() }
                    } -ArgumentList $Destination, $b64
                    break
                } catch {
                    $attempt++
                    if ($attempt -ge $MaxRetriesPerChunk) {
                        throw "Chunk upload failed after $MaxRetriesPerChunk attempts at offset $sent bytes: $($_.Exception.Message)"
                    }
                    Write-Warning "Chunk upload retry $attempt/$MaxRetriesPerChunk at offset $sent bytes: $($_.Exception.Message)"
                    # If the session went south, drop it so the next attempt reconnects.
                    if ($TargetSession.Value -and $TargetSession.Value.State -ne 'Opened') {
                        try { Remove-PSSession $TargetSession.Value -ErrorAction SilentlyContinue } catch {}
                        $TargetSession.Value = $null
                    }
                    Start-Sleep -Seconds (2 * $attempt)
                }
            }

            $sent += $read
            $chunkIndex++
            $pct = [math]::Round(($sent / $totalBytes) * 100)
            Write-Output ("  uploaded {0,6:N2} MB / {1,6:N2} MB ({2}%)" -f ($sent / 1MB), ($totalBytes / 1MB), $pct)
        }
    } finally {
        $stream.Close()
    }

    # Verify size on the remote side as a basic integrity check.
    $s = Get-OrReconnectSession -S $TargetSession -Factory $SessionFactory
    $remoteSize = Invoke-Command -Session $s -ScriptBlock {
        param($dest)
        (Get-Item $dest).Length
    } -ArgumentList $Destination

    if ($remoteSize -ne $totalBytes) {
        throw "Upload size mismatch: local=$totalBytes remote=$remoteSize"
    }
    Write-Output "Upload complete and verified ($remoteSize bytes)."
}

Send-FileChunked -Source $SourcePath -Destination $zipPath -SessionFactory $sessionFactory -TargetSession ([ref]$session)

if ($SkipBackup) {
    Write-Warning 'Skipping the database dump (-SkipBackup).'
} else {
    Invoke-Command -Session $session -FilePath (Join-Path $PSScriptRoot 'backup-db.ps1') -ArgumentList $DbName, $DbUser, $DbPassword, $DbPort, $BackupFolder, 'predeploy'
}

$settings = @{
    'ConnectionStrings:PostgresConnection' = "Host=localhost;Port=$DbPort;Database=$DbName;Username=$DbUser;Password=$DbPassword;Pooling=true"
    'JwtSettings:Secret'                   = $JwtSecret
    'App:BaseUrl'                          = $BaseUrl
    'StorageConfiguration:BasePath'        = $StoragePath
}
if ($HealthSecret) { $settings['HealthEndpoints:ReadySharedSecret'] = $HealthSecret }
if ($EmailFrom) { $settings['EmailConfiguration:FromEmail'] = $EmailFrom }
$settings['EmailConfiguration:Provider'] = $EmailProvider
if ($EmailProvider -eq 'Ses') {
    $settings['EmailConfiguration:Region'] = $AwsRegion
} else {
    $settings['EmailConfiguration:SmtpServer'] = $SmtpServer
    $settings['EmailConfiguration:Port'] = $SmtpPort
    $settings['EmailConfiguration:Username'] = $SmtpUser
    $settings['EmailConfiguration:Password'] = $SmtpPassword
}

Invoke-Command -Session $session -ArgumentList $AppPoolName, $AppName, $DestinationPath, $StoragePath, $zipPath, $settings -ScriptBlock {
    param($AppPoolName, $AppName, $DestinationPath, $StoragePath, $zipPath, $settings)

    $ErrorActionPreference = 'Stop'
    Import-Module WebAdministration

    if ((Get-Website -Name $AppName).State -eq 'Started') {
        Write-Output "Stopping IIS site: $AppName"
        Stop-Website -Name $AppName
    }
    if ((Get-WebAppPoolState -Name $AppPoolName).Value -ne 'Stopped') {
        Write-Output "Stopping app pool: $AppPoolName"
        Stop-WebAppPool -Name $AppPoolName
    }

    # Stop-WebAppPool returns before the worker process exits; the app's graceful shutdown (hosted
    # services such as the background worker) keeps the DLLs locked until then.
    $deadline = (Get-Date).AddSeconds(90)
    while ((Get-WebAppPoolState -Name $AppPoolName).Value -ne 'Stopped' -and (Get-Date) -lt $deadline) {
        Start-Sleep -Seconds 1
    }
    $workers = @(Get-CimInstance Win32_Process -Filter "Name='w3wp.exe'" |
        Where-Object { $_.CommandLine -match "-ap `"$([regex]::Escape($AppPoolName))`"" })
    foreach ($w in $workers) {
        $remaining = ($deadline - (Get-Date)).TotalMilliseconds
        $p = Get-Process -Id $w.ProcessId -ErrorAction SilentlyContinue
        if ($p -and -not $p.WaitForExit([Math]::Max(0, [int]$remaining))) {
            Write-Output "Worker process $($w.ProcessId) did not exit in time; killing it"
            Stop-Process -Id $w.ProcessId -Force -ErrorAction SilentlyContinue
            Start-Sleep -Seconds 2
        }
    }

    # Clear old files (retry: antivirus or a closing handle can hold a file briefly).
    New-Item -ItemType Directory -Path $DestinationPath -Force | Out-Null
    Write-Output "Cleaning $DestinationPath"
    for ($attempt = 1; ; $attempt++) {
        try {
            Get-ChildItem -LiteralPath $DestinationPath -Force | Remove-Item -Recurse -Force -ErrorAction Stop
            break
        } catch {
            if ($attempt -ge 5) { throw }
            Write-Output "Cleanup attempt $attempt failed: $($_.Exception.Message); retrying"
            Start-Sleep -Seconds 3
        }
    }

    Write-Output "Extracting $zipPath"
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    [System.IO.Compression.ZipFile]::ExtractToDirectory($zipPath, $DestinationPath)

    # Uploads live outside the site folder; the app pool identity needs to write there.
    New-Item -ItemType Directory -Path $StoragePath -Force | Out-Null
    & icacls $StoragePath /grant "IIS AppPool\${AppPoolName}:(OI)(CI)M" | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "icacls failed on $StoragePath" }

    $jsonPath = Join-Path $DestinationPath 'appsettings.json'
    if (-not (Test-Path $jsonPath)) { throw "appsettings.json not found at $jsonPath - the package did not extract as expected." }

    # appsettings.json is JSONC: .NET's configuration provider skips // and /* */ comments, and the
    # file uses them to document settings. Windows PowerShell 5.1 - which is what this remote
    # session runs - does NOT: its ConvertFrom-Json fails with
    #   "Invalid object passed in, ':' or '}' expected. (<offset>)"
    # and dumps the whole file into the error, having already stopped the site and wiped the
    # destination folder. Strip the comments before parsing.
    #
    # The scan is string-aware on purpose: a naive regex would maul every "https://..." value in
    # the settings.
    function Remove-JsonComments {
        param([Parameter(Mandatory = $true)] [string] $Text)

        $sb = New-Object System.Text.StringBuilder
        $inString = $false
        $escaped = $false
        $i = 0
        $len = $Text.Length
        while ($i -lt $len) {
            $c = $Text[$i]
            if ($inString) {
                [void]$sb.Append($c)
                if ($escaped) { $escaped = $false }
                elseif ($c -eq [char]92) { $escaped = $true }   # backslash
                elseif ($c -eq '"') { $inString = $false }
                $i++
                continue
            }
            if ($c -eq '"') { $inString = $true; [void]$sb.Append($c); $i++; continue }
            if ($c -eq '/' -and ($i + 1) -lt $len) {
                $next = $Text[$i + 1]
                if ($next -eq '/') {
                    # Line comment: skip to the newline, which the next pass appends.
                    while ($i -lt $len -and $Text[$i] -ne "`n") { $i++ }
                    continue
                }
                if ($next -eq '*') {
                    $i += 2
                    while (($i + 1) -lt $len -and -not ($Text[$i] -eq '*' -and $Text[$i + 1] -eq '/')) { $i++ }
                    $i += 2
                    continue
                }
            }
            [void]$sb.Append($c)
            $i++
        }
        $sb.ToString()
    }

    function Set-JsonValue {
        param($Root, [string]$Key, $Value)
        $parts = $Key -split ':'
        $node = $Root
        for ($i = 0; $i -lt $parts.Length - 1; $i++) {
            if (-not $node.PSObject.Properties[$parts[$i]]) {
                $node | Add-Member -NotePropertyName $parts[$i] -NotePropertyValue ([pscustomobject]@{})
            }
            $node = $node.($parts[$i])
        }
        $node | Add-Member -NotePropertyName $parts[-1] -NotePropertyValue $Value -Force
    }

    try {
        $json = Remove-JsonComments (Get-Content $jsonPath -Raw -Encoding UTF8) | ConvertFrom-Json
    } catch {
        # Do not echo the file: the parser's message can contain it.
        throw "Failed to parse $jsonPath. The site is left stopped rather than started with placeholder secrets."
    }
    foreach ($key in $settings.Keys) { Set-JsonValue $json $key $settings[$key] }
    [System.IO.File]::WriteAllText($jsonPath, ($json | ConvertTo-Json -Depth 20))
    Write-Output "Wrote $($settings.Count) settings to $jsonPath"

    Write-Output "Starting $AppPoolName and $AppName"
    if ((Get-WebAppPoolState -Name $AppPoolName).Value -ne 'Started') { Start-WebAppPool -Name $AppPoolName }
    if ((Get-Website -Name $AppName).State -ne 'Started') { Start-Website -Name $AppName }
}

Remove-PSSession $session

# The first request starts the app, which applies pending migrations before it answers.
$path = '/health'
$headers = @{}
if ($HealthSecret) { $path = '/health/ready'; $headers['X-Health-Key'] = $HealthSecret }
$url = $BaseUrl.TrimEnd('/') + $path
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
$deadline = (Get-Date).AddSeconds($HealthTimeoutSeconds)
while ($true) {
    try {
        $response = Invoke-WebRequest -Uri $url -Headers $headers -UseBasicParsing -TimeoutSec 30
        if ($response.StatusCode -eq 200) { Write-Output "$url answered 200. Deployed."; break }
        $reason = "status $($response.StatusCode)"
    } catch {
        $reason = $_.Exception.Message
    }
    if ((Get-Date) -ge $deadline) {
        throw "$url is not healthy after $HealthTimeoutSeconds s ($reason). See README.md, 'Rollback'."
    }
    Start-Sleep -Seconds 5
}
