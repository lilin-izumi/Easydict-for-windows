$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    # Keep the installed/running preview usable until the next one has been verified.
    $appVersion = ([xml](Get-Content src/Easydict/Easydict.csproj -Raw)).Project.PropertyGroup.Version
    $output = Join-Path $PSScriptRoot "artifacts/v$appVersion/win-x64"
    dotnet publish src/Easydict -c Release -r win-x64 --self-contained true `
        -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
        -p:EnableCompressionInSingleFile=true -p:DebugType=None -o $output
    if ($LASTEXITCODE -ne 0) { throw '发布失败' }
    $assets = Get-Content src/Easydict/obj/project.assets.json -Raw | ConvertFrom-Json
    $packages = $assets.project.restore.packagesPath
    $dependencies = $assets.project.frameworks.PSObject.Properties.Value.downloadDependencies
    $files = @('Easydict.exe')
    foreach ($id in 'Microsoft.NETCore.App.Runtime.win-x64', 'Microsoft.WindowsDesktop.App.Runtime.win-x64') {
        $dependency = $dependencies | Where-Object { $_.name -eq $id } | Select-Object -First 1
        if (!$dependency) { throw "缺少运行时版本信息 $id" }
        $version = ($dependency.version -split ',')[0].Trim('[', ' ')
        $path = Join-Path $packages "$id/$version"
        foreach ($license in Get-ChildItem -LiteralPath $path -File | Where-Object { $_.Name -like 'LICENSE*' -or $_.Name -like '*NOTICES*' }) {
            $name = "$id-$($license.Name)"
            Copy-Item -LiteralPath $license.FullName -Destination (Join-Path $output $name)
            $files += $name
        }
    }
    # Both READMEs use local links and images. Keep the relative paths in the ZIP.
    $docs = @('LICENSE', 'README.md', 'README_EN.md', 'docs/port.md',
        'docs/images/logo.png', 'docs/images/query.png', 'docs/images/settings.png',
        'docs/images/license.svg', 'docs/images/windows.svg')
    New-Item -ItemType Directory -Path (Join-Path $output 'docs/images') -Force | Out-Null
    foreach ($name in $docs) {
        Copy-Item -LiteralPath $name -Destination (Join-Path $output $name)
    }

    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $package = Join-Path $PSScriptRoot "artifacts/Easydict-for-windows-v$appVersion-x64.zip"
    $temporary = "$package.$([guid]::NewGuid()).tmp"
    $zip = [IO.Compression.ZipFile]::Open($temporary, [IO.Compression.ZipArchiveMode]::Create)
    try {
        foreach ($name in ($files + $docs)) {
            [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, (Join-Path $output $name), $name) | Out-Null
        }
    }
    finally { $zip.Dispose() }
    Move-Item -LiteralPath $temporary -Destination $package -Force
}
finally {
    Pop-Location
}
