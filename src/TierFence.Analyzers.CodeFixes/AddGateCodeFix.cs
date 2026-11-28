using System.Collections.Immutable;
using System.Composition;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Editing;

namespace TierFence.Analyzers;

/// <summary>
/// Fixes TF0001 by adding <c>[Gate("")]</c>. The feature name is left empty on purpose: TF0001
/// stays until you name the feature that unlocks the property. There is deliberately no fix that
/// adds <c>[Public]</c>, because one click would show the property to every tier.
/// </summary>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(AddGateCodeFix))]
[Shared]
public sealed class AddGateCodeFix : CodeFixProvider
{
    private const string Title = "Add [Gate(\"\")]";

    /// <inheritdoc/>
    public override ImmutableArray<string> FixableDiagnosticIds { get; } = ImmutableArray.Create(UnannotatedPropertyAnalyzer.DiagnosticId);

    /// <inheritdoc/>
    public override FixAllProvider GetFixAllProvider() => WellKnownFixAllProviders.BatchFixer;

    /// <inheritdoc/>
    public override async Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        var root = await context.Document.GetSyntaxRootAsync(context.CancellationToken).ConfigureAwait(false);
        if (root is null)
            return;

        foreach (var diagnostic in context.Diagnostics)
        {
            if (!diagnostic.Properties.ContainsKey(UnannotatedPropertyAnalyzer.CanAddGate))
                continue;

            var declaration = root.FindNode(diagnostic.Location.SourceSpan, getInnermostNodeForTie: true)
                .FirstAncestorOrSelf<SyntaxNode>(node => node is PropertyDeclarationSyntax or ParameterSyntax);
            if (declaration is null)
                continue;

            context.RegisterCodeFix(
                CodeAction.Create(Title, ct => AddGateAsync(context.Document, declaration, ct), equivalenceKey: Title),
                diagnostic);
        }
    }

    private static async Task<Document> AddGateAsync(Document document, SyntaxNode declaration, CancellationToken cancellationToken)
    {
        var editor = await DocumentEditor.CreateAsync(document, cancellationToken).ConfigureAwait(false);
        var gateType = editor.SemanticModel.Compilation.GetTypeByMetadataName("TierFence.GateAttribute");
        if (gateType is null)
            return document;

        // Written fully qualified; the cleanup that runs after a code fix shortens it as far as the file's usings allow.
        var name = (NameSyntax)editor.Generator.TypeExpression(gateType, addImport: true);
        var gate = SyntaxFactory.Attribute(
            name,
            SyntaxFactory.AttributeArgumentList(SyntaxFactory.SingletonSeparatedList(
                SyntaxFactory.AttributeArgument(SyntaxFactory.LiteralExpression(SyntaxKind.StringLiteralExpression, SyntaxFactory.Literal(""))))));

        var list = SyntaxFactory.AttributeList(SyntaxFactory.SingletonSeparatedList(gate));

        // A positional record parameter declares a property; the attribute must target it.
        if (declaration is ParameterSyntax)
            list = list.WithTarget(SyntaxFactory.AttributeTargetSpecifier(SyntaxFactory.Token(SyntaxKind.PropertyKeyword)));

        editor.ReplaceNode(declaration, (current, generator) => generator.AddAttributes(current, list));
        return editor.GetChangedDocument();
    }
}
