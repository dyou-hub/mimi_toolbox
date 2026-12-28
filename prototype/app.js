(() => {
  'use strict';
  const tools = [
    {id:'lan',name:'局域网控制',category:'网络工具',icon:'network',color:'blue',description:'让局域网里的设备，从这里连接。发现设备、管理连接，构建你的本地控制中心。',tags:['设备互联','远程管理'],mode:'内嵌页面 / 本地服务',features:[['发现你的设备','未来按授权范围发现局域网设备，提供清晰的在线与离线状态。'],['管理连接与会话','未来支持设备配对、连接管理与会话状态；控制范围由具体工具确定。'],['一个集中的控制入口','按实际支持的功能设计控制面板，接入失败时给出明确原因。']]},
    {id:'cooler',name:'黑鲨散热器',category:'设备控制',icon:'fan',color:'mint',description:'为你的散热设备留一个专属面板。连接设备、切换档位，按你的节奏保持冷静。',tags:['散热管理','硬件设备'],mode:'内嵌页面 / 外部应用',features:[['设备连接','先验证具体型号、连接方式与可用协议，再实现设备连接。'],['散热档位','未来根据真实设备能力提供档位调节，不假定全部型号支持。'],['设备状态','只展示可实际读取的设备数据；未连接时给出明确空态。']]},
    {id:'environment',name:'本地环境',category:'开发工具',icon:'terminal',color:'sand',description:'已经配好的环境，一眼就能找到。集中展示本地工具、版本与路径，少一点来回查找。',tags:['环境一览','开发配置'],mode:'优先接入现有程序',features:[['集中查看环境','接入已有环境工具的数据或入口；当前不扫描本机。'],['版本与路径','未来展示已检测到的真实版本与安装位置，不生成虚假数据。'],['复用你的现有工具','优先复用已有成果；首版聚焦展示，不自动安装或修改配置。']]}
  ];
  const storageKey = 'mimi-toolbox-design-v1';
  let storageAvailable = true;
  let saved = {};
  try { saved = JSON.parse(localStorage.getItem(storageKey) || '{}') || {}; } catch { storageAvailable = false; }
  const state = {page:'home',toolId:null,category:'全部',query:'',favorites:new Set(Array.isArray(saved.favorites) ? saved.favorites.filter(id => tools.some(t => t.id === id)) : []),compact:saved.compact === true,startView:saved.startView === 'favorites' ? 'favorites' : 'home'};
  state.page = state.startView;
  const page = document.getElementById('page');
  const modal = document.getElementById('modal');
  let toastTimer, returnFocus;
  const icon = (name, cls = '') => `<svg class="${cls}" aria-hidden="true"><use href="#i-${name}"/></svg>`;
  const escape = value => String(value).replace(/[&<>"']/g, c => ({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'}[c]));

  function toast(message) {
    const target = document.getElementById('toast');
    target.textContent = message;
    target.classList.add('visible');
    clearTimeout(toastTimer);
    toastTimer = setTimeout(() => target.classList.remove('visible'), 2800);
  }
  function persist() {
    try {
      localStorage.setItem(storageKey, JSON.stringify({favorites:[...state.favorites],compact:state.compact,startView:state.startView}));
      storageAvailable = true;
      return true;
    } catch {
      storageAvailable = false;
      toast('浏览器无法保存偏好，本次操作仅在当前页面生效');
      return false;
    }
  }
  function searchBox() {
    return `<label class="search-box">${icon('search')}<input type="search" id="search" placeholder="搜索你的工具…" aria-label="搜索工具名称、描述或类别" value="${escape(state.query)}" autocomplete="off"><kbd>Ctrl K</kbd></label>`;
  }
  function pageHeading(eyebrow, title, description, actions = '') {
    return `<header class="page-heading"><div><span class="eyebrow">${eyebrow}</span><h1>${title}</h1><p>${description}</p></div>${actions ? `<div class="page-actions">${actions}</div>` : ''}</header>`;
  }
  function renderSidebar() {
    document.getElementById('tool-nav').innerHTML = tools.map(tool => `<button class="nav-item ${state.page === 'tool' && state.toolId === tool.id ? 'active' : ''}" data-tool="${tool.id}" title="${tool.name} · 规划示例" aria-label="${tool.name}，规划示例" ${state.page === 'tool' && state.toolId === tool.id ? 'aria-current="page"' : ''}>${icon(tool.icon)}<span>${tool.name}</span><span class="nav-tool-dot"></span></button>`).join('');
    document.querySelectorAll('[data-page]').forEach(button => {
      const active = button.dataset.page === state.page;
      button.classList.toggle('active', active);
      if (active) button.setAttribute('aria-current','page'); else button.removeAttribute('aria-current');
      if (innerWidth <= 650) button.title = button.textContent.trim();
    });
    document.getElementById('favorite-count').textContent = state.favorites.size;
    document.body.classList.toggle('compact',state.compact);
    const labels = {home:'工作台',favorites:'我的收藏',settings:'设置',about:'关于 Mimi',tool:tools.find(t => t.id === state.toolId)?.name};
    document.getElementById('breadcrumb-current').textContent = labels[state.page] || '工作台';
    document.title = `${labels[state.page]} · Mimi_toolbox`;
  }
  function favoriteButton(tool) {
    const selected = state.favorites.has(tool.id);
    return `<button class="icon-button favorite-button ${selected ? 'selected' : ''}" data-favorite="${tool.id}" aria-pressed="${selected}" aria-label="${selected ? '取消收藏' : '收藏'}${tool.name}" title="${selected ? '取消收藏' : '收藏'}">${icon('star')}</button>`;
  }
  function toolCard(tool) {
    return `<article class="tool-card"><div class="card-top"><div class="tool-icon ${tool.color}">${icon(tool.icon)}</div><div class="card-tools"><span class="plan-badge">规划中</span>${favoriteButton(tool)}</div></div><button class="card-title" data-tool="${tool.id}" aria-label="查看${tool.name}的规划">${tool.name}</button><p class="card-description">${tool.description}</p><div class="card-tags">${tool.tags.map(tag => `<span>${tag}</span>`).join('')}</div><div class="card-bottom"><span>${tool.category}</span><span class="open-hint">查看规划${icon('arrow')}</span></div></article>`;
  }
  function visibleTools() {
    const query = state.query.trim().toLocaleLowerCase();
    return tools.filter(tool => (state.page !== 'favorites' || state.favorites.has(tool.id)) && (state.category === '全部' || state.category === tool.category) && (!query || `${tool.name} ${tool.description} ${tool.category} ${tool.tags.join(' ')}`.toLocaleLowerCase().includes(query)));
  }
  function renderCatalog() {
    const visible = visibleTools();
    const grid = document.getElementById('tool-grid');
    if (!grid) return;
    document.getElementById('result-count').textContent = `${visible.length} 个${state.page === 'favorites' ? '收藏' : '规划示例'}`;
    document.querySelectorAll('[data-category]').forEach(button => {
      const active = state.category === button.dataset.category;
      button.classList.toggle('active',active);
      button.setAttribute('aria-pressed',String(active));
    });
    if (visible.length) grid.innerHTML = visible.map(toolCard).join('');
    else {
      const emptyFavorites = state.page === 'favorites' && state.favorites.size === 0;
      grid.innerHTML = `<div class="empty-results">${icon(emptyFavorites ? 'star' : 'search')}<h2>${emptyFavorites ? '把顺手的工具，留在这里' : '没有找到匹配的工具'}</h2><p>${emptyFavorites ? '点击工具卡片上的星标，就能收藏这个规划示例。' : '换个关键词，或清空筛选再试试。'}</p><button class="button ghost" data-action="${emptyFavorites ? 'home' : 'clear'}">${emptyFavorites ? '浏览工具目录' : '清空搜索与筛选'}</button></div>`;
    }
  }
  function homeView() {
    const isFavorites = state.page === 'favorites';
    const heading = pageHeading(isFavorites ? 'YOUR FAVORITES' : 'YOUR PERSONAL WORKSPACE',isFavorites ? '我的收藏' : '工作台',isFavorites ? '给常用的工具留一个更近的位置。' : '不同的工具，同一个顺手的入口。',`${searchBox()}<button class="button primary" data-action="add">${icon('plus')}添加工具</button>`);
    const overview = `<section class="overview-strip" aria-label="工具概况"><div class="stat"><div class="stat-icon">${icon('grid')}</div><div><div class="stat-label">工具规划</div><div class="stat-value">03<small>个</small></div></div></div><div class="stat"><div class="stat-icon">${icon('box')}</div><div><div class="stat-label">已接入</div><div class="stat-value muted">00<small>个</small></div></div></div><div class="stat"><div class="stat-icon">${icon('clock')}</div><div><div class="stat-label">运行中</div><div class="stat-value muted">00<small>个</small></div></div></div><div class="workspace-status">${icon('monitor')}<div><strong>你的本地工作空间</strong><small>从一个工具开始，慢慢丰富。</small></div></div></section>`;
    const bottom = `<div class="content-bottom"><section class="panel"><header class="panel-heading"><h2>${icon('clock')}最近使用</h2><span>等待第一个真实工具</span></header><div class="recent-empty"><div class="empty-icon">${icon('folder')}</div><div><strong>还没有使用记录</strong><p>工具接入后，从这里继续上次的工作。</p></div></div></section><section class="panel"><header class="panel-heading"><h2>${icon('link')}慢慢搭建你的工具箱</h2><span>QUICK START</span></header><div class="guide-list"><div class="guide-step"><span class="guide-number">1</span><strong>做好一个自己的工具</strong><span>从想法开始</span></div><div class="guide-step"><span class="guide-number">2</span><strong>把它接入 Mimi_toolbox</strong><span>统一入口</span></div><div class="guide-step"><span class="guide-number">3</span><strong>在左侧，随时找到它</strong><span>触手可及</span></div></div></section></div><div class="callout">${icon('info')}当前为设计预览。以上工具均是规划示例，尚未接入实际功能。</div>`;
    page.innerHTML = heading + (isFavorites ? '' : overview) + `<section aria-labelledby="catalog-title"><header class="section-header"><div class="section-title"><h2 id="catalog-title">${isFavorites ? '已收藏的规划' : '工具目录'}</h2><span class="section-count">${isFavorites ? state.favorites.size : '03'}</span></div><span class="view-label">${icon('grid')}卡片视图</span></header><div class="filters" role="group" aria-label="按类别筛选">${['全部','网络工具','设备控制','开发工具'].map(category => `<button class="filter ${state.category === category ? 'active' : ''}" data-category="${category}" aria-pressed="${state.category === category}">${category}</button>`).join('')}<span class="result-count" id="result-count" role="status" aria-live="polite"></span></div><div class="tool-grid" id="tool-grid"></div></section>` + (isFavorites ? '' : bottom);
    renderCatalog();
  }
  function toolView() {
    const tool = tools.find(t => t.id === state.toolId);
    if (!tool) { navigate('home'); return; }
    page.innerHTML = `<button class="back-button" data-action="home">${icon('back')}返回工具目录</button><header class="detail-header"><div class="tool-icon ${tool.color}">${icon(tool.icon)}</div><div><span class="eyebrow">TOOL PREVIEW</span><h1>${tool.name}<span class="plan-badge">规划中</span></h1><p>${tool.category} · 为下一个顺手的工具，先留好位置</p></div><button class="button ghost" data-favorite="${tool.id}" aria-pressed="${state.favorites.has(tool.id)}">${icon('star')}${state.favorites.has(tool.id) ? '已收藏规划' : '收藏这个规划'}</button></header><div class="notice">${icon('info')}<div><strong>这是一张规划卡片</strong><p>此页面用于确认工具在 Mimi_toolbox 中的呈现方式。具体功能尚未开发或接入，不连接设备，也不执行操作。</p></div></div><div class="detail-layout"><section class="panel"><h2>期待它能做什么</h2><div class="feature-list">${tool.features.map(([title,description]) => `<div class="feature-row">${icon('check')}<div><h3>${title}</h3><p>${description}</p></div></div>`).join('')}</div></section><section class="panel"><h2>工具信息</h2><dl class="definition-list"><div><dt>当前状态</dt><dd>规划中 · 未接入</dd></div><div><dt>工具分类</dt><dd>${tool.category}</dd></div><div><dt>建议接入</dt><dd>${tool.mode}</dd></div><div><dt>版本</dt><dd>待开发后确定</dd></div><div><dt>运行记录</dt><dd>暂无</dd></div></dl></section></div><p class="detail-footnote">后续按工具的实际形态接入：可以是内嵌页面，也可以打开已有的独立应用。<br>工具功能与接入方式将在实现阶段确定。</p><button class="button ghost" style="margin-top:20px" data-action="integration">${icon('link')}查看接入方式</button>`;
  }
  function settingsView() {
    page.innerHTML = pageHeading('MAKE IT YOURS','设置','让这个空间，更符合你的使用习惯。') + `<div class="settings-section"><h2>界面与工作空间</h2><div class="setting-row"><div><h3>深色外观</h3><p>以炭黑背景和低饱和强调色，保持内容清晰。</p></div><span class="setting-value">当前设计</span></div><div class="setting-row"><div><h3>紧凑卡片</h3><p>减少工具卡片的留白，在同一屏幕看到更多内容。</p></div><button class="switch" role="switch" aria-label="紧凑卡片" aria-checked="${state.compact}" data-action="compact"></button></div><div class="setting-row"><div><h3>启动视图</h3><p>下次打开此原型时，先进入哪个页面。</p></div><select id="start-view" aria-label="启动视图"><option value="home" ${state.startView === 'home' ? 'selected' : ''}>工作台</option><option value="favorites" ${state.startView === 'favorites' ? 'selected' : ''}>我的收藏</option></select></div><h2>原型数据</h2><div class="setting-row"><div><h3>恢复默认偏好</h3><p>清空本浏览器的收藏，恢复标准卡片与工作台启动视图。</p></div><button class="button ghost" data-action="reset">恢复默认</button></div><p class="settings-note">${icon('info')}这些偏好${storageAvailable ? '仅保存在当前浏览器，不会修改系统设置。' : '无法在当前浏览器持久保存，刷新后可能丢失。'}</p></div>`;
  }
  function aboutView() {
    page.innerHTML = pageHeading('A LITTLE SPACE FOR BIG IDEAS','关于 Mimi','让你自己做的工具，有一个共同的家。') + `<section class="panel about-panel"><div class="about-brand"><div class="brand-mark"><span>m</span><i></i></div><div><h2>Mimi_toolbox</h2><p>你的个人工具空间</p></div></div><p>今天是一个工具，明天可能是一个新想法。<br>无论是设备控制、环境展示，还是毫不相干的小功能，都可以在这里找到自己的位置。</p><dl class="definition-list"><div><dt>设计版本</dt><dd>v0.1</dd></div><div><dt>当前阶段</dt><dd>产品规划与 UI 原型</dd></div><div><dt>真实工具</dt><dd>尚未接入</dd></div><div><dt>原型运行方式</dt><dd>本地浏览器 · 无远程资源</dd></div></dl><div class="about-actions"><a class="button ghost" href="../docs/项目计划书.md" target="_blank" rel="noopener">${icon('folder')}项目计划书</a><button class="button primary" data-action="integration">${icon('link')}了解工具接入</button></div></section>`;
  }
  function render() {
    renderSidebar();
    if (state.page === 'home' || state.page === 'favorites') homeView();
    else if (state.page === 'tool') toolView();
    else if (state.page === 'settings') settingsView();
    else aboutView();
  }
  function navigate(next,toolId = null) {
    state.page = next;
    state.toolId = toolId;
    state.query = '';
    state.category = '全部';
    render();
    window.scrollTo({top:0,behavior:'instant'});
    document.getElementById('main').focus({preventScroll:true});
  }
  function showModal(kind) {
    returnFocus = document.activeElement;
    const integration = kind === 'integration';
    document.getElementById('modal-content').innerHTML = `<header class="modal-header"><div><h2 id="modal-title">${integration ? '每种工具，都有自己的接入方式' : '给新工具留一个位置'}</h2><p>${integration ? '后续按实际工具形态选择，统一从左侧打开。' : '当前先确认设计，真实接入将在桌面版中实现。'}</p></div><button class="icon-button" data-action="close-modal" aria-label="关闭弹窗">${icon('close')}</button></header><div class="modal-body"><p>${integration ? '不必把每个工具做成相同的样子。已有的独立程序，也可以先作为外部应用接入。' : '以后做好的工具，会通过注册入口出现在这里。当前原型仅展示接入思路，不读取文件，也不安装或启动程序。'}</p><div class="modal-option">${icon('grid')}<div><strong>内嵌工具页面</strong><p>在工具箱的主区域中使用，导航与外观统一。</p></div><span>内置模块</span></div><div class="modal-option">${icon('monitor')}<div><strong>已有的独立应用</strong><p>保留原来的程序，从统一入口打开。</p></div><span>外部应用</span></div><div class="modal-option">${icon('network')}<div><strong>本地服务面板</strong><p>连接独立运行的本地服务，呈现工具页面。</p></div><span>服务接入</span></div></div><footer class="modal-footer"><span>接入能力尚未实现</span><button class="button primary" data-action="close-modal">知道了</button></footer>`;
    modal.showModal();
    modal.querySelector('button').focus();
  }
  modal.addEventListener('close',() => { if (returnFocus?.isConnected) returnFocus.focus(); });
  modal.addEventListener('click',event => {
    if (event.target === modal) {
      const box = modal.getBoundingClientRect();
      if (event.clientX < box.left || event.clientX > box.right || event.clientY < box.top || event.clientY > box.bottom) modal.close();
    }
  });
  document.addEventListener('click',event => {
    const button = event.target.closest('button');
    if (!button) return;
    if (button.dataset.page) { navigate(button.dataset.page); return; }
    if (button.dataset.tool) { navigate('tool',button.dataset.tool); return; }
    if (button.dataset.favorite) {
      const toolId = button.dataset.favorite;
      if (state.favorites.has(toolId)) state.favorites.delete(toolId); else state.favorites.add(toolId);
      const stored = persist();
      const focusId = button.dataset.favorite;
      renderSidebar();
      if (state.page === 'tool') toolView(); else {
        renderCatalog();
        const count = page.querySelector('.section-count');
        if (state.page === 'favorites' && count) count.textContent = state.favorites.size;
      }
      const replacement = page.querySelector(`[data-favorite="${focusId}"]`);
      if (replacement) replacement.focus({preventScroll:true});
      else page.querySelector('.empty-results button, [data-category]')?.focus({preventScroll:true});
      if (stored) toast(state.favorites.has(toolId) ? '已收藏规划 · 当前浏览器已保存' : '已取消收藏');
      return;
    }
    if (button.dataset.category) {
      state.category = button.dataset.category;
      renderCatalog();
      return;
    }
    switch (button.dataset.action) {
      case 'add': showModal('add'); break;
      case 'integration': showModal('integration'); break;
      case 'close-modal': modal.close(); break;
      case 'home': navigate('home'); break;
      case 'clear':
        state.query = ''; state.category = '全部';
        document.getElementById('search').value = '';
        renderCatalog(); document.getElementById('search').focus(); break;
      case 'compact':
        state.compact = !state.compact;
        document.body.classList.toggle('compact',state.compact);
        button.setAttribute('aria-checked',String(state.compact));
        if (persist()) toast(state.compact ? '已切换为紧凑卡片' : '已恢复标准卡片');
        break;
      case 'reset':
        state.favorites.clear(); state.compact = false; state.startView = 'home';
        if (persist()) toast('已恢复默认偏好');
        render(); page.querySelector('[data-action="reset"]')?.focus({preventScroll:true}); break;
    }
  });
  document.addEventListener('input',event => {
    if (event.target.id === 'search') {state.query = event.target.value; renderCatalog();}
  });
  document.addEventListener('change',event => {
    if (event.target.id === 'start-view') {
      state.startView = event.target.value === 'favorites' ? 'favorites' : 'home';
      if (persist()) toast('启动视图已保存，下次打开原型时生效');
    }
  });
  document.addEventListener('keydown',event => {
    if ((event.ctrlKey || event.metaKey) && event.key.toLowerCase() === 'k') {
      event.preventDefault();
      if (modal.open) return;
      if (!document.getElementById('search')) navigate('home');
      document.getElementById('search').focus();
    }
    if (event.key === 'Tab' && modal.open) {
      const focusable = [...modal.querySelectorAll('button, a, input, select, [tabindex="0"]')].filter(el => !el.disabled);
      const first = focusable[0],last = focusable[focusable.length - 1];
      if (event.shiftKey && document.activeElement === first) {event.preventDefault(); last.focus();}
      else if (!event.shiftKey && document.activeElement === last) {event.preventDefault(); first.focus();}
    }
  });
  render();
  if (!storageAvailable) toast('浏览器存储不可用，偏好仅在本次预览中生效');
})();
