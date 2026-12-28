import { build } from 'esbuild';
import {copyFile, readFile} from 'node:fs/promises';
import {join} from 'node:path';
const root = '../../artifacts/browser-playground/wwwroot/';
const assets = JSON.parse(await readFile('obj/project.assets.json', 'utf8'));
const cache = Object.keys(assets.packageFolders)[0];
const runtimeId = 'Microsoft.NETCore.App.Runtime.Mono.browser-wasm';
const runtime = assets.project.frameworks['net10.0'].downloadDependencies
  .find((entry: {name: string}) => entry.name === runtimeId);
const runtimeVersion = runtime.version.match(/^\[([^,]+), \1\]$/)?.[1];
if (!runtimeVersion) throw new Error('Could not determine the exact .NET runtime version.');

for (const name of ['index.html', 'style.css', 'runner.html']) {
  await copyFile('wwwroot/' + name, root + name);
}
for (const [packageId, version, name, destination] of [
  [runtimeId.toLowerCase(), runtimeVersion, 'LICENSE.TXT', 'dotnet-license.txt'],
  [runtimeId.toLowerCase(), runtimeVersion, 'THIRD-PARTY-NOTICES.TXT', 'dotnet-notices.txt'],
  ['microsoft.codeanalysis.csharp', '5.0.0', 'ThirdPartyNotices.rtf', 'roslyn-notices.rtf'],
  ['opennetpdf', '0.1.0-alpha.1', 'LICENSE', 'opennetpdf-license.txt'],
  ['opennetpdf', '0.1.0-alpha.1', 'THIRD-PARTY-NOTICES', 'opennetpdf-notices.txt'],
]) {
  await copyFile(join(cache, packageId, version, name), root + destination);
}
for (const name of ['pdf.min.mjs', 'pdf.worker.min.mjs']) {
  await copyFile('node_modules/pdfjs-dist/build/' + name, root + name);
}
await copyFile('node_modules/pdfjs-dist/LICENSE', root + 'pdfjs-license.txt');
await copyFile('../../docs/brand/opennetpdf.svg', root + 'opennetpdf.svg');
for (const name of ['ABeeZee-Regular.ttf', 'OFL.txt']) {
  await copyFile('../../tests/fixtures/I11/' + name, root + name);
}
await copyFile('node_modules/monaco-editor/LICENSE', root + 'monaco-license.txt');
await copyFile('node_modules/monaco-editor/ThirdPartyNotices.txt', root + 'monaco-notices.txt');
await build({
  entryPoints: {
    app: 'client/app.ts', compiler: 'client/compiler.ts', runner: 'client/runner.ts',
    'editor.worker': 'node_modules/monaco-editor/esm/vs/editor/editor.worker.js',
  },
  outdir: root, format: 'esm', bundle: true, minify: true,
  loader: {'.ttf': 'dataurl'}, legalComments: 'inline',
});
