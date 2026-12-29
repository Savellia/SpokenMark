param([switch]$Tests,[switch]$Vectors,[switch]$Stage)
$ErrorActionPreference='Stop'
$root=(Resolve-Path "$PSScriptRoot/../..").Path
Set-Location $root
$ErrorActionPreference='Stop'
$vs=& "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe" -latest -products '*' -requires Microsoft.Component.MSBuild -property installationPath
if(!$vs){throw 'MSBuild / Roslyn missing'}
$compiler=Join-Path $vs 'MSBuild\Current\Bin\Roslyn\csc.exe'
$f="$env:windir\Microsoft.NET\Framework64\v4.0.30319"
$src="work\mcp"
$out="outputs"
if($Stage){$out="work\mcp\stage";New-Item $out -Type Directory -Force|Out-Null}
if($Tests){$out="work\mcp\testbin";New-Item $out -Type Directory -Force|Out-Null}
$flags=@('/nologo','/platform:x64','/optimize+','/codepage:65001','/r:System.Web.Extensions.dll','/r:System.Security.dll')
if($Tests){$flags+='/define:TEST'}
& $compiler /deterministic+ "/pathmap:$pwd=." @flags /target:exe "/out:$out\SpokenMark-MCP.exe" work\Version.cs work\UserData.cs work\MeetingVault.cs $src\Archive.cs $src\Server.cs $src\Tools.cs $src\FullText.cs $src\Semantic.cs $src\Index.cs
if($LASTEXITCODE){throw 'Serveur'}
if(Test-Path "$src\Panel.cs"){
 $c="work\core\lib\netstandard2.0\NAudio.Core.dll"
 $w="work\wasapi\lib\netstandard2.0\NAudio.Wasapi.dll"
 & $compiler /deterministic+ "/pathmap:$pwd=." @flags /target:winexe /win32icon:work\SpokenMark.ico /resource:work\SpokenMark.ico,SpokenMark.ico "/out:$out\SpokenMark-Search.exe" /r:$f\netstandard.dll /r:$c /r:$w "/resource:$c,NAudio.Core" "/resource:$w,NAudio.Wasapi" /resource:work\License.txt,NAudio.License work\Version.cs work\UserData.cs work\MeetingVault.cs work\Ui.cs $src\Panel.cs $src\Remote.cs $src\Archive.cs $src\Index.cs work\AudioFiles.cs work\FlacWaveStream.cs
 if($LASTEXITCODE){throw 'Client'}
}
if($Vectors){
 $dest=New-Item -ItemType Directory -Force "$out\MCP"
 $info=(Get-Item "$out\SpokenMark-MCP.exe").VersionInfo
 if($info.ProductName -cne 'SpokenMark' -or $info.ProductVersion -notmatch '^\d+\.\d+\.\d+$' -or
    $info.FileVersion -cne ($info.ProductVersion+'.0')){throw 'Inconsistent vector helper version'}
 $numeric=$info.FileVersion.Replace('.',',')
 @"
#include <winver.h>
1 VERSIONINFO
 FILEVERSION $numeric
 PRODUCTVERSION $numeric
 FILEOS VOS_NT_WINDOWS32
 FILETYPE VFT_APP
BEGIN
 BLOCK "StringFileInfo"
 BEGIN
  BLOCK "040904b0"
  BEGIN
   VALUE "CompanyName", "SpokenMark contributors\0"
   VALUE "FileDescription", "SpokenMark semantic search\0"
   VALUE "FileVersion", "$($info.FileVersion)\0"
   VALUE "OriginalFilename", "SpokenMark-Vectors.exe\0"
   VALUE "ProductName", "SpokenMark\0"
   VALUE "ProductVersion", "$($info.ProductVersion)\0"
  END
 END
 BLOCK "VarFileInfo"
 BEGIN
  VALUE "Translation", 0x409, 1200
 END
END
"@ | Set-Content -LiteralPath "$src\Vectors.rc" -Encoding ascii
 & .\work\mcp\compile.cmd
 if($LASTEXITCODE){throw 'Encodage'}
 $native=(Get-Item "$src\SpokenMark-Vectors.exe").VersionInfo
 if($native.ProductName -cne $info.ProductName -or $native.ProductVersion -cne $info.ProductVersion -or
    $native.FileVersion -cne $info.FileVersion){throw 'Missing native version resource'}
 Copy-Item work\mcp\SpokenMark-Vectors.exe,work\mcp\minilm\model_quantized.onnx,work\mcp\vocab.bin,work\mcp\LICENSE-onnxruntime.txt,work\mcp\minilm\LICENSE-MiniLM.txt $dest -Force
}
