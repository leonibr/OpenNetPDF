const origin = new URL(location.href).origin;

window.addEventListener('message', event => {
  if (event.source !== window.parent || event.origin !== origin ||
      event.data !== 'connect' || event.ports.length !== 1) return;

  const [port] = event.ports;
  const compiler = new URL('./compiler.js', import.meta.url);
  // Workers created from the sandboxed document inherit its opaque origin.
  const url = URL.createObjectURL(new Blob([
    'import(' + JSON.stringify(compiler.href) + ').then(() => self.postMessage({connected: true}), ' +
      'error => self.postMessage({error: String(error)}));',
  ], {
    type: 'text/javascript',
  }));
  const worker = new Worker(url, {type: 'classic'});
  worker.onmessage = ({data}: MessageEvent) => {
    if (data?.connected === true) {
      URL.revokeObjectURL(url);
      port.onmessage = ({data}: MessageEvent) => worker.postMessage(data);
    } else if (data?.pdf instanceof Uint8Array) {
      if (data.pdf.byteLength <= 2_097_152) port.postMessage(data, [data.pdf.buffer]);
      else port.postMessage({error: 'The PDF exceeds the 2 MiB preview limit.'});
    } else if (data?.runtimeReady === true || data?.ready === true || typeof data?.error === 'string' ||
        (typeof data?.request === 'number' && Array.isArray(data.symbols))) {
      port.postMessage(data);
    }
  };
  worker.onerror = event => {
    port.postMessage({error: event.message || 'The compiler worker could not start.'});
  };
});
