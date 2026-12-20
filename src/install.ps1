$ErrorActionPreference='Stop'
$vs=& "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe" -latest -products '*' -requires Microsoft.Component.MSBuild -property installationPath
if(!$vs){throw 'MSBuild / Roslyn missing'}
$compiler=Join-Path $vs 'MSBuild\Current\Bin\Roslyn\csc.exe'
& $compiler /deterministic+ "/pathmap:$pwd=." /nologo /target:winexe /win32icon:work\SpokenMark.ico /resource:work\SpokenMark.ico,SpokenMark.ico /optimize+ /codepage:65001 /out:outputs\SpokenMark-Install.exe /r:System.Web.Extensions.dll /r:Microsoft.CSharp.dll work\Version.cs work\UserData.cs work\Ui.cs work\Install.cs
if($LASTEXITCODE){throw "Installer build failed"}
