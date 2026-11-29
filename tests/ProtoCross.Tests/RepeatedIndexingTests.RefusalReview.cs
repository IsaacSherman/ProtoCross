using ProtoCross.Diagnostics;
using ProtoCross.Ir;
using ProtoCross.Semantics;
using Xunit;

namespace ProtoCross.Tests;

public partial class RepeatedIndexingTests
{
    /// <summary>
    /// A value that takes the place of a method's refusal is bound as the refusal, so an editor's request inside it,
    /// a hover on a count or a completion after a dot, finds what it asks about.
    /// </summary>
    [Fact]
    public void ARefusalReplacementKeepsTheListQueryForEditorRequests()
    {
        var result = Compile("""
                fn replaced() -> int32 refuses int32 { refuse 0; }
                fn f(given: repeated int32) -> int32 refuses int32 {
                    return replaced() on_refused refuse given.count();
                }
            """);

        Assert.True(result.Success, string.Join("\n", result.Diagnostics));
        var refusable = Assert.Single(IrWalk.DescendantsAndSelf(result.Module!).OfType<IrRefusableCall>());
        Assert.True(
            refusable.Fallback is IrListQuery { Method: RepeatedMethod.Count },
            "the count the caller refuses with must be the value the call holds in place of its refusal");
    }

    /// <summary>
    /// A try method inside an expression is offered no refusal, which it may not write from there, and one that stands
    /// on its own still is.
    /// </summary>
    [Fact]
    public void ATryMethodInsideAnExpressionIsNotToldToRefuse()
    {
        const string Offered = "'on_refused refuse' and a";
        var nested = TheOnly(
            Compile("    fn f() -> int32 refuses BoundsRefusal { return counts.try_get_index(0) + 1; }"),
            DiagnosticCodes.RefusalNotAnswered.Code);
        var standing = TheOnly(
            Compile("    fn f() -> int32 refuses BoundsRefusal { return counts.try_get_index(0); }"),
            DiagnosticCodes.RefusalNotAnswered.Code);

        Assert.DoesNotContain(Offered, nested.Help, StringComparison.Ordinal);
        Assert.Contains(Offered, standing.Help, StringComparison.Ordinal);
    }
}
