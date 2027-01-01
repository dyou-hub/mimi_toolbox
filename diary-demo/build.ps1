$ErrorActionPreference='Stop'
if (!$env:JAVA_HOME) { throw 'Set JAVA_HOME to a JDK with javac.' }
$env:Path="$env:JAVA_HOME\bin;$env:Path"
$tools='build/android-15'
$jar='build/android-35/android.jar'
function run($exe,[string[]]$arguments) {
 & $exe @arguments
 if($LASTEXITCODE){throw "$exe failed"}
}
run javac @('-encoding','UTF-8','--release','8','-cp',$jar,'-d','build/classes','Main.java','Updater.java','UpdateFile.java')
$classes=Get-ChildItem build/classes -Recurse -Filter *.class | ForEach-Object FullName
run "$tools/d8.bat" (@('--min-api','30','--lib',$jar,'--output','build/dex')+$classes)
run "$tools/aapt2.exe" @('compile','--dir','res','-o','build/resources.zip')
run "$tools/aapt2.exe" @('link','--manifest','AndroidManifest.xml','-A','assets','-I',$jar,'-o','build/raw.apk','build/resources.zip')
Push-Location build/dex
try{run '../android-15/aapt.exe' @('add','../raw.apk','classes.dex')}finally{Pop-Location}
run "$tools/zipalign.exe" @('-f','4','build/raw.apk','build/aligned.apk')
run "$tools/apksigner.bat" @('sign','--ks','build/demo.jks','--ks-pass','pass:android','--out','Diary-demo.apk','build/aligned.apk')
run "$tools/apksigner.bat" @('verify','--verbose','Diary-demo.apk')
