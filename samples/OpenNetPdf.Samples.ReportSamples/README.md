# OpenNetPDF report samples

These two fictional three-page reports use OpenNetPDF Core from C#. They demonstrate embedded fonts and
JPEGs, clipped photos, vector charts, transparency, and rotated watermarks.

- **The Grid at Dusk** follows a fictional evening electricity shortfall and compares three battery trial sizes.
- **How a Leaf Learns Summer** presents a fictional shade-cloth trial with life-size leaf illustrations and temperature, water, and crop measurements.

From the repository root, prepare the assets with Python 3 and generate both PDFs with the .NET SDK.

```sh
python3 samples/OpenNetPdf.Samples.ReportSamples/prepare-assets.py artifacts/report-samples/assets
dotnet run --project samples/OpenNetPdf.Samples.ReportSamples -c Release -- \
  artifacts/report-samples/assets artifacts/report-samples
```

The first command downloads the photos and fonts. PDF generation uses only the resulting local
files. Both PDFs are written to the supplied output directory. Print the greenhouse report at
100% scale to preserve the specimen ruler.

To validate both generated PDFs and render per-page PNGs and a contact sheet, install PyMuPDF
and run the preview helper against the output directory.

```sh
python3 samples/OpenNetPdf.Samples.ReportSamples/render-preview.py artifacts/report-samples
```

## Asset credits

The reports use these photos under the [Pexels license](https://www.pexels.com/license/).

- [Wind turbines by Ali Akdemir](https://www.pexels.com/photo/wind-turbines-at-sunset-over-rolling-hills-30037320/)
- [Solar farm by Anonim Zero](https://www.pexels.com/photo/aerial-view-of-a-solar-farm-16659262/)
- [Greenhouse crops by Mark Stebnicki](https://www.pexels.com/photo/field-of-plants-in-greenhouse-2886937/)
- [Greenhouse interior by Philipp Deus](https://www.pexels.com/photo/green-plants-in-a-greenhouse-2234006/)

Lato, Spectral, and IBM Plex Mono are distributed under the SIL Open Font License. The preparation
script downloads each font family's license alongside the font files.
