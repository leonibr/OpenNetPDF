import {strToU8, Zip, ZipPassThrough} from 'fflate';

export function pdfArchive() {
  const parts: Blob[] = [];
  const maxZipSize = 0xffffffff;
  const maxZipEntries = 0xffff;
  let archiveSize = 0;
  let entries = 0;
  let complete: Blob | undefined;
  let failure: Error | undefined;
  const zip = new Zip((error, bytes, final) => {
    if (error) {
      failure = error;
      return;
    }
    archiveSize += bytes.length;
    if (archiveSize >= maxZipSize) {
      failure = Error('These PDFs exceed the ZIP size limit. Export a smaller batch.');
      return;
    }
    if (bytes.length) parts.push(new Blob([bytes]));
    if (final) complete = new Blob(parts, {type: 'application/zip'});
  });
  // The PDFs already contain compressed streams. Copy each file through the ZIP
  // writer in chunks, without building an aggregate typed array of PDF bytes.
  async function add(name: string, source: Blob) {
    if (++entries > maxZipEntries || source.size >= maxZipSize - archiveSize)
      throw Error('These PDFs exceed the ZIP size limit. Export a smaller batch.');
    const entry = new ZipPassThrough(name);
    entry.mtime = new Date(2000, 0, 1);
    zip.add(entry);
    const reader = source.stream().getReader();
    try {
      while (true) {
        const {done, value} = await reader.read();
        if (done) break;
        entry.push(value);
        if (failure) throw failure;
      }
      entry.push(new Uint8Array(), true);
      if (failure) throw failure;
    } finally {
      reader.releaseLock();
    }
  }
  return {
    add,
    async finish(results: object) {
      await add('results.json', new Blob([strToU8(JSON.stringify(results, null, 2))]));
      zip.end();
      if (failure) throw failure;
      if (!complete) throw Error('The report archive could not be completed.');
      return complete;
    }
  };
}

export function reportFilename(filename: string, used: Set<string>) {
  const stem = filename.replace(/(?:\.data)?\.json$/i, '').normalize('NFKD')
    .replace(/[^a-z0-9_-]+/gi, '-').replace(/^-+|-+$/g, '').slice(0, 90) || 'report';
  const base = /^(con|prn|aux|nul|com[1-9]|lpt[1-9])$/i.test(stem) ? 'report-' + stem : stem;
  let next = base + '.pdf';
  for (let suffix = 2; used.has(next.toLowerCase()); suffix++) next = base + '-' + suffix + '.pdf';
  used.add(next.toLowerCase());
  return next;
}
