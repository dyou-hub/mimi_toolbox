export class Run {
  constructor({ id, toolId, toolName, parameters, startedAt, status = 'running', output = '', duration = 0 }) { Object.assign(this, { id, toolId, toolName, parameters, startedAt, status, output, duration }); }
  complete(output, duration) {
    if (this.status !== 'running') throw new Error('只有运行中的任务可以完成');
    return new Run({ ...this, status:'succeeded', output, duration });
  }
  fail(output, duration) {
    if (this.status !== 'running') throw new Error('只有运行中的任务可以失败');
    return new Run({ ...this, status:'failed', output, duration });
  }
}
