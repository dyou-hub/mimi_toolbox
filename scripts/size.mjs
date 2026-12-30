import { readFile } from 'node:fs/promises';
import path from 'node:path';
const files = new Set(['index.html', 'src/presentation/styles.css']);
async function visit(file) {
  if (files.has(file)) return;
  files.add(file);
  const text = await readFile(file, 'utf8');
  for (const match of text.matchAll(/from\s*['"]([^'"]+)['"]/g)) {
    if (match[1].startsWith('.')) await visit(path.posix.normalize(path.posix.join(path.posix.dirname(file), match[1])));
  }
}
await visit('src/bootstrap.js');
let total = 0;
for (const file of files) total += (await readFile(file)).length;
console.log(`Initial HTML + CSS + JS: ${total} bytes (${(total / 1024).toFixed(1)} KiB, uncompressed, ${files.size} files)`);
console.log('Runtime dependencies: 0. Size budget: 64 KiB. Browser/desktop host memory is not included.');
if (total > 64 * 1024) { console.error('Size budget exceeded'); process.exitCode = 1; }
