param([string]$Version='',[string]$InstallerRevision='1',[switch]$TestInstall,[string]$TestDataRoot='', [string]$FFmpegUrl='')
$ErrorActionPreference='Stop'
$projectRoot=Split-Path $PSScriptRoot -Parent
if([string]::IsNullOrWhiteSpace($Version)){
    $project=Join-Path $projectRoot 'src/Liangtu/Liangtu.csproj'
    $Version=([xml](Get-Content -LiteralPath $project -Raw)).Project.PropertyGroup.Version
    if([string]::IsNullOrWhiteSpace($Version)){throw "Missing Version in $project"}
    $Version=$Version.Trim()
}
$source=Join-Path $projectRoot ('dist/Liangtu-'+$Version)
$infoPath=Join-Path $source 'update-info.json'
if(Test-Path -LiteralPath $infoPath){
    $packageVersion=(Get-Content -LiteralPath $infoPath -Raw | ConvertFrom-Json).version
    if($packageVersion -isnot [string] -or $packageVersion -cne $Version){
        throw "update-info.json version mismatch: expected $Version, found '$packageVersion'"
    }
}
$appPath=Join-Path $source 'Liangtu.exe'
if(Test-Path -LiteralPath $appPath){
    $versionInfo=(Get-Item -LiteralPath $appPath).VersionInfo
    # Allow a revision or build suffix, but never match 0.10.70 against 0.10.7.
    $prefix='^'+[regex]::Escape($Version)+'(?:$|[.+-])'
    foreach($field in 'ProductVersion','FileVersion'){
        $actual=$versionInfo.$field
        if($actual -cnotmatch $prefix){throw "Liangtu.exe $field mismatch: expected $Version, found '$actual'"}
    }
}
$compiler=Join-Path $projectRoot '.tools/InnoSetup/ISCC.exe'
if(-not(Test-Path -LiteralPath $compiler)){throw 'Missing Inno Setup compiler in .tools/InnoSetup'}
if(-not(Test-Path -LiteralPath (Join-Path $source 'SHA256SUMS.json'))){throw 'Build and verify the portable release first'}
$suffix=if($TestInstall){'test'}else{'release'}
$stage=Join-Path $projectRoot ('artifacts/installer-payload-'+$Version+'-r'+$InstallerRevision+'-'+$suffix)
if(Test-Path -LiteralPath $stage){throw "Payload staging directory already exists: $stage"}
New-Item -ItemType Directory -Force $stage | Out-Null
$manifest=Get-Content -LiteralPath (Join-Path $source 'SHA256SUMS.json') -Raw | ConvertFrom-Json
foreach($entry in $manifest.PSObject.Properties){
    $from=[IO.Path]::GetFullPath((Join-Path $source $entry.Name))
    if(-not $from.StartsWith($source+[IO.Path]::DirectorySeparatorChar,[StringComparison]::OrdinalIgnoreCase)){throw 'Unsafe manifest path'}
    if((Get-FileHash -LiteralPath $from).Hash -ne $entry.Value){throw ('Release checksum mismatch: '+$entry.Name)}
    if($entry.Name -in @('README.txt','README.md','Start.cmd')){continue}
    $to=Join-Path $stage $entry.Name
    New-Item -ItemType Directory -Force (Split-Path $to) | Out-Null
    Copy-Item -LiteralPath $from -Destination $to
}
Copy-Item -LiteralPath (Join-Path $projectRoot 'docs/friends-readme.txt') -Destination (Join-Path $stage '使用说明.txt')
Copy-Item -LiteralPath (Join-Path $projectRoot 'installer/video-component.json') -Destination (Join-Path $stage 'licenses/video-component.json')
$hashes=[ordered]@{}
Get-ChildItem -LiteralPath $stage -File -Recurse | Sort-Object FullName | ForEach-Object {$hashes[[IO.Path]::GetRelativePath($stage,$_.FullName)]=(Get-FileHash -LiteralPath $_.FullName).Hash}
[IO.File]::WriteAllText((Join-Path $stage 'SHA256SUMS.json'),($hashes|ConvertTo-Json -Depth 4),[Text.UTF8Encoding]::new($false))
$output=Join-Path $projectRoot $(if($TestInstall){'artifacts/installer-test-output-r'+$InstallerRevision}else{'dist/Share-Liangtu-'+$Version+'-r'+$InstallerRevision})
New-Item -ItemType Directory -Force $output | Out-Null
$arguments=@(('/DAppVersion='+$Version),('/DInstallerRevision='+$InstallerRevision),('/DPayloadDir='+$stage),('/DOutputPath='+$output))
if($TestInstall){
    if(-not $TestDataRoot){throw 'TestDataRoot is required for a test installer'}
    $arguments+=('/DTestInstall=1',('/DTestDataRoot='+[IO.Path]::GetFullPath($TestDataRoot)))
}
if($FFmpegUrl){$arguments+=('/DFFmpegURL='+$FFmpegUrl)}
& $compiler @arguments (Join-Path $projectRoot 'installer/Liangtu.iss')
if($LASTEXITCODE -ne 0){throw 'Installer compilation failed'}
$base=if($TestInstall){'Liangtu-'+$Version+'-InstallerTest-x64-r'+$InstallerRevision+'.exe'}else{'Liangtu-'+$Version+'-Setup-x64-r'+$InstallerRevision+'.exe'}
$exe=Join-Path $output $base
$sha=(Get-FileHash -LiteralPath $exe).Hash
[IO.File]::WriteAllText(($exe+'.sha256'),($sha+'  '+$base+[Environment]::NewLine),[Text.Encoding]::ASCII)
if(-not $TestInstall){
    Copy-Item -LiteralPath (Join-Path $projectRoot 'docs/friends-readme.txt') -Destination (Join-Path $output '使用说明.txt')
    $updateInfo=[ordered]@{schemaVersion=1;product='Liangtu';version=$Version;runtime='win-x64';kind='installer';installerFile=$base}
    [IO.File]::WriteAllText((Join-Path $output 'update-info.json'),($updateInfo|ConvertTo-Json),[Text.UTF8Encoding]::new($false))
    $upgradeHashes=[ordered]@{}
    Get-ChildItem -LiteralPath $output -File | Where-Object {$_.Name -ne 'SHA256SUMS.json'} | Sort-Object Name | ForEach-Object {$upgradeHashes[$_.Name]=(Get-FileHash -LiteralPath $_.FullName).Hash}
    [IO.File]::WriteAllText((Join-Path $output 'SHA256SUMS.json'),($upgradeHashes|ConvertTo-Json),[Text.UTF8Encoding]::new($false))
    $shareZip=Join-Path $projectRoot ('dist/Liangtu-'+$Version+'-Windows-x64-Installer-r'+$InstallerRevision+'.zip')
    Compress-Archive -Path (Join-Path $output '*') -DestinationPath $shareZip -Force
    $zipHash=(Get-FileHash -LiteralPath $shareZip).Hash
    [IO.File]::WriteAllText(($shareZip+'.sha256'),($zipHash+'  '+[IO.Path]::GetFileName($shareZip)+[Environment]::NewLine),[Text.Encoding]::ASCII)
    Write-Output ('Share bundle: '+$shareZip)
}
Write-Output ('Installer: '+$exe)
Write-Output ('SHA256: '+$sha)
