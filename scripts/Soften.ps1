<#
.SYNOPSIS
  The buffer between you and the send button. Runs a draft reply through Claude's
  softening check: returns your text UNCHANGED if it's fine, or makes the minimum edits
  to pull it back from the line if it crosses it — preserving your voice and humor.

.DESCRIPTION
  Token-thrifty by design: invokes headless `claude -p` with the default system prompt
  REPLACED by the softening rubric, all tools and MCP servers disabled, a clean working
  directory (so the large workspace CLAUDE.md isn't loaded), and a cheaper model than the
  interactive default. Claude never sends anything — it hands you polished text and
  copies it to your clipboard so you can paste and send yourself.

.EXAMPLE
  .\Soften.ps1 -DraftFile .\drafts\reply.txt -To "Dana (manager)" -Re "her note about the deadline"

.EXAMPLE
  "Are you actually serious right now?" | .\Soften.ps1

.EXAMPLE
  .\Soften.ps1 -Draft "No. That timeline is not happening." -Model opus
#>
[CmdletBinding()]
param(
    [Parameter(ValueFromPipeline = $true)] [string] $Draft,
    [string] $DraftFile,
    [string] $To,
    [string] $Re,
    [string] $ReFile,
    [string] $Model = 'sonnet',
    [switch] $Raw,
    [switch] $NoClipboard
)

$ErrorActionPreference = 'Stop'
$claude = "$env:USERPROFILE\.local\bin\claude.exe"
if (-not (Test-Path $claude)) { throw "claude.exe not found at $claude" }

# Ensure the CLI trusts Mitsui's SSL-inspecting proxy (so this works on the VPN).
# Self-sufficient: don't rely on the persisted User env var having propagated to this shell.
if (-not $env:NODE_EXTRA_CA_CERTS) {
    $bundle = "$env:USERPROFILE\.local\ca-bundle.pem"
    if (Test-Path $bundle) { $env:NODE_EXTRA_CA_CERTS = $bundle }
    else { Write-Warning "CA bundle not found at $bundle. On the VPN this call may fail with an SSL error. Run scripts\Update-CaBundle.ps1." }
}

# --- resolve inputs ---
if ($DraftFile) { $Draft = Get-Content -Raw -LiteralPath $DraftFile }
if (-not $Draft -or -not $Draft.Trim()) { throw "No draft provided. Use -Draft, -DraftFile, or pipe text in." }
if ($ReFile)    { $Re = Get-Content -Raw -LiteralPath $ReFile }

# --- load rubric + voice profile (relative to this script, not the cwd) ---
$root       = Split-Path -Parent $PSScriptRoot
$rubricPath = Join-Path $root 'config\soften.system.md'
$voicePath  = Join-Path $root 'voice.md'
if (-not (Test-Path $rubricPath)) { throw "Missing rubric: $rubricPath" }
$rubric = Get-Content -Raw $rubricPath
$voice  = if (Test-Path $voicePath) { Get-Content -Raw $voicePath } else { '(no voice profile yet)' }

$system = @"
$rubric

----------------------------------------------------------------------
# VOICE PROFILE (how this person sounds — preserve it)
----------------------------------------------------------------------
$voice
"@

$ctx = @()
if ($To) { $ctx += "Recipient: $To" }
if ($Re) { $ctx += "Replying to:`n$Re" }
$ctxBlock = if ($ctx.Count) { ($ctx -join "`n`n") + "`n`n" } else { '' }

$user = @"
${ctxBlock}# DRAFT TO CHECK
$Draft
"@

# --- run from a clean dir OUTSIDE the workspace so the big workspace CLAUDE.md isn't loaded ---
$engineDir = "$env:USERPROFILE\.local\correspondence-engine"
if (-not (Test-Path $engineDir)) { New-Item -ItemType Directory -Force $engineDir | Out-Null }
# Empty MCP config (disables all MCP servers); passing as a file avoids JSON-arg quoting issues.
$noMcp = Join-Path $engineDir 'no-mcp.json'
if (-not (Test-Path $noMcp)) { '{"mcpServers":{}}' | Set-Content -Path $noMcp -Encoding ascii }

Push-Location $engineDir
try {
    $out = & $claude -p $user `
        --system-prompt $system `
        --model $Model `
        --output-format json `
        --tools '' `
        --strict-mcp-config --mcp-config $noMcp `
        --setting-sources user `
        --no-session-persistence 2>&1
} finally {
    Pop-Location
}

# claude may prepend a harmless "no stdin" warning line; keep only the JSON envelope
$envelopeLine = ($out | Where-Object { $_ -match '^\s*\{.*"type"\s*:\s*"result"' } | Select-Object -Last 1)
if (-not $envelopeLine) { Write-Host ($out -join "`n"); throw "Unexpected output from claude (no result envelope)." }

$envelope = $envelopeLine | ConvertFrom-Json
if ($envelope.is_error) { throw "claude error: $($envelope.result)" }
$resultText = $envelope.result

if ($Raw) { $resultText; return }

# inner payload may be wrapped in ```json fences — strip them
$payloadText = $resultText.Trim() -replace '(?s)^```(json)?\s*', '' -replace '(?s)\s*```$', ''
try { $payload = $payloadText | ConvertFrom-Json } catch {
    Write-Warning "Could not parse structured verdict; showing raw result."
    Write-Host $resultText; return
}

# --- present ---
$divider = '-' * 70
if ($payload.verdict -eq 'ACCEPTABLE') {
    Write-Host "VERDICT: ACCEPTABLE — sending your words unchanged." -ForegroundColor Green
} else {
    Write-Host "VERDICT: REVISED" -ForegroundColor Yellow
    if ($payload.note) { Write-Host "  Why: $($payload.note)" -ForegroundColor Yellow }
}
Write-Host $divider
Write-Host $payload.text
Write-Host $divider

if (-not $NoClipboard) {
    try { Set-Clipboard -Value $payload.text; Write-Host "(Copied to clipboard — paste and send.)" -ForegroundColor DarkGray } catch {}
}

# token footprint (the actual resource consumed against your subscription)
if ($envelope.usage) {
    $u = $envelope.usage
    $total = [int]$u.input_tokens + [int]$u.output_tokens + [int]$u.cache_creation_input_tokens + [int]$u.cache_read_input_tokens
    Write-Host ("[{0} | {1:N0} tokens — in {2:N0}, out {3:N0}, cache {4:N0}]" -f `
        $Model, $total, $u.input_tokens, $u.output_tokens, ([int]$u.cache_creation_input_tokens + [int]$u.cache_read_input_tokens)) -ForegroundColor DarkGray
}
