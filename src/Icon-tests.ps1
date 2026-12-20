param([string]$Monitor='outputs\SpokenMark.exe',[string]$Client='outputs\SpokenMark-Search.exe')
$ErrorActionPreference='Stop'
$paths=@((Resolve-Path -LiteralPath $Monitor).Path,(Resolve-Path -LiteralPath $Client).Path)
$target='work\audit\icons-'+[Guid]::NewGuid().ToString('N').Substring(0,8)
$base=(New-Item $target -ItemType Directory -Force).FullName
$case=(New-Item -Path "$base\fixtures\Teams_2026-12-18_09-10-11-222" -ItemType Directory -Force).FullName
Set-Content "$case\transcript.txt" -Value '00:00:02   Moi   Essai local du lecteur.'
$wav=[IO.BinaryWriter]::new([IO.File]::Create("$case\mix.wav"))
try{
 foreach($item in @('RIFF',32036,'WAVEfmt ',16,[short]1,[short]1,16000,32000,[short]2,[short]16,'data',32000)){
  if($item -is [string]){$wav.Write([Text.Encoding]::ASCII.GetBytes($item))}else{$wav.Write($item)}
 }
 $wav.Write([byte[]]::new(32000))
}finally{$wav.Dispose()}
.\work\mcp\build.ps1 -Tests
Copy-Item work\mcp\testbin\SpokenMark-MCP.exe,work\mcp\testbin\SpokenMark-Search.exe $base
$root='Path.Combine(UserData.Root,"Audio")'
$testRoot='Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"fixtures")'
$app=(Get-Content work\SpokenMark.cs -Raw).Replace($root,$testRoot).Replace('timer.Start();','timer.Stop();').Replace('tray.Visible=true;','tray.Visible=false;').Replace('Speech.Resume();','')
$jobs=(Get-Content work\Jobs.cs -Raw).Replace($root,$testRoot)
if(!$jobs.Contains($testRoot) -or !$app.Contains($testRoot) -or $app.Contains('timer.Start();')){throw 'Isolation des tests'}
Set-Content "$base\SpokenMark.cs" -Value $app -Encoding utf8
Set-Content "$base\Jobs.cs" -Value $jobs -Encoding utf8
$compile=(Get-Content work\build.ps1 -Raw).Replace('outputs\SpokenMark.exe',"$target\Icons.exe").Replace('work\SpokenMark.cs',"$target\SpokenMark.cs").Replace('work\Jobs.cs',"$target\Jobs.cs").Replace('work\Ui.cs','/main:IconTests work\IconTests.cs work\Ui.cs')
Set-Content "$base\compile.ps1" -Value $compile -Encoding utf8
& "$base\compile.ps1"
if($LASTEXITCODE){throw 'Compilation des essais'}
$proc=Start-Process -FilePath "$base\Icons.exe" -WorkingDirectory $base -WindowStyle Hidden -ArgumentList @('"' + $paths[0] + '" "' + $paths[1] + '"') -PassThru
"Dossier $target"
if(!$proc.WaitForExit(30000)){throw "Timeout $($proc.Id)"}
Get-Content "$base\icons.txt"
if($proc.ExitCode -ne 0 -or (Get-Content "$base\icons.txt" -Tail 1) -ne 'OK'){throw 'Vérification des icônes'}
