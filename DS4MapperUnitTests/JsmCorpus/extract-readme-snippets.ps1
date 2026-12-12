# Extracts every fenced code block of the JoyShockMapper README into
# readme-snippets\NN_sSECTION.txt (one file per block, README order).
#
#   NN       block number in the README, two digits
#   SECTION  the number of the nearest preceding numbered heading ("1.2"),
#            or 0 when the block is not under a numbered heading
#
# Block content is copied byte for byte (lines joined with LF, a final LF), so
# it is real README text and not a paraphrase. A fence follows the CommonMark
# rule that matters here: an opening fence is a line of 3 or more backticks
# followed by an info string that contains no backtick. That rule is what
# keeps inline code such as ```NO_GYRO_BUTTON``` on a line of its own from
# being mistaken for a fence.
#
# Usage:
#   powershell -File extract-readme-snippets.ps1 -ReadmePath C:\path\README.md
#
# Provenance of the checked in snippets: see README.md in this folder.

param(
    [Parameter(Mandatory = $true)][string]$ReadmePath,
    [string]$OutputDirectory = ''
)

if (-not $OutputDirectory) {
    $root = $PSScriptRoot
    if (-not $root) { $root = Split-Path -Parent $MyInvocation.MyCommand.Path }
    $OutputDirectory = Join-Path $root 'readme-snippets'
}

$utf8 = New-Object System.Text.UTF8Encoding($false)
$lines = [System.IO.File]::ReadAllText($ReadmePath, $utf8) -split "`r?`n"

if (Test-Path $OutputDirectory) { Remove-Item -Recurse -Force $OutputDirectory }
New-Item -ItemType Directory -Force $OutputDirectory | Out-Null

$section = '0'
$blockSection = '0'
$inside = $false
$fenceLength = 0
$buffer = New-Object System.Collections.Generic.List[string]
$count = 0

foreach ($line in $lines) {
    if (-not $inside) {
        if ($line -match '^#{1,6}\s+(\d+(?:\.\d+)*)\.?\s') { $section = $Matches[1] }
        elseif ($line -match '^#{1,6}\s+') { $section = '0' }

        if ($line -match '^ {0,3}(`{3,})([^`]*)$') {
            $inside = $true
            $fenceLength = $Matches[1].Length
            $blockSection = $section
            $buffer.Clear()
        }
    }
    else {
        if ($line -match '^ {0,3}(`{3,})\s*$' -and $Matches[1].Length -ge $fenceLength) {
            $count++
            $name = ('{0:00}_s{1}.txt' -f $count, $blockSection)
            $text = ($buffer -join "`n") + "`n"
            [System.IO.File]::WriteAllText((Join-Path $OutputDirectory $name), $text, $utf8)
            $inside = $false
        }
        else {
            $buffer.Add($line)
        }
    }
}

if ($inside) { throw 'The README ends inside a fenced block.' }
Write-Output "Wrote $count snippets to $OutputDirectory"
