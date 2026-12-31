import { readdir, readFile } from 'node:fs/promises';
const layers = ['Domain', 'Application', 'Infrastructure', 'Presentation'];
let count = 0;
const errors = [];
for (const layer of layers) {
  for (const file of await readdir(`desktop/${layer}`)) {
    if (!file.endsWith('.cs')) continue;
    count++;
    const source = await readFile(`desktop/${layer}/${file}`, 'utf8');
    if (layer === 'Domain' && /using (System\.(IO|Windows|Diagnostics)|MiniToolbox\.(Application|Infrastructure|Presentation))/.test(source)) errors.push(`${layer}/${file}: outward dependency`);
    if (layer === 'Application' && /using (System\.(IO|Windows|Diagnostics)|MiniToolbox\.(Infrastructure|Presentation))/.test(source)) errors.push(`${layer}/${file}: concrete adapter dependency`);
    if (layer === 'Infrastructure' && /using (System\.Windows|MiniToolbox\.Presentation)/.test(source)) errors.push(`${layer}/${file}: presentation dependency`);
    if (layer === 'Presentation' && /MiniToolbox\.Infrastructure|File\.(Read|Write)|Process\.Start/.test(source)) errors.push(`${layer}/${file}: direct infrastructure access`);
  }
}
for (const layer of layers) {
  for (const file of await readdir(`shared/Updates/${layer}`)) {
    if (!file.endsWith('.cs')) continue;
    count++;
    const source = await readFile(`shared/Updates/${layer}/${file}`, 'utf8');
    if (layer === 'Domain' && /using (System\.(IO|Windows|Diagnostics|Net)|MiniToolbox\.Updates\.(Application|Infrastructure|Presentation))/.test(source)) errors.push(`Updates/${layer}/${file}: outward dependency`);
    if (layer === 'Application' && /using (System\.(IO|Windows|Diagnostics|Net)|MiniToolbox\.Updates\.(Infrastructure|Presentation))/.test(source)) errors.push(`Updates/${layer}/${file}: adapter dependency`);
    if (layer === 'Infrastructure' && /using (System\.Windows|MiniToolbox\.Updates\.Presentation)/.test(source)) errors.push(`Updates/${layer}/${file}: UI dependency`);
    if (layer === 'Presentation' && /using MiniToolbox\.Updates\.Infrastructure|File\.(Read|Write)|Process\.Start/.test(source)) errors.push(`Updates/${layer}/${file}: direct infrastructure access`);
  }
}
if (errors.length) { console.error(errors.join('\n')); process.exitCode = 1; }
else console.log(`Desktop DDD boundaries OK (${count} source files; separately compiled assemblies)`);
