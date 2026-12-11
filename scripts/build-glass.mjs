import fs from 'node:fs';
import { stripTypeScriptTypes } from 'node:module';
import { fileURLToPath } from 'node:url';
const root = new URL('../', import.meta.url);
const file = p => new URL(p, root);
const get = p => fs.readFileSync(file(p), 'utf8');
const css = get('ui/liquid.css')+'\n'+get('ui/alignment.css');
const engine = stripTypeScriptTypes(get('ui/vendor/engine.ts'),{mode:'transform'}).replace(/^export /gm,'');
const adapter = get('ui/liquid-adapter.js');
const dialogs = get('ui/dialogs.js');
const updater = get('ui/updater.js');
const voiceMenus = get('ui/voice-menus.js');
const path = file('src/quietmix.html');
const old=fs.readFileSync(path,'utf8');
const base = old
  .replace(/<!-- qm-liquid-style -->[\s\S]*?<!-- qm-liquid-style-end -->/g,'')
  .replace(/<!-- qm-liquid-code -->[\s\S]*?<!-- qm-liquid-code-end -->/g,'');
const bundle = base.replace('</head>',`<!-- qm-liquid-style --><style>\n${css}</style><!-- qm-liquid-style-end --></head>`)
  .replace('</body>',`<!-- qm-liquid-code --><script>\n(()=>{'use strict';\n${engine}\n${dialogs}\n${updater}\n${voiceMenus}\n${adapter}\n})();\n</script><!-- qm-liquid-code-end --></body>`);
if(process.argv.includes('--check')){
  if(old!==bundle) throw new Error('Liquid Glass bundle is stale; run npm run build:glass');
}else fs.writeFileSync(path,bundle);
console.log(fileURLToPath(path), bundle.length);
