const maxLocalPdfBytes = 512 * 1024 * 1024;
export const pdfLoadOptions = {
  wasmUrl: '/proof-runtime/wasm/',
  isEvalSupported: false,
  enableXfa: false
};

export function validateLocalPdf(file: File) {
  if (!file.size || file.size > maxLocalPdfBytes) throw Error('Choose a nonempty PDF of up to 512 MiB.');
}

export function loadLocalPdf(pdfjs: typeof import('pdfjs-dist'), file: File) {
  validateLocalPdf(file);
  const readers = new Set<FileReader>();
  let readError: Error | undefined;
  let passwordRequired = false;
  const range = new class extends pdfjs.PDFDataRangeTransport {
    requestDataRange(begin: number, end: number) {
      const reader = new FileReader();
      readers.add(reader);
      reader.onloadend = () => {
        if (!readers.delete(reader)) return;
        if (!(reader.result instanceof ArrayBuffer) || reader.result.byteLength !== end - begin) {
          readError = Error('The local PDF could not be read. Select the file again.');
          void loader.destroy().catch(() => {});
          return;
        }
        this.onDataRange(begin, new Uint8Array(reader.result));
      };
      reader.readAsArrayBuffer(file.slice(begin, end));
    }

    abort() {
      for (const reader of readers) {
        reader.onloadend = null;
        reader.abort();
      }
      readers.clear();
    }
  }(file.size, null, true, file.name);

  const loader = pdfjs.getDocument({
    ...pdfLoadOptions, range, disableStream: true, disableAutoFetch: true
  });
  loader.onPassword = () => {
    passwordRequired = true;
    void loader.destroy().catch(() => {});
  };
  const document = loader.promise.catch(error => {
    if (passwordRequired) throw Error('Choose a PDF that opens without a password.');
    throw readError ?? error;
  });
  return {loader, document};
}
