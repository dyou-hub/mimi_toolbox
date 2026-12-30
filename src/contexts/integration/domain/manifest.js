export function validateManifest(m) {
  if (!m || typeof m !== 'object' || Array.isArray(m)) throw new Error('协议文件必须是 JSON 对象');
  if (m.protocolVersion !== '1.0') throw new Error('目前仅支持 protocolVersion 1.0');
  if (!/^[a-z][a-z0-9.-]{2,63}$/.test(m.id)) throw new Error('id 应为 3–64 位小写字母、数字、点或连字符，并以字母开头');
  for (const key of ['name','version']) if (typeof m[key] !== 'string' || !m[key].trim()) throw new Error(`缺少有效字段：${key}`);
  for (const key of ['description','category']) if (m[key] !== undefined && typeof m[key] !== 'string') throw new Error(`${key} 必须为字符串`);
  if (!m.entry || m.entry.type !== 'executable' || typeof m.entry.command !== 'string' || !m.entry.command.trim()) throw new Error('entry 需要 executable 类型和 command');
  if (m.entry.args !== undefined && (!Array.isArray(m.entry.args) || m.entry.args.some(x => typeof x !== 'string'))) throw new Error('entry.args 必须为字符串数组');
  if (m.parameters !== undefined && !Array.isArray(m.parameters)) throw new Error('parameters 必须为数组');
  const keys = new Set();
  for (const p of m.parameters || []) {
    if (!p || !/^[a-zA-Z][a-zA-Z0-9_]*$/.test(p.key) || keys.has(p.key)) throw new Error('参数 key 无效或重复');
    keys.add(p.key);
    if (!['string','number','boolean','select','file','directory'].includes(p.type)) throw new Error(`参数 ${p.key} 的类型不支持`);
    if (typeof p.label !== 'string' || !p.label.trim()) throw new Error(`参数 ${p.key} 缺少 label`);
    if (p.required !== undefined && typeof p.required !== 'boolean') throw new Error('required 必须为布尔值');
    if (p.type === 'select' && (!Array.isArray(p.options) || !p.options.length || p.options.some(x => typeof x !== 'string'))) throw new Error('select 参数需要非空字符串 options');
    if (p.default !== undefined && (p.type === 'number' ? typeof p.default !== 'number' || !Number.isFinite(p.default) : p.type === 'boolean' ? typeof p.default !== 'boolean' : typeof p.default !== 'string')) throw new Error(`参数 ${p.key} 默认值类型错误`);
    if (p.type === 'select' && p.default !== undefined && !p.options.includes(p.default)) throw new Error('默认值必须在 options 中');
  }
  return m;
}
