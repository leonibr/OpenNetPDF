import {readFile} from 'node:fs/promises';

export async function compareReportPage(page, reference, before, after, target = 1) {
  const files = await Promise.all([reference, before, after].map(path => readFile(path, 'base64')));
  return page.evaluate(async ({files: [reference, before, after], target}) => {
    const runtime = '/proof-runtime/';
    const pdfjs = await import(runtime + 'pdf.min.mjs');
    pdfjs.GlobalWorkerOptions.workerSrc = runtime + 'pdf.worker.min.mjs';
    const loaders = [reference, before, after].map(bytes =>
      pdfjs.getDocument({data: Uint8Array.fromBase64(bytes), wasmUrl: runtime + 'wasm/'}));
    async function raster(pdf, index) {
      const sheet = await pdf.getPage(index);
      const viewport = sheet.getViewport({scale: 2});
      const canvas = window.document.createElement('canvas');
      canvas.width = viewport.width;
      canvas.height = viewport.height;
      await sheet.render({canvas, viewport, background: '#fff', intent: 'print'}).promise;
      const pixels = canvas.getContext('2d').getImageData(0, 0, canvas.width, canvas.height);
      return {canvas, pixels};
    }
    function difference(left, right, threshold) {
      if (left.width !== right.width || left.height !== right.height) throw Error('Page dimensions changed');
      let different = 0;
      for (let offset = 0; offset < left.data.length; offset += 4) {
        if (Math.abs(left.data[offset] - right.data[offset]) > threshold
          || Math.abs(left.data[offset + 1] - right.data[offset + 1]) > threshold
          || Math.abs(left.data[offset + 2] - right.data[offset + 2]) > threshold) different++;
      }
      return 100 * different / (left.width * left.height);
    }
    try {
      const [reference, before, after] = await Promise.all(loaders.map(loader => loader.promise));
      if ([reference, before, after].some(pdf => pdf.numPages !== 3)) throw Error('Expected three report pages');
      const figures = await Promise.all([reference, before, after].map(pdf => raster(pdf, target)));
      const interiors = [];
      for (const index of [1, 2, 3].filter(index => index !== target)) {
        const [old, revised] = await Promise.all([raster(before, index), raster(after, index)]);
        interiors.push(difference(old.pixels, revised.pixels, 0));
      }
      return {before: difference(figures[0].pixels, figures[1].pixels, 8),
        after: difference(figures[0].pixels, figures[2].pixels, 8), interiors,
        proof: figures[2].canvas.toDataURL('image/png').split(',')[1]};
    } finally {
      await Promise.all(loaders.map(loader => loader.destroy()));
    }
  }, {files, target});
}
