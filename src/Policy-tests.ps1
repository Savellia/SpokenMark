$ErrorActionPreference='Stop'
$case="policy-"+[Guid]::NewGuid().ToString("N").Substring(0,8)
$base=(New-Item -ItemType Directory -Path "work/audit/$case").FullName
"Testing $case"
New-Item -ItemType Directory "$base\Whisper"|Out-Null
Copy-Item outputs/Whisper/Flac "$base/Whisper/Flac" -Recurse
$s=(Get-Content work/SpokenMark.cs -Raw).Replace('Tests.Run();return 0;','PolicyTests.Run();return 0;')
if(!$s.Contains('PolicyTests.Run();return 0;')){throw 'Test entry not isolated'}
Set-Content "$base\Entry.cs" $s -Encoding utf8
$compile=(Get-Content work/build.ps1 -Raw).Replace('outputs\SpokenMark.exe',"work\audit\$case\Policy.exe").Replace('work\SpokenMark.cs',"/define:TEST work\audit\$case\Entry.cs work\PolicyTests.cs")
Set-Content "$base\compile.ps1" $compile -Encoding utf8
& "$base\compile.ps1"
$p=Start-Process -FilePath "$base\Policy.exe" -WorkingDirectory $base -WindowStyle Hidden -ArgumentList '--test' -PassThru
if(!$p.WaitForExit(60000)){throw 'Policy test timeout'}
Get-Content "$base\policy-results.txt" -ErrorAction SilentlyContinue
if($p.ExitCode){Get-Content "$base\test.txt";throw 'Policy tests failed'}
$server=(Resolve-Path work/mcp/testbin/SpokenMark-MCP.exe).Path
Copy-Item $server $base
$info=[Diagnostics.ProcessStartInfo]::new("$base\SpokenMark-MCP.exe","--stdio --allow-notes")
$info.UseShellExecute=$false
$info.CreateNoWindow=$true
$info.RedirectStandardInput=$true
$info.RedirectStandardOutput=$true
$info.StandardInputEncoding=[Text.UTF8Encoding]::new($false)
$info.StandardOutputEncoding=[Text.UTF8Encoding]::new($false)
$client=[Diagnostics.Process]::Start($info)
function Invoke-PolicyRpc($method,$payload){
 $json=@{jsonrpc='2.0';id=1;method=$method;params=$payload}|ConvertTo-Json -Depth 9 -Compress
 $client.StandardInput.WriteLine($json)
 $reply=$client.StandardOutput.ReadLineAsync()
 if(!$reply.Wait(10000)){throw 'Timeout'}
 $body=$reply.Result|ConvertFrom-Json
 if(!$body.result -or $body.result.isError){throw 'RPC failed'}
 $body.result
}
try{
 $null=Invoke-PolicyRpc 'initialize' @{protocolVersion='2025-11-25';capabilities=@{};clientInfo=@{name='Test';version='1'}}
 $client.StandardInput.WriteLine('{"jsonrpc":"2.0","method":"notifications/initialized"}')
 $meeting='Teams_2026-12-18_09-10-11-222'
 $reply=Invoke-PolicyRpc 'tools/call' @{name='get_transcript';arguments=@{meeting_id=$meeting}}
 if($reply.structuredContent.items[0].text -notlike '*Cerise*'){throw 'Protected transcript unreadable'}
 $null=Invoke-PolicyRpc 'tools/call' @{name='add_note';arguments=@{meeting_id=$meeting;text='Fraise'}}
 $reply=Invoke-PolicyRpc 'tools/call' @{name='list_notes';arguments=@{meeting_id=$meeting}}
 if($reply.structuredContent.items[0].text -ne 'Fraise'){throw 'Protected note unreadable'}
 $note=Get-ChildItem "$base\fixtures\$meeting\mcp-note-*.json"|Select-Object -First 1
 if(!$note -or [IO.File]::ReadAllText($note.FullName).Contains('Fraise')){throw 'Unprotected note'}
 'MCP and encrypted notes OK'
}finally{
 $client.StandardInput.Close()
 if(!$client.WaitForExit(3000)){$client.Kill()}
 $client.Dispose()
}
