import concurrent.futures,subprocess,zipfile,tarfile
def fetch(args):
 f,url=args
 subprocess.run(['curl.exe','-fsSL','--retry','2',url,'-o',f],check=True)
 if f=='asr.aar':zipfile.ZipFile(f).extractall('asr')
 if f=='tiny.tar.bz2':tarfile.open(f).extractall(filter='data')
 print(f,flush=True)
with concurrent.futures.ThreadPoolExecutor(3) as pool:list(pool.map(fetch,[('speaker.onnx','https://github.com/k2-fsa/sherpa-onnx/releases/download/speaker-recongition-models/3dspeaker_speech_campplus_sv_zh_en_16k-common_advanced.onnx'),('asr.aar','https://github.com/k2-fsa/sherpa-onnx/releases/download/v2.0.4/sherpa-onnx-2.0.4.aar'),('tiny.tar.bz2','https://github.com/k2-fsa/sherpa-onnx/releases/download/asr-models/sherpa-onnx-whisper-tiny.tar.bz2'),('kotlin.jar','https://repo.maven.apache.org/maven2/org/jetbrains/kotlin/kotlin-stdlib/2.1.20/kotlin-stdlib-2.1.20.jar')]))
