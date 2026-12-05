'use strict';

const test=require('node:test');
const assert=require('node:assert/strict');
const {filterEntries}=require('./fit-pool-view.js');

const entries=[
  {name:'双集引用',theme:'星星',source:'ＴＶ第２、９話 · 纯那登场口上',cardIds:['A']},
  {name:'跨作品引用',theme:'言叶',source:'TV 第2话约09:42；2021剧场版狩猎片段约07:38'},
  {name:'第10话引用',theme:'星星',source:'TV 第10集 · 配图约16:20'},
  {name:'片头配图',source:'TV动画片头 · 配图'},
  {name:'特典配图',source:'TV特典第2话（配图）'},
  {name:'歌曲标题',source:'Star Diamond',sourceUrl:'https://www.uta-net.com/song/1/'},
  {name:'舞台公演',source:'舞台公演约1:30:27；劇場版约09:32（配图）'},
  {name:'其他出处',source:'《查拉图斯特拉如是说》'},
  {name:'旧条目'}
];
const cards=[{id:'A',name:'星星牌'}];
const names=ui=>filterEntries(entries,cards,ui).map(entry=>entry.name);

test('fit-pool sources match each cited episode and source medium',()=>{
  assert.deepEqual(names({fitSource:'TV 第2话'}),['双集引用','跨作品引用']);
  assert.deepEqual(names({fitSource:'TV 第9话'}),['双集引用']);
  assert.deepEqual(names({fitSource:'TV 第10话'}),['第10话引用']);
  assert.deepEqual(names({fitSource:'剧场版'}),['跨作品引用','舞台公演']);
  assert.deepEqual(names({fitSource:'舞台剧'}),['舞台公演']);
  assert.deepEqual(names({fitSource:'TV 未分集'}),['片头配图']);
  assert.deepEqual(names({fitSource:'TV 特典'}),['特典配图']);
  assert.deepEqual(names({fitSource:'歌曲'}),['歌曲标题']);
  assert.deepEqual(names({fitSource:'其他'}),['其他出处']);
  assert.deepEqual(names({fitSource:'未标注'}),['旧条目']);
});

test('fit-pool sources combine with theme, status and search',()=>{
  assert.deepEqual(names({}),entries.map(entry=>entry.name));
  const fitSource={included:['TV 第2话','TV 第10话'],excluded:['剧场版']};
  assert.deepEqual(names({fitSource}),['双集引用','第10话引用']);
  assert.deepEqual(names({fitSource,fitTheme:'星星',fitStatus:'used',search:'星星牌'}),['双集引用']);
  assert.deepEqual(names({fitSource,fitTheme:'言叶'}),[]);
});
