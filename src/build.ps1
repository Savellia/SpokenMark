$ErrorActionPreference='Stop'
$vs=& "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe" -latest -products '*' -requires Microsoft.Component.MSBuild -property installationPath
if(!$vs){throw 'MSBuild / Roslyn missing'}
$compiler=Join-Path $vs 'MSBuild\Current\Bin\Roslyn\csc.exe'
$f="$env:windir\Microsoft.NET\Framework64\v4.0.30319"
$c="work\core\lib\netstandard2.0\NAudio.Core.dll"
$w="work\wasapi\lib\netstandard2.0\NAudio.Wasapi.dll"
& $compiler /deterministic+ "/pathmap:$pwd=." /nologo /target:winexe /win32icon:work\SpokenMark.ico /resource:work\SpokenMark.ico,SpokenMark.ico /optimize+ /codepage:65001 /out:outputs\SpokenMark.exe /r:$f\netstandard.dll /r:$c /r:$w "/resource:$c,NAudio.Core" "/resource:$w,NAudio.Wasapi" /resource:work\License.txt,NAudio.License /r:System.Security.dll /r:System.IO.Compression.dll work\Version.cs work\UserData.cs work\MeetingVault.cs work\StoragePolicy.cs work\PrivacyWindow.cs work\Ui.cs work\SpokenMark.cs work\AppAudio.cs work\Scope.cs work\Speech.cs work\PlaybackCue.cs work\Updates.cs work\Jobs.cs work\AudioFiles.cs work\FlacWaveStream.cs work\Engine.cs work\SessionProbe.cs /r:System.Web.Extensions.dll /r:System.Runtime.Serialization.dll work\ChromePipe.cs work\WebButtons.cs work\CallBrowser.cs work\MeetingMic.cs work\MeetingControls.cs work\ChromeMeetSetup.cs /r:$f\WPF\UIAutomationClient.dll /r:$f\WPF\UIAutomationTypes.dll /r:$f\WPF\WindowsBase.dll
if($LASTEXITCODE){throw "Compilation du moniteur"}
