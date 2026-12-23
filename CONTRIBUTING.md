# Contributing

Use the .NET SDK pinned in global.json and PowerShell 7. Run `pwsh ./release.ps1` from a clean checkout. It restores locked dependencies, builds NPDF.slnx, runs both test suites, packs Core and Layout and runs a console consumer using only the generated feed. It does not publish. Use an empty artifacts directory for each run.

Exercise public behavior with small licensed or synthetic fixtures. Cover failure and resource limits, preserve sync and async behavior, and update the shared Web sample and relevant guide. Keep Core dependency-free. Call out public API changes explicitly.

The test report lists skipped measurement and tagged structure cases separately. Those behaviors remain outside the preview. Historical measurement collection is unavailable in this source distribution.
