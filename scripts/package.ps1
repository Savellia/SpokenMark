param(
 [string]$BuildDir = (Join-Path $PSScriptRoot '..\build'),
 [string]$Destination = (Join-Path $PSScriptRoot '..\dist'),
 [string]$CertificateThumbprint,
 [uri]$BaseUrl,
 [uri]$TimestampUrl,
 [string]$StoreIdentityPath,
 [switch]$StorePreview
)
$ErrorActionPreference='Stop'
$root=(Resolve-Path "$PSScriptRoot\..").Path
$build=(Resolve-Path $BuildDir).Path
$out=(Resolve-Path "$build\outputs").Path
if($StorePreview -or $PSBoundParameters.ContainsKey('StoreIdentityPath')){
 if($CertificateThumbprint -or $BaseUrl -or $TimestampUrl){throw 'Store packages use Store signing and servicing only.'}
 if($PSBoundParameters.ContainsKey('StoreIdentityPath')){
  if($StorePreview -or !$StoreIdentityPath){throw 'Choose preview or an assigned Partner Center identity.'}
  $privatePath=(Resolve-Path -LiteralPath $StoreIdentityPath).Path
  if($privatePath.StartsWith($root+'\',[StringComparison]::OrdinalIgnoreCase)){throw 'Keep Partner Center data outside the repository.'}
  $assigned=Get-Content -LiteralPath $privatePath -Raw -Encoding utf8 | ConvertFrom-Json -AsHashtable
  if($assigned -isnot [Collections.IDictionary] -or $assigned.Count -ne 3 -or
    (Compare-Object @('Name','Publisher','PublisherDisplayName') @($assigned.Keys) -CaseSensitive)){
   throw 'Provide only the three Product identity fields from Partner Center.'
  }
  foreach($field in $assigned.Values){
   if($field -isnot [string] -or !$field.Trim() -or $field -cne $field.Trim() -or $field -match '[\x00-\x1F]'){throw 'Invalid Store identity value'}
  }
  if($assigned.Name -cnotmatch '^[A-Za-z0-9.-]{3,50}$' -or $assigned.Publisher -cnotmatch '^CN=.{1,8189}$' -or
     $assigned.Publisher -eq 'CN=SpokenMark' -or $assigned.PublisherDisplayName.Length -gt 256){throw 'Invalid or placeholder Store identity'}
 }
}
if($BaseUrl -and (!$CertificateThumbprint -or !$BaseUrl.IsDefaultPort -or $BaseUrl.IsLoopback -or $BaseUrl.HostNameType -ne "Dns" -or $BaseUrl.Scheme -ne 'https' -or $BaseUrl.UserInfo -or $BaseUrl.Query -or $BaseUrl.Fragment)){
 throw 'A signed build and an HTTPS directory are required to create an update feed.'
}
if($CertificateThumbprint -and (!$TimestampUrl -or $TimestampUrl.Scheme -ne 'https' -or $TimestampUrl.UserInfo -or $TimestampUrl.Fragment -or $TimestampUrl.Query)){
 throw 'Provide a trusted HTTPS RFC 3161 service to timestamp the signed release.'
}
if(!(Test-Path "$out\Whisper\ggml-large-v3-turbo.bin")){throw 'Build the full application first.'}
if(!(Test-Path "$build\inventory.json")){throw 'Missing build inventory.'}
$accelerated=Test-Path -LiteralPath "$build\store-accelerated.sha256"
$marker="$build\release.sha256"
if($accelerated){
 if((Test-Path -LiteralPath $marker) -or !($StorePreview -or $StoreIdentityPath)){throw 'Use a separate accelerated build for Store packages only.'}
 $marker="$build\store-accelerated.sha256"
}
if(!(Test-Path -LiteralPath $marker) -or (Get-Content -LiteralPath $marker -Raw) -ne (Get-FileHash "$root\scripts\public-files.txt").Hash){
 throw 'Run a fresh --release build from the reviewed checkout.'
}
if((Test-Path -LiteralPath $Destination) -and (Get-ChildItem -LiteralPath $Destination -Force|Select-Object -First 1)){throw 'Use an empty destination.'}
$dist=(New-Item -ItemType Directory -Force $Destination).FullName
$sdk=Get-ChildItem "${env:ProgramFiles(x86)}\Windows Kits\10\bin\10.*\x64\makeappx.exe"|Sort-Object FullName -Descending|Select-Object -First 1
if(!$sdk){throw 'Windows SDK with MakeAppx is required.'}
$vs=& "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe" -latest -products '*' -requires Microsoft.Component.MSBuild -property installationPath
& "$vs\MSBuild\Current\Bin\Roslyn\csc.exe" /nologo /target:winexe /deterministic+ /optimize+ "/out:$build\SpokenMark-Startup.exe" "/win32icon:$root\src\SpokenMark.ico" "$root\src\Startup.cs" "$root\src\Version.cs"
if($LASTEXITCODE){throw 'Startup helper failed'}
[xml]$manifest=Get-Content "$root\packaging\AppxManifest.xml" -Raw
$identity=$manifest.Package.Identity
if($StoreIdentityPath){
 $identity.SetAttribute('Name',$assigned.Name)
 $identity.SetAttribute('Publisher',$assigned.Publisher)
 $manifest.Package.Properties.PublisherDisplayName=$assigned.PublisherDisplayName
}
if($identity.Version -notmatch '^\d+\.\d+\.\d+\.0$' -or
   $identity.Version -cne ([version]$identity.Version).ToString(4) -or
   $identity.Version -cne (Get-Item "$out\SpokenMark.exe").VersionInfo.FileVersion -or
   $identity.Version -cne (Get-Item "$build\SpokenMark-Startup.exe").VersionInfo.FileVersion){
 throw 'MSIX, startup helper and desktop version must match with revision zero.'
}
if($CertificateThumbprint){
 if($CertificateThumbprint -notmatch '^[0-9a-f]{40}$'){throw 'Invalid signing certificate reference'}
 $cert=Get-Item "Cert:\CurrentUser\My\$CertificateThumbprint"
 if(!$cert.HasPrivateKey){throw 'Missing signing key'}
 if($cert.NotAfter -le (Get-Date) -or $cert.NotBefore -gt (Get-Date) -or
   '1.3.6.1.5.5.7.3.3' -notin @($cert.EnhancedKeyUsageList.ObjectId.Value) -or !$cert.Verify()){throw 'Trusted code signing identity required'}
 $identity.Publisher=$cert.Subject
}
$manifest.Save("$build\AppxManifest.xml")
$mapping=@('[Files]', ('"{0}\AppxManifest.xml" "AppxManifest.xml"' -f $build),
 ('"{0}\SpokenMark-Startup.exe" "SpokenMark-Startup.exe"' -f $build))
foreach($size in 44,50,150){$mapping+=('"{0}\artwork\mark-{1}.png" "Assets\mark-{1}.png"' -f $root,$size)}
$inventory=Get-Content "$build\inventory.json" -Raw | ConvertFrom-Json -AsHashtable
$allowed=@(Get-Content -LiteralPath "$root\packaging\portable-files.txt")
if($accelerated){$allowed+=@(Get-Content -LiteralPath "$root\packaging\store-accelerator.txt")}
if($inventory.Count -ne $allowed.Count -or (Compare-Object -ReferenceObject $allowed -DifferenceObject @($inventory.Keys) -CaseSensitive)){
 throw 'Inventory differs from the reviewed distribution.'
}
foreach($name in $inventory.Keys){
 if($name -eq 'SpokenMark-Install.exe'){continue}
 if($name -notmatch '^[a-zA-Z0-9_./-]+$' -or $name -match '\.\.|^/|\.mcp\.json$|\.(wav|flac|mp3|log|dat|pfx|key)$'){throw 'Unexpected file'}
 $file=Get-Item -LiteralPath (Join-Path $out $name)
 $parent=$file.Directory
 while($parent -and $parent.FullName.StartsWith($out,[StringComparison]::OrdinalIgnoreCase)){
   if($parent.Attributes -band [IO.FileAttributes]::ReparsePoint){throw 'Redirected package directory'}
   $parent=$parent.Parent
 }
 if(($file.Attributes -band [IO.FileAttributes]::ReparsePoint) -or (Get-FileHash $file.FullName).Hash -ne $inventory[$name]){throw 'Build output changed. Rebuild before packaging.'}
 $mapping+=('"{0}" "{1}"' -f $file.FullName,$name.Replace('/','\'))
}
if($BaseUrl){
 $uri=$BaseUrl.AbsoluteUri.TrimEnd('/')
 $pin=(Get-FileHash -Algorithm SHA256 -InputStream ([IO.MemoryStream]::new($cert.RawData))).Hash
 $channel=Join-Path $dist 'SpokenMark.channel'
 @("$uri/",$pin)|Set-Content -LiteralPath $channel -Encoding utf8NoBOM
 $mapping+=('"{0}" "SpokenMark.channel"' -f $channel)
}
$mapping|Set-Content "$build\files.map" -Encoding utf8BOM
$base="SpokenMark-$($identity.Version)-x64.msix"
if($StorePreview){$base="PREVIEW-$base"}
elseif($StoreIdentityPath){$base="Store-$base"}
$package="$dist\$base"
if(Test-Path $package){throw 'Choose a new destination or increment the package version.'}
& $sdk.FullName pack /nc /f "$build\files.map" /p $package | Select-Object -Last 8
if($LASTEXITCODE){throw 'MakeAppx failed'}
if($CertificateThumbprint){
 $sign=Join-Path $sdk.DirectoryName signtool.exe
 & $sign sign /sha1 $CertificateThumbprint /fd SHA256 /tr $TimestampUrl.AbsoluteUri /td SHA256 $package
 if($LASTEXITCODE){throw 'Signing failed'}
 & $sign verify /pa $package
 if($LASTEXITCODE){throw 'Signature verification failed'}
}
if($BaseUrl){
 Add-Type -AssemblyName System.Security.Cryptography.Pkcs
 $length=(Get-Item -LiteralPath $package).Length
 $hash=(Get-FileHash -Algorithm SHA256 -LiteralPath $package).Hash
 $message=@('SpokenMark.Desktop/x64',"$uri/",$identity.Version,$length,$hash) -join "`n"
 $content=[Security.Cryptography.Pkcs.ContentInfo]::new([Text.Encoding]::UTF8.GetBytes($message))
 $signed=[Security.Cryptography.Pkcs.SignedCms]::new($content,$false)
 $signer=[Security.Cryptography.Pkcs.CmsSigner]::new($cert)
 $signer.DigestAlgorithm=[Security.Cryptography.Oid]::new('2.16.840.1.101.3.4.2.1')
 $signed.ComputeSignature($signer)
 $signed.CheckSignature($false)
 [IO.File]::WriteAllBytes((Join-Path $dist 'SpokenMark.release'),$signed.Encode())
 $uri=[Security.SecurityElement]::Escape($uri)
 $publisher=[Security.SecurityElement]::Escape($identity.Publisher)
 $version=$identity.Version
 @"
<?xml version="1.0" encoding="utf-8"?>
<AppInstaller xmlns="http://schemas.microsoft.com/appx/appinstaller/2018" Uri="$uri/SpokenMark.appinstaller" Version="$version">
 <MainPackage Name="$($identity.Name)" Publisher="$publisher" Version="$version" ProcessorArchitecture="x64" Uri="$uri/$base"/>
 <UpdateSettings><OnLaunch HoursBetweenUpdateChecks="24"/><AutomaticBackgroundTask/></UpdateSettings>
</AppInstaller>
"@ | Set-Content "$dist\SpokenMark.appinstaller" -Encoding utf8
}
"$( (Get-FileHash $package).Hash )  $base"|Set-Content "$package.sha256" -Encoding ascii
