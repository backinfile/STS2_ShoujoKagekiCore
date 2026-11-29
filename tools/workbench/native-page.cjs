'use strict';
const fs = require('node:fs');
const path = require('node:path');
const {modPage} = require('./mod-page.cjs');
const {externalize} = require('./deploy/static-runtime.cjs');
const {writeAssets} = require('./write-assets.cjs');

const read = name => fs.readFileSync(path.join(__dirname, name), 'utf8');

function nativeAssets(directory) {
  const shared = JSON.parse(read('assets.json'));
  const assets = Object.fromEntries(Object.entries(shared).filter(([name]) =>
    /^(?:frame-|portrait-(?:attack|power|skill)-|banner-|plaque-|ancient-|card-highlight-|game-(?:regular|bold)$|card-icon$)/.test(name)));
  Object.assign(assets, JSON.parse(read('native-art.json')));
  writeAssets(assets, directory);
  return assets;
}

function buildNativePage({directory, editorPrefix, assets = nativeAssets(directory)}) {
  const css = ['workbench.css','relic.css','readonly.css','mobile.css','mod-switcher.css','native-view.css']
    .map(read).join('\n').replaceAll('__REGULAR_FONT__', assets['game-regular']).replaceAll('__BOLD_FONT__', assets['game-bold']);
  const js = ['mod-switcher.js','filter-state.js','catalog-view.js','mobile-layout.js','native-view.js'].map(read).join('\n');
  const html = modPage(read('native-shell.html'), {modId:'sts2', editorPrefix})
    .replace('<!--STYLE-->', () => '<style>' + css + '</style>')
    .replace('<!--ASSETS-->', () => '<script id="native-assets" type="application/json">' + JSON.stringify(assets) + '</script>')
    .replace('<!--APP-->', () => '<script>' + js + '</script>');
  return externalize(html, directory);
}
module.exports = {buildNativePage,nativeAssets};
