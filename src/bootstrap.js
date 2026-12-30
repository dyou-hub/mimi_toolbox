import { ToolLibrary } from './contexts/tool-library/application/tool-library.js';
import { RunTool } from './contexts/execution/application/run-tool.js';
import { JsonManifestReader } from './contexts/integration/infrastructure/json-manifest-reader.js';
import { BrowserToolRepository, TransientRunRepository } from './infrastructure/browser-storage.js';
import { DemoExecutor } from './infrastructure/demo-executor.js';
import { seedTools } from './infrastructure/seed-tools.js';
import { mountApp } from './presentation/app.js';
const id = () => crypto.randomUUID();
mountApp({ library:new ToolLibrary(new BrowserToolRepository(localStorage, seedTools),new JsonManifestReader(),id), runner:new RunTool(new DemoExecutor(),new TransientRunRepository(),id,Date.now) });
