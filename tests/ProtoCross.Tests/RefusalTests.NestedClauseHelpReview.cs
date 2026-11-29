using ProtoCross.Diagnostics;
using Xunit;

namespace ProtoCross.Tests;

public partial class RefusalTests
{
    /// <summary>A call used as part of another expression cannot refuse from that position.</summary>
    [Fact]
    public void ACallInsideAnExpressionIsNotToldToReplaceItsRefusalInPlace()
    {
        AssertOk(Compile(Replacing("string", "return new Ticket { seats: (create(o) on_refused new Ticket {}).seats };")));
        TheOnly(
            Compile(Replacing("string", "return new Ticket { seats: (create(o) on_refused refuse \"none\").seats };")),
            DiagnosticCodes.RefusalInsideAnExpression);

        var unanswered = TheOnly(
            Compile(Replacing("string", "return new Ticket { seats: create(o).seats };")),
            DiagnosticCodes.RefusalNotAnswered);

        Assert.DoesNotContain("'on_refused refuse' and a 'string' to refuse with", unanswered.Help, StringComparison.Ordinal);
    }

    /// <summary>A call that stands on its own is offered a value to refuse with from each place it may stand.</summary>
    [Theory]
    [InlineData("create(o);\n        return new Ticket {};")]
    [InlineData("var t: Ticket = create(o);\n        return t;")]
    [InlineData("var t: Ticket = new Ticket {};\n        t = create(o);\n        return t;")]
    [InlineData("return create(o);")]
    public void ACallThatStandsOnItsOwnIsToldItMayReplaceItsRefusal(string statements)
        => Assert.Contains(
            "'on_refused refuse' and a 'string' to refuse with",
            TheOnly(Compile(Replacing("string", statements)), DiagnosticCodes.RefusalNotAnswered).Help,
            StringComparison.Ordinal);

    /// <summary>A call inside an expression is not told to pass its refusal on either, which it may not do from there.</summary>
    [Fact]
    public void ACallInsideAnExpressionIsNotToldToPassItsRefusalOn()
    {
        var unanswered = TheOnly(
            Compile(Replacing("Refusal", "return new Ticket { seats: create(o).seats };")),
            DiagnosticCodes.RefusalNotAnswered);

        Assert.Equal(
            "Write 'on_refused' and a 'acme.billing.Ticket' after the call, or 'on_refused fail' to end the program where "
            + "it refuses (spec 16.3).",
            unanswered.Help);
    }

    /// <summary>
    /// A refusal passed on from inside an expression, of a type the caller does not refuse with, is not told to
    /// refuse with a value of its own instead, which it may not do from there either.
    /// </summary>
    [Fact]
    public void ARefusalPassedOnInsideAnExpressionIsNotToldToReplaceIt()
    {
        var result = Compile(Replacing("string", "return new Ticket { seats: (create(o) on_refused refuse).seats };"));
        var unmatched = Assert.Single(result.Diagnostics, diagnostic => diagnostic.Code == DiagnosticCodes.RefusalCannotBePassedOn.Code);

        Assert.DoesNotContain("'on_refused refuse' and a", unmatched.Help, StringComparison.Ordinal);
        Assert.Contains(result.Diagnostics, diagnostic => diagnostic.Code == DiagnosticCodes.RefusalInsideAnExpression.Code);
    }
}
