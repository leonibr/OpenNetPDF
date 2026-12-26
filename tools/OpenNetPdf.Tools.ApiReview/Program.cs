using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using System.Globalization;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
var format = new SymbolDisplayFormat(
    typeQualificationStyle: SymbolDisplayTypeQualificationStyle.NameAndContainingTypesAndNamespaces,
    genericsOptions: SymbolDisplayGenericsOptions.IncludeTypeParameters | SymbolDisplayGenericsOptions.IncludeTypeConstraints,
    memberOptions: SymbolDisplayMemberOptions.IncludeAccessibility | SymbolDisplayMemberOptions.IncludeModifiers |
        SymbolDisplayMemberOptions.IncludeType | SymbolDisplayMemberOptions.IncludeContainingType |
        SymbolDisplayMemberOptions.IncludeParameters | SymbolDisplayMemberOptions.IncludeConstantValue |
        SymbolDisplayMemberOptions.IncludeRef,
    parameterOptions: SymbolDisplayParameterOptions.IncludeName | SymbolDisplayParameterOptions.IncludeType |
        SymbolDisplayParameterOptions.IncludeDefaultValue | SymbolDisplayParameterOptions.IncludeParamsRefOut,
    propertyStyle: SymbolDisplayPropertyStyle.ShowReadWriteDescriptor,
    miscellaneousOptions: SymbolDisplayMiscellaneousOptions.UseSpecialTypes |
        SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier);
var libraries = new[] { "OpenNetPdf", "OpenNetPdf.Layout" };
var inputs = libraries.Select(name => MetadataReference.CreateFromFile(
    Path.GetFullPath($"src/{name}/bin/Release/net10.0/{name}.dll"))).ToArray();
var runtime = Path.GetDirectoryName(typeof(object).Assembly.Location)!;
var references = Directory.GetFiles(runtime, "*.dll").Select(path => MetadataReference.CreateFromFile(path));
var compilation = CSharpCompilation.Create("Review", references: references.Concat(inputs));
foreach (var input in inputs)
{
    var assembly = (IAssemblySymbol)compilation.GetAssemblyOrModuleSymbol(input)!;
    var signatures = new SortedSet<string>(StringComparer.Ordinal);
    foreach (var type in PublicTypes(assembly.GlobalNamespace))
    {
        var bases = type.Interfaces.AsEnumerable();
        if (type.BaseType is { SpecialType: SpecialType.None } parent)
            bases = bases.Prepend(parent);
        if (type.EnumUnderlyingType is { } underlying)
            bases = [underlying];
        string suffix = string.Join(", ", bases.Select(b => b.ToDisplayString(format)).Order(StringComparer.Ordinal));
        string modifiers = type.IsStatic ? "static " : type.TypeKind == TypeKind.Class && type.IsSealed ? "sealed " :
            type.TypeKind == TypeKind.Class && type.IsAbstract ? "abstract " : type.IsReadOnly ? "readonly " : "";
        string kind = type.TypeKind.ToString().ToLowerInvariant();
        string declaration = $"public {modifiers}{kind} {type.ToDisplayString(format)}" + (suffix.Length == 0 ? "" : " : " + suffix);
        signatures.Add(declaration);
        foreach (var member in type.GetMembers())
        {
            if (member.DeclaredAccessibility != Accessibility.Public || member is INamedTypeSymbol ||
                member is IMethodSymbol { AssociatedSymbol: not null } || member.Name == "value__") continue;
            if (member is IMethodSymbol { MethodKind: MethodKind.Constructor, IsImplicitlyDeclared: true }) continue;
            string signature = member.ToDisplayString(format);
            if (member is IFieldSymbol { ContainingType.TypeKind: TypeKind.Enum } field)
                signature = $"{type.ToDisplayString(format)}.{field.Name} = {field.ConstantValue}";
            if (member is IPropertySymbol { SetMethod: { } setter } &&
                setter.Parameters.Last().GetAttributes().Any(attr => attr.AttributeClass?.ToString() == "System.Diagnostics.CodeAnalysis.AllowNullAttribute"))
                signature = "[AllowNull] " + signature;
            if (!signatures.Add(signature)) throw new InvalidOperationException($"Duplicate signature: {signature}");
        }
    }

    var file = $"api-baselines/{assembly.Name}.txt";
    if (args.Contains("--list"))
    {
        Directory.CreateDirectory("artifacts");
        File.WriteAllLines($"artifacts/{assembly.Name}.txt", signatures);
        continue;
    }
    var expected = File.ReadLines(file).Select(line =>
        line.StartsWith("S ") || line.StartsWith("E ") || line.StartsWith("I ")
            ? line[2..] : throw new InvalidDataException($"Missing classification in {file}: {line}")).ToArray();
    if (expected.Distinct(StringComparer.Ordinal).Count() != expected.Length)
        throw new InvalidDataException($"Duplicate signatures in {file}");
    foreach (var removed in expected.Except(signatures)) Report("-", removed);
    foreach (var added in signatures.Except(expected)) Report("+", added);
    Console.WriteLine($"{assembly.Name}: reviewed {signatures.Count} signatures");
}

static IEnumerable<INamedTypeSymbol> PublicTypes(INamespaceOrTypeSymbol scope)
{
    foreach (var member in scope.GetMembers())
    {
        if (member is INamespaceSymbol ns)
            foreach (var child in PublicTypes(ns)) yield return child;
        if (member is INamedTypeSymbol { DeclaredAccessibility: Accessibility.Public } type)
        {
            yield return type;
            foreach (var child in PublicTypes(type)) yield return child;
        }
    }
}

static void Report(string change, string signature)
{
    Console.Error.WriteLine($"{change} {signature}");
    Environment.ExitCode = 1;
}
