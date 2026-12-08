(function(root,factory){
  const commonJS=typeof module==='object'&&module.exports;
  const api=factory(commonJS?require('./pool-reference.js'):JunnaPoolReference);
  if(commonJS)module.exports=api;
  else root.JunnaOverviewMatrix=api;
})(globalThis,function(poolReference){
  'use strict';

  const referenceKeys={rarity:'rarities',type:'types',cost:'costs'};
  const hasReference=dimensions=>dimensions.some(dimension=>Object.hasOwn(referenceKeys,dimension.key));
  const collator=new Intl.Collator('zh-CN',{numeric:true});

  function compare(dimension,a,b){
    const order=dimension.order||[];
    const rank=value=>{const index=order.indexOf(value);return index<0?order.length:index;};
    return rank(a)-rank(b)||collator.compare(a,b);
  }

  function compute(cards,dimensions,{getValue,reference}){
    const rowAxis=dimensions[0],columnAxis=dimensions.at(-1),facetAxes=dimensions.slice(1,-1);
    const targets=reference?dimensions.flatMap((dimension,index)=>{
      const rows=reference[referenceKeys[dimension.key]];
      return rows?[{index,dimension,values:new Map(rows.filter(row=>row.min!==undefined).map(row=>[row.name,row]))}]:[];
    }):[];
    const rowTargets=targets.find(target=>target.index===0)?.values;
    const columnTargets=targets.find(target=>target.index===dimensions.length-1)?.values;
    const actualRows=new Map(),actualColumns=new Map();
    const overall=new Map(),facets=new Map();

    function addCell(cells,row,column){
      if(!cells.has(row))cells.set(row,new Map());
      const columns=cells.get(row);
      columns.set(column,(columns.get(column)||0)+1);
    }

    for(const card of cards){
      const values=dimensions.map(dimension=>getValue(card,dimension.key));
      const row=values[0],column=values.at(-1);
      addCell(overall,row,column);
      actualRows.set(row,(actualRows.get(row)||0)+1);
      actualColumns.set(column,(actualColumns.get(column)||0)+1);
      if(facetAxes.length){
        const facet=values.slice(1,-1),key=JSON.stringify(facet);
        if(!facets.has(key))facets.set(key,{facet,cells:new Map()});
        addCell(facets.get(key).cells,row,column);
      }
    }

    function table(cells,includeTargets){
      const rowNames=new Set(cells.keys()),columnNames=new Set();
      for(const columns of cells.values())for(const column of columns.keys())columnNames.add(column);
      if(includeTargets){
        for(const name of rowTargets?.keys()||[])rowNames.add(name);
        for(const name of columnTargets?.keys()||[])columnNames.add(name);
      }
      const columns=[...columnNames].sort((a,b)=>compare(columnAxis,a,b));
      const columnTotals=columns.map(()=>0);
      let total=0,max=0;
      const rows=[...rowNames].sort((a,b)=>compare(rowAxis,a,b)).map(value=>{
        let rowTotal=0;
        const counts=columns.map((column,index)=>{
          const count=cells.get(value)?.get(column)||0;
          rowTotal+=count;
          columnTotals[index]+=count;
          max=Math.max(max,count);
          return count;
        });
        total+=rowTotal;
        return {value,counts,total:rowTotal};
      });
      return {columns,columnTotals,rows,total,max};
    }

    const panels=[...facets.values()].sort((a,b)=>{
      for(const [index,dimension] of facetAxes.entries()){
        const order=compare(dimension,a.facet[index],b.facet[index]);
        if(order)return order;
      }
      return 0;
    }).map(({facet,cells})=>({facet,...table(cells,false)}));
    const combined=(!facetAxes.length||reference)?table(overall,Boolean(reference)):null;
    const scale=panels.reduce((peak,panel)=>Math.max(peak,panel.max),combined?.max||0);
    const axisReferences=targets.map(target=>{
      const counts=target.index===0?actualRows:target.index===dimensions.length-1?actualColumns:new Map();
      const inMatrix=target.index===0||target.index===dimensions.length-1;
      if(!inMatrix){
        for(const panel of panels){
          const value=panel.facet[target.index-1];
          counts.set(value,(counts.get(value)||0)+panel.total);
        }
      }
      return {...target,counts,inMatrix};
    });
    const totalTarget=reference?.structure.find(row=>row.name==='总牌数');
    return {dimensions,rowAxis,columnAxis,facetAxes,panels,combined,scale,rowTargets,columnTargets,axisReferences,total:cards.length,totalTarget};
  }

  function render(model,{escape,formatValue,scope}){
    const {dimensions,rowAxis,columnAxis,facetAxes,panels,combined,scale,rowTargets,columnTargets,axisReferences,total,totalTarget}=model;
    const countLabel=n=>n+' 张';
    const difference=(target,current)=>target?poolReference.difference({...target,current}):'—';
    const recommendation=target=>'<td class="overview-matrix-target">'+(target?poolReference.range(target):'—')+'</td>';
    const differenceCell=(target,current)=>{
      const state=target?(current<target.min||current>target.max?'outside':'within'):'';
      return '<td class="overview-matrix-difference" data-range="'+state+'">'+difference(target,current)+'</td>';
    };

    function renderTable(table,title,max,displayTargets){
      const rowLimits=displayTargets?rowTargets:null,columnLimits=displayTargets?columnTargets:null;
      const columnHeaders=table.columns.map(column=>'<th scope="col">'+escape(formatValue(columnAxis,column))+'</th>').join('');
      const rowLimitHeaders=rowLimits?'<th scope="col" class="overview-matrix-target">建议</th><th scope="col" class="overview-matrix-difference">差额</th>':'';
      const rows=table.rows.map(row=>{
        const cells=row.counts.map(count=>count
          ?'<td class="overview-matrix-count" style="--matrix-level:'+(10+30*count/max).toFixed(1)+'%">'+count+'</td>'
          :'<td class="overview-matrix-zero" aria-label="0 张">—</td>').join('');
        const target=rowLimits?.get(row.value);
        return '<tr><th scope="row">'+escape(formatValue(rowAxis,row.value))+'</th>'+cells+'<td class="overview-matrix-total">'+row.total+'</td>'+
          (rowLimits?recommendation(target)+differenceCell(target,row.total):'')+'</tr>';
      }).join('');
      const totalCells=table.columnTotals.map(count=>'<td>'+count+'</td>').join('');
      const extraSpace=rowLimits?'<td colspan="2"></td>':'';
      const columnLimitSpace='<td colspan="'+(rowLimits?3:1)+'"></td>';
      const columnLimitRows=columnLimits
        ?'<tr class="overview-matrix-limit"><th scope="row">建议</th>'+table.columns.map(column=>recommendation(columnLimits.get(column))).join('')+columnLimitSpace+'</tr>'+
          '<tr class="overview-matrix-limit"><th scope="row">差额</th>'+table.columns.map((column,index)=>differenceCell(columnLimits.get(column),table.columnTotals[index])).join('')+columnLimitSpace+'</tr>'
        :'';
      const label=escape(title);
      return '<section class="overview-matrix-panel"><div class="overview-matrix-caption"><h3>'+label+'</h3><span>'+countLabel(table.total)+'</span><span class="overview-matrix-column-label">列 · '+escape(columnAxis.label)+'</span></div>'+
        '<div class="overview-table-wrap overview-matrix-scroll" role="region" aria-label="'+label+'" tabindex="0"><table class="overview-table overview-matrix-table" aria-label="'+label+'"><thead><tr>'+
        '<th scope="col">'+escape(rowAxis.label)+' <small>行</small></th>'+columnHeaders+'<th scope="col" class="overview-matrix-total">合计</th>'+rowLimitHeaders+'</tr></thead><tbody>'+rows+'</tbody>'+
        '<tfoot><tr><th scope="row">合计</th>'+totalCells+'<td>'+table.total+'</td>'+extraSpace+'</tr>'+columnLimitRows+'</tfoot></table></div></section>';
    }

    function renderReference({dimension,values,counts,inMatrix}){
      const rows=[...values.keys()].sort((a,b)=>compare(dimension,a,b)).map(value=>{
        const actual=counts.get(value)||0,target=values.get(value);
        return '<tr><th scope="row">'+escape(formatValue(dimension,value))+'</th><td>'+countLabel(actual)+'</td>'+
          recommendation(target)+differenceCell(target,actual)+'</tr>';
      }).join('');
      const label=escape(dimension.label)+' · 推荐';
      return '<section class="overview-matrix-reference'+(inMatrix?' overview-matrix-reference-narrow':'')+'"><h3>'+label+'</h3><table class="overview-table" aria-label="'+label+'">'+
        '<thead><tr><th scope="col">'+escape(dimension.label)+'</th><th scope="col">实际</th><th scope="col">建议</th><th scope="col">差额</th></tr></thead><tbody>'+rows+'</tbody></table></section>';
    }

    const axes=dimensions.map(dimension=>escape(dimension.label)).join('<span aria-hidden="true"> › </span>');
    const title='<div class="overview-matrix-heading"><div><h2>分组对比</h2><div class="overview-matrix-axes">'+axes+'</div></div><span>'+escape(scope)+' · '+countLabel(total)+'</span></div>';
    if(!total&&!totalTarget)return '<section class="overview-section overview-comparison overview-matrix">'+title+'<p class="overview-empty">暂无卡牌</p></section>';

    const combinedHTML=combined?renderTable(combined,rowAxis.label+' × '+columnAxis.label,scale,true):'';
    const references=axisReferences.length?'<div class="overview-matrix-references'+(axisReferences.every(item=>item.inMatrix)?' overview-matrix-references-narrow':'')+'">'+axisReferences.map(renderReference).join('')+'</div>':'';
    const panelHTML=panels.map(panel=>renderTable(panel,panel.facet.map((value,index)=>facetAxes[index].label+' · '+formatValue(facetAxes[index],value)).join(' / '),scale,false)).join('');
    const totals=totalTarget?'<div class="overview-matrix-summary"><strong>合计</strong><span>'+countLabel(total)+' · 建议 '+poolReference.range(totalTarget)+' · '+difference(totalTarget,total)+'</span></div>':'';
    return '<section class="overview-section overview-comparison overview-matrix">'+title+combinedHTML+references+panelHTML+totals+'</section>';
  }

  return {hasReference,compute,render};
});
