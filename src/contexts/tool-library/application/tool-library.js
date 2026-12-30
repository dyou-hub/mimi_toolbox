import { Tool } from '../domain/tool.js';
export class ToolLibrary {
  constructor(repository, manifestReader, createId) { Object.assign(this, { repository, manifestReader, createId }); }
  list({ query = '', category = '全部工具', favorites = false } = {}) {
    const q = query.trim().toLowerCase();
    return this.repository.list().filter(t => (!favorites || t.favorite) && (category === '全部工具' || t.category === category) && `${t.name} ${t.description} ${t.category}`.toLowerCase().includes(q));
  }
  get(id) { const tool = this.repository.list().find(t => t.id === id); if (!tool) throw new Error('工具不存在'); return tool; }
  toggleFavorite(id) { this.repository.saveAll(this.repository.list().map(t => t.id === id ? t.toggleFavorite() : t)); }
  move(id, direction) {
    if (!['up', 'down'].includes(direction)) throw new Error('移动方向无效');
    const tools = this.repository.list();
    const index = tools.findIndex(tool => tool.id === id);
    if (index === -1) throw new Error('工具不存在');
    const target = index + (direction === 'up' ? -1 : 1);
    if (target < 0 || target >= tools.length) return;
    [tools[index], tools[target]] = [tools[target], tools[index]];
    this.repository.saveAll(tools);
  }
  importStandard(data) { const location = data.location?.trim() || ''; return this.add(new Tool({ ...data, location, id:this.createId(), mode:'standard', source:location.replaceAll('\\','/').startsWith('tools/') ? 'workspace' : 'external' })); }
  importManifest(manifest, location) { return this.add(new Tool({ ...this.manifestReader.read(manifest), location, source:location.replaceAll('\\','/').startsWith('tools/') ? 'workspace' : 'external' })); }
  add(tool) {
    const all = this.repository.list();
    if (all.some(t => t.id === tool.id)) throw new Error('该工具 ID 已存在，请勿重复导入');
    this.repository.saveAll([...all, tool]); return tool;
  }
}
