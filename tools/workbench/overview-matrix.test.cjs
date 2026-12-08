'use strict';

const test=require('node:test');
const assert=require('node:assert/strict');
const matrix=require('./overview-matrix.js');
const reference=require('./pool-reference.js');

const rarity={key:'rarity',label:'稀有度',order:['基础','普通','罕见','稀有','远古']};
const type={key:'type',label:'卡牌类型',order:['攻击','技能','能力']};
const cost={key:'cost',label:'费用'};
const card=(id,rarity,type,cost,flags={})=>({id,rarity,type,cost,...flags});
const getValue=(card,key)=>String(card[key]);
const model=(cards,dimensions,options={})=>matrix.compute(cards,dimensions,{getValue,...options});

test('two axes show each intersection once, with row, column and overall totals',()=>{
  const cards=[
    card('a','普通','攻击',2),
    card('b','普通','技能',2),
    card('c','普通','技能',0),
    card('d','罕见','能力',0),
  ];
  const result=model(cards,[rarity,cost]);
  assert.equal(result.panels.length,0);
  assert.deepEqual(result.combined.columns,['0','2']);
  assert.deepEqual(result.combined.rows,[
    {value:'普通',counts:[1,2],total:3},
    {value:'罕见',counts:[1,0],total:1},
  ]);
  assert.deepEqual(result.combined.columnTotals,[2,2]);
  assert.equal(result.combined.total,4);
});

test('extra dimensions create disjoint facets with a common count scale',()=>{
  const cards=[
    card('a','罕见','能力',1),
    card('b','普通','攻击',1),
    card('c','普通','攻击',1),
    card('d','普通','技能',1),
  ];
  const result=model(cards,[rarity,type,cost]);
  assert.equal(result.combined,null);
  assert.deepEqual(result.panels.map(({facet,total})=>[facet,total]),[
    [['攻击'],2],[['技能'],1],[['能力'],1],
  ]);
  assert.equal(result.scale,2);
});

test('reference fits the complete card pool and compares only whole-axis totals',()=>{
  const cards=[
    card('a','基础','攻击',1),
    card('b','罕见','技能',4),
    card('c','罕见','技能',5,{multiplayerOnly:true}),
    card('d','稀有','能力',1,{multiplayerOnly:true}),
    card('e','远古','能力',1),
    card('f','普通','攻击',1,{reservedAt:'archive'}),
  ];
  const targets=reference.compute({cards},{includeMultiplayer:true});
  const result=model(targets.cards,[rarity,type,cost],{
    reference:targets,
    getValue:(card,key)=>key==='cost'?targets.costs.find(row=>row.match(card.cost)).name:getValue(card,key)
  });
  assert.equal(result.total,5);
  assert.equal(result.totalTarget.min,92);
  assert.equal(result.rowTargets.get('罕见').min,39);
  assert.equal(result.rowTargets.get('稀有').min,28);
  const expensive=result.combined.columns.indexOf('4费及以上');
  assert.equal(result.combined.columnTotals[expensive],2);
  assert.equal(result.combined.rows.find(row=>row.value==='普通').total,0);
  const facetReference=result.axisReferences.find(item=>item.dimension.key==='type');
  assert.equal(facetReference.inMatrix,false);
  assert.equal(facetReference.counts.get('技能'),2);
  assert.deepEqual(result.panels.map(panel=>panel.total),[1,2,2]);
});
