import fs from 'node:fs';
const icon = 'data:image/png;base64,'+fs.readFileSync(new URL('../src/QuietMix-Icon.png',import.meta.url)).toString('base64');
const bridge = fs.readFileSync(new URL('../tests/demo-bridge.js',import.meta.url),'utf8');
const page = fs.readFileSync(new URL('../src/quietmix.html',import.meta.url),'utf8');
if(!process.argv[2]) throw new Error('Provide the test-only output path');
fs.writeFileSync(process.argv[2],page.replace('<body>',`<body><script>window.__qmDemoIcon=${JSON.stringify(icon)};\n${bridge}</script>`));
