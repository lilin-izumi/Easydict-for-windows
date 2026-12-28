param(
    [Parameter(Mandatory)][ValidatePattern('^v\d+\.\d+\.\d+$')][string]$PreviousTag,
    [Parameter(Mandatory)][ValidatePattern('^v\d+\.\d+\.\d+$')][string]$Tag
)

$ErrorActionPreference = 'Stop'
$base = "refs/tags/$PreviousTag"
git merge-base --is-ancestor $base HEAD
if ($LASTEXITCODE -ne 0) { throw "当前提交未包含 $PreviousTag 的历史，请检查发布分支和标签。" }

# Only use titles and the optional public Release-Note trailer, never the full commit body.
$format = '%s%x1f%(trailers:key=Release-Note,valueonly,unfold,separator=%x20)'
$commits = git log --no-merges --reverse "--format=$format" "$base..HEAD" --
if ($LASTEXITCODE -ne 0) { throw "无法读取 $PreviousTag 之后的提交。" }

$groups = [ordered]@{ '新增功能' = @(); '改进' = @(); '问题修复' = @() }
foreach ($commit in $commits) {
    $subject, $note = $commit -split [char]31, 2
    if ($subject -notmatch '^(feat|perf|fix)(?:\([^)]+\))?!?:\s+(.+)$') { continue }
    $group = switch ($Matches[1]) {
        'feat' { '新增功能' }
        'perf' { '改进' }
        'fix'  { '问题修复' }
    }
    if ([string]::IsNullOrWhiteSpace($note)) { $note = $Matches[2] }
    $note = $note.Trim()
    if ($note -eq 'none' -or $groups[$group] -contains $note) { continue }
    $groups[$group] += $note
}

foreach ($group in $groups.Keys) {
    if (!$groups[$group].Count) { continue }
    "## $group"
    ''
    foreach ($note in $groups[$group]) { "- $note" }
    ''
}
"[完整变更记录](https://github.com/lilin-izumi/Easydict-for-windows/compare/$PreviousTag...$Tag)"
