import { readdir, readFile } from 'node:fs/promises';
import path from 'node:path';
async function walk(dir) { const entries = await readdir(dir,{withFileTypes:true}); return (await Promise.all(entries.map(e => e.isDirectory()?walk(path.join(dir,e.name)):[path.join(dir,e.name)]))).flat(); }
const files=(await walk('src')).filter(f=>f.endsWith('.js')); const errors=[];
for (const file of files) {
  const source=(await readFile(file,'utf8')); const rel=file.replaceAll('\\','/');
  if(rel.includes('/domain/') && /\b(document|window|localStorage|fetch)\b/.test(source))errors.push(`${rel}: domain references browser`);
  if(rel.includes('/application/') && /\b(document|window|localStorage)\b/.test(source))errors.push(`${rel}: application references browser`);
  for(const match of source.matchAll(/(?:from\s*|import\s*)['"]([^'"]+)['"]/g)) {
    const target=path.posix.normalize(path.posix.join(path.posix.dirname(rel),match[1]));
    if(rel.includes('/domain/') && /\/(application|infrastructure|presentation)\//.test(target))errors.push(`${rel} -> ${target}`);
    if(rel.includes('/application/') && /\/(infrastructure|presentation)\//.test(target))errors.push(`${rel} -> ${target}`);
    if(rel.startsWith('src/presentation/') && /\/(infrastructure|domain)\//.test(target))errors.push(`${rel} -> ${target}`);
    const own=rel.match(/contexts\/([^/]+)/)?.[1]; const other=target.match(/contexts\/([^/]+)/)?.[1];
    if(own && other && own!==other && !target.endsWith('integration/application/manifest-reader.js'))errors.push(`Cross-context private import: ${rel} -> ${target}`);
  }
}
if(errors.length){console.error(errors.join('\n'));process.exitCode=1;}else console.log(`Architecture boundaries OK (${files.length} modules)`);
