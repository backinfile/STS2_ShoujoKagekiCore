'use strict';
const test=require('node:test');
const assert=require('node:assert/strict');
const domain=require('./workbench-domain.js');
const flow=require('./route-statistics.js');
const reference=require('./pool-reference.js');
const comparison=require('./native-pool-comparison.js');
const {getMod}=require('./mods.cjs');

const workspaceId=getMod('junna').workspaceId;
const card=(id,rarity,fields={})=>({id,uid:id,name:id,rarity,cost:1,type:'技能',...fields});
const normalize=domain.create({seed:{workspaceId,data:{cards:[]}}});

test('reward views agree on native rarities and the Junna game exclusions',()=>{
  const cards=[
    card('starter','基础',{pool:true}),
    card('common','普通',{pool:false}),
    card('uncommon','罕见'),
    card('rare','稀有'),
    card('ancient','远古',{pool:true}),
    card('choice','稀有',{choiceOnly:true}),
    card('generated','普通',{cardPool:'衍生'}),
    card('colorless','罕见',{cardPool:'无色'}),
    card('JK11','罕见',{pool:true}),
    card('reserved','稀有',{reservedAt:'archived'}),
    card('deleted','稀有',{trashedAt:'archived'})
  ];
  const data=normalize({cards});
  const settings={workspaceId,onlyRewards:true};
  const defaults={routes:[],standard:[]};
  assert.deepEqual(flow.compute(data,defaults,settings).cards.map(c=>c.id),['common','uncommon','rare']);
  assert.deepEqual(flow.compute(data,defaults,{...settings,scope:'reserve'}).cards.map(c=>c.id),['reserved']);
  assert.equal(comparison.compute(cards,settings).columns[0].total,3);
  assert.equal(reference.compute(data,settings).total,5);
  assert.equal(reference.compute(data,{...settings,includeAll:true}).total,9);
  assert.deepEqual(data.cards.slice(0,9).map(c=>c.pool),[false,true,true,true,false,false,false,false,false]);
  assert.equal(domain.isRewardCard(cards[8],getMod('karen').workspaceId),true);
});

test('overview filters multiplayer cards independently of reward eligibility and adds their quota',()=>{
  const cards=[
    card('starter','基础'),
    card('single','普通'),
    card('both','罕见',{multiplayerOnly:false}),
    card('coop-uncommon','罕见',{multiplayerOnly:true}),
    card('coop-rare','稀有',{multiplayerOnly:true}),
    card('coop-generated','罕见',{cardPool:'衍生',multiplayerOnly:true}),
    card('coop-reserved','稀有',{reservedAt:'archived',multiplayerOnly:true})
  ];
  const data=normalize({cards});
  const before=reference.compute(data,{workspaceId});
  const after=reference.compute(data,{workspaceId,includeMultiplayer:true});
  assert.equal(before.total,3);
  assert.equal(after.total,5);
  assert.equal(reference.compute(data,{workspaceId,includeAll:true}).total,3);
  assert.equal(reference.compute(data,{workspaceId,includeAll:true,includeMultiplayer:true}).total,6);
  assert.deepEqual(before.rarities.slice(2,4).map(({current,min,max})=>[current,min,max]),[[1,36,36],[0,26,26]]);
  assert.deepEqual(after.rarities.slice(2,4).map(({current,min,max})=>[current,min,max]),[[2,39,39],[1,28,28]]);
  assert.equal(reference.range(before.structure[0]),'87–88张');
  assert.equal(reference.range(after.structure[0]),'92–93张');

  const singlePlayer=comparison.compute(data.cards,{workspaceId});
  const multiplayer=comparison.compute(data.cards,{workspaceId,includeMultiplayer:true});
  assert.deepEqual(multiplayer.columns.map((column,index)=>column.total-singlePlayer.columns[index].total),[2,2,2,2,2,2]);
});

test('changing the knowledge group main preserves reward eligibility and card counts',()=>{
  const data=normalize({
    cards:[card('main','普通'),card('JK11','罕见')],
    partnerGroups:[{id:'group',uid:'group',mainCardId:'main',grantedCardIds:['JK11'],grantedCardCounts:{JK11:2}}]
  });
  assert.equal(domain.setGroupMain(data,'group','JK11'),true);
  const updated=normalize(data);
  assert.deepEqual(updated.partnerGroups[0],{
    id:'group',uid:'group',title:'JK11',mainCardId:'JK11',mainCardCount:2,
    grantedCardIds:['main'],grantedCardCounts:{main:1}
  });
  assert.deepEqual(updated.cards.map(c=>c.pool),[true,false]);
});

test('changing a main with an equivalent knowledge list updates both group records',()=>{
  const data=normalize({
    cards:[card('A','普通',{cardPool:'角色'}),card('B','普通',{cardPool:'衍生'}),card('C','罕见')],
    partnerGroups:[
      {id:'source',uid:'source',title:'成组设计',mainCardId:'A',mainCardCount:2,grantedCardIds:['B','C'],grantedCardCounts:{B:3,C:4}},
      {id:'target',uid:'target',title:'B',mainCardId:'B',mainCardCount:5,grantedCardIds:['A','C'],grantedCardCounts:{A:1,C:6}},
    ]
  });

  assert.equal(domain.setGroupMain(data,'source','B'),true);
  const updated=normalize(data);
  assert.deepEqual(updated.partnerGroups,[
    {id:'source',uid:'source',title:'成组设计',mainCardId:'B',mainCardCount:3,grantedCardIds:['A','C'],grantedCardCounts:{A:2,C:4}},
    {id:'target',uid:'target',title:'A',mainCardId:'A',grantedCardIds:['B','C'],grantedCardCounts:{B:5,C:6}},
  ]);
  assert.deepEqual(updated.cards.map(card=>card.cardPool),['衍生','角色',undefined]);
  assert.deepEqual(updated.cards.map(card=>card.pool),[false,false,true]);
  assert.equal(domain.cardGroup(updated,'B','B',workspaceId).group.uid,'source');
  assert.equal(domain.setGroupMain(updated,'source','B'),false);
});
