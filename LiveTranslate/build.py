from pathlib import Path
import subprocess,zipfile,os
Path('classes').mkdir(exist_ok=True)
jdk=next(Path('.').glob('jdk-17*')).resolve()
os.environ['JAVA_HOME']=str(jdk)
def run(*args):
 subprocess.run(args,check=True)
def java(tool,*args):
 run(jdk/'bin'/(tool+'.exe'),*args)
sdk='android-35/android.jar'
tools='android-15/'
run(tools+'aapt.exe','package','-f','-M','AndroidManifest.xml','-S','res','-I',sdk,'-F','base.apk')
java('javac','-encoding','UTF-8','--release','8','-classpath',sdk+';asr/classes.jar;kotlin.jar','-d','classes','Main.java','Prompt.java','Updates.java','Microphone.java','Denoiser.java','Speaker.java')
java('java','-cp',tools+'lib/d8.jar','com.android.tools.r8.D8','--lib',sdk,'--min-api','28','--output','.',*Path('classes/local/live/translate').glob('Main*.class'),*Path('classes/local/live/translate').glob('Prompt*.class'),*Path('classes/local/live/translate').glob('Updates*.class'),*Path('classes/local/live/translate').glob('Microphone*.class'),*Path('classes/local/live/translate').glob('Denoiser*.class'),*Path('classes/local/live/translate').glob('Speaker*.class'),'asr/classes.jar','kotlin.jar')
engine=Path('llama-b13866')
with zipfile.ZipFile('base.apk','a',zipfile.ZIP_DEFLATED) as app:
 app.write('classes.dex')
 app.write('denoise.bin','assets/denoise.bin')
 app.write('speaker.onnx','assets/speaker.onnx',zipfile.ZIP_STORED)
 for f in Path('sherpa-onnx-whisper-tiny').glob('tiny-*'):
  if f.name.endswith(('.int8.onnx','-tokens.txt')): app.write(f,'assets/'+f.name,zipfile.ZIP_STORED)
 for f in Path('asr/jni/arm64-v8a').glob('*.so'):
  app.write(f,'lib/arm64-v8a/'+f.name)
 app.write(engine/'LICENSE','assets/llama-license.txt')
 for f in [*engine.glob('*.so'),engine/'llama-server']:
  if '-impl' in f.name and 'server' not in f.name: continue
  app.write(f,'lib/arm64-v8a/'+(f.name if f.suffix else 'libserver.so'))
run(tools+'zipalign.exe','-f','4','base.apk','aligned.apk')
if not Path('demo.p12').exists():
 raise SystemExit('Missing original signing key demo.p12')
def sign(*args):
 java('java','-jar',tools+'lib/apksigner.jar',*args)
sign('sign','--ks','demo.p12','--ks-pass','env:LIVE_TRANSLATE_STORE_PASS','--out','LiveTranslate.apk','aligned.apk')
sign('verify','--verbose','LiveTranslate.apk')
