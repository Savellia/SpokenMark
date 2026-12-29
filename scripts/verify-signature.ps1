param(
 [Parameter(Mandatory)][string]$Path,
 [Parameter(Mandatory)][version]$Version,
 [Parameter(Mandatory)][string]$ExpectedSha256
)
$ErrorActionPreference='Stop'
$file=Get-Item -LiteralPath $Path
$info=$file.VersionInfo
if((Get-FileHash -LiteralPath $Path).Hash -ne $ExpectedSha256 -or
   $info.ProductName -cne 'SpokenMark' -or $info.FileVersion -cne $Version.ToString(4) -or
   $info.ProductVersion -cne $Version.ToString(3) -or $info.OriginalFilename -cne $file.Name){
 throw 'Unexpected binary metadata or digest'
}
$sig=Get-AuthenticodeSignature -LiteralPath $Path
if($sig.Status -ne 'Valid' -or $sig.SignatureType -ne 'Authenticode' -or !$sig.TimeStamperCertificate -or
   $sig.SignerCertificate.GetNameInfo('SimpleName',$false) -cne 'SignPath Foundation'){
 throw 'Expected a trusted, timestamped SignPath Foundation signature'
}
$kits=Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Windows Kits\10\bin\10.*\x64\signtool.exe'
$tool=Get-ChildItem $kits | Sort-Object FullName -Descending | Select-Object -First 1
if(!$tool){throw 'Windows SDK required'}
& $tool.FullName verify /pa /all /tw $file.FullName
if($LASTEXITCODE -or (Get-FileHash -LiteralPath $Path).Hash -ne $ExpectedSha256){throw 'Signature verification failed'}
