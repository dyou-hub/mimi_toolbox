from pathlib import Path
from xml.etree import ElementTree
import json,hashlib
manifest=ElementTree.parse('AndroidManifest.xml').getroot()
prefix='{http://schemas.android.com/apk/res/android}'
version=manifest.attrib[prefix+'versionName']
tag='live-translate-v'+version
repo='https://github.com/dyou-hub/mimi_toolbox/releases/'
apk=Path('LiveTranslate.apk')
update=dict(schemaVersion=1,appId='live-translate',version=version,
    versionCode=int(manifest.attrib[prefix+'versionCode']),
    downloadUrl=repo+'download/'+tag+'/'+apk.name,releaseUrl=repo+'tag/'+tag,
    sha256=hashlib.file_digest(apk.open('rb'),'sha256').hexdigest(),sizeBytes=apk.stat().st_size)
Path('../updates/live-translate.json').write_text(json.dumps(update,indent=2)+'\n')
