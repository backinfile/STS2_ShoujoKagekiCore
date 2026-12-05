/* THESIS: A themed shelf of source images and words, linked to their implemented cards.
 * OWN-WORLD: Existing dark workbench, pale blue selection and compact controls.
 * STORY: Browse a theme, inspect its source, open a card or edit the reference.
 * FIRST VIEWPORT: Theme counts at left; image-led references in the main area.
 * FORM: Local gallery extension; the inspector opens for the selected reference. */
(function(root){
  'use strict';
  const filters=typeof module==='object'&&module.exports?require('./filter-state.js'):root.JunnaFilters;
  const order=['物理飞矢','言叶','星星','引文与剧目','舞台技法','日常锻炼','日常生活','学习与记录','舞台与伙伴'];
  const sourceURL=value=>/^https?:\/\//i.test(String(value||'').trim())?String(value).trim():'';
  const isEventEntry=entry=>Boolean(entry?.eventDesign&&typeof entry.eventDesign==='object'&&!Array.isArray(entry.eventDesign));
  const isPotionEntry=entry=>Boolean(entry?.potionDesign&&typeof entry.potionDesign==='object'&&!Array.isArray(entry.potionDesign));
  const linkedCards=(entry,cards)=>(entry.cardIds||[]).map(id=>cards.find(card=>card.id===id)).filter(card=>card&&!card.trashedAt&&!card.reservedAt);
  function normalizeEntry(entry){
    for(const field of ['name','theme','text','original','source','sourceUrl','notes','art'])entry[field]=String(entry[field]||'');
    entry.name=entry.name||'未命名契合';entry.theme=entry.theme.trim()||'未分类';
    entry.cardIds=[...new Set(Array.isArray(entry.cardIds)?entry.cardIds.filter(id=>typeof id==='string'):[])];return entry;
  }
  function themes(entries){const rank=name=>order.includes(name)?order.indexOf(name):order.length;return [...new Set(entries.map(entry=>entry.theme))].sort((a,b)=>rank(a)-rank(b)||a.localeCompare(b,'zh-CN'));}
  const sourceOrder=['TV 未分集','TV 特典','剧场版','舞台剧','歌曲','Re LIVE','同人','其他','未标注'];
  function entrySources({source,sourceUrl}){
    const text=String(source||'').normalize('NFKC').trim();
    if(!text)return ['未标注'];

    const sources=new Set();
    const remaining=text.replace(/\bTV\s*(?:[动動][画畫]\s*)?第\s*(\d+(?:\s*[,、]\s*\d+)*)\s*[话話集]/gi,(_,episodes)=>{
      for(const number of episodes.match(/\d+/g))sources.add('TV 第'+Number(number)+'话');
      return '';
    });
    if(/\bTV\s*特典/i.test(remaining))sources.add('TV 特典');
    if(/\bTV\b(?!\s*特典)/i.test(remaining))sources.add('TV 未分集');
    if(/[剧劇][场場]版/.test(text))sources.add('剧场版');
    if(/舞台[剧劇]|舞台版|公演\s*(?:[:：]|约|\d)/.test(text))sources.add('舞台剧');
    if(/歌曲|演唱|[词詞]曲|作[词詞]|歌[词詞]|插曲|主题曲|唱段/.test(text)
      ||/^https?:\/\/(?:www\.)?(?:uta-net\.com|utaten\.com|joysound\.com)\//i.test(sourceURL(sourceUrl)))sources.add('歌曲');
    if(/\bRe\s*LIVE\b/i.test(text))sources.add('Re LIVE');
    if(/同人/.test(text))sources.add('同人');
    return sources.size?[...sources]:['其他'];
  }
  function sourceOptions(entries,selection){
    const {included,excluded}=filters.read(selection);
    const sources=new Set([...entries.flatMap(entrySources),...included,...excluded]);
    const episodes=[...sources].filter(name=>/^TV 第\d+话$/.test(name)).sort((a,b)=>a.localeCompare(b,'zh-CN',{numeric:true}));
    return [...episodes,...sourceOrder.filter(name=>sources.has(name))];
  }
  function filterEntries(entries,cards,ui){
    const query=String(ui.search||'').trim().toLowerCase();
    return entries.filter(entry=>{
      const linked=linkedCards(entry,cards);
      return filters.matches(ui.fitTheme,entry.theme)
        &&filters.matches(ui.fitStatus,linked.length?'used':'candidate')
        &&filters.matches(ui.fitSource,entrySources(entry))
        &&(!query||[entry.name,entry.theme,entry.text,entry.original,entry.source,...linked.map(card=>card.name)].join(' ').toLowerCase().includes(query));
    });
  }
  function create({data,ui:getUI,dom,escape,assetURL,field,area,checkedPicker,filterButtons,render,flush}){
    const entries=()=>(data().fitPool||[]).filter(entry=>!isEventEntry(entry)&&!isPotionEntry(entry));
    function sidebar(){const ui=getUI(),all=entries(),sources=sourceOptions(all,ui.fitSource);ui.fitTheme=filters.prune(ui.fitTheme,themes(all));
      ui.fitSource=filters.prune(ui.fitSource,sources);
      const button=(name,count,value=name)=>'<button type="button" class="side-item '+(filters.state(ui.fitTheme,value)==='include'?'active':'')+'" data-fit-theme="'+escape(value)+'" '+filters.attributes(ui.fitTheme,value,name)+'><span>'+escape(name)+'</span><span>'+count+'</span></button>';
      return '<label class="field"><span class="field-label">搜索</span><input id="filter-search" type="search" value="'+escape(ui.search)+'" placeholder="名称、文本、卡牌" autocomplete="off"></label><fieldset class="field filter-group"><legend class="field-label">实装</legend><div class="filter-options">'+[['all','全部'],['candidate','待实装'],['used','已实装']].map(([value,label])=>'<button type="button" class="filter-option" data-fit-status="'+value+'" '+filters.attributes(ui.fitStatus,value,label)+'>'+label+'</button>').join('')+'</div></fieldset>'+(sources.length?filterButtons('来源','fitSource',sources):'')+'<div class="sidebar-section"><p class="sidebar-title">主题</p>'+button('全部主题',all.length,'all')+themes(all).map(name=>button(name,all.filter(e=>e.theme===name).length)).join('')+'</div>';
    }
    function workspace(){const ui=getUI(),all=entries(),rank=name=>{const i=order.indexOf(name);return i<0?order.length:i;},list=filterEntries(all,data().cards,ui).sort((a,b)=>rank(a.theme)-rank(b.theme)||a.theme.localeCompare(b.theme,'zh-CN')),seenThemes=new Set();dom('body-layout').classList.toggle('has-fit-selection',ui.selected?.collection==='fitPool');dom('page-title').textContent='契合池';dom('result-count').textContent=list.length+' / '+all.length+' 条 · '+themes(all).length+' 个主题';dom('work-area').setAttribute('aria-labelledby','tab-fits');dom('page-actions').innerHTML='<button type="button" class="button primary" data-action="add">新增契合</button>';
      dom('work-area').innerHTML=list.length?'<div class="fit-gallery">'+list.map(entry=>{const cards=linkedCards(entry,data().cards),url=sourceURL(entry.sourceUrl),heading=seenThemes.has(entry.theme)?'':'<h2 class="fit-topic-heading">'+escape(entry.theme)+' <span>'+list.filter(e=>e.theme===entry.theme).length+'</span></h2>';seenThemes.add(entry.theme);return heading+'<article class="fit-entry '+(ui.selected?.uid===entry.uid?'selected':'')+'" data-fit-entry="'+escape(entry.uid)+'"><button type="button" class="fit-open" data-edit="fitPool" data-uid="'+escape(entry.uid)+'" aria-label="编辑契合 '+escape(entry.name)+'">'+(entry.art?'<img class="fit-image" src="'+assetURL(entry.art)+'" alt="'+escape(entry.name)+'" loading="lazy" decoding="async">':'')+'<span class="fit-heading"><span class="fit-name">'+escape(entry.name)+'</span><span class="fit-status'+(cards.length?' is-used':'')+'">'+(cards.length?'已实装':'待实装')+'</span></span></button><div class="fit-entry-body"><span class="fit-theme">'+escape(entry.theme)+'</span>'+(entry.text?'<p class="fit-text">'+escape(entry.text)+'</p>':'')+(entry.original&&entry.original!==entry.name?'<p class="fit-original">'+escape(entry.original)+'</p>':'')+(entry.source?(url?'<a class="fit-source" href="'+escape(url)+'" target="_blank" rel="noopener noreferrer">'+escape(entry.source)+' ↗</a>':'<span class="fit-source">'+escape(entry.source)+'</span>'):'')+(cards.length?'<div class="fit-card-links">'+cards.map(card=>'<button type="button" class="text-button" data-open-card="'+escape(card.uid)+'">'+escape(card.name)+' ↗</button>').join('')+'</div>':'')+'</div></article>';}).join('')+'</div>':'<p class="empty">没有匹配的契合</p>';
    }
    function editor(entry){const cards=data().cards.filter(c=>!c.trashedAt&&!c.reservedAt);dom('preview').innerHTML=entry.art?'<img class="fit-inspector-image" src="'+assetURL(entry.art)+'" alt="'+escape(entry.name)+'">':'';return field('名称','name',entry.name,'class="name-input" data-on="change"')+field('主题','theme',entry.theme,'list="fit-theme-options" data-on="change"')+'<datalist id="fit-theme-options">'+themes([...entries(),...order.map(theme=>({theme}))]).map(theme=>'<option value="'+escape(theme)+'"></option>').join('')+'</datalist>'+area('文本','text',entry.text,4)+area('原文','original',entry.original,3)+field('出处','source',entry.source)+field('来源链接','sourceUrl',entry.sourceUrl,'type="url"')+'<div class="inline-actions"><button type="button" class="button" data-action="upload-art">选择图片</button>'+(entry.art?'<button type="button" class="button" data-action="reset-art">移除图片</button>':'')+'</div>'+checkedPicker('实装卡牌','cardIds',cards,entry.cardIds)+area('备注','notes',entry.notes,4);}
    function sidebarClick(event){const button=event.target.closest('[data-fit-theme],[data-fit-status]');if(!button)return false;flush();const ui=getUI();if(button.hasAttribute('data-fit-theme'))ui.fitTheme=filters.cycle(ui.fitTheme,button.dataset.fitTheme);else ui.fitStatus=filters.cycle(ui.fitStatus,button.dataset.fitStatus);render();return true;}
    return{sidebar,workspace,editor,sidebarClick};
  }
  const api={create,normalizeEntry,linkedCards,filterEntries,themes,sourceURL,isEventEntry,isPotionEntry};if(typeof module==='object'&&module.exports)module.exports=api;else root.JunnaFitPool=api;
})(typeof globalThis==='object'?globalThis:this);
