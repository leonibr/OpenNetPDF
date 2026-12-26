# OpenNetPDF contributor instructions

Follow [CONTRIBUTING.md](CONTRIBUTING.md), the documentation for the affected package, and any instructions closer to the files you change. The Folio sample has its own [Angular and ASP.NET Core instructions](samples/OpenNetPdf.Samples.ReportStudio/AGENTS.md). Use the .NET SDK in [global.json](global.json) and the repository’s existing C# conventions. Consult the official guidance linked below for framework-specific changes and use the documentation for the version the project targets.

Apply the relevant rules to each change, including prototypes and samples. When an established project constraint requires a departure from framework guidance, explain the constraint and how you verified the chosen approach in the change summary.

## C# and .NET

- Follow the repository’s [build and analyzer settings](Directory.Build.props). Keep nullable contracts accurate, resolve warnings introduced by a change, and scope any required suppression with a reason.
- Use the repository’s existing types and validation helpers. Validate public arguments at the boundary and keep exception types and parameter names consistent across overloads. Keep sample measurements, data formats, and serialization culture-independent where they cross a file or API boundary.
- Await asynchronous I/O directly. Avoid blocking on tasks or wrapping blocking I/O in `Task.Run` to present it as asynchronous.
- Put `CancellationToken` last in new public signatures that accept it. Forward it to operations that accept cancellation and preserve the existing exception behavior for canceled operations.
- Keep synchronous and asynchronous entry points consistent by sharing validation and state transitions where practical. Exercise cancellation and partial failures where they can affect caller-owned streams, files, or document state.

[Microsoft C# coding conventions](https://learn.microsoft.com/en-us/dotnet/csharp/fundamentals/coding-style/coding-conventions)

## Library changes

- Keep OpenNetPDF Core dependency-free. Put application concerns, endpoints, browser automation, and product-specific defaults in the appropriate sample or integration layer.
- Preserve source and binary compatibility along with documented defaults, ownership, cancellation, and sync and async behavior. For intentional API changes, follow the public API inventory and XML documentation workflow in [CONTRIBUTING.md](CONTRIBUTING.md).
- Keep existing parameter names for named callers. When reviewing a public signature change, check overload resolution and the behavior of existing consumer code as well as the API inventory.
- Document units, defaults, resource ownership, and error behavior on public APIs where callers need them. Use existing public types and conventions so library calls and samples describe the same contract.
- Treat saved documents and other persisted inputs as compatibility fixtures. Verify that existing consumer code and documents still work when a change touches their public entry points or formats.
- Use the existing input, work, storage, and output budgets at the boundary that owns the operation. Validate input before committing state. Keep cancellation and failure paths consistent with successful ownership transfer, and discard incomplete output according to the save contract.
- Use bounded buffers for large inputs and outputs. Make stream ownership explicit and keep sources alive through the operations that use them. Dispose owned resources with `using` or `await using` as appropriate and honor caller ownership and `leaveOpen` contracts. Avoid full-size copies on streaming paths.
- Preserve the trimming and Native AOT compatibility of any path with that existing requirement. Prefer statically analyzable code and resolve relevant warnings. Verify published AOT behavior before reporting AOT support.
- Use source-generated `System.Text.Json` metadata when adding JSON contracts to a trimming or Native AOT path. Include the concrete types used by those contracts in the serialization context and exercise the published application when the contracts change.

[.NET library guidance](https://learn.microsoft.com/en-us/dotnet/standard/library-guidance/) · [.NET resource disposal guidance](https://learn.microsoft.com/en-us/dotnet/standard/garbage-collection/implementing-disposeasync) · [.NET trimming guidance](https://learn.microsoft.com/dotnet/core/deploying/trimming/prepare-libraries-for-trimming) · [.NET Native AOT guidance](https://learn.microsoft.com/dotnet/core/deploying/native-aot/)

## .NET samples

- Show the public OpenNetPDF API a consumer would use. Keep sample-specific data access, HTTP behavior, and presentation in the sample. Preserve consumer-facing behavior such as download filenames and content types when changing the implementation.
- Use asynchronous I/O end to end. Pass the request cancellation token through the data read, PDF operation, and response write where supported. For large downloads, stream in bounded chunks and keep the data source alive until the response finishes or is canceled. Use temporary storage when the workflow needs a complete, validated file before download.
- For download endpoints, exercise the public route with the real stream provider or a representative integration fixture. Check the filename, content type, byte integrity, and resource cleanup on cancellation when those behaviors are affected.
- For performance changes, record a baseline and compare using the same input, runtime, and workload. Measure managed allocations and the increase in peak process memory during the operation separately when evaluating streaming or other memory-sensitive changes.

[ASP.NET Core best practices](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/best-practices?view=aspnetcore-10.0)

## Verification

- Build and exercise affected public workflows through their normal entry points. Cover both synchronous and asynchronous public paths when a change affects both. Use small synthetic or properly licensed fixtures and cover the failure or resource boundary when it changes.
- Run the relevant projects in `tests/` with `dotnet test -c Release <project>`. Use `dotnet test OpenNetPdf.slnx -c Release` when changes cross packages or affect shared build settings. Build samples outside the solution directly when they are affected.
- Follow the existing release verification for package and public-contract changes. Run a sample or browser check when a change affects how consumers create, view, or receive a PDF.
- Keep reproducible build and test commands in the affected project’s README. Store generated PDFs, screenshots, and benchmark output under ignored `artifacts/`.
