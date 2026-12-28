using System.Diagnostics;
using System.Reflection;
using System.Reflection.Metadata;
using System.Runtime.InteropServices.JavaScript;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using OpenNetPdf;
using OpenNetPdf.Layout;

[assembly: System.Runtime.Versioning.SupportedOSPlatform("browser")]

public static partial class Program
{
    private static MetadataReference[]? references;
    private static double compileMs;
    private static double generateMs;
    private static long allocated;
    private static int runs;

    public static void Main() { }

    [JSExport]
    public static double[] Metrics() => [compileMs, generateMs, allocated, GC.GetTotalMemory(false)];

    [JSExport]
    public static byte[] Run(string source, byte[] font)
    {
        if (source.Length > 16_384)
            throw new ArgumentException("The playground accepts at most 16,384 characters.", nameof(source));

        var before = GC.GetAllocatedBytesForCurrentThread();
        var timer = Stopwatch.StartNew();
        var compilation = Compile(source);
        using var stream = new MemoryStream();
        var result = compilation.Emit(stream);
        if (!result.Success)
            throw new InvalidOperationException(string.Join("\n", result.Diagnostics
                .Where(d => d.Severity == DiagnosticSeverity.Error).Take(5)));

        var assembly = Assembly.Load(stream.ToArray());
        var generate = assembly.GetType("Example", throwOnError: true)!.GetMethod("Generate")!
            .CreateDelegate<Func<byte[], byte[]>>();
        compileMs = timer.Elapsed.TotalMilliseconds;
        timer.Restart();
        var pdf = generate(font);
        generateMs = timer.Elapsed.TotalMilliseconds;
        allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        if (pdf.Length > 2_097_152 || !pdf.AsSpan().StartsWith("%PDF-"u8))
            throw new InvalidDataException("Return a PDF of at most 2 MiB.");
        return pdf;
    }

    private const string Prefix = """
            using System;
            using System.IO;
            using OpenNetPdf;
            using OpenNetPdf.Layout;
            public static class Example
            {
                public static byte[] Generate(byte[] fontBytes)
                {
            #line 1 "Example.cs"
            """ + "\n";

    private static CSharpCompilation Compile(string source)
    {
        references ??= References();
        var syntax = CSharpSyntaxTree.ParseText(Prefix + source + "\n}}");
        return CSharpCompilation.Create($"Example{++runs}", [syntax], references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, concurrentBuild: false));
    }

    // Bind the expression at the cursor without emitting or running the snippet.
    [JSExport]
    public static string[] Complete(string source, int offset)
    {
        if (source.Length > 16_384 || offset < 0 || offset > source.Length)
            return [];

        int position = Prefix.Length + offset;
        var compilation = Compile(source);
        var tree = compilation.SyntaxTrees.Single();
        var model = compilation.GetSemanticModel(tree);
        var token = tree.GetRoot().FindToken(position - 1);
        var access = token.Parent?.AncestorsAndSelf().OfType<MemberAccessExpressionSyntax>()
            .FirstOrDefault(a => a.OperatorToken.Span.End <= position && position <= a.Name.Span.End);
        IEnumerable<ISymbol> symbols;
        if (access is not null)
        {
            var receiver = model.GetSymbolInfo(access.Expression).Symbol;
            var type = receiver as INamespaceOrTypeSymbol ?? model.GetTypeInfo(access.Expression).Type;
            if (type is null || type is IErrorTypeSymbol)
                return [];
            bool isStatic = receiver is INamedTypeSymbol;
            symbols = model.LookupSymbols(position, type)
                .Where(s => type is INamespaceSymbol || s.IsStatic == isStatic);
        }
        else
        {
            symbols = model.LookupSymbols(position).Where(s => s is ILocalSymbol or IParameterSymbol ||
                s is INamedTypeSymbol && s.ContainingNamespace.ToDisplayString().StartsWith("OpenNetPdf", StringComparison.Ordinal));
        }

        return symbols.Where(s => s.CanBeReferencedByName && !s.IsImplicitlyDeclared &&
                (s is not IMethodSymbol method || method.MethodKind == MethodKind.Ordinary))
            .OrderBy(s => s.Name, StringComparer.Ordinal)
            .Take(1000)
            .SelectMany(s => new[] { s.Name, s.Kind.ToString(), s.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat) })
            .ToArray();
    }

    // The worker owns the loaded assemblies for the entire lifetime of these references.
    private static unsafe MetadataReference[] References()
    {
        Assembly[] assemblies = [typeof(object).Assembly, Assembly.Load("System.Runtime"),
            Assembly.Load("System.Collections"), Assembly.Load("System.Threading"),
            typeof(PdfDocument).Assembly, typeof(PdfParagraph).Assembly];
        var metadata = new List<MetadataReference>();
        foreach (var assembly in assemblies)
        {
            if (!assembly.TryGetRawMetadata(out var pointer, out var length))
                throw new InvalidOperationException($"Missing metadata for {assembly.FullName}");
            var module = ModuleMetadata.CreateFromMetadata((nint)pointer, length);
            metadata.Add(AssemblyMetadata.Create(module).GetReference());
        }
        return metadata.ToArray();
    }
}
