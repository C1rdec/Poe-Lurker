# Mirrors .github/skills (Copilot, canonical) to .agents/skills (Codex).
# Usage: .github/scripts/sync-skills.ps1 [-Check]
# -Check reports drift and exits 1 without copying.
param([switch]$Check)

$root = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
$source = Join-Path $root '.github\skills'
$target = Join-Path $root '.agents\skills'

if ($Check) {
    git -C $root --no-pager diff --no-index --stat -- $source $target
    if ($LASTEXITCODE -ne 0) {
        Write-Error '.agents/skills is out of sync. Run .github/scripts/sync-skills.ps1.'
        exit 1
    }

    exit 0
}

robocopy $source $target /MIR /NJH /NJS /NP | Out-Null
if ($LASTEXITCODE -ge 8) {
    Write-Error "robocopy failed with exit code $LASTEXITCODE."
    exit $LASTEXITCODE
}

exit 0
