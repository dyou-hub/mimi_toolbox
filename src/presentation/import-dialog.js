import { icon, esc } from './icons.js';

export function showImportDialog({ root, library, onImported }) {
  const previousFocus = document.activeElement;
  const dialog = document.createElement('dialog');
  dialog.setAttribute('aria-labelledby', 'import-title');
  let mode = 'standard';
  const drafts = { standard:{}, enhanced:{} };
  const close = () => { dialog.close(); dialog.remove(); previousFocus?.focus(); };

  function render() {
    const draft = drafts[mode];
    dialog.innerHTML = `<div class="dialog-heading"><h2 id="import-title">导入工具</h2><button class="icon-button" data-close aria-label="关闭">${icon('close')}</button></div>
      <div class="import-tabs"><button type="button" data-mode="standard" class="${mode === 'standard' ? 'active' : ''}">普通工具</button><button type="button" data-mode="enhanced" class="${mode === 'enhanced' ? 'active' : ''}">协议工具</button></div>
      <form id="import-form"><div class="dialog-body">
        ${mode === 'standard' ? `<label>工具名称<span class="required"> *</span><input name="name" required maxlength="80" value="${esc(draft.name)}" placeholder="例如：截图工具"></label><label>可执行文件路径<span class="required"> *</span><input name="location" required value="${esc(draft.location)}" placeholder="D:/MyTools/tool.exe"></label>` : `<label>协议文件<input id="manifest-file" type="file" accept=".json,application/json"></label><label>协议 JSON<span class="required"> *</span><textarea name="manifest" required rows="6" placeholder="选择或粘贴 mini-tool.json">${esc(draft.manifest)}</textarea></label><label>工具所在目录<span class="required"> *</span><input name="location" required value="${esc(draft.location)}" placeholder="tools/my-tool 或 D:/MyTools/my-tool"></label>`}
        <p class="hint">可放在 tools/，也可使用外部路径。Demo 仅登记，不复制或执行文件。</p><p class="error" id="import-error" role="alert"></p>
      </div><div class="dialog-footer"><button type="button" class="secondary" data-close>取消</button><button class="primary" type="submit">导入工具</button></div></form>`;
  }
  dialog.addEventListener('click', e => {
    const button = e.target.closest('button');
    if (button?.hasAttribute('data-close')) close();
    if (button?.dataset.mode) {
      drafts[mode] = Object.fromEntries(new FormData(dialog.querySelector('form')));
      mode = button.dataset.mode;
      render();
    }
    if (e.target === dialog) close();
  });
  dialog.addEventListener('cancel', e => { e.preventDefault(); close(); });
  dialog.addEventListener('change', async e => {
    if (e.target.id !== 'manifest-file') return;
    try {
      const file = e.target.files[0];
      if (!file) return;
      if (file.size > 1048576) throw new Error('协议文件不能超过 1 MB');
      const content = await file.text();
      if (mode === 'enhanced' && dialog.isConnected) dialog.querySelector('[name="manifest"]').value = content;
    } catch (error) { if (dialog.isConnected) dialog.querySelector('#import-error').textContent = error.message; }
  });
  dialog.addEventListener('submit', e => {
    e.preventDefault();
    const data = Object.fromEntries(new FormData(e.target));
    try {
      const tool = mode === 'standard' ? library.importStandard({ name:data.name.trim(), location:data.location.trim() }) : library.importManifest(data.manifest, data.location.trim());
      close();
      onImported(tool);
    } catch (error) { dialog.querySelector('#import-error').textContent = error.message; }
  });
  render();
  root.append(dialog);
  dialog.showModal();
}
