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
 & .\work\mcp\compile.cmd
 if($LASTEXITCODE){throw 'Encodage'}
 Copy-Item work\mcp\SpokenMark-Vectors.exe,work\mcp\minilm\model_quantized.onnx,work\mcp\vocab.bin,work\mcp\LICENSE-onnxruntime.txt,work\mcp\minilm\LICENSE-MiniLM.txt $dest -Force
}
