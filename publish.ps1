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
    foreach ($name in 'LICENSE', 'README.md') {
        Copy-Item -LiteralPath $name -Destination $output
        $files += $name
    }
    $entries = $files | ForEach-Object { Join-Path $output $_ }
    Compress-Archive -LiteralPath $entries -DestinationPath "artifacts/Easydict-for-windows-v$appVersion-x64.zip" -Force
}
finally {
    Pop-Location
}
