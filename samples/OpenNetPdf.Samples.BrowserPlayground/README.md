# OpenNetPDF C# browser playground

Edit the Chart and Layout samples in Monaco, use Ctrl+Space for suggestions,
and run the code with Roslyn on .NET WebAssembly. The playground uses the
published OpenNetPdf and OpenNetPdf.Layout 0.1.0-alpha.1 packages. It shows the
first PDF page and downloads the full document. The host serves static files.
Compilation and PDF generation happen in the browser.

## Build and include in the website

Use the repository's .NET 10 SDK and Node 24. Run from the repository root.

```sh
cd samples/OpenNetPdf.Samples.BrowserPlayground
dotnet restore --locked-mode --source https://api.nuget.org/v3/index.json --packages "$PWD/../../artifacts/browser-playground-packages"
dotnet publish -c Release --no-restore -o ../../artifacts/browser-playground
npm ci
npm run check
npm run build
```

With the sample gallery already built, run the following from `website/`.

```sh
SITE_LIVE_PREVIEW=1 SITE_BASE=/OpenNetPDF/ npm run build
```

The output includes the playground at `examples/live/`, with links from the
quickstart and gallery. Serve the output over HTTP or HTTPS with the correct
JavaScript and WebAssembly MIME types and cross-origin reads enabled for static
assets. GitHub Pages sends `Access-Control-Allow-Origin: *`. For local tests,
serve the site at the same project path and include that header. Open the
playground from the gallery. From this sample folder, run `npm test` and
`npm run editor` with `PLAYGROUND_URL` set to the rendered playground URL.

## Runtime behavior

The editor loads .NET and Roslyn on the first run or completion request. The
runtime currently retains the framework metadata needed by the interactive
compiler, so the first load is larger than a precompiled PDF form. This sample
uses .NET WebAssembly with runtime compilation of snippets.

The compiler runs in a worker created by an opaque-origin sandboxed frame.
The parent exchanges requests and results through a message port. A timeout,
the Stop button, and periodic worker recycling bound normal usage. The
playground accepts source snippets up to 16,384 characters and PDF output up
to 2 MiB. Run code you trust. Native AOT behavior and resource isolation for
untrusted workloads are outside this sample's verification scope.

Licenses and notices are linked from the playground footer for OpenNetPDF,
.NET, Roslyn, Monaco, PDF.js, and the ABeeZee font.
