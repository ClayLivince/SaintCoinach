# Run from an x64 MSVC developer shell with Rust 2024 installed.
param([string]$Compiler = 'rustc')
$ErrorActionPreference = 'Stop'
$rlib = Join-Path $env:TEMP ("libsc_luadec_" + [guid]::NewGuid().ToString("N") + ".rlib")
try {
    & $Compiler --edition=2024 -O -C target-feature=+crt-static --crate-type=rlib --crate-name luadec "$PSScriptRoot/lib.rs" -o $rlib
    if ($LASTEXITCODE) { throw "Could not build luadec" }
    & $Compiler --edition=2024 -O --extern "luadec=$rlib" "$PSScriptRoot/main.rs" -C target-feature=+crt-static -C strip=symbols -o "$PSScriptRoot/../x64/ScLua.exe"
    if ($LASTEXITCODE) { throw "Could not link ScLua" }
} finally {
    if (Test-Path -LiteralPath $rlib) { Remove-Item -LiteralPath $rlib }
}
