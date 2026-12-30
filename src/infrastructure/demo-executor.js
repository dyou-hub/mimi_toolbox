import { Executor } from '../contexts/execution/application/ports.js';
export class DemoExecutor extends Executor {
  async execute(request) {
    await new Promise(resolve => setTimeout(resolve, 1300));
    return `[DEMO] ${request.toolName}\n\n${JSON.stringify(request.values, null, 2)}\n\n模拟运行完成。参数已接收，未启动进程、访问文件或生成实际产物。`;
  }
}
