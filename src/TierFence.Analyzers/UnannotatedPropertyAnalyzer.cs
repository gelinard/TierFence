using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace TierFence.Analyzers;

/// <summary>
/// TF0001: every property of a <c>[TierFenced]</c> type that JSON can write must have
/// <c>[Gate("feature")]</c> or <c>[Public]</c>. The startup check enforces the same rule; this
/// reports it while you write the code.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class UnannotatedPropertyAnalyzer : DiagnosticAnalyzer
{
    /// <summary>The diagnostic ID.</summary>
    public const string DiagnosticId = "TF0001";

    /// <summary>Diagnostic property set when the code fix can add <c>[Gate("")]</c> to the property.</summary>
    public const string CanAddGate = nameof(CanAddGate);

    private const string Title = "Property of a [TierFenced] type doesn't say who can see it";
    private const string Category = "Security";
    private const string HelpLink = "https://github.com/gelinard/TierFence/blob/main/docs/TF0001.md";

    private const string Description =
        "Every property of a [TierFenced] type that JSON can write needs [Gate(\"feature\")] or [Public], " +
        "so a new property can't reach every tier by accident. The app's startup check enforces the same rule.";

    // The messages match the startup check's, so both read the same.
    private static readonly DiagnosticDescriptor Unannotated = new(
        DiagnosticId,
        Title,
        "{0}: has neither [Gate] nor [Public]. Every property of a [TierFenced] type must say who can see it.",
        Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        Description,
        HelpLink);

    private static readonly DiagnosticDescriptor EmptyGate = new(
        DiagnosticId,
        Title,
        "{0}: [Gate] needs a feature name. Use one declared with Feature(...).",
        Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        Description,
        HelpLink);

    private static readonly ImmutableDictionary<string, string?> Fixable =
        ImmutableDictionary<string, string?>.Empty.Add(CanAddGate, null);

    private static readonly SymbolDisplayFormat TypeName = new(
        typeQualificationStyle: SymbolDisplayTypeQualificationStyle.NameAndContainingTypes,
        genericsOptions: SymbolDisplayGenericsOptions.IncludeTypeParameters);

    /// <inheritdoc/>
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(Unannotated, EmptyGate);

    /// <inheritdoc/>
    public override void Initialize(AnalysisContext context)
    {
        // Generated code can leak too.
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.Analyze | GeneratedCodeAnalysisFlags.ReportDiagnostics);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(start =>
        {
            if (KnownSymbols.Find(start.Compilation) is { } symbols)
                start.RegisterSymbolAction(c => AnalyzeType(c, symbols), SymbolKind.NamedType);
        });
    }

    private static void AnalyzeType(SymbolAnalysisContext context, KnownSymbols symbols)
    {
        var type = (INamedTypeSymbol)context.Symbol;
        if (type.TypeKind != TypeKind.Class || !symbols.IsFenced(type))
            return;

        // Like the serializer, the most derived property of a name wins. A fenced base reports its own properties.
        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (var current = type; current is not null; current = current.BaseType)
        {
            var inherited = !SymbolEqualityComparer.Default.Equals(current, type);
            if (inherited && symbols.IsFenced(current))
                break;

            foreach (var member in current.GetMembers())
            {
                if (member is IPropertySymbol { IsStatic: false, IsIndexer: false } property
                    && seen.Add(property.Name)
                    && symbols.IsWritten(property))
                {
                    Check(context, type, property, inherited, symbols);
                }
            }
        }
    }

    private static void Check(SymbolAnalysisContext context, INamedTypeSymbol type, IPropertySymbol property, bool inherited, KnownSymbols symbols)
    {
        // An inherited property is reported on the fenced type, because that is where it becomes a problem.
        var location = SourceLocation(inherited ? type : property);
        if (location is null)
            return;

        var member = $"{type.ToDisplayString(TypeName)}.{property.Name}";
        var (gate, gateOwner, isPublic) = symbols.ReadAnnotation(property);

        if (gate is null && !isPublic)
        {
            context.ReportDiagnostic(Diagnostic.Create(Unannotated, location, inherited ? null : Fixable, member));
        }
        else if (gate is not null && KnownSymbols.HasBlankFeature(gate))
        {
            var onAttribute = !inherited && SymbolEqualityComparer.Default.Equals(gateOwner, property)
                ? gate.ApplicationSyntaxReference?.GetSyntax(context.CancellationToken).GetLocation()
                : null;
            context.ReportDiagnostic(Diagnostic.Create(EmptyGate, onAttribute ?? location, member));
        }
    }

    private static Location? SourceLocation(ISymbol symbol)
    {
        foreach (var location in symbol.Locations)
        {
            if (location.IsInSource)
                return location;
        }

        return null;
    }
}
