[CmdletBinding()]
param(
    [ValidatePattern('^[0-9a-fA-F]{7,40}$')]
    [string]$Commit
)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
$root = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
$repository = 'C1rdec/Poe-Lurker'
$appveyor = 'https://ci.appveyor.com/api'
$result = [ordered]@{ status = 'starting'; commit = $null; appVersion = $null; package = $null; signing = $null; draft = $null; receipt = $null }

function Get-GitHubJson([string]$Path) {
    $response = gh api $Path 2>&1
    if ($LASTEXITCODE -ne 0) {
        $detail = $response | Select-Object -Last 1
        throw "GitHub request failed for $Path. $detail"
    }

    $response | ConvertFrom-Json
}

function Save-Receipt {
    if ($result.receipt) {
        $temporaryReceipt = "$($result.receipt).tmp"
        $result | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $temporaryReceipt -Encoding utf8
        [IO.File]::Move($temporaryReceipt, $result.receipt, $true)
    }
}

function Start-AppVeyorBuild([string]$Slug) {
    $payload = @{ accountName = 'C1rdec'; projectSlug = $Slug; branch = 'main'; commitId = $result.commit }
    $build = Invoke-RestMethod -Uri "$appveyor/account/C1rdec/builds" -Method Post -Headers $headers `
        -ContentType 'application/json' -Body (ConvertTo-Json -InputObject $payload -Compress) -TimeoutSec 30

    if (!$build.buildId -or !$build.version -or $build.commitId -ne $result.commit) {
        throw "AppVeyor did not acknowledge the requested commit for $Slug. Check the project before starting another build."
    }

    [ordered]@{
        id = $build.buildId
        slug = $Slug
        version = $build.version
        status = $build.status
        url = "https://ci.appveyor.com/project/C1rdec/$Slug/build/$($build.version)"
    }
}

function Get-PackageBuild {
    $package = $result.package
    $projectUrl = "$appveyor/projects/C1rdec/$($package.slug)"
    try {
        $build = (Invoke-RestMethod -Uri "$projectUrl/build/$($package.version)" -Headers $headers -TimeoutSec 30).build
    } catch {
        if ($_.Exception.Response.StatusCode -ne [System.Net.HttpStatusCode]::NotFound) {
            throw
        }

        # AppVeyor can rename a queued build once it reads the project configuration.
        $history = Invoke-RestMethod -Uri "$projectUrl/history?recordsNumber=20" -Headers $headers -TimeoutSec 30
        $build = $history.builds | Where-Object buildId -eq $package.id | Select-Object -First 1
        if ($build.version -and $build.version -ne $package.version) {
            $build = (Invoke-RestMethod -Uri "$projectUrl/build/$($build.version)" -Headers $headers -TimeoutSec 30).build
        }
    }

    if ($build.buildId -ne $package.id -or $build.commitId -ne $result.commit) {
        throw "Could not verify AppVeyor build $($package.id) for commit $($result.commit)."
    }

    if ($package.version -ne $build.version -or $package.status -ne $build.status) {
        $package.version = $build.version
        $package.status = $build.status
        $package.url = "https://ci.appveyor.com/project/C1rdec/$($package.slug)/build/$($build.version)"
        Save-Receipt
    }

    $build
}

function Wait-ReleaseDraft([string]$BuildVersion, [string]$PackageName) {
    $deadline = [DateTimeOffset]::UtcNow.AddMinutes(5)
    do {
        $releases = Get-GitHubJson "repos/$repository/releases?per_page=30"
        $matches = @($releases | Where-Object { $_.draft -and ($_.name -eq $BuildVersion -or $_.tag_name -eq $BuildVersion) })
        if ($matches.Count -gt 1) {
            throw "More than one draft matches AppVeyor build $BuildVersion."
        }

        if ($matches.Count -eq 1) {
            $draft = $matches[0]
            $assets = @($draft.assets | Where-Object { $_.name -eq $PackageName -and $_.size -gt 0 })
            if ($assets.Count -eq 1) {
                $target = $draft.target_commitish
                if ($target -ne $result.commit) {
                    $target = (Get-GitHubJson "repos/$repository/commits/$([uri]::EscapeDataString($target))").sha
                }

                if ($target -ne $result.commit) {
                    throw "Draft $($draft.id) targets $target instead of $($result.commit)."
                }

                return [ordered]@{ id = $draft.id; url = $draft.html_url; asset = $assets[0].name }
            }
        }

        if ([DateTimeOffset]::UtcNow -ge $deadline) {
            throw "No unique draft with $PackageName appeared for AppVeyor build $BuildVersion within five minutes."
        }

        Start-Sleep -Seconds 30
    } while ($true)
}

try {
    $token = [Environment]::GetEnvironmentVariable('APPVEYOR_TOKEN', 'Machine')
    if (!$token) {
        $token = $env:APPVEYOR_TOKEN
    }
    if (!$token) {
        throw 'APPVEYOR_TOKEN is unavailable.'
    }
    $headers = @{ Authorization = "Bearer $token" }

    if ($Commit) {
        $comparison = Get-GitHubJson "repos/$repository/compare/$Commit...main"
        if ($comparison.status -notin 'identical', 'ahead') {
            throw "Commit $Commit must be on remote main before building a release."
        }
        $result.commit = $comparison.base_commit.sha
    } else {
        $result.commit = (Get-GitHubJson "repos/$repository/git/ref/heads/main").object.sha
    }

    if ($result.commit -notmatch '^[0-9a-f]{40}$') {
        throw 'Could not resolve the release commit on GitHub.'
    }

    $projectText = (git -C $root show "$($result.commit):src/PoeLurker.UI/PoeLurker.UI.csproj") -join "`n"
    if ($LASTEXITCODE -ne 0) {
        throw "The release commit is missing locally. Fetch $($result.commit) and retry."
    }
    $project = [xml]$projectText.TrimStart([char]0xFEFF)
    $result.appVersion = $project.SelectSingleNode('/Project/PropertyGroup/Version').InnerText
    if ([string]::IsNullOrWhiteSpace($result.appVersion)) {
        throw 'The release commit has no app version.'
    }

    $receiptFolder = Join-Path $root '.tmp/release-build'
    New-Item -ItemType Directory -Path $receiptFolder -Force | Out-Null
    $timestamp = [DateTimeOffset]::UtcNow.ToString('yyyyMMdd-HHmmss-fff')
    $result.receipt = Join-Path $receiptFolder "$timestamp-$($result.commit.Substring(0, 7)).json"
    Save-Receipt

    $result.package = Start-AppVeyorBuild 'poe-lurker'
    Save-Receipt
    $result.signing = Start-AppVeyorBuild 'poe-lurker-jto06'
    Save-Receipt

    do {
        $build = Get-PackageBuild
        if ($build.status -in 'success', 'failed', 'cancelled', 'canceled') {
            break
        }
        Start-Sleep -Seconds 30
    } while ($true)
    if ($build.status -ne 'success') {
        throw "The AppVeyor package build ended with status $($build.status)."
    }

    $packageName = "PoeLurker-$($result.appVersion)-full.nupkg"
    $artifacts = foreach ($job in $build.jobs) {
        foreach ($artifact in (Invoke-RestMethod -Uri "$appveyor/buildjobs/$($job.jobId)/artifacts" -Headers $headers -TimeoutSec 30)) {
            $artifact
        }
    }
    $fullPackages = @($artifacts | Where-Object { [IO.Path]::GetFileName($_.fileName) -eq $packageName -and $_.size -gt 0 })
    if ($fullPackages.Count -ne 1) {
        throw "The AppVeyor package build did not produce a unique $packageName artifact."
    }

    $result.package.artifact = $fullPackages[0].fileName
    Save-Receipt
    $result.draft = Wait-ReleaseDraft $build.version $packageName
    $result.status = 'success'
} catch {
    $result.status = 'failed'
    $result.error = ($_.Exception.Message -split '\r?\n', 2)[0]
}

Save-Receipt
$result | ConvertTo-Json -Depth 6 -Compress
if ($result.status -ne 'success') {
    exit 1
}
