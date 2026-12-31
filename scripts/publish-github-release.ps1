param([string]$Repository = 'dyou-hub/mimi_toolbox', [string]$AssetsFile = '', [string]$Title = '', [string]$NotesFile = '')
$ErrorActionPreference = 'Stop'
$taskRoot = Split-Path -Parent $PSScriptRoot
if (!$AssetsFile) { $AssetsFile = Join-Path $taskRoot 'release/github-assets.json' }
if ($Repository -notmatch '^[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+$') { throw 'Invalid GitHub repository.' }
$manifest = [IO.File]::ReadAllText($AssetsFile) | ConvertFrom-Json
if (!$Title) { $Title = "Mini_toolbox $($manifest.tag) - GitHub updates and icons" }
$releaseNotes = "Native toolbox with manual version checks, opt-in automatic updates, host-managed tool updates, and four icon families.`n`nAssets: Mini_toolbox (standalone), NearDesk (standalone), DiskMonitor (standalone), BlackSharkCooler (update-only; requires its existing Python and sensor environment).`n`nAll downloads are verified against the per-application feeds in updates/. Personal data and third-party sensor binaries are excluded. Source and setup: README.md."
if ($NotesFile) { $releaseNotes = [IO.File]::ReadAllText([IO.Path]::GetFullPath($NotesFile)) }
if ($manifest.tag -notmatch '^v[0-9]+\.[0-9]+\.[0-9]+$') { throw 'Invalid release tag.' }
foreach ($asset in $manifest.assets) {
    if (!(Test-Path -LiteralPath $asset.file)) { throw "Missing asset: $($asset.name)" }
    if ((Get-Item -LiteralPath $asset.file).Length -ne $asset.sizeBytes -or (Get-FileHash -LiteralPath $asset.file -Algorithm SHA256).Hash.ToLowerInvariant() -ne $asset.sha256) { throw "Asset differs from its published feed: $($asset.name)" }
}
$head = (& git -C $taskRoot rev-parse HEAD).Trim()
if ($LASTEXITCODE -ne 0) { throw 'No local Git commit.' }
if (@(& git -C $taskRoot status --porcelain).Count -gt 0) { throw 'Commit source and update feeds before publishing.' }
$env:GIT_TERMINAL_PROMPT = '0'; $env:GCM_INTERACTIVE = 'never'
$manager = Join-Path ${env:ProgramFiles} 'Git/mingw64/bin/git-credential-manager.exe'
if (!(Test-Path -LiteralPath $manager)) { throw 'This publisher requires an existing Git Credential Manager GitHub login.' }
$owner = $Repository.Split('/')[0]
$credentialLines = "protocol=https`nhost=github.com`nusername=$owner`n`n" | & $manager get
if ($LASTEXITCODE -ne 0) { throw 'Cannot access GitHub authentication.' }
$credentials = @{}
foreach ($line in $credentialLines) { $separator=$line.IndexOf('='); if ($separator -gt 0) { $credentials[$line.Substring(0,$separator)]=$line.Substring($separator+1) } }
if (!$credentials['password']) { throw 'GitHub authentication is unavailable.' }
$headers = @{ Authorization='Bearer '+$credentials['password']; Accept='application/vnd.github+json'; 'User-Agent'='MiniToolbox-Release'; 'X-GitHub-Api-Version'='2022-11-28' }
$api = "https://api.github.com/repos/$Repository"
try {
    $branch = Invoke-RestMethod -Uri "$api/branches/main" -Headers $headers
    if ($branch.commit.sha -ne $head) { throw 'Push the reviewed local main before creating a release.' }
    $release = $null
    try { $release=Invoke-RestMethod -Uri "$api/releases/tags/$($manifest.tag)" -Headers $headers }
    catch { if ([int]$_.Exception.Response.StatusCode -ne 404) { throw 'Could not inspect release state.' } }
    if (!$release) {
        $body = @{ tag_name=$manifest.tag; target_commitish=$head; name=$Title; draft=$true; prerelease=$false; body=$releaseNotes } | ConvertTo-Json
        $release = Invoke-RestMethod -Method Post -Uri "$api/releases" -Headers $headers -ContentType 'application/json; charset=utf-8' -Body ([Text.Encoding]::UTF8.GetBytes($body))
    }
    if ($release.draft -and $release.target_commitish -ne $head) {
        $targetBody = @{ target_commitish=$head } | ConvertTo-Json
        $release = Invoke-RestMethod -Method Patch -Uri "$api/releases/$($release.id)" -Headers $headers -ContentType 'application/json' -Body $targetBody
    }
    if ($release.target_commitish -ne $head -and $release.target_commitish -ne 'main') { throw 'Existing release targets a different commit; it will not be replaced.' }
    $tagRef = $null
    try { $tagRef = Invoke-RestMethod -Uri "$api/git/ref/tags/$($manifest.tag)" -Headers $headers }
    catch { if (!$release.draft -or [int]$_.Exception.Response.StatusCode -ne 404) { throw 'Could not verify the existing release tag.' } }
    if ($tagRef) {
        $tagCommit = $tagRef.object
        if ($tagCommit.type -eq 'tag') { $tagCommit = (Invoke-RestMethod -Uri "$api/git/tags/$($tagCommit.sha)" -Headers $headers).object }
        if ($tagCommit.sha -ne $head) { throw 'Existing tag does not identify the reviewed source commit.' }
    }
    foreach ($asset in $manifest.assets) {
        $existing = @($release.assets | Where-Object name -eq $asset.name)
        if ($existing.Count) {
            if ($existing[0].size -ne $asset.sizeBytes -or $existing[0].digest -ne ('sha256:'+$asset.sha256)) { throw "Refusing to replace a different existing asset: $($asset.name)" }
            Write-Host "Verified existing asset: $($asset.name)"
            continue
        }
        $uploadBase = $release.upload_url -replace '\{.*$',''
        $uri = $uploadBase + '?name=' + [Uri]::EscapeDataString($asset.name)
        $uploaded = Invoke-RestMethod -Method Post -Uri $uri -Headers $headers -ContentType 'application/zip' -InFile $asset.file
        if ($uploaded.size -ne $asset.sizeBytes) { throw 'Uploaded size mismatch.' }
        if ($uploaded.digest -and $uploaded.digest -ne ('sha256:'+$asset.sha256)) { throw 'Uploaded digest mismatch.' }
        Write-Host "Uploaded: $($asset.name) ($($uploaded.size) bytes)"
    }
    if ($release.draft) {
        $release = Invoke-RestMethod -Method Patch -Uri "$api/releases/$($release.id)" -Headers $headers -ContentType 'application/json' -Body '{"draft":false,"make_latest":"true"}'
    }
    Write-Host "Published: $($release.html_url)"
} finally { $credentials.Clear();$headers.Clear();$credentialLines=$null }
