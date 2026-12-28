param([string]$ReleaseNotes, [string]$PreviousTag)

$ErrorActionPreference = 'Stop'
if ($ReleaseNotes) { $ReleaseNotes = (Resolve-Path -LiteralPath $ReleaseNotes).Path }
$stage = $null
Push-Location $PSScriptRoot
try {
    $project = ([xml](Get-Content src/Easydict/Easydict.csproj -Raw)).Project
    $appVersion = $project.PropertyGroup.Version
    if ($appVersion -notmatch '^\d+\.\d+\.\d+$') { throw '仅打包三段式正式版本号' }
    $tools = Get-Content .config/dotnet-tools.json -Raw | ConvertFrom-Json
    if ($tools.tools.vpk.version -ne ($project.ItemGroup.PackageReference | Where-Object Include -eq 'Velopack').Version) {
        throw 'Velopack 与 vpk 版本不一致'
    }
    $dotnet = 'dotnet'
    if (Test-Path -LiteralPath '.tools/dotnet/dotnet.exe') { $dotnet = './.tools/dotnet/dotnet.exe' }
    & $dotnet tool restore
    if ($LASTEXITCODE -ne 0) { throw '无法还原 vpk' }

    # Never package a previous preview, settings or an old release feed.
    $versionDir = Join-Path $PSScriptRoot "artifacts/v$appVersion"
    $stage = New-Item -ItemType Directory -Path (Join-Path $versionDir ("build-" + [guid]::NewGuid())) -Force
    $output = Join-Path $stage.FullName 'publish'
    $payload = Join-Path $stage.FullName 'payload'
    $packagesDir = Join-Path $stage.FullName 'packages'
    $notesPath = "docs/releases/v$appVersion.md"
    if (!$ReleaseNotes -and (Test-Path -LiteralPath $notesPath -PathType Leaf)) {
        $ReleaseNotes = (Resolve-Path -LiteralPath $notesPath).Path
    }
    if (!$ReleaseNotes -and $PreviousTag) {
        $ReleaseNotes = Join-Path $stage.FullName 'notes.md'
        ./scripts/Get-ReleaseNotes.ps1 -PreviousTag $PreviousTag -Tag "v$appVersion" |
            Set-Content -LiteralPath $ReleaseNotes -Encoding UTF8
    }
    $body = ''
    if ($ReleaseNotes) {
        $body = (Get-Content -LiteralPath $ReleaseNotes -Raw -Encoding UTF8)
        if ([string]::IsNullOrWhiteSpace($body)) { throw "更新说明为空，请检查 $ReleaseNotes" }
        $body = $body.Trim()
    }
    & $dotnet publish src/Easydict -c Release -r win-x64 --self-contained true `
        -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
        -p:EnableCompressionInSingleFile=true -p:DebugType=None -o $output
    if ($LASTEXITCODE -ne 0) { throw '发布失败' }
    $assets = Get-Content src/Easydict/obj/project.assets.json -Raw | ConvertFrom-Json
    $packages = $assets.project.restore.packagesPath
    $dependencies = $assets.project.frameworks.PSObject.Properties.Value.downloadDependencies
    New-Item -ItemType Directory -Path (Join-Path $payload 'docs/images') -Force | Out-Null
    Copy-Item -LiteralPath (Join-Path $output 'Easydict.exe') -Destination $payload
    foreach ($id in 'Microsoft.NETCore.App.Runtime.win-x64', 'Microsoft.WindowsDesktop.App.Runtime.win-x64') {
        $dependency = $dependencies | Where-Object { $_.name -eq $id } | Select-Object -First 1
        if (!$dependency) { throw "缺少运行时版本信息 $id" }
        $version = ($dependency.version -split ',')[0].Trim('[', ' ')
        $path = Join-Path $packages "$id/$version"
        foreach ($license in Get-ChildItem -LiteralPath $path -File | Where-Object { $_.Name -like 'LICENSE*' -or $_.Name -like '*NOTICES*' }) {
            $name = "$id-$($license.Name)"
            Copy-Item -LiteralPath $license.FullName -Destination (Join-Path $payload $name)
        }
    }
    # Both READMEs use local links and images. Keep the relative paths in the ZIP.
    $docs = @('LICENSE', 'README.md', 'README_EN.md', 'docs/port.md', 'docs/Velopack-LICENSE.txt',
        'docs/images/logo.png', 'docs/images/query.png', 'docs/images/settings.png',
        'docs/images/license.svg', 'docs/images/windows.svg')
    foreach ($name in $docs) {
        Copy-Item -LiteralPath $name -Destination (Join-Path $payload $name)
    }

    # The default install directory is %LOCALAPPDATA%\<packId>. Keep it separate from settings.
    $packId = 'Easydict.Windows'
    $extra = @()
    if ($ReleaseNotes) { $extra = @('--releaseNotes', $ReleaseNotes) }
    & $dotnet tool run vpk -- pack --packId $packId --packVersion $appVersion --packDir $payload `
        --mainExe Easydict.exe --packTitle Easydict-for-windows --packAuthors lilin-izumi `
        --runtime win-x64 --channel win --delta None --icon src/Easydict/Resources/App.ico `
        --outputDir $packagesDir @extra
    if ($LASTEXITCODE -ne 0) { throw 'Velopack 打包失败' }

    $index = 'releases.win.json'
    $feed = Get-Content -LiteralPath (Join-Path $packagesDir $index) -Raw -Encoding UTF8 | ConvertFrom-Json
    $package = "$packId-$appVersion-full.nupkg"
    if ($feed.Assets.Count -ne 1 -or $feed.Assets[0].FileName -cne $package -or
        $feed.Assets[0].SHA256 -cne (Get-FileHash -LiteralPath (Join-Path $packagesDir $package) -Algorithm SHA256).Hash) {
        throw '更新索引与完整更新包不匹配'
    }
    $release = Join-Path $versionDir 'release'
    New-Item -ItemType Directory -Path $release -Force | Out-Null
    $prefix = "Easydict-for-windows-v$appVersion-x64"
    $downloads = @{
        "$packId-win-Setup.exe" = "$prefix-Setup.exe"
        "$packId-win-Portable.zip" = "$prefix-Portable.zip"
        $package = $package
        $index = $index
    }
    foreach ($name in $downloads.Keys) {
        Copy-Item -LiteralPath (Join-Path $packagesDir $name) -Destination (Join-Path $release $downloads[$name])
    }

    $baseUrl = "https://github.com/lilin-izumi/Easydict-for-windows/releases/download/v$appVersion"
    $summary = "Windows x64 · [安装版]($baseUrl/$prefix-Setup.exe) · [便携版 ZIP]($baseUrl/$prefix-Portable.zip)"
    if ($body) { $summary += "`n`n" + $body }
    Set-Content -LiteralPath (Join-Path $versionDir 'release.md') -Value $summary -Encoding UTF8
    Write-Output "本地打包完成，GitHub Release v$appVersion 的四个附件位于 $release"
}
finally {
    if ($stage -and $stage.Parent.FullName -eq [IO.Path]::GetFullPath($versionDir) -and
        $stage.Name -match '^build-[0-9a-f-]{36}$') {
        Remove-Item -LiteralPath $stage.FullName -Force -Recurse
    }
    Pop-Location
}
