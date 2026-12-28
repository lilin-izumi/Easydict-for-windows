param([Parameter(Mandatory)][string]$Repository)

$ErrorActionPreference = 'Stop'
$json = gh release list --repo $Repository --exclude-drafts --exclude-pre-releases `
    --limit 100 --json tagName,isLatest
if ($LASTEXITCODE -ne 0 -or !$json) { throw '无法读取 GitHub 正式版列表。' }

# An empty list confirms the first release. A missing Latest in a non-empty page does not.
$releases = ConvertFrom-Json -InputObject ($json -join "`n") -NoEnumerate
if ($releases -isnot [array]) { throw 'GitHub 正式版列表格式异常。' }
if ($releases.Count -eq 0) { return }
$latest = @($releases | Where-Object isLatest)
if ($latest.Count -ne 1 -or $latest[0].tagName -cnotmatch '^v[0-9]+\.[0-9]+\.[0-9]+\z') {
    throw '无法确定 Latest 正式版，请检查 GitHub Release 和版本标签。'
}
$latest[0].tagName
