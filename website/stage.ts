import { copyFile, cp, mkdir, access, rm, readFile, writeFile } from 'node:fs/promises';

const gallery = '../artifacts/gallery';
const output = '../artifacts/site-public';
for (const name of ['index.html', 'invoice.pdf', 'benchmark/index.html']) {
  await access(gallery + '/' + name).catch(() => {
    throw new Error('Build the sample gallery with --benchmark first. See website/README.md.');
  });
}
await rm(output, { recursive: true, force: true });
await mkdir(output);
await cp(gallery, output + '/examples', { recursive: true, dereference: true });
await copyFile('../LICENSE', output + '/license.txt');
for (const name of ['manrope', 'newsreader']) {
  await copyFile('node_modules/@fontsource-variable/' + name + '/LICENSE', output + '/' + name + '.txt');
}
await copyFile('node_modules/@lucide/astro/LICENSE', output + '/lucide.txt');

// The gallery can also ship on its own. Only the website copy links to its parent.
const index = output + '/examples/index.html';
const html = await readFile(index, 'utf8');
let galleryPage = html.replace('class="wordmark" href="./index.html"', 'class="wordmark" href="../"');
if (process.env.SITE_LIVE_PREVIEW === '1') {
  const playground = '../artifacts/browser-playground/wwwroot';
  await access(playground + '/runner.js').catch(() => {
    throw new Error('Build the browser playground first. See website/README.md.');
  });
  await cp(playground, output + '/examples/live', {
    recursive: true,
    // GitHub Pages handles its HTTP encoding. Skip the SDK's alternate files.
    filter: source => !/\.(?:br|gz)$/.test(source),
  });
  galleryPage = galleryPage.replace('    <section class="grid"', `    <section class="comparison" aria-labelledby="live-title">
      <h2 id="live-title">Live C# preview</h2>
      <p>Edit, compile and run OpenNetPDF examples in your browser with .NET WebAssembly. Try Core drawing or Layout pagination.</p>
      <a class="button" href="live/">Open the C# playground</a>
    </section>
    <section class="grid"`);
}
await writeFile(index, galleryPage);
