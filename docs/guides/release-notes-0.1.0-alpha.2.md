# OpenNetPDF 0.1.0-alpha.2 candidate

This candidate keeps the [.NET 10 preview support contract](r1-guide.md).
Core provides the reader, writer, extraction, and page operations. Layout
adds paragraph and table pagination and restores Core transitively.

- Follow the [runnable workflows](common-workflows.md) to validate provisional
  page geometry, search extracted text, merge selected pages, or paginate a table.
- Use the [package compatibility checks](../../tests/integration/PreviewCompatibility/README.md)
  to reproduce the comparison with the published `0.1.0-alpha.1) packages.
  The suite includes reopening a merge and table written by the published preview.
- See the [skip dispositions](../../tests/integration/PreviewCompatibility/README.md#skip-dispositions)
  for historical measurement and paused tagged-structure coverage.

The [first preview notes](release-notes-0.1.0-alpha.1.md#known-limits) describe
the existing exclusions and diagnostics. General opacity and additional
page-box support remain follow-up decisions.
