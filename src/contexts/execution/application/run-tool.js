import { Run } from '../domain/run.js';
export class RunTool {
  constructor(executor, repository, createId, now) { Object.assign(this, { executor, repository, createId, now }); }
  history() { return this.repository.list(); }
  async execute(request) {
    for (const p of request.parameters || []) {
      const value = request.values[p.key];
      if (p.required && (value === '' || value === undefined || value === null)) throw new Error(`请填写${p.label}`);
      if (value !== '' && value !== undefined && p.type === 'number' && !Number.isFinite(Number(value))) throw new Error(`${p.label}必须是数字`);
      if (p.type === 'select' && value && !p.options.includes(value)) throw new Error(`${p.label}选项无效`);
    }
    const start = this.now();
    let run = new Run({ id:this.createId(), toolId:request.toolId, toolName:request.toolName, parameters:request.values, startedAt:start });
    this.repository.save(run);
    try { const result = await this.executor.execute(request); run = run.complete(result, this.now() - start); }
    catch (error) { run = run.fail(error.message, this.now() - start); }
    this.repository.save(run); return run;
  }
}
