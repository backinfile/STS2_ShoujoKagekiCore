(async () => {
  'use strict';
  const $ = id => document.getElementById(id);
  const {escape, cardFace, fitCards, filterButtons, sortControls} = WorkbenchCatalog;
  const assets = JSON.parse($('native-assets').textContent);
  const assetURL = id => assets[id];
  $('brand-icon').src = assetURL('card-icon');
  document.documentElement.style.setProperty('--ancient-mask', 'url("' + assetURL('ancient-portrait-mask-large') + '")');

  let data;
  try {
    const response = await fetch($('native-data').dataset.src, {cache:'no-cache'});
    if (!response.ok) throw Error();
    ({data} = await response.json());
  } catch {
    $('work-area').innerHTML = '<div class="empty" role="alert">资料载入失败 <button class="button" id="retry">重试</button></div>';
    $('retry').onclick = () => location.reload();
    return;
  }

  const collections = {cards:data.cards, relics:data.meta.relics, ancients:data.ancients};
  const titles = {cards:'卡池', relics:'遗物', ancients:'先古之民'};
  const byId = Object.fromEntries(Object.entries(collections).map(([key, entries]) => [key, new Map(entries.map(e => [e.id,e]))]));
  const characters = ['ironclad','silent','regent','necrobinder','defect','fool'];
  const owners = new Map([...data.cards, ...data.meta.relics].map(e => [e.ownerId,e.owner]));
  const professions = characters.filter(id => owners.has(id)).map(value => ({value,label:owners.get(value)}));
  const cardPool = entry => characters.includes(entry.ownerId) ? '角色' : entry.owner;
  const types = ['攻击','技能','能力','状态','诅咒','任务'];
  const rarities = ['基础','普通','罕见','稀有','先古','事件','衍生','状态','诅咒','任务'];
  const sorts = [['natural','自然排序'],['id','编号'],['name','名称'],['cost','费用'],['rarity','稀有度'],['type','类型']]
    .map(([value,label]) => ({value,label}));
  const keywords = [...new Set(data.cards.flatMap(card => [...card.keywords, ...card.upgradedKeywords]))];
  const filterKeys = {cards:['owner','cardPool','multiplayerOnly','type','rarity','cost','term'], relics:['owner','rarity'], ancients:[]};
  const collator = new Intl.Collator('zh-CN',{numeric:true});
  const fresh = () => ({search:'', sort:'natural', descending:false, upgraded:false});
  const tabs = Object.fromEntries(Object.keys(collections).map(key => [key, fresh()]));
  let tab, selected;
  const ui = () => tabs[tab];
  const field = (card, base, upgraded) => ui().upgraded ? card[upgraded] : card[base];
  const cost = card => field(card,'cost','upgradedCost');
  const terms = card => field(card,'keywords','upgradedKeywords');
  const mobile = JunnaMobileLayout.create({dom:$, fitCards, closeInspector() {
    if (tab !== 'ancients') select(null);
  }});

  function readRoute() {
    const params = new URLSearchParams(location.hash.slice(1));
    tab = Object.hasOwn(collections,params.get('tab')) ? params.get('tab') : 'cards';
    selected = byId[tab].has(params.get('id')) ? params.get('id') : null;
    tabs[tab] = fresh();
    ui().search = params.get('search') || '';
    for (const key of filterKeys[tab]) if (params.has(key)) ui()[key] = JunnaFilters.decode(params.get(key));
    if (sorts.some(option => option.value === params.get('sort'))) ui().sort = params.get('sort');
    ui().upgraded = params.get('upgraded') === '1';
    ui().descending = params.get('descending') === '1';
  }

  function saveRoute() {
    const params = new URLSearchParams({tab});
    if (selected) params.set('id',selected);
    if (ui().search) params.set('search',ui().search);
    for (const key of filterKeys[tab]) if (ui()[key] && ui()[key] !== 'all') params.set(key,JunnaFilters.encode(ui()[key]));
    if (tab === 'cards') {
      if (ui().sort !== 'natural') params.set('sort',ui().sort);
      if (ui().descending) params.set('descending','1');
      if (ui().upgraded) params.set('upgraded','1');
    }
    history.replaceState(null,'','#' + params);
  }

  function matches(entry) {
    const query = ui().search.trim().toLowerCase();
    if (query && ![entry.name,entry.id,entry.owner,entry.text,entry.upgradedText,entry.epithet,entry.unlock,
      ...(entry.keywords || []),...(entry.upgradedKeywords || []),...(entry.selectionRules || [])]
      .join(' ').toLowerCase().includes(query)) return false;
    const match = (key, value) => JunnaFilters.matches(ui()[key],value);
    if (!match('owner',entry.ownerId) || !match('rarity',entry.rarity)) return false;
    if (tab !== 'cards') return true;
    const energy = cost(entry);
    return match('cardPool',cardPool(entry)) && match('multiplayerOnly',entry.multiplayerOnly === true) &&
      match('type',entry.type) && match('term',terms(entry)) &&
      match('cost', typeof energy === 'number' && energy >= 3 ? '3+' : String(energy));
  }

  function compareCards(a,b) {
    const byCost = (cost(a) === 'X' ? Infinity : cost(a)) - (cost(b) === 'X' ? Infinity : cost(b));
    const byRarity = rarities.indexOf(a.rarity) - rarities.indexOf(b.rarity);
    const byType = types.indexOf(a.type) - types.indexOf(b.type);
    const order = {natural:byRarity || byType || byCost, cost:byCost, rarity:byRarity, type:byType,
      name:collator.compare(a.name,b.name)};
    return (order[ui().sort] || collator.compare(a.id,b.id)) * (ui().descending ? -1 : 1);
  }

  function renderSidebar() {
    const group = (label,key,values) => filterButtons(label,key,values,ui()[key]);
    const search = '<label class="field"><span class="field-label">搜索</span><input id="filter-search" type="search" value="' +
      escape(ui().search) + '" placeholder="' + (tab === 'cards' ? '卡名、牌面、词条' : '名称、编号、效果') + '" autocomplete="off"></label>';
    let filters = '';
    if (tab === 'cards') {
      filters = group('职业','owner',professions) + group('卡池','cardPool',[...new Set(data.cards.map(cardPool))]) +
        group('模式','multiplayerOnly',[{value:'true',label:'联机牌'}]) + group('类型','type',types) + group('稀有度','rarity',rarities) +
        group('费用','cost',['0','1','2','3+','X',{value:'-1',label:'无费用'}]) + group('关键词','term',keywords);
    } else if (tab === 'relics') {
      const shared = [...new Set(collections.relics.map(e => e.ownerId))].filter(id => !characters.includes(id));
      filters = group('职业','owner',[...professions,...shared.map(value => ({value,label:owners.get(value)}))]) +
        group('稀有度','rarity',[...new Set(collections.relics.map(e => e.rarity))]);
    }
    $('sidebar').innerHTML = search + filters + '<div class="sidebar-bottom"><button class="button" data-action="clear-filters">重置筛选</button></div>';
  }

  function richText(text,base) {
    const numbers = base?.match(/\d+/g) || [];
    let at = 0;
    return escape(text).replace(/\d+|不能被打出|格挡|消耗|保留|虚弱|易伤|奇巧|固有|虚无|永恒/g, word => {
      if (/^\d/.test(word)) return base && numbers[at++] !== word ? '<span class="text-green">' + word + '</span>' : word;
      return '<span class="text-gold">' + word + '</span>';
    });
  }

  function face(card,lazy) {
    const energyIcon = assets['energy-' + card.ownerId] ? 'energy-' + card.ownerId : 'energy-colorless';
    return cardFace({...card, art:card.uid}, ui().upgraded, lazy, {assetURL,richText,energyIcon});
  }
  function link(collection,id) {
    return '<button class="text-button" data-collection="' + collection + '" data-id="' + escape(id) + '">' +
      escape(byId[collection].get(id).name) + '</button>';
  }
  function tile(entry,index) {
    const active = entry.id === selected;
    const open = ' data-collection="' + tab + '" data-id="' + escape(entry.id) + '" aria-label="查看 ' +
      escape(entry.name) + '" aria-expanded="' + active + '" aria-controls="inspector"';
    if (tab === 'cards') return '<article class="card-entry' + (active ? ' selected' : '') + '" data-owner="' +
      escape(entry.ownerId) + '"><button class="card-button"' + open + '>' + face(entry,index >= 4) +
      '</button><div class="card-caption"><span>' + escape(entry.id) + ' · ' + escape(entry.rarity) +
      '</span><span>' + escape(entry.owner) + '</span></div></article>';
    return '<article class="relic-entry' + (active ? ' selected' : '') + '"><button class="relic-open"' + open +
      '><span class="relic-tile-heading"><img class="relic-icon" alt="" loading="lazy" src="' + assetURL(entry.uid) +
      '"><span class="relic-heading"><span class="relic-name">' + escape(entry.name) + '</span><span class="relic-rarity">' +
      escape(entry.owner + ' · ' + entry.rarity) + '</span></span></span><span class="relic-effect">' + escape(entry.text) + '</span></button></article>';
  }

  const paragraph = text => '<p>' + escape(text) + '</p>';
  const bullets = items => '<ul>' + items.map(text => '<li>' + escape(text) + '</li>').join('') + '</ul>';
  function ancientDetail(entry) {
    const pools = entry.optionPools.map(pool => '<section><h3>' + escape(pool.name) + ' <small>' + pool.relicIds.length +
      '</small></h3>' + pool.relicIds.map(id => '<div class="offering">' + link('relics',id) + paragraph(byId.relics.get(id).text) +
        (entry.relicConditions[id] ? paragraph(entry.relicConditions[id]) : '') + '</div>').join('') + '</section>').join('');
    return '<section class="ancient-detail"><h2>' + escape(entry.name) + '</h2>' + paragraph(entry.epithet) +
      '<div class="ancient-rules"><section><h3>出现规则</h3>' + paragraph(entry.acts.map(n => '第' + n + '幕').join('、')) +
      paragraph(entry.unlock) + '</section><section><h3>抽取规则</h3>' + bullets(entry.selectionRules) + '</section></div>' +
      '<div class="ancient-pools">' + pools + '</div><details><summary>通用出现规则</summary>' + bullets(data.meta.ancientRules) + '</details></section>';
  }

  function renderInspector() {
    const entry = tab !== 'ancients' && byId[tab].get(selected);
    $('inspector').hidden = $('close-inspector').hidden = !entry;
    $('preview').innerHTML = $('editor-form').innerHTML = '';
    if (entry) {
      $('inspector-title').textContent = entry.name;
      $('preview').dataset.owner = entry.ownerId;
      $('preview').innerHTML = tab === 'cards' ? face(entry,false) :
        '<img class="relic-inspector-icon" alt="" width="88" height="88" src="' + assetURL(entry.uid) + '">';
      let html = paragraph([entry.id,entry.owner,entry.rarity,entry.type].filter(Boolean).join(' · '));
      if (tab === 'cards') {
        for (const [label,energy,stars,text,words] of [
          ['基础',entry.cost,entry.starCost,entry.text,entry.keywords],
          ['升级',entry.upgradedCost,entry.upgradedStarCost,entry.upgradedText,entry.upgradedKeywords]]) {
          html += '<h3>' + label + ' · ' + (energy === -1 ? '无费用' : escape(energy) + '费') +
            (stars == null ? '' : ' · ' + escape(stars) + '星') + '</h3>' + paragraph(text);
          if (words.length) html += '<p class="detail-keywords">' + words.map(escape).join(' · ') + '</p>';
        }
        const related = entry.relatedCardIds.filter(id => byId.cards.has(id));
        if (related.length) html += '<h3>关联卡牌</h3>' + related.map(id => link('cards',id)).join(' ');
      } else {
        html += paragraph(entry.text);
        if (entry.conditions?.length) html += '<h3>出现条件</h3>' + bullets(entry.conditions);
        if (entry.ancientIds?.length) html += '<h3>先古之民</h3>' + entry.ancientIds.map(id => link('ancients',id)).join(' ');
        if (entry.flavor) html += paragraph(entry.flavor);
      }
      $('editor-form').innerHTML = html;
      $('editor-form').scrollTop = 0;
    }
    mobile.update();
    fitCards();
  }

  function renderList() {
    const entries = collections[tab].filter(matches);
    if (!entries.some(e => e.id === selected)) selected = null;
    if (tab === 'ancients' && !selected) selected = entries[0]?.id;
    $('result-count').textContent = entries.length + ' / ' + collections[tab].length;
    $('page-actions').innerHTML = tab === 'cards' ? sortControls(ui(),sorts) +
      '<button class="button" data-action="upgrade" aria-pressed="' + ui().upgraded + '">' +
      (ui().upgraded ? '升级牌面' : '基础牌面') + '</button>' : '';
    let html;
    if (!entries.length) html = '<p class="empty">没有匹配的条目</p>';
    else if (tab === 'ancients') html = '<nav class="ancient-directory">' + entries.map(e =>
      '<button class="filter-option" data-collection="ancients" data-id="' + escape(e.id) +
      '" aria-pressed="' + (e.id === selected) + '">' + escape(e.name) + '</button>').join('') +
      '</nav>' + ancientDetail(byId.ancients.get(selected));
    else {
      if (tab === 'cards') entries.sort(compareCards);
      html = '<div class="' + (tab === 'cards' ? 'card-grid' : 'relic-grid') + '">' + entries.map(tile).join('') + '</div>';
    }
    $('work-area').innerHTML = html;
    renderInspector();
    saveRoute();
  }
  function render() {
    $('page-title').textContent = titles[tab];
    $('work-area').setAttribute('aria-labelledby','tab-' + tab);
    document.title = '少女歌剧工作台 · 游戏本体 · ' + titles[tab];
    for (const button of document.querySelectorAll('[data-tab]')) button.setAttribute('aria-selected',String(button.dataset.tab === tab));
    renderSidebar();
    renderList();
  }
  function select(id) {
    const toggle = (key,active) => {
      const button = key && $('work-area').querySelector('[data-id="' + CSS.escape(key) + '"]');
      if (!button) return;
      button.closest('article')?.classList.toggle('selected',active);
      button.setAttribute('aria-expanded',String(active));
    };
    toggle(selected,false);
    selected = id;
    toggle(selected,true);
    renderInspector();
    saveRoute();
  }

  $('sidebar').addEventListener('input',event => {
    if (event.target.id === 'filter-search') {
      ui().search = event.target.value;
      renderList();
      mobile.scrollToTop();
    }
  });
  document.addEventListener('click',event => {
    const button = event.target.closest('button');
    if (!button) return;
    const {filter,filterValue,action,sortKey,collection,id} = button.dataset;
    if (button.dataset.tab) {
      tab = button.dataset.tab;
      selected = null;
      render();
      mobile.scrollToTop();
    } else if (filter || action === 'clear-filters') {
      if (filter) ui()[filter] = JunnaFilters.cycle(ui()[filter],filterValue);
      else {
        for (const key of filterKeys[tab]) delete ui()[key];
        ui().search = '';
      }
      const scroll = $('sidebar').scrollTop;
      renderSidebar();
      renderList();
      $('sidebar').scrollTop = scroll;
      const selector = filter ? '[data-filter="' + filter + '"][data-filter-value="' + CSS.escape(filterValue) + '"]' : '[data-action="clear-filters"]';
      $('sidebar').querySelector(selector)?.focus({preventScroll:true});
      mobile.scrollToTop();
    } else if (collection) {
      if (collection === tab && tab !== 'ancients' && !button.closest('#editor-form')) return select(id);
      tab = collection;
      if (!matches(byId[tab].get(id))) {
        ui().search = '';
        for (const key of filterKeys[tab]) delete ui()[key];
      }
      selected = id;
      render();
      if (tab !== 'ancients') $('work-area').querySelector('[data-id="' + CSS.escape(id) + '"]')?.scrollIntoView({block:'nearest'});
      else mobile.scrollToTop();
    } else if (button.id === 'close-inspector') select(null);
    else if (action === 'upgrade' || sortKey || button.hasAttribute('data-sort-direction')) {
      if (action === 'upgrade') ui().upgraded = !ui().upgraded;
      else if (sortKey) ui().sort = sortKey;
      else ui().descending = !ui().descending;
      renderList();
      mobile.scrollToTop();
      $('page-actions').querySelector(sortKey ? '[data-sort-key="' + sortKey + '"]' : action ? '[data-action="upgrade"]' : '[data-sort-direction]').focus();
    }
  });
  $('page-actions').addEventListener('change',event => {
    if (event.target.matches('[data-sort-select]')) {
      ui().sort = event.target.value;
      renderList();
      mobile.scrollToTop();
      $('page-actions').querySelector('[data-sort-select]').focus();
    }
  });
  window.addEventListener('hashchange',() => { readRoute(); render(); mobile.scrollToTop(); });
  window.addEventListener('resize',() => fitCards());
  document.fonts.ready.then(() => fitCards(true));
  document.fonts.addEventListener('loadingdone',() => fitCards(true));
  $('native-version').textContent = data.meta.nativeSource.gameVersion + ' · 只读';
  readRoute();
  render();
})();
