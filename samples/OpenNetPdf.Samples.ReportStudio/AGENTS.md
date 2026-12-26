# Folio Report Studio contributor instructions

Follow the [repository instructions](../../AGENTS.md) and the [Folio README](README.md). Folio is a visual report and template designer. Angular owns the UI, the shared scene modules own layout and data binding, and OpenNetPDF Core writes the PDF.

## Angular

- Use the supported stable Angular version pinned by the sample and the matching supported Node.js and TypeScript versions. Prefer stable framework APIs for new work. When upgrading, target the latest stable release and follow the official update guide, applying major-version migrations in order. Keep framework and build packages compatible and update the lockfile with dependency changes.
- Add UI under `angular/` as small standalone components or directives. Write browser
  controllers outside Angular in strict TypeScript under `runtime/`. Run the package
  build to compile both. Keep generated JavaScript out of source changes. Keep typed inputs and events, local signals for view state, and computed values for derived state. Keep TypeScript strict mode and `strictTemplates` enabled. Use Angular control flow with stable identifiers for repeated rows and keep business logic in shared modules.
- Type the values that cross the Angular, scene, and API boundaries. Validate imported and server-provided data before using it as editor state. Keep application state in typed models and handle asynchronous results against the document or selection that requested them.
- Organize UI code by feature. Keep templates focused on display and user interaction, and put nontrivial logic in typed code that can be tested independently. Use the existing Angular services for shared dependencies. Keep browser API and transport details behind the existing integration boundaries.
- For new multi-field editors, keep form state and validation typed. Label inputs explicitly, expose validation errors to assistive technology, and preserve a user’s edits while validation, saving, or export is in progress.
- Prefer `inject()` for new Angular dependency injection and declare host bindings in component or directive metadata. Keep template-only members `protected` and Angular-managed fields `readonly` when their references are never reassigned.
- Keep one owner for editable state. Use computed signals for derivations and reserve effects for synchronizing with imperative APIs such as the canvas. Use Angular-managed subscriptions in templates or scope imperative subscriptions to the owning component’s lifetime.
- Let Angular own templates, panel state, and control events. Keep direct SVG, canvas, or DOM work at a focused rendering boundary with lifecycle cleanup for listeners, subscriptions, and observers. Extend the Angular boundary when changing existing controller-driven UI.
- Treat imported scenes, template data, and asset URLs as untrusted. Use Angular bindings for text and attributes and create text nodes at imperative rendering boundaries. Validate imported URLs where they enter the application and keep Angular’s sanitization enabled.
- Preserve keyboard and screen-reader behavior. Use native controls, accessible names for icon-only actions, visible focus, and deliberate dialog focus handling. Ensure editor actions introduced through drag, hover, or pointer controls have an equivalent keyboard workflow. Reuse the local Lucide set, including its license notice.
- Keep high-frequency canvas events at the rendering boundary. Batch visual updates per frame when needed and keep template computations free of repeated layout reads or expensive transformations. Keep preview geometry and shared layout decisions consistent with native PDF export.

[Angular coding style guide](https://angular.dev/style-guide) · [Angular version compatibility](https://angular.dev/reference/versions) · [Angular update guide](https://angular.dev/update-guide) · [Angular template type checking](https://angular.dev/tools/cli/template-typecheck) · [Angular signals](https://angular.dev/guide/signals) · [Angular security](https://angular.dev/best-practices/security) · [Angular accessibility](https://angular.dev/best-practices/a11y)

## ASP.NET Core and OpenNetPDF

- Use ASP.NET Core dependency injection for application services and keep request-specific state within the request scope. Keep concurrent render requests isolated. Use the host's existing error handling and structured logging without exposing report contents or uploaded data.
- Match service lifetimes to the resources they own. Let the container dispose services it creates and dispose streams, temporary files, and other resources at the boundary that owns them.
- Keep HTTP endpoints thin and keep scene validation, layout, and native rendering in their owning layers. Pass the request cancellation token to data sources, OpenNetPDF, and response I/O where supported. Keep streams and readers alive until their consumers finish.
- Bound uploads, parsed input, render work, and exported output using the application’s existing limits. Stream large assets through the response pipeline when the upstream API permits. Retain staging where it provides atomic publication or an exact proof download.
- Validate supplied data before writing response headers where possible. Preserve download filenames and content types. After streaming begins, handle cancellation or failure through the response pipeline and release owned resources.
- Preserve portable Folio projects, template input contracts, and existing data bindings. Reflow linked text, tables, and charts through the shared scene pipeline for visual edits, automation, and MCP. Validate data and preflight through the same rendering path before publishing output.
- For scene or template format changes, verify an existing saved project still opens and exports, and check that a newly saved project can complete a load, edit, and export round trip. Keep units and numeric serialization consistent across the browser, automation, and .NET.
- Generate the PDF through OpenNetPdf. Use PDF.js to inspect the resulting bytes in Print Proof and keep displayed proof and downloads tied to the same snapshot. Verify affected trimming or AOT paths when changing dependencies or serialization.

[ASP.NET Core best practices for .NET 10](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/best-practices?view=aspnetcore-10.0)

## Verification

Use Vitest for Angular and shared TypeScript unit tests. Place specs next to the code in
`angular/` or `runtime/`, import the test APIs from `vitest`, and run
`npm test --prefix samples/OpenNetPdf.Samples.ReportStudio` from the repository root.
Use Angular TestBed for component behavior.

For application code changes, build the Angular frontend before the .NET host so the host serves current assets. From the repository root, run the following after installing dependencies with the [README setup](README.md#run-locally).

```sh
npm run build --prefix samples/OpenNetPdf.Samples.ReportStudio
dotnet build samples/OpenNetPdf.Samples.ReportStudio -c Release
```

Run the relevant [browser workflows](README.md#verify) against that build. Prefer assertions on the visible UI, persisted project, or exported bytes and use accessible names for control interactions. Exercise keyboard access when changing editor interactions. Verify editor-to-PDF output for export or layout changes and run MCP round trips for template changes. Check both existing reports when shared layout or native output changes. For download changes, check the response headers and cancellation path as well as the PDF bytes.
