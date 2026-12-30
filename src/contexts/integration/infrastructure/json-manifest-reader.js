import { ManifestReader } from '../application/manifest-reader.js';
import { validateManifest } from '../domain/manifest.js';
export class JsonManifestReader extends ManifestReader {
  read(input) {
    const m = validateManifest(typeof input === 'string' ? JSON.parse(input) : input);
    return { id:m.id, name:m.name, version:m.version, description:m.description || '', category:m.category || '开发工具', mode:'enhanced', icon:'box', color:'violet', parameters:m.parameters || [], entry:m.entry };
  }
}
