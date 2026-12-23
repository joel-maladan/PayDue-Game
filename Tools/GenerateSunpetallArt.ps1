param([string]$Preview = "$PSScriptRoot/../Temp/Sunpetall")
$ErrorActionPreference = "Stop"
$env:NODE_PATH = "$env:TEMP/sunart/node_modules"
if (!(Test-Path "$env:NODE_PATH/pngjs")) {
    npm.cmd install --prefix "$env:TEMP/sunart" pngjs@7.0.0 --no-audit --no-fund
    if ($LASTEXITCODE) { throw "Cannot install pngjs" }
}
node "$PSScriptRoot/Sunpetall.cjs" $Preview
if ($LASTEXITCODE) { throw "Generation failed" }
