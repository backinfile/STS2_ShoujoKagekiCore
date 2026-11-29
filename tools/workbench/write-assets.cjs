'use strict';
const fs = require('node:fs');
const crypto = require('node:crypto');
const path = require('node:path');

function writeAssets(assets,out) {
  fs.mkdirSync(path.join(out,'assets'),{recursive:true});
  const assetFiles = new Set();
  for (const [id, value] of Object.entries(assets)) {
    if (value.startsWith('/assets/')) {
      assetFiles.add(path.basename(value));
      assets[id] = value;
      continue;
    }
    const match = /^data:([^;,]+);base64,([\s\S]+)$/.exec(value);
    if (!match) throw Error('Unsupported asset: ' + id);
    const bytes = Buffer.from(match[2], 'base64');
    const ext = {'image/png':'png','image/jpeg':'jpg','image/webp':'webp','image/gif':'gif','image/svg+xml':'svg','font/woff2':'woff2','font/woff':'woff','font/ttf':'ttf','application/font-woff':'woff','application/octet-stream':'bin'}[match[1]] || 'bin';
    const name = crypto.createHash('sha256').update(bytes).digest('hex').slice(0, 24) + '.' + ext;
    fs.writeFileSync(path.join(out, 'assets', name), bytes);
    assetFiles.add(name); assets[id] = '/assets/' + name;
  }
  return assetFiles;
}

module.exports = {writeAssets};
