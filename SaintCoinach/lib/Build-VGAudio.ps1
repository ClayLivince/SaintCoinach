# Input: local Thealexbarney/VGAudio checkout 9d8f6ea04c83cccccb3dd7851a631bbd53a8dbbe.
param([Parameter(Mandatory)][string]$Source)
$ErrorActionPreference = 'Stop'
$stage = Join-Path ([IO.Path]::GetTempPath()) ('sc-vgaudio-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $stage | Out-Null
Copy-Item -LiteralPath (Join-Path $Source 'src/VGAudio') -Destination "$stage/src" -Recurse
$file = Join-Path $stage 'src/Utilities/ArrayUnpacker.cs'
$code = [IO.File]::ReadAllText($file)
# DeflateStream.Read can complete before the entire table has been inflated.
[IO.File]::WriteAllText($file,$code.Replace('deflate.Read(inflatedBytes, 0, length);','deflate.ReadExactly(inflatedBytes);'))
Set-Content -LiteralPath "$stage/VGAudio.csproj" -Value '<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <Authors>Alex Barney</Authors>
    <Version>2.2.1-sc</Version>
    <DefaultItemExcludes>$(DefaultItemExcludes);src/bin/**;src/obj/**</DefaultItemExcludes>
  </PropertyGroup>
</Project>'
dotnet build "$stage/VGAudio.csproj" -c Release -p:NuGetAudit=false -v:q
if ($LASTEXITCODE) { throw 'VGAudio build failed' }
Copy-Item -LiteralPath "$stage/bin/Release/net10.0/VGAudio.dll" -Destination "$PSScriptRoot/VGAudio.dll" -Force
