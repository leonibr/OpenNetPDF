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
await cp(gallery, output + '/examples', { recursive: true });
await copyFile('../LICENSE', output + '/license.txt');
for (const name of ['manrope', 'newsreader']) {
  await copyFile('node_modules/@fontsource-variable/' + name + '/LICENSE', output + '/' + name + '.txt');
}
await copyFile('node_modules/@lucide/astro/LICENSE', output + '/lucide.txt');

// The gallery can also ship on its own. Only the website copy links to its parent.
const index = output + '/examples/index.html';
const html = await readFile(index, 'utf8');
await writeFile(index, html.replace('class="wordmark" href="./index.html"', 'class="wordmark" href="../"'));
