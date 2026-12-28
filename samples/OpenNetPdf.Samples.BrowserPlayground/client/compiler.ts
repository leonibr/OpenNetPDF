interface Compiler {
  Run(source: string, font: Uint8Array): Uint8Array;
  Complete(source: string, offset: number): string[];
  Metrics(): Float64Array;
}

async function start() {
  const runtime = new URL('./_framework/dotnet.js', import.meta.url);
  const [{dotnet}, font] = await Promise.all([
    import(runtime.href),
    fetch(new URL('./ABeeZee-Regular.ttf', import.meta.url)).then(response => {
      if (!response.ok) throw Error('The embedded font could not be loaded.');
      return response.arrayBuffer();
    }),
  ]);
  const host = await dotnet.create();
  const {Program} = await host.getAssemblyExports('OpenNetPdf.Samples.BrowserPlayground.dll') as {Program: Compiler};
  return {Program, font: new Uint8Array(font)};
}

const ready = start();
void ready.then(() => self.postMessage({runtimeReady: true}), () => {});
// .NET 10 checks for an existing onmessage property during worker startup.
self.addEventListener('message', async event => {
  const {data} = event as MessageEvent<string | {request: number, source: string, offset: number}>;
  if (typeof data !== 'string') {
    const {request, source, offset} = data;
    try {
      const {Program} = await ready;
      self.postMessage({request, symbols: Program.Complete(source, offset)});
    } catch (error) {
      console.warn('C# suggestions unavailable', error);
      self.postMessage({request, symbols: []});
    }
    return;
  }
  try {
    const {Program, font} = await ready;
    self.postMessage({ready: true});
    const pdf = Program.Run(data, font);
    self.postMessage({pdf, metrics: Array.from(Program.Metrics())}, {transfer: [pdf.buffer]});
  } catch (error) {
    self.postMessage({error: String(error).split('\n   at ')[0].slice(0, 1000)});
  }
});
