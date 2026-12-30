import { ToolRepository } from '../contexts/tool-library/domain/tool-repository.js';
import { Tool } from '../contexts/tool-library/domain/tool.js';
import { RunRepository } from '../contexts/execution/application/ports.js';
export class BrowserToolRepository extends ToolRepository {
  constructor(storage, seed) { super(); this.storage = storage; this.seed = seed; }
  list() { const raw = this.storage.getItem('mini-toolbox.tools.v1'); return (raw ? JSON.parse(raw) : this.seed).map(t => new Tool(t)); }
  saveAll(tools) { this.storage.setItem('mini-toolbox.tools.v1', JSON.stringify(tools)); }
}
/** The launcher retains only the current run; no accumulating history or disk writes. */
export class TransientRunRepository extends RunRepository {
  constructor() { super(); this.current = null; }
  list() { return this.current ? [this.current] : []; }
  save(run) { this.current = run; }
}
