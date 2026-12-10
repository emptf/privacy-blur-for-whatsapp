// Usado pelos testes .NET (ExtensionTests): carrega selectors.js + blur.js como o Chrome faria
// e imprime o CSS gerado para as opções JSON recebidas em argv[2].
'use strict';
const fs = require('fs');
const path = require('path');
const vm = require('vm');

const dir = path.join(__dirname, '..');
const ctx = vm.createContext({});
for (const f of ['selectors.js', 'blur.js'])
  vm.runInContext(fs.readFileSync(path.join(dir, f), 'utf8'), ctx, { filename: f });

const opts = JSON.parse(process.argv[2] || '{}');
process.stdout.write(vm.runInContext(`WPB.buildCss(WPB_SELECTORS, ${JSON.stringify(opts)})`, ctx));
