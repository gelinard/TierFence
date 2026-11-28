using System.Collections.Immutable;
using System.Globalization;
using System.Runtime.Loader;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;

namespace TierFence.Analyzers.Tests.Support;

/// <summary>A TF0001 diagnostic: the code it points at and its message.</summary>
internal sealed record Flag(string At, string Message);

/// <summary>Compiles test code against .NET and TierFence, and runs TF0001 and its code fix on it.</summary>
internal static class Compiler
{
    // Test code gets these like a project with implicit usings; TierFence's namespace it imports itself.
    private const string GlobalUsings = "global using System; global using System.Collections.Generic;";

    private static readonly CSharpParseOptions ParseOptions = new(LanguageVersion.Latest);

    private static readonly CSharpCompilationOptions CompilationOptions = new(
        OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable);

    private static readonly ImmutableArray<MetadataReference> References = LoadReferences();

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    /// <summary>TF0001 diagnostics in source order.</summary>
    public static async Task<IReadOnlyList<Flag>> AnalyzeAsync(string source) =>
        Describe(await DiagnosticsAsync(Compile(source)));

    /// <summary>Titles of the code fixes offered for every TF0001 in <paramref name="source"/>.</summary>
    public static async Task<IReadOnlyList<string>> FixTitlesAsync(string source)
    {
        using var workspace = new AdhocWorkspace();
        var document = AddDocument(workspace, source);

        var titles = new List<string>();
        foreach (var diagnostic in await DiagnosticsAsync(document))
            titles.AddRange((await ActionsAsync(document, diagnostic)).Select(a => a.Title));
        return titles;
    }

    /// <summary>Applies the code fix to the first fixable TF0001 until none is left, and returns the code.</summary>
    public static async Task<string> FixAsync(string source)
    {
        using var workspace = new AdhocWorkspace();
        var document = AddDocument(workspace, source);

        for (var round = 0; round < 20; round++)
        {
            CodeAction? action = null;
            foreach (var diagnostic in await DiagnosticsAsync(document))
            {
                action = (await ActionsAsync(document, diagnostic)).FirstOrDefault();
                if (action is not null)
                    break;
            }

            if (action is null)
                break;

            document = await ApplyAsync(document, action);
        }

        return await TextAsync(document);
    }

    /// <summary>Runs "Fix all in document" for TF0001 and returns the code.</summary>
    public static async Task<string> FixAllAsync(string source)
    {
        using var workspace = new AdhocWorkspace();
        var document = AddDocument(workspace, source);
        var diagnostics = await DiagnosticsAsync(document);
        var fix = new AddGateCodeFix();
        var first = (await ActionsAsync(document, diagnostics.First())).Single();

        var context = new FixAllContext(
            document,
            fix,
            FixAllScope.Document,
            first.EquivalenceKey,
            [UnannotatedPropertyAnalyzer.DiagnosticId],
            new FixedDiagnostics(diagnostics),
            Cancellation);
        var action = await fix.GetFixAllProvider().GetFixAsync(context);

        document = await ApplyAsync(document, action.ShouldNotBeNull());
        return await TextAsync(document);
    }

    // The formatter writes the platform's line endings for the lines it adds; tests compare with \n.
    private static async Task<string> TextAsync(Document document) =>
        (await document.GetTextAsync(Cancellation)).ToString().ReplaceLineEndings("\n");

    /// <summary>
    /// Compiles and loads <paramref name="source"/>, builds a policy over every type in it, and returns
    /// the startup check's errors (none when the policy builds).
    /// </summary>
    public static IReadOnlyList<string> StartupErrors(string source, Action<TierFenceBuilder> tiers)
    {
        using var stream = new MemoryStream();
        var emit = Compile(source).Emit(stream, cancellationToken: Cancellation);
        emit.Success.ShouldBeTrue();
        stream.Position = 0;

        // TierFence itself comes from the test's own load context, so the attribute types match.
        var context = new AssemblyLoadContext("tested", isCollectible: true);
        try
        {
            var assembly = context.LoadFromStream(stream);
            TierPolicy.Create(f => tiers(f.AddTypesFrom(assembly)));
            return [];
        }
        catch (TierFenceConfigurationException ex)
        {
            return ex.Errors;
        }
        finally
        {
            context.Unload();
        }
    }

    private static CSharpCompilation Compile(string source)
    {
        var compilation = CSharpCompilation.Create(
            "Tested",
            [Parse(GlobalUsings), Parse(source)],
            References,
            CompilationOptions);

        // Test code must compile, or a typo could make a test pass for the wrong reason.
        compilation.GetDiagnostics(Cancellation).Where(d => d.Severity == DiagnosticSeverity.Error).ShouldBeEmpty();
        return compilation;
    }

    private static SyntaxTree Parse(string source) => CSharpSyntaxTree.ParseText(source, ParseOptions, cancellationToken: Cancellation);

    private static Document AddDocument(AdhocWorkspace workspace, string source)
    {
        var project = workspace.AddProject(ProjectInfo.Create(
            ProjectId.CreateNewId(),
            VersionStamp.Default,
            "Tested",
            "Tested",
            LanguageNames.CSharp,
            compilationOptions: CompilationOptions,
            parseOptions: ParseOptions,
            metadataReferences: References));

        workspace.AddDocument(project.Id, "GlobalUsings.cs", Microsoft.CodeAnalysis.Text.SourceText.From(GlobalUsings));
        return workspace.AddDocument(project.Id, "Tested.cs", Microsoft.CodeAnalysis.Text.SourceText.From(source));
    }

    private static async Task<ImmutableArray<Diagnostic>> DiagnosticsAsync(Compilation compilation) =>
        await compilation
            .WithAnalyzers([new UnannotatedPropertyAnalyzer()])
            .GetAnalyzerDiagnosticsAsync(Cancellation);

    private static async Task<ImmutableArray<Diagnostic>> DiagnosticsAsync(Document document)
    {
        var compilation = (await document.Project.GetCompilationAsync(Cancellation)).ShouldNotBeNull();
        var tree = await document.GetSyntaxTreeAsync(Cancellation);
        var diagnostics = await DiagnosticsAsync(compilation);
        return [.. diagnostics.Where(d => d.Location.SourceTree == tree).OrderBy(d => d.Location.SourceSpan.Start)];
    }

    private static async Task<IReadOnlyList<CodeAction>> ActionsAsync(Document document, Diagnostic diagnostic)
    {
        var actions = new List<CodeAction>();
        var context = new CodeFixContext(document, diagnostic, (action, _) => actions.Add(action), Cancellation);
        await new AddGateCodeFix().RegisterCodeFixesAsync(context);
        return actions;
    }

    private static async Task<Document> ApplyAsync(Document document, CodeAction action)
    {
        var operations = await action.GetOperationsAsync(Cancellation);
        var solution = operations.OfType<ApplyChangesOperation>().Single().ChangedSolution;
        return solution.GetDocument(document.Id).ShouldNotBeNull();
    }

    private static List<Flag> Describe(IEnumerable<Diagnostic> diagnostics) =>
    [
        .. diagnostics
            .OrderBy(d => d.Location.SourceSpan.Start)
            .Select(d => new Flag(
                d.Location.SourceTree!.GetText(Cancellation).ToString(d.Location.SourceSpan),
                d.GetMessage(CultureInfo.InvariantCulture))),
    ];

    // The .NET reference set the tests run on, and TierFence.
    private static ImmutableArray<MetadataReference> LoadReferences()
    {
        var framework = Path.GetDirectoryName(typeof(object).Assembly.Location)!;
        return
        [
            .. Directory.GetFiles(framework, "*.dll")
                .Where(IsManagedAssembly)
                .Select(path => MetadataReference.CreateFromFile(path)),
            MetadataReference.CreateFromFile(typeof(TierFencedAttribute).Assembly.Location),
        ];
    }

    private static bool IsManagedAssembly(string path)
    {
        try
        {
            _ = System.Reflection.AssemblyName.GetAssemblyName(path);
            return true;
        }
        catch (BadImageFormatException)
        {
            return false;
        }
    }

    private sealed class FixedDiagnostics(ImmutableArray<Diagnostic> diagnostics) : FixAllContext.DiagnosticProvider
    {
        public override async Task<IEnumerable<Diagnostic>> GetDocumentDiagnosticsAsync(Document document, CancellationToken cancellationToken)
        {
            var tree = await document.GetSyntaxTreeAsync(cancellationToken);
            return diagnostics.Where(d => d.Location.SourceTree == tree);
        }

        public override Task<IEnumerable<Diagnostic>> GetProjectDiagnosticsAsync(Project project, CancellationToken cancellationToken) =>
            Task.FromResult(Enumerable.Empty<Diagnostic>());

        public override Task<IEnumerable<Diagnostic>> GetAllDiagnosticsAsync(Project project, CancellationToken cancellationToken) =>
            Task.FromResult<IEnumerable<Diagnostic>>(diagnostics);
    }
}
