(function(root){
  'use strict';

  const escape=value=>String(value??'').replace(/[&<>"']/g,c=>({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'}[c]));
  let fitTimer;
  function cardFace(card,upgraded,lazy,{assetURL,richText,energyIcon='energy-junna'}){const type=card.type==='攻击'?'attack':card.type==='能力'?'power':'skill',arrow=card.type==='飞矢',kind=arrow?'stage':type,rarity=['远古','先古'].includes(card.rarity)?'ancient':card.rarity==='稀有'?'rare':card.rarity==='罕见'?'uncommon':'common',ancient=rarity==='ancient',cost=upgraded?card.upgradedCost:card.cost,text=upgraded?card.upgradedText:card.text;
    const layer=(name,id)=>'<img class="native-layer '+name+'" src="'+assetURL(id)+'" alt="" draggable="false" decoding="async"'+(lazy?' loading="lazy"':'')+'>';let layers='';
    if(ancient){layers+=layer('native-ancient-portrait',card.art)+layer('native-ancient-border','ancient-card-border')+layer('native-ancient-text','ancient-text-'+type)+layer('native-ancient-highlight','card-highlight-ancient')+(arrow?layer('native-arrow-badge','portrait-stage-junna'):'')+layer('native-banner','banner-ancient')+layer('native-ancient-flame','ancient-flame-0');}
    else{layers+=layer('native-shadow','frame-'+type)+(arrow?'<svg class="native-layer native-arrow-portrait" viewBox="0 0 1456 1080" preserveAspectRatio="none" aria-hidden="true"><image '+(lazy?'data-image-src':'href')+'="'+assetURL(card.art)+'" width="1456" height="1080" preserveAspectRatio="xMidYMid slice" clip-path="url(#junna-arrow-window)"/></svg>':layer('native-portrait',card.art))+layer('native-frame','frame-'+type)+layer('native-class-frame','frame-'+type)+(arrow?layer('native-arrow-portrait-border','portrait-stage-junna'):layer('native-portrait-border','portrait-'+type+'-'+rarity))+layer('native-banner','banner-'+rarity);}
    const starCost=upgraded?card.upgradedStarCost:card.starCost;
    const energy=cost===-1?'':'<div class="native-energy '+(upgraded&&cost!==card.cost?'cost-upgraded':'')+'">'+layer('native-energy-art',energyIcon)+'<span>'+escape(cost)+'</span></div>';
    const stars=starCost==null?'':'<div class="native-stars" aria-label="'+escape(starCost)+'星">★ '+escape(starCost)+'</div>';
    return '<div class="game-card '+(ancient?'ancient-card ':'')+(upgraded?'is-upgraded':'')+'" data-type="'+kind+'" data-rarity="'+rarity+'" data-frame="'+type+'" data-hover-card="'+escape(card.uid)+'">'+layers+'<div class="native-title"><span>'+escape(card.name)+(upgraded?'+':'')+'</span></div><div class="native-type" style="--plaque:url(\''+assetURL('plaque-'+rarity)+'\')">'+escape(card.type)+'</div><div class="native-description"><div>'+richText(text,upgraded?card.text:null,upgraded,card)+'</div></div>'+energy+stars+(arrow?'<div class="native-arrow-turns '+(upgraded&&card.upgradedTurns!==card.turns?'turns-upgraded':'')+'">'+escape(upgraded?card.upgradedTurns:card.turns)+'</div>':'')+'</div>';
  }
  const fittedCards=new WeakMap();let fontGeneration=0;
  function fitCard(card){
    for(const image of card.querySelectorAll('[data-image-src]')){image.setAttribute('href',image.dataset.imageSrc);image.removeAttribute('data-image-src');}
    const width=card.clientWidth;if(!width)return;
    const title=card.querySelector('.native-title span'),body=card.querySelector('.native-description>div');
    const key=width+':'+fontGeneration+':'+title.textContent+':'+body.textContent;
    if(fittedCards.get(card)===key)return;
    const scale=width/300;title.style.whiteSpace=title.textContent.length>10?'normal':'nowrap';
    for(const [node,max,min]of [[title,26,11],[body,21,12]]){
      const overflows=()=>node.scrollHeight>node.parentElement.clientHeight+1||node.scrollWidth>node.parentElement.clientWidth+1;
      node.style.fontSize=max*scale+'px';if(!overflows())continue;
      let low=min,high=max-1;
      while(low<high){const middle=Math.ceil((low+high)/2);node.style.fontSize=middle*scale+'px';if(overflows())high=middle-1;else low=middle;}
      node.style.fontSize=low*scale+'px';
    }
    fittedCards.set(card,key);
  }
  const cardFitObserver=typeof IntersectionObserver==='function'?new IntersectionObserver(entries=>{for(const entry of entries)if(entry.isIntersecting)fitCard(entry.target);},{rootMargin:'300px'}):null;
  function fitCards(invalidate=false){
    if(invalidate)fontGeneration++;
    cancelAnimationFrame(fitTimer);fitTimer=requestAnimationFrame(()=>{
      cardFitObserver?.disconnect();
      const cards=[...document.querySelectorAll('.game-card')],visible=cards.filter(card=>{const bounds=card.getBoundingClientRect();return bounds.width&&bounds.bottom>=-300&&bounds.top<=innerHeight+300&&bounds.right>=0&&bounds.left<=innerWidth;});
      if(cardFitObserver){for(const card of cards)cardFitObserver.observe(card);for(const card of visible)fitCard(card);}
      else for(const card of cards)fitCard(card);
    });
  }
  function filterButtons(label,key,values,selected){
    const buttons=[{value:'all',label:'全部'},...values].map(option=>{
      const value=typeof option==='object'?option.value:option,name=typeof option==='object'?option.label:option;
      return '<button type="button" class="filter-option" data-filter="'+key+'" data-filter-value="'+escape(value)+'" '+JunnaFilters.attributes(selected,String(value),name)+'>'+escape(name)+'</button>';
    });
    return '<fieldset class="field filter-group" data-filter-group="'+key+'"><legend class="field-label">'+label+'</legend><div class="filter-options">'+buttons.join('')+'</div></fieldset>';
  }
  function sortControls(ui,options){
    const select='<select class="mobile-sort-select" data-sort-select aria-label="排序">'+options.map(option=>'<option value="'+option.value+'"'+(ui.sort===option.value?' selected':'')+'>'+option.label+'</option>').join('')+'</select>';
    return '<div class="sort-controls" role="group" aria-label="排序"><span class="sort-label">排序</span>'+select+options.map(option=>'<button type="button" class="filter-option sort-option" data-sort-key="'+option.value+'" aria-pressed="'+(ui.sort===option.value)+'">'+option.label+'</button>').join('')+'<button type="button" class="filter-option sort-option" data-sort-direction aria-pressed="'+ui.descending+'" aria-label="排序方向：'+(ui.descending?'降序':'升序')+'"><span aria-hidden="true">'+(ui.descending?'↓':'↑')+'</span><span class="sort-direction-label">'+(ui.descending?'降序':'升序')+'</span></button></div>';
  }

  root.WorkbenchCatalog={escape,cardFace,fitCards,filterButtons,sortControls};
})(globalThis);
