import {copyFile, cp, mkdir} from 'node:fs/promises';

const library = new URL('./node_modules/pdfjs-dist/', import.meta.url);
const target = new URL('./wwwroot/proof-runtime/', import.meta.url);
const modules = ['pdf.min.mjs', 'pdf.worker.min.mjs', 'pdf.renderer.min.mjs'];

await mkdir(target, {recursive: true});
await Promise.all([
  ...modules.map(name => copyFile(new URL('build/' + name, library), new URL(name, target))),
  copyFile(new URL('LICENSE', library), new URL('LICENSE.txt', target)),
  cp(new URL('wasm/', library), new URL('wasm/', target), {recursive: true})
]);
