using ProtoCross.LanguageServer.Hosting;
using ProtoCross.LanguageServer.Protocol;
using ProtoCross.LanguageServer.Protocol.Lsp;
using ProtoCross.LanguageServer.Workspace;
using Xunit;

namespace ProtoCross.Tests;

/// <summary>
/// What is published when a document is compiled with its project (#106, spec 26.1): each open
/// document gets its own share of the one compilation, a closed one gets nothing, and an edit to one
/// document moves what the others show.
/// </summary>
public class ProjectDiagnosticsTests
{
    private const string Pricing =
        """
        import proto "fixtures.proto";

        extend Outer {
            fn doubled() -> int64 {
                return count * 2;
            }
        }
        """;

    private const string Totals =
        """
        import proto "fixtures.proto";

        extend Outer {
            fn total() -> int64 {
                return doubled() + 1;
            }
        }
        """;

    private const string EveryFile = "<ProtoCrossProject><Sources Include=\"*.pcross\" /></ProtoCrossProject>";

    /// <summary>
    /// An editor's scheduler over a directory beside the fixture schemas holding <paramref name="files"/>,
    /// every one of them written long enough ago that a stamp of it is trusted.
    /// </summary>
    private static Editor Workspace(params (string Name, string Text)[] files)
    {
        var directory = EditorFixture.DirectoryWithSchemas();
        foreach (var path in TestPaths.WriteSources(directory, files))
        {
            File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddHours(-1));
        }

        return new Editor(directory);
    }

    private sealed class Editor
    {
        private readonly Dictionary<string, Diagnostic[]> _latest = new(StringComparer.Ordinal);

        public Editor(string directory)
        {
            Directory = directory;
            Semantics = new DocumentSemantics(EditorFixture.Loaders(), Documents);

            var router = new DiagnosticRouter(
                message =>
                {
                    lock (_latest)
                    {
                        _latest[message.Uri] = [.. message.Diagnostics];
                    }

                    return Task.CompletedTask;
                },
                uri => Documents.Find(uri)?.Version);

            Scheduler = new CompileScheduler(
                Documents,
                EditorFixture.Configuration(),
                EditorFixture.Loaders(),
                router,
                () => new DiagnosticMapper(relatedInformationSupported: true),
                new ServerLog { Mirror = TextWriter.Null },
                debounce: TimeSpan.Zero,
                semantics: Semantics);
        }

        public string Directory { get; }

        public DocumentStore Documents { get; } = new();

        public DocumentSemantics Semantics { get; }

        public CompileScheduler Scheduler { get; }

        public DocumentUri UriOf(string name) => DocumentUri.FromPath(Path.Combine(Directory, name));

        /// <summary>Opens a file with what is on disk, or with <paramref name="text"/>, and schedules it as a host would.</summary>
        public DocumentUri Open(string name, string? text = null)
        {
            var uri = UriOf(name);
            Documents.Open(uri, "protocross", 1, text ?? File.ReadAllText(uri.Path!));
            Scheduler.Schedule(uri);
            return uri;
        }

        public void Edit(string name, string text)
        {
            var uri = UriOf(name);
            Documents.Apply(uri, Documents.Find(uri)!.Version + 1, [new TextDocumentContentChangeEvent { Text = text }]);
            Scheduler.Schedule(uri);
        }

        public Task CloseAsync(string name)
        {
            var uri = UriOf(name);
            Documents.Close(uri);
            return Scheduler.ForgetAsync(uri);
        }

        /// <summary>How long a wait goes on while the scheduler still has work, before it fails all the same.</summary>
        /// <remarks>
        /// <para>
        /// A backstop for a scheduler that never finishes, not the bound a wait is judged by. A wait for what a
        /// document shows fails as soon as the scheduler has nothing left to compile and the document still does
        /// not show it, since nothing would change what it shows after that (<see cref="ShownAsync"/>).
        /// </para>
        /// <para>
        /// Ten seconds of wall clock was the bound, and it failed a full run in which the whole test process
        /// stalled. The four tests running beside this one, each a fraction of a second on its own, all took 11.9 s
        /// over the same twelve seconds, and the compile a close had scheduled had not run when the ten were up.
        /// The same test had taken 5.2 s in the full run before. A clock measures the machine's load as much as
        /// the scheduler; whether the scheduler is done measures only the scheduler.
        /// </para>
        /// </remarks>
        private static readonly TimeSpan Patience = TimeSpan.FromSeconds(60);

        /// <summary>Whether nothing is scheduled or compiling.</summary>
        /// <remarks>
        /// A compile publishes before it stops being pending, so once this is true everything scheduled so far has
        /// published what it is going to.
        /// </remarks>
        private bool IsIdle => Scheduler.Pending == 0 && Scheduler.InFlight == 0;

        /// <summary>Waits until nothing is scheduled or compiling, failing when that never happens.</summary>
        /// <remarks>
        /// Asked before a test disturbs anything, so that what it sees afterwards was compiled because of
        /// the disturbance: a compile left over from opening the documents would otherwise run after it,
        /// read what it changed, and publish what the test is waiting for with nothing having scheduled it.
        /// </remarks>
        public async Task IdleAsync()
        {
            var deadline = DateTime.UtcNow + Patience;
            while (!IsIdle)
            {
                Assert.True(
                    DateTime.UtcNow < deadline,
                    $"what was scheduled must finish before the test goes on, and {Busy()} after {Patience.TotalSeconds} s");
                await Task.Delay(10, TestContext.Current.CancellationToken);
            }
        }

        /// <summary>Whether anything at all has been published for <paramref name="uri"/>.</summary>
        public bool HasPublished(DocumentUri uri)
        {
            lock (_latest)
            {
                return _latest.ContainsKey(uri.Text);
            }
        }

        /// <summary>
        /// What <paramref name="uri"/> shows once it shows something <paramref name="until"/> accepts,
        /// failing when nothing it is sent does.
        /// </summary>
        /// <remarks>
        /// It fails once the scheduler is idle and the document does not show it, rather than when a clock runs
        /// out, for the reason <see cref="Patience"/> gives. Idleness is asked before what is shown is read: a
        /// scheduler idle then has published everything it will, so what is read after it is final.
        /// </remarks>
        public async Task<Diagnostic[]> ShownAsync(DocumentUri uri, Func<Diagnostic[], bool> until)
        {
            var deadline = DateTime.UtcNow + Patience;
            while (true)
            {
                var idle = IsIdle;
                Diagnostic[]? shown;
                lock (_latest)
                {
                    if (_latest.TryGetValue(uri.Text, out shown) && until(shown))
                    {
                        return shown;
                    }
                }

                Assert.False(idle, $"'{uri}' never showed what was waited for, and nothing left to compile would show it. {Described(shown)}");
                Assert.True(
                    DateTime.UtcNow < deadline,
                    $"'{uri}' never showed what was waited for, and {Busy()} after {Patience.TotalSeconds} s. {Described(shown)}");
                await Task.Delay(10, TestContext.Current.CancellationToken);
            }
        }

        /// <summary>What the scheduler still has, for a failure to say.</summary>
        private string Busy() => $"{Scheduler.Pending} compilation(s) were pending and {Scheduler.InFlight} in flight";

        /// <summary>What a document last showed, for a failure to say.</summary>
        private static string Described(Diagnostic[]? shown) => shown switch
        {
            null => "Nothing was published for it.",
            [] => "It last showed no diagnostics.",
            _ => "It last showed: " + string.Join("; ", shown.Select(diagnostic => $"{diagnostic.Code} {diagnostic.Message}")),
        };
    }

    private static bool Mentions(Diagnostic[] shown, string word)
        => shown.Any(diagnostic => diagnostic.Message.Contains(word, StringComparison.Ordinal));

    private static bool IsClean(Diagnostic[] shown) => shown.All(diagnostic => diagnostic.Severity != DiagnosticSeverity.Error);

    // ------- each document's share

    /// <summary>
    /// One compile publishes every open member, and each is shown what is wrong in it and nothing that is
    /// wrong in another.
    /// </summary>
    [Fact]
    public async Task EachOpenMemberIsShownOnlyWhatIsWrongInIt()
    {
        var editor = Workspace(
            ("billing.pcproj", EveryFile),
            ("pricing.pcross", Pricing.Replace("count * 2", "count * wrong_in_pricing", StringComparison.Ordinal)),
            ("totals.pcross", Totals.Replace("+ 1", "+ wrong_in_totals", StringComparison.Ordinal)));

        var pricing = editor.Open("pricing.pcross");
        var totals = editor.Open("totals.pcross");

        var inPricing = await editor.ShownAsync(pricing, shown => Mentions(shown, "wrong_in_pricing"));
        var inTotals = await editor.ShownAsync(totals, shown => Mentions(shown, "wrong_in_totals"));

        Assert.False(Mentions(inPricing, "wrong_in_totals"), "pricing.pcross must not be shown what is wrong in totals.pcross");
        Assert.False(Mentions(inTotals, "wrong_in_pricing"), "totals.pcross must not be shown what is wrong in pricing.pcross");
    }

    /// <summary>A closed member's problems are not published: nothing would ever clear them.</summary>
    [Fact]
    public async Task AClosedMemberIsNotPublished()
    {
        var editor = Workspace(
            ("billing.pcproj", EveryFile),
            ("pricing.pcross", Pricing.Replace("count * 2", "count * wrong_in_pricing", StringComparison.Ordinal)),
            ("totals.pcross", Totals));

        var totals = editor.Open("totals.pcross");
        await editor.ShownAsync(totals, _ => true);

        Assert.False(editor.HasPublished(editor.UriOf("pricing.pcross")), "a closed member must not be published");
    }

    // ------- one document's edit, another's squiggles

    /// <summary>
    /// An edit to one member moves what another shows: a method renamed in one file is an unresolved
    /// name in the file that calls it, and naming it back clears that.
    /// </summary>
    [Fact]
    public async Task AnEditToOneMemberMovesWhatAnotherShows()
    {
        var editor = Workspace(("billing.pcproj", EveryFile), ("pricing.pcross", Pricing), ("totals.pcross", Totals));
        editor.Open("pricing.pcross");
        var totals = editor.Open("totals.pcross");
        await editor.ShownAsync(totals, IsClean);

        editor.Edit("pricing.pcross", Pricing.Replace("doubled", "tripled", StringComparison.Ordinal));
        await editor.ShownAsync(totals, shown => Mentions(shown, "doubled"));

        editor.Edit("pricing.pcross", Pricing);
        await editor.ShownAsync(totals, IsClean);
    }

    /// <summary>
    /// Closing a member compiles the others again with its file, since its unsaved edits went with the
    /// buffer.
    /// </summary>
    [Fact]
    public async Task ClosingAMemberCompilesTheOthersWithItsFile()
    {
        var editor = Workspace(("billing.pcproj", EveryFile), ("pricing.pcross", Pricing), ("totals.pcross", Totals));
        editor.Open("pricing.pcross", Pricing.Replace("doubled", "tripled", StringComparison.Ordinal));
        var totals = editor.Open("totals.pcross");
        await editor.ShownAsync(totals, shown => Mentions(shown, "doubled"));
        await editor.IdleAsync();

        await editor.CloseAsync("pricing.pcross");

        await editor.ShownAsync(totals, IsClean);
    }

    /// <summary>
    /// A document a nearer project owns is compiled by a project over the whole tree as well, and an
    /// edit to it moves what that project's own open documents show.
    /// </summary>
    [Fact]
    public async Task AnEditToADocumentAnotherProjectAlsoCompilesMovesThatProjectsDocuments()
    {
        var editor = Workspace(
            ("root.pcproj", "<ProtoCrossProject><Sources Include=\"**/*.pcross\" /></ProtoCrossProject>"),
            ("sub/sub.pcproj", "<ProtoCrossProject><Sources Include=\"*.pcross\" /><ProtoPath>..</ProtoPath></ProtoCrossProject>"),
            ("sub/pricing.pcross", Pricing),
            ("totals.pcross", Totals));

        editor.Open("sub/pricing.pcross");
        var totals = editor.Open("totals.pcross");
        await editor.ShownAsync(totals, IsClean);
        await editor.IdleAsync();

        editor.Edit("sub/pricing.pcross", Pricing.Replace("doubled", "tripled", StringComparison.Ordinal));

        await editor.ShownAsync(totals, shown => Mentions(shown, "doubled"));
    }

    /// <summary>
    /// A schema that fails to load is summarized on each open document's own import line: the import
    /// that reached it in the document that wrote one, and the document's first import in another,
    /// never a line measured in some other file's text.
    /// </summary>
    [Fact]
    public async Task ASchemaFailureIsShownOnEachDocumentsOwnImport()
    {
        var editor = Workspace(
            ("billing.pcproj", EveryFile),
            ("broken.proto", "syntax = \"proto3\";\nmessage Broken { int64 amount = ; }\n"),
            ("pricing.pcross", "import proto \"broken.proto\";\n"),
            ("totals.pcross", "// Totals, which reach the broken schema only through pricing.pcross.\n" + Totals));

        editor.Open("pricing.pcross");
        var totals = editor.Open("totals.pcross");

        var shown = await editor.ShownAsync(
            totals, published => published.Any(diagnostic => diagnostic.Source == CompilationDiagnostics.ProtocSource));

        var summary = shown.First(diagnostic => diagnostic.Source == CompilationDiagnostics.ProtocSource);
        Assert.Equal(1, summary.Range.Start.Line);
    }

    /// <summary>
    /// A document whose answer was made stale by another document's edit is compiled again and
    /// published, although that edit was made while the project's first compile was still running and
    /// so scheduled nothing that would publish for it.
    /// </summary>
    [Fact]
    public async Task ADocumentAnotherBuffersEditOutdatedIsStillPublished()
    {
        var editor = Workspace(("billing.pcproj", EveryFile), ("pricing.pcross", Pricing), ("totals.pcross", Totals));
        var pricing = editor.UriOf("pricing.pcross");
        var totals = editor.UriOf("totals.pcross");
        editor.Documents.Open(pricing, "protocross", 1, Pricing);
        editor.Documents.Open(totals, "protocross", 1, Totals);

        var compiling = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var compiles = 0;
        editor.Semantics.Compile = (compilation, token) =>
        {
            if (Interlocked.Increment(ref compiles) == 1)
            {
                compiling.TrySetResult();
                release.Task.Wait(TimeSpan.FromSeconds(10), token);
            }

            return compilation.Compile(token);
        };

        editor.Scheduler.Schedule(pricing);
        await compiling.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        editor.Edit("totals.pcross", Totals + "\n");
        await editor.ShownAsync(totals, _ => true);
        release.TrySetResult();

        await editor.ShownAsync(pricing, _ => true);
    }

    /// <summary>
    /// A source of the project that cannot be read is said to be missing, on each open document, rather
    /// than showing only as the unresolved names it leaves behind.
    /// </summary>
    [Fact]
    public async Task ASourceThatCannotBeReadIsReportedOnTheDocumentsCompiledWithoutIt()
    {
        var editor = Workspace(("billing.pcproj", EveryFile), ("pricing.pcross", Pricing), ("totals.pcross", Totals));

        using (new FileStream(Path.Combine(editor.Directory, "pricing.pcross"), FileMode.Open, FileAccess.Read, FileShare.None))
        {
            var totals = editor.Open("totals.pcross", Totals);

            var shown = await editor.ShownAsync(
                totals, published => published.Any(diagnostic => diagnostic.Code == HostDiagnosticCodes.ProjectSourceUnreadable.Code));

            Assert.Contains(
                shown,
                diagnostic => diagnostic.Code == HostDiagnosticCodes.ProjectSourceUnreadable.Code
                    && diagnostic.Message.Contains("pricing.pcross", StringComparison.Ordinal));
        }
    }

    // ------- a project the build refuses

    /// <summary>
    /// A project whose <c>&lt;Sources&gt;</c> match nothing is refused in the editor as the build refuses
    /// it: why is shown in the project file, and that the document is not compiled on the document.
    /// </summary>
    [Fact]
    public async Task AProjectThatCompilesNothingIsRefusedWhereTheBuildRefusesIt()
    {
        var editor = Workspace(
            ("billing.pcproj", "<ProtoCrossProject><Sources Include=\"src/*.pcross\" /><Tests Include=\"*.pcross\" /></ProtoCrossProject>"),
            ("totals.pcross", Totals));

        var totals = editor.Open("totals.pcross");

        await editor.ShownAsync(totals, shown => shown.Any(diagnostic => diagnostic.Code == HostDiagnosticCodes.ProjectRefused.Code));
        await editor.ShownAsync(
            editor.UriOf("billing.pcproj"),
            shown => shown.Any(diagnostic => diagnostic.Code == ProtoCross.Diagnostics.DiagnosticCodes.ProjectCompilesNothing.Code));
    }
}
