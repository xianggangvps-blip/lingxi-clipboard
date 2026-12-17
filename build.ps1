param([string]$Tools=$env:LINGXI_TOOLS,[switch]$PCOnly,[switch]$Stage,[string]$SigningDir)
$ErrorActionPreference='Stop'
Set-Location -LiteralPath $PSScriptRoot
function Invoke-BuildTool([string]$file,[string[]]$params) {
    & $file @params
    if ($LASTEXITCODE -ne 0) {throw "Build failed: $file"}
}
$outDir=if($Stage){'build\candidate'}else{'release'}
New-Item -ItemType Directory -Force -Path 'build',$outDir,'private' | Out-Null
& "$PSScriptRoot\art\package.ps1"
$csc="$env:windir\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$flags=@('/nologo','/codepage:65001','/r:System.Windows.Forms.dll','/r:System.Management.dll','/r:System.Security.dll','/r:System.Drawing.dll','/optimize+','/resource:res\drawable-nodpi\portrait.jpg,courier')
Invoke-BuildTool $csc ($flags+@('/target:winexe','/win32icon:build\icon.ico',"/out:$outDir\JinTie.exe",'pc\Theme.cs','pc\Core.cs','pc\Library.cs','pc\App.cs'))
if($PCOnly){return}
if(!$Tools){throw "Provide -Tools or set LINGXI_TOOLS. See docs/build.md."}
$Tools=(Resolve-Path -LiteralPath $Tools).Path
$env:JAVA_HOME=(Get-ChildItem -LiteralPath "$Tools\jdk" -Directory -Filter 'jdk-17*' | Select-Object -First 1).FullName
$j="$env:JAVA_HOME\bin"
$b="$Tools\android-sdk\build-tools\34.0.0"
$p="$Tools\android-sdk\platforms\android-34"
$base="build\run-"+[Guid]::NewGuid().ToString('N').Substring(0,8)
New-Item -ItemType Directory -Path "$base\classes","$base\gen","$base\dex" -Force | Out-Null
foreach($x in 'IChanges','IReader'){
    Invoke-BuildTool "$b\aidl.exe" @("-p$p\framework.aidl",'-Iaidl',"-o$base\gen","aidl\cn\jintie\lan\$x.aidl")
}
Invoke-BuildTool "$b\aapt2.exe" @('compile','--dir','res','-o',"$base\res.zip")
Invoke-BuildTool "$b\aapt2.exe" @('link','-I',"$p\android.jar",'-o',"$base\base.apk",'-R',"$base\res.zip",'--manifest','AndroidManifest.xml','--java',"$base\gen",'--auto-add-overlay')
$src=@(Get-ChildItem -Path 'android',"$base\gen" -Filter '*.java' -Recurse | ForEach-Object {$_.FullName})
Invoke-BuildTool "$j\javac.exe" (@('-encoding','UTF-8','-source','8','-target','8','-bootclasspath',"$p\android.jar;$b\core-lambda-stubs.jar",'-d',"$base\classes")+$src)
Invoke-BuildTool "$j\jar.exe" @('cf',"$base\app.jar",'-C',"$base\classes",'.')
Invoke-BuildTool "$b\d8.bat" (@('--release','--min-api','29','--lib',"$p\android.jar",'--output',"$base\dex","$base\app.jar"))
Invoke-BuildTool "$j\jar.exe" @('uf',"$base\base.apk",'-C',"$base\dex",'classes.dex')
Invoke-BuildTool "$b\zipalign.exe" @('-f','4',"$base\base.apk","$base\aligned.apk")
$signing=if($SigningDir){[IO.Path]::GetFullPath($SigningDir)}else{Join-Path $PSScriptRoot "private"}
$key="$signing\release.p12"
$pass="$signing\sign.dpapi"
try{
    if($SigningDir -and (!(Test-Path -LiteralPath $key) -or !(Test-Path -LiteralPath $pass))){throw "Existing signing files required for -SigningDir"}
    if((Test-Path -LiteralPath $pass) -ne (Test-Path -LiteralPath $key)){throw "Incomplete key pair"}
    if(!(Test-Path -LiteralPath $key)){
        $bytes=[byte[]]::new(32)
        [Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($bytes)
        $env:JT_PASS=[Convert]::ToBase64String($bytes)
        [IO.File]::WriteAllBytes($pass,[Security.Cryptography.ProtectedData]::Protect($bytes,$null,'CurrentUser'))
        Invoke-BuildTool "$j\keytool.exe" @('-genkeypair','-keystore',$key,'-storetype','PKCS12','-alias','jintie','-keyalg','RSA','-keysize','3072','-validity','9500','-dname','CN=JinTie Local','-storepass:env','JT_PASS')
    }
    $env:JT_PASS=[Convert]::ToBase64String([Security.Cryptography.ProtectedData]::Unprotect([IO.File]::ReadAllBytes($pass),$null,'CurrentUser'))
    Invoke-BuildTool "$b\apksigner.bat" @('sign','--ks',$key,'--ks-pass','env:JT_PASS','--v4-signing-enabled','false','--out',"$outDir\JinTie.apk","$base\aligned.apk")
    Invoke-BuildTool "$b\apksigner.bat" @('verify','--verbose',"$outDir\JinTie.apk")
}finally{$env:JT_PASS=$null}
& "$PSScriptRoot\installer.ps1" -OutDir $outDir
