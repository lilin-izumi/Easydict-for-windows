# Run with PowerShell 7.4+. All GitHub and Git operations here are read-only.
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
$repo = 'lilin-izumi/Easydict-for-windows'
Push-Location -LiteralPath (Join-Path $PSScriptRoot '../../../..')
try {
    $version = ([xml](Get-Content -LiteralPath src/Easydict/Easydict.csproj -Raw)).Project.PropertyGroup.Version
    $head = git rev-parse --verify HEAD
    $branch = git branch --show-current
    $dirty = @(git status --porcelain --untracked-files=normal).Count
    $main = gh api "repos/$repo/commits/main" --jq .sha
    if ($main -cnotmatch '^[0-9a-f]{40}$') { throw '无法核对远端 main。' }
    "工作区版本 v$version · 待提交路径 $dirty"
    "本地 $branch  $head"
    "远端 main  $main"
    if ($dirty -or $head -ne $main) { '本地预览与 Actions 使用的远端源码可能不同。' }

    $previous = ./scripts/Get-LatestReleaseTag.ps1 -Repository $repo
    $range = $head
    if ($previous) {
        $base = gh api "repos/$repo/commits/$previous" --jq .sha
        # These Git probes use a non-zero exit code to indicate missing history.
        $PSNativeCommandUseErrorActionPreference = $false
        $local = git rev-parse --verify --quiet "refs/tags/$previous^{commit}"
        if ($LASTEXITCODE -ne 0) { throw "本地缺少正式版标签 $previous，请先获取此标签。" }
        if (!$base -or $local -ne $base) { throw "请核对本地 $previous 标签和 GitHub 上的提交。" }
        git merge-base --is-ancestor $base $head
        if ($LASTEXITCODE -ne 0) { throw "当前分支缺少 $previous 的历史。" }
        $PSNativeCommandUseErrorActionPreference = $true
        $range = "$base..$head"
        "上次正式版 $previous  $base"
    } else {
        '首次正式发布，检查当前功能，忽略预览标签。'
    }

    # Match by commit, not merge date. Keep direct commits, including non-conventional titles.
    $merges = @{}
    gh api "repos/$repo/pulls?state=closed&base=main&per_page=100" --paginate `
        --jq '.[] | select(.merged_at != null) | [.merge_commit_sha, .number, .user.login] | @tsv' |
        ForEach-Object {
            $sha, $number, $author = $_ -split "`t"
            $merges[$sha] = "PR #$number @$author · "
        }
    $format = '%H%x1f%s%x1f%(trailers:key=Release-Note,valueonly,unfold,separator=%x20)'
    git log --reverse "--format=$format" $range -- | ForEach-Object {
        $sha, $title, $note = $_ -split [char]31, 3
        "$($sha.Substring(0, 9)) $($merges[$sha])$title"
        if ($note) { "  Release-Note: $note" }
    }
} finally {
    Pop-Location
}
