<#
.SYNOPSIS
  Regenerates the corporate CA bundle that lets CLI tools (claude, npm, gh, node, ...)
  connect through Mitsui's SSL-inspecting proxy WITH THE VPN ON.

.DESCRIPTION
  Mitsui's VPN routes HTTPS through an SSL-inspecting proxy that re-signs traffic with a
  "Forward Trust CA". Browsers and VSCode trust it via the Windows cert store, but
  standalone Node/Bun CLIs do not — they fail with "self-signed certificate detected".

  This script exports the currently-valid, de-duplicated root/intermediate certs from the
  Windows trust store into a PEM bundle, and points NODE_EXTRA_CA_CERTS at it (User scope,
  permanent). Expired certs are excluded — including a stale copy of the proxy CA is what
  triggers the misleading "SSL certificate has expired" error.

  The proxy certs rotate (they last rotated 2025-11-22), so re-run this if CLI tools
  start failing with cert errors again. Consider scheduling it (see NOTES).

.NOTES
  Safe: only ADDS trust anchors already present in the Windows store. Does not weaken TLS.
  To schedule a periodic refresh, register a daily/weekly Scheduled Task that runs:
    pwsh -NoProfile -File "<this script>"
#>
[CmdletBinding()]
param(
    [string] $BundlePath = "$env:USERPROFILE\.local\ca-bundle.pem",
    [switch] $SetEnv = $true
)

$ErrorActionPreference = 'Stop'
$now = Get-Date

$stores = @('Cert:\LocalMachine\Root', 'Cert:\CurrentUser\Root', 'Cert:\LocalMachine\CA')
$all = foreach ($s in $stores) { Get-ChildItem $s -ErrorAction SilentlyContinue }

$valid = $all |
    Where-Object { $_.NotAfter -gt $now -and $_.NotBefore -le $now } |
    Sort-Object Thumbprint -Unique

$lines = foreach ($c in $valid) {
    "# Subject: $($c.Subject)  (expires $($c.NotAfter.ToString('yyyy-MM-dd')))"
    '-----BEGIN CERTIFICATE-----'
    [Convert]::ToBase64String($c.RawData, 'InsertLineBreaks')
    '-----END CERTIFICATE-----'
}

$dir = Split-Path -Parent $BundlePath
if (-not (Test-Path $dir)) { New-Item -ItemType Directory -Force $dir | Out-Null }
$lines | Set-Content -Path $BundlePath -Encoding ascii

$dropped = $all.Count - $valid.Count
Write-Host "Wrote $($valid.Count) valid unique certs to $BundlePath (dropped $dropped expired/dupe)."

$corp = $valid | Where-Object { $_.Subject -match 'Mitsui|Forward Trust' }
if ($corp) {
    Write-Host "Corporate proxy CAs included:"
    $corp | ForEach-Object { Write-Host "  - $($_.Subject) (expires $($_.NotAfter.ToString('yyyy-MM-dd')))" }
} else {
    Write-Warning "No Mitsui/Forward-Trust CA found in the store. If you're on the VPN, CLI TLS may still fail."
}

if ($SetEnv) {
    [Environment]::SetEnvironmentVariable('NODE_EXTRA_CA_CERTS', $BundlePath, 'User')
    Write-Host "Set User env var NODE_EXTRA_CA_CERTS -> $BundlePath"
    Write-Host "(New shells inherit it automatically; current shells need a restart.)"
}
