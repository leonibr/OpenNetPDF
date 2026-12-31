# OpenNetPDF landing page

Astro builds a static homepage. The quickstart comes from the repository README. The PDF covers, files, source downloads, credits and comparison come from the verified [sample gallery](../docs/gallery/README.md). The website has no runtime CDN or application server dependency.

## Build from a checkout

Use Node 24, npm, Python with PyMuPDF, and the tools listed in the [benchmark guide](../docs/benchmarks/README.md). Have the gallery package feed and the two-page benchmark report available before running the following. To stage a historical report with newer samples, follow the [gallery instructions](../docs/gallery/README.md#include-the-package-benchmarks) for `--benchmark-feed`.

```sh
python3 samples/OpenNetPdf.Samples.ReportSamples/prepare-assets.py artifacts/report-samples/assets
python3 docs/gallery/build.py --benchmark
node docs/gallery/check.mjs
cd website
npm ci
npm run check
npm run build
npm run preview -- --port 4321
```

Visit [the preview](http://localhost:4321/). In another terminal, run the following from the repository root.

```sh
cd website
npx playwright install chromium
npm test
```

The browser checks cover five widths, theme persistence, keyboard dismissal, the PDF carousel, local links and the copy controls. Screenshots are in `artifacts/`. For live editing run `npm run dev` from `website/`. Restart after rebuilding the gallery.

## Static hosting

The build stages the gallery in `artifacts/site-public` and emits only the site into `artifacts/site`. Keep the rest of `artifacts/` private. For a project path, use `SITE_BASE=/OpenNetPDF/ npm run build` and preview with the same environment setting. Set `SITE_URL=http://localhost:4321/OpenNetPDF/` when testing that path. A custom domain at the root uses the default base. Confirm the GitHub repository link and release version before publishing.

## Live C# gallery sample

To include the optional browser playground, publish and stage the sample
using its [build instructions](../samples/OpenNetPdf.Samples.BrowserPlayground/README.md).
Set `SITE_LIVE_PREVIEW=1` when building the website. The normal site build
can run with the static gallery alone.
