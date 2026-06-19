<#
.SYNOPSIS
  Mines your Outlook Sent Items (locally, via COM — no cloud, no tenant consent) for
  calibration examples for the softener. Scans everything for free, strips quoted history
  from each message, scores each composed reply for "regret-prone" tone markers, and
  writes a ranked shortlist. NO Claude tokens are spent here — this is pure PowerShell.

.DESCRIPTION
  Two buckets come out:
    * SPICY  — high tone-marker score: sarcasm cue-phrases, rhetorical jabs, exclamation
               pile-ups, ALL-CAPS, profanity, curt heat. These are the calibration gold.
    * CALM   — low score, polite, normal length: samples of your neutral voice.
  The top of each bucket is written as individual text files for review/distillation into
  voice.md. Full metadata for all scored messages goes to candidates.json.

.EXAMPLE
  .\Harvest-SentExamples.ps1                  # all of Sent Items
  .\Harvest-SentExamples.ps1 -MaxItems 500    # quick trial run
#>
[CmdletBinding()]
param(
    [int]    $MaxItems = 0,          # 0 = all
    [int]    $TopSpicy = 50,
    [int]    $CalmSample = 15,
    [string] $OutDir = "c:\Users\H1683\workspace\sandbox\composure\data\calibration"
)

$ErrorActionPreference = 'Stop'

# --- weighted tone markers (matched against the COMPOSED reply only, case-insensitive) ---
$cues = @(
    @{ rx = 'i believe in you';                                     w = 5; tag = 'faux-warm' }
    @{ rx = 'in your heart';                                        w = 5; tag = 'faux-warm' }
    @{ rx = 'good luck with that';                                  w = 5; tag = 'sarcasm' }
    @{ rx = 'sentient being';                                       w = 5; tag = 'sarcasm' }
    @{ rx = 'free will';                                            w = 3; tag = 'sarcasm' }
    @{ rx = 'per my (last|previous) (e-?mail|message)';             w = 4; tag = 'passive-aggressive' }
    @{ rx = 'as i (already |previously |clearly )?(said|stated|mentioned|noted|explained)'; w = 4; tag = 'passive-aggressive' }
    @{ rx = 'to be (perfectly )?clear';                             w = 2; tag = 'passive-aggressive' }
    @{ rx = 'for the record';                                       w = 3; tag = 'passive-aggressive' }
    @{ rx = 'with all due respect';                                 w = 4; tag = 'passive-aggressive' }
    @{ rx = 'needless to say';                                      w = 2; tag = 'condescension' }
    @{ rx = 'as (i.?m sure )?you(.?re| are) (aware|well aware)';    w = 3; tag = 'condescension' }
    @{ rx = '\bobviously\b';                                        w = 2; tag = 'condescension' }
    @{ rx = '\bclearly\b';                                          w = 1; tag = 'condescension' }
    @{ rx = '\b(frankly|honestly)\b';                               w = 2; tag = 'edge' }
    @{ rx = 'figure it out';                                        w = 4; tag = 'dismissive' }
    @{ rx = 'do better';                                            w = 4; tag = 'dismissive' }
    @{ rx = 'make it make sense';                                   w = 3; tag = 'sarcasm' }
    @{ rx = 'are you (serious|kidding)';                            w = 5; tag = 'hostile' }
    @{ rx = '\bridiculous\b|\babsurd\b|\bidiotic\b|\bincompeten';   w = 4; tag = 'contempt' }
    @{ rx = 'do you (even|actually)';                               w = 4; tag = 'contempt' }
    @{ rx = '\b(damn|hell|crap|wtf|bullshit|shit|ass)\b';           w = 5; tag = 'profanity' }
    @{ rx = '\?!|!\?';                                              w = 3; tag = 'rhetorical' }
    @{ rx = '\breally\?';                                           w = 3; tag = 'rhetorical' }
    @{ rx = '\b(good|best of) luck\b';                              w = 4; tag = 'sarcasm' }
    @{ rx = '\bkindly\b';                                           w = 2; tag = 'passive-aggressive' }
    @{ rx = 'this is the (second|third|fourth|fifth|\d)\w* time';   w = 4; tag = 'exasperation' }
    @{ rx = '\b(yet again|once again|as i keep|how many times)\b';  w = 3; tag = 'exasperation' }
    @{ rx = 'i should ?n.?t have to';                              w = 4; tag = 'exasperation' }
    @{ rx = 'i don.?t have (a lot of |the )?time';                  w = 2; tag = 'edge' }
)

# Acronyms/IDs that look like shouting but aren't, so they don't trigger the caps signal.
$capsStop = 'RMSA|AMD|UWF|MEXAD|NLMK|PO|FW|RE|FYI|EOD|ASAP|TEST|OK|URL|API|PDF|CSV|XML|JSON|ID|AKS|CDH|CAA|OS|TSC|RPA|FD|NA|USA|US|EXPR|EXPRESS|OCEAN|NETWORK'

function Get-ComposedReply([string]$body) {
    if (-not $body) { return '' }
    # Cut at the earliest quoted-history marker
    $markers = @(
        '(?m)^\s*From:\s',
        '(?m)^\s*On .{0,80}\bwrote:\s*$',
        '(?m)^\s*-{2,}\s*Original Message\s*-{2,}',
        '(?m)^_{5,}\s*$'
    )
    $cut = $body.Length
    foreach ($m in $markers) {
        $mm = [regex]::Match($body, $m)
        if ($mm.Success -and $mm.Index -lt $cut) { $cut = $mm.Index }
    }
    $reply = $body.Substring(0, $cut)
    $reply = $reply -replace '<https?://[^>]*>','' -replace '<mailto:[^>]*>',''
    $reply = $reply -replace '(?m)^\s*Teams Chat\s*$',''
    ($reply -replace '(\r?\n[ \t]*){3,}', "`r`n`r`n").Trim()
}

function Get-SpiceScore([string]$text) {
    $hits = @(); $score = 0
    foreach ($c in $cues) {
        $n = ([regex]::Matches($text, $c.rx, 'IgnoreCase')).Count
        if ($n -gt 0) { $score += ($c.w * $n); $hits += "$($c.tag)($n)" }
    }
    # exclamation pile-ups (enthusiasm is common, so require 3+ and cap the contribution)
    $excl = ([regex]::Matches($text, '!')).Count
    if ($excl -ge 3) { $score += [Math]::Min($excl, 3); $hits += "exclam($excl)" }
    # genuine shouting = a RUN of 3+ consecutive all-caps words, excluding acronyms/IDs
    $shout = ([regex]::Matches($text, "\b(?!(?:$capsStop)\b)[A-Z]{3,}\b(?:[ \t]+(?!(?:$capsStop)\b)[A-Z]{3,}\b){2,}")).Count
    if ($shout -ge 1) { $score += [Math]::Min($shout * 2, 4); $hits += "shouting($shout)" }
    [PSCustomObject]@{ Score = $score; Hits = ($hits -join '; ') }
}

if (-not (Test-Path $OutDir)) { New-Item -ItemType Directory -Force $OutDir | Out-Null }
$spicyDir = Join-Path $OutDir 'candidates'
if (Test-Path $spicyDir) { Remove-Item "$spicyDir\*" -Force -ErrorAction SilentlyContinue }
else { New-Item -ItemType Directory -Force $spicyDir | Out-Null }

$ol   = New-Object -ComObject Outlook.Application
$ns   = $ol.GetNamespace("MAPI")
$sent = $ns.GetDefaultFolder(5)
$items = $sent.Items
$total = $items.Count
Write-Host "Scanning $total Sent items..."

$records = New-Object System.Collections.Generic.List[object]
$minDate = $null; $maxDate = $null
$n = 0; $scanned = 0
foreach ($it in $items) {
    $n++
    if ($MaxItems -gt 0 -and $n -gt $MaxItems) { break }
    if ($n % 250 -eq 0) { Write-Host "  ...$n / $total" }
    try {
        if ($it.MessageClass -notlike 'IPM.Note*') { continue }
        $reply = Get-ComposedReply ([string]$it.Body)
        if ($reply.Length -lt 1) { continue }
        $scanned++
        $sent_on = $it.SentOn
        if (-not $minDate -or $sent_on -lt $minDate) { $minDate = $sent_on }
        if (-not $maxDate -or $sent_on -gt $maxDate) { $maxDate = $sent_on }
        $sc = Get-SpiceScore $reply
        $records.Add([PSCustomObject]@{
            Date    = $sent_on
            To      = [string]$it.To
            Subject = [string]$it.Subject
            Chars   = $reply.Length
            Score   = $sc.Score
            Hits    = $sc.Hits
            Reply   = $reply
        })
    } catch { }
    finally { if ($it -and [System.Runtime.InteropServices.Marshal]::IsComObject($it)) { [void][System.Runtime.InteropServices.Marshal]::ReleaseComObject($it) } }
}

Write-Host "Scanned $scanned mail messages (date range $($minDate) .. $($maxDate))."

# --- rank & write ---
$spicy = $records | Where-Object { $_.Score -gt 0 } | Sort-Object Score -Descending
$calm  = $records | Where-Object { $_.Score -eq 0 -and $_.Chars -ge 120 -and $_.Chars -le 1200 } | Get-Random -Count ([Math]::Min($CalmSample, ($records | Where-Object { $_.Score -eq 0 }).Count)) -ErrorAction SilentlyContinue

# metadata json (no bodies) for everything scored > 0
$spicy | Select-Object Date,To,Subject,Chars,Score,Hits | ConvertTo-Json -Depth 3 |
    Set-Content -LiteralPath (Join-Path $OutDir 'candidates.json') -Encoding utf8

# write top spicy + calm sample as individual files for review
$i = 0
foreach ($r in ($spicy | Select-Object -First $TopSpicy)) {
    $i++
    $fn = Join-Path $spicyDir ("spicy-{0:D3}-score{1}.txt" -f $i, $r.Score)
    @("Date: $($r.Date)","To: $($r.To)","Subject: $($r.Subject)","Score: $($r.Score)","Hits: $($r.Hits)","----","$($r.Reply)") |
        Set-Content -LiteralPath $fn -Encoding utf8
}
$j = 0
foreach ($r in $calm) {
    $j++
    $fn = Join-Path $spicyDir ("calm-{0:D2}.txt" -f $j)
    @("Date: $($r.Date)","To: $($r.To)","Subject: $($r.Subject)","----","$($r.Reply)") |
        Set-Content -LiteralPath $fn -Encoding utf8
}

# summary
$summary = @()
$summary += "HARVEST SUMMARY  ($(Get-Date))"
$summary += "Scanned mail messages : $scanned of $total Sent items"
$summary += "Date range            : $minDate .. $maxDate"
$summary += "Scored > 0 (spicy)    : $($spicy.Count)"
$summary += "Top spicy written     : $([Math]::Min($TopSpicy,$spicy.Count))  -> $spicyDir"
$summary += "Calm samples written  : $j"
$summary += ""
$summary += "TOP 20 BY SCORE:"
foreach ($r in ($spicy | Select-Object -First 20)) {
    $summary += ("  [{0,3}] {1:yyyy-MM-dd}  {2}  | {3}" -f $r.Score, $r.Date, ($r.Subject -replace '\s+',' ').Substring(0,[Math]::Min(55,($r.Subject).Length)), $r.Hits)
}
$summary -join "`r`n" | Set-Content -LiteralPath (Join-Path $OutDir 'harvest-summary.txt') -Encoding utf8
$summary -join "`r`n" | Write-Host
