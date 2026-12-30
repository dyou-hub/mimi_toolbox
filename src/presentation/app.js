import { icon, esc } from './icons.js';
import { showImportDialog } from './import-dialog.js';

export function mountApp({ library, runner }) {
  const root = document.querySelector('#app');
  let selectedId = library.list()[0]?.id;
  let busy = false;

  function notify(message) {
    const el = document.querySelector('#toast');
    el.textContent = message;
    el.classList.add('visible');
    clearTimeout(notify.timer);
    notify.timer = setTimeout(() => el.classList.remove('visible'), 2400);
  }

  function parameterField(p) {
    const name = esc(p.key);
    if (p.type === 'boolean') return `<label class="checkbox-field"><input type="checkbox" name="${name}" ${p.default ? 'checked' : ''}>${esc(p.label)}</label>`;
    const field = p.type === 'select'
      ? `<select name="${name}">${p.options.map(v => `<option ${v === p.default ? 'selected' : ''}>${esc(v)}</option>`).join('')}</select>`
      : `<input name="${name}" type="${p.type === 'number' ? 'number' : 'text'}" ${p.type === 'number' ? 'step="any"' : ''} value="${esc(p.default ?? '')}" ${p.required ? 'required' : ''} placeholder="${['file', 'directory'].includes(p.type) ? '输入本地路径' : '请输入' + esc(p.label)}">`;
    return `<label>${esc(p.label)}${p.required ? '<span class="required"> *</span>' : ''}${field}</label>`;
  }

  function detail(tool) {
    if (!tool) return `<div class="empty">${icon('box')}<h1>还没有工具</h1><button class="primary" data-import>${icon('plus')} 导入工具</button></div>`;
    return `<section class="tool-detail">
      <div class="detail-heading"><span class="tool-symbol ${esc(tool.color)}">${icon(tool.icon)}</span><div><h1>${esc(tool.name)}</h1><div class="metadata">${tool.mode === 'enhanced' ? '协议工具' : '普通工具'}<span>·</span>v${esc(tool.version)}</div></div></div>
      ${tool.description ? `<p class="description">${esc(tool.description)}</p>` : ''}
      <div class="path-row">${icon('folder')}<code>${esc(tool.location)}</code></div>
      <form id="run-form"><fieldset>
        ${tool.parameters.length ? `<div class="form-section-label">运行参数</div><div class="parameter-fields">${tool.parameters.map(parameterField).join('')}</div>` : ''}
        <div class="launch-row"><button class="primary launch" type="submit">${icon('play')} 启动工具</button><span class="demo-note">前端 Demo · 模拟启动</span></div>
      </fieldset></form>
      <div id="output" aria-live="polite"></div>
    </section>`;
  }

  function render() {
    const tools = library.list();
    const tool = tools.find(t => t.id === selectedId) || tools[0];
    selectedId = tool?.id;
    root.innerHTML = `<div class="launcher">
      <aside class="sidebar"><div class="brand">${icon('box')}<span>Mini_toolbox</span></div>
        <div class="list-heading">工具 <span class="tool-count">${tools.length}</span></div>
        <nav class="tool-list" aria-label="已有工具">${tools.map((t, i) => `<div class="tool-row ${t.id === selectedId ? 'selected' : ''}">
          <button class="tool-select" data-select="${esc(t.id)}" ${t.id === selectedId ? 'aria-current="true"' : ''} title="${esc(t.name)}"><span class="list-symbol ${esc(t.color)}">${icon(t.icon)}</span><span class="tool-name">${esc(t.name)}</span></button>
          <div class="move-controls"><button data-move="up" data-id="${esc(t.id)}" aria-label="上移${esc(t.name)}" title="上移" ${i === 0 ? 'disabled' : ''}>${icon('up')}</button><button data-move="down" data-id="${esc(t.id)}" aria-label="下移${esc(t.name)}" title="下移" ${i === tools.length - 1 ? 'disabled' : ''}>${icon('down')}</button></div>
        </div>`).join('')}</nav>
        <button class="import-button" data-import>${icon('plus')} 导入工具</button>
      </aside>
      <main><header class="main-header"><span>${tool ? esc(tool.name) : '工具'}</span><span class="local-label"><i></i> 本地</span></header><div class="detail-container">${detail(tool)}</div></main>
    </div>`;
  }

  root.addEventListener('click', e => {
    const button = e.target.closest('button');
    if (!button || busy) return;
    try {
      if (button.hasAttribute('data-import')) showImportDialog({ root, library, onImported(tool) { selectedId = tool.id; render(); notify('已导入 ' + tool.name); } });
      if (button.dataset.select && selectedId !== button.dataset.select) { selectedId = button.dataset.select; render(); }
      if (button.dataset.move) {
        // Reordering must retain all draft values, including unchecked booleans.
        const form = root.querySelector('#run-form');
        const draft = form ? [...form.elements].filter(el => el.name).map(el => ({ name:el.name, value:el.value, checked:el.checked })) : [];
        library.move(button.dataset.id, button.dataset.move);
        render();
        for (const value of draft) {
          const input = root.querySelector('#run-form')?.elements.namedItem(value.name);
          if (input) { input.value = value.value; if (input.type === 'checkbox') input.checked = value.checked; }
        }
        root.querySelector(`button[data-move="${button.dataset.move}"][data-id="${CSS.escape(button.dataset.id)}"]`)?.focus();
      }
    } catch (error) { notify(error.message); }
  });

  root.addEventListener('submit', async e => {
    if (e.target.id !== 'run-form') return;
    e.preventDefault();
    if (busy) return;
    const tool = library.get(selectedId);
    const values = Object.fromEntries(new FormData(e.target));
    for (const p of tool.parameters) {
      if (p.type === 'boolean') values[p.key] = !!values[p.key];
      if (p.type === 'number' && values[p.key] !== '') values[p.key] = Number(values[p.key]);
    }
    busy = true;
    const fieldset = e.target.querySelector('fieldset');
    const button = e.target.querySelector('[type="submit"]');
    fieldset.disabled = true;
    // Disable navigation while a task owns the current detail view.
    const navigation = [...root.querySelectorAll('.sidebar button:not(:disabled)')];
    navigation.forEach(el => { el.disabled = true; });
    button.textContent = '正在模拟启动…';
    const output = root.querySelector('#output');
    output.innerHTML = '<p class="running">正在模拟启动…</p>';
    try {
      const result = await runner.execute({ toolId:tool.id, toolName:tool.name, parameters:tool.parameters, values });
      output.innerHTML = `<div class="output-header ${result.status === 'failed' ? 'failed' : ''}">${icon(result.status === 'failed' ? 'close' : 'check')}${result.status === 'failed' ? '模拟失败' : '模拟完成'}<span>${(result.duration / 1000).toFixed(2)}s</span></div><pre>${esc(result.output)}</pre>`;
    } catch (error) { output.innerHTML = `<p class="error" role="alert">${esc(error.message)}</p>`; }
    finally { busy = false; fieldset.disabled = false; navigation.forEach(el => { el.disabled = false; }); button.innerHTML = `${icon('play')} 启动工具`; }
  });

  render();
}
