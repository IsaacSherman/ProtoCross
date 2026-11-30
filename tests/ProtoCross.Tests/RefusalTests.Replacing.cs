using ProtoCross.Backend.Cpp;
using ProtoCross.Backend.CSharp;
using ProtoCross.Diagnostics;
using ProtoCross.Ir;
using ProtoCross.Semantics;
using ProtoCross.Types;
using Xunit;

namespace ProtoCross.Tests;

public partial class RefusalTests
{
    // ------- refusing with a value in place of a call's refusal
    //
    // 'on_refused refuse value' after a call to a method that may refuse ends the caller with the value instead of
    // the call's refusal (spec 16.3.1). The value has the caller's own refusal type, which need not be the call's,
    // and is bound as 'refuse value' is. What it does at run time is pinned in refusal_replacement.pcross.

    /// <summary><see cref="Refusing"/>'s factory with <c>f</c> in it, refusing with <paramref name="refusal"/> and doing <paramref name="statements"/>.</summary>
    private static string Replacing(string refusal, string statements)
        => WithCreate($"    fn f(o: TicketOptions) -> Ticket refuses {refusal} {{\n        {statements}\n    }}\n");

    /// <summary>The one call in <paramref name="result"/> whose clause refuses with a value of its own.</summary>
    private static IrRefusableCall TheReplacement(CompilationResult result)
        => Assert.Single(IrWalk.DescendantsAndSelf(result.Module!).OfType<IrRefusableCall>(), call => call.Fallback is not null);

    /// <summary>The shape of the example the user's article gives: a string refusal answered with a double.</summary>
    [Fact]
    public void ACallsRefusalIsReplacedByAValueOfTheCallersOwnType()
    {
        var result = Compile(Replacing("double", "return create(o) on_refused refuse 12.4;"));

        AssertOk(result);
        var replaced = TheReplacement(result);
        Assert.Equal(RefusalBehavior.Refuse, replaced.OnRefused);
        Assert.Equal(ScalarType.DoubleType, replaced.Fallback!.Type);
    }

    /// <summary>A value of the call's own refusal type replaces it too, rather than being passed on as the call gave it.</summary>
    [Fact]
    public void ARefusalOfTheCallsOwnTypeMayBeReplaced()
        => AssertOk(Compile(Replacing("Refusal", "return create(o) on_refused refuse new Refusal { why: \"again\" };")));

    [Theory]
    [InlineData("require_seats(o) on_refused refuse \"no seats\";\n        return new Ticket {};")]
    [InlineData("create(o) on_refused refuse \"none\";\n        return new Ticket {};")]
    [InlineData("var t: Ticket = create(o) on_refused refuse \"none\";\n        return t;")]
    [InlineData("var t: Ticket = new Ticket {};\n        t = create(o) on_refused refuse \"none\";\n        return t;")]
    [InlineData("return create(o) on_refused refuse \"none\";")]
    public void ARefusalIsReplacedFromWhereverACallStandsOnItsOwn(string statements)
        => AssertOk(Compile(Replacing("string", statements)));

    [Fact]
    public void AReplacementHasTheCallersRefusalType()
        => Assert.Equal(
            "Cannot refuse with a value of type 'string' from a method that refuses with 'double'.",
            TheOnly(Compile(Replacing("double", "return create(o) on_refused refuse \"none\";")), DiagnosticCodes.RefusalTypeMismatch).Message);

    [Fact]
    public void AReplacementIsOnlyInAMethodThatDeclaresARefusal()
        => Assert.Equal(
            "'f' declares no refusal, so it cannot refuse.",
            TheOnly(
                Compile(WithCreate("    fn f(o: TicketOptions) -> Ticket {\n        return create(o) on_refused refuse 1;\n    }\n")),
                DiagnosticCodes.RefuseInAMethodThatCannotRefuse).Message);

    [Fact]
    public void ATestCannotReplaceARefusal()
        => Assert.Equal(
            "A test cannot refuse.",
            TheOnly(
                Compile(Refusing + "\nextend Holder {\n    fn g(t: Ticket) -> int64 {\n        return 1;\n    }\n}\n\n"
                    + "test Holder.g \"replaces\" {\n    receiver { }\n"
                    + "    arg t = Ticket.factory.create(new TicketOptions {}) on_refused refuse \"none\";\n    expect return 1;\n}\n"),
                DiagnosticCodes.RefuseInAMethodThatCannotRefuse).Message);

    [Fact]
    public void ARefusalIsNotReplacedFromInsideAnExpression()
        => Assert.Equal(
            "'on_refused refuse' refuses only from a call that stands on its own.",
            TheOnly(
                Compile(Replacing("string", "return new Ticket { seats: (create(o) on_refused refuse \"none\").seats };")),
                DiagnosticCodes.RefusalInsideAnExpression).Message);

    /// <summary>The value is evaluated as the method ends, so it may not itself refuse, as a <c>refuse</c> value may not.</summary>
    [Fact]
    public void AReplacementCannotItselfRefuse()
        => Assert.Equal(
            "A refusal from 'code_or_none' is passed on only from a call that stands on its own.",
            TheOnly(
                Compile(WithCreate(
                    "    fn f(o: TicketOptions) -> Ticket refuses string {\n"
                    + "        return create(o) on_refused refuse (code_or_none(o) on_refused refuse);\n    }\n\n"
                    + "    helper fn code_or_none(o: TicketOptions) -> string refuses string {\n        refuse \"none\";\n    }\n")),
                DiagnosticCodes.RefusalInsideAnExpression).Message);

    /// <summary>Where the caller refuses with another type than the call, the help offers a value of the caller's own.</summary>
    [Fact]
    public void TheHelpOffersAValueToRefuseWithWhereTheCallerRefusesWithAnotherType()
        => Assert.Equal(
            "Write 'on_refused' and a 'acme.billing.Ticket' after the call, 'on_refused fail' to end the program where it refuses, "
            + "or 'on_refused refuse' and a 'string' to refuse with (spec 16.3).",
            TheOnly(Compile(Replacing("string", "return create(o);")), DiagnosticCodes.RefusalNotAnswered).Help);

    /// <summary>A refusal that cannot be passed on as it is can still be answered with a value of the caller's type.</summary>
    [Fact]
    public void ARefusalThatCannotBePassedOnIsOfferedAValueToRefuseWith()
        => Assert.Equal(
            "A refusal is passed on as it is, so the two have to refuse with one type. Otherwise write 'on_refused refuse' "
            + "and a 'string' to refuse with, or 'on_refused' and a fallback, or 'on_refused fail', instead (spec 16.3).",
            TheOnly(Compile(Replacing("string", "return create(o) on_refused refuse;")), DiagnosticCodes.RefusalCannotBePassedOn).Help);

    // ------- what a replacement generates

    /// <summary>
    /// C# discards the call's refusal, and refuses with the value where the call refused; a call returned builds
    /// into the method's result, which it says it built only after the test.
    /// </summary>
    [Fact]
    public void CSharpDiscardsTheCallsRefusalAndRefusesWithTheValue()
    {
        var generated = Generated(
            Compile(Replacing("double", "require_seats(o) on_refused refuse 12.4;\n        return create(o) on_refused refuse 0.5;")),
            new CSharpBackend());

        Assert.Matches(
            @"if \(!global::Acme\.Billing\.TicketFactory\.RequireSeats\(o, out _\)\)\s+\{\s+result = default;\s+refusal = 12\.4d;\s+return false;\s+\}",
            generated);
        Assert.Matches(
            @"if \(!global::Acme\.Billing\.TicketFactory\.Create\(o, out result, out _\)\)\s+\{\s+result = default;\s+refusal = 0\.5d;\s+"
            + @"return false;\s+\}\s+refusal = default;\s+return true;",
            generated);
    }

    /// <summary>
    /// C++ hands the call a refusal of the call's own type, set aside in a block of its own, and refuses with the
    /// value where the call refused.
    /// </summary>
    [Fact]
    public void CppSetsTheCallsRefusalAsideAndRefusesWithTheValue()
    {
        var generated = Generated(
            Compile(Replacing("double", "require_seats(o) on_refused refuse 12.4;\n        return create(o) on_refused refuse 0.5;")),
            new CppBackend());

        Assert.Matches(
            @"\{\s+::acme::billing::Refusal refused\{\};\s+if \(!::acme::billing::TicketFactory::require_seats\(o, refused\)\)\s+\{\s+"
            + @"refusal = 12\.4;\s+return false;\s+\}\s+\}",
            generated);
        Assert.Matches(
            @"\{\s+::acme::billing::Refusal refused\{\};\s+if \(!::acme::billing::TicketFactory::create\(o, result, refused\)\)\s+\{\s+"
            + @"refusal = 0\.5;\s+return false;\s+\}\s+\}\s+return true;",
            generated);
    }

    /// <summary>The local a refusal is set aside in is named apart from what the call builds into, and from what the value reads.</summary>
    [Fact]
    public void CppNamesTheSetAsideRefusalApartFromTheLocalsAroundIt()
    {
        var generated = Generated(
            Compile(Replacing("string", "var refused: Ticket = create(o) on_refused refuse \"none\";\n        return refused;")),
            new CppBackend());

        Assert.Matches(
            @"::acme::billing::Ticket refused\{\};\s+\{\s+::acme::billing::Refusal refused1\{\};\s+"
            + @"if \(!::acme::billing::TicketFactory::create\(o, refused, refused1\)\)",
            generated);
    }

    /// <summary>
    /// A wrapper C# holds as its value is changed through a copy and stored back before the refusal is answered, so
    /// the value a replacement refuses with reads it changed, as C++ changes it in place.
    /// </summary>
    [Fact]
    public void CSharpStoresAHeldWrappersChangeBackBeforeRefusingWithTheValue()
    {
        var generated = Generated(
            Compile(
                "extend google.protobuf.Int64Value {\n    mut fn bump() -> int64 refuses Refusal {\n        value += 1;\n"
                + "        return value;\n    }\n}\n\n"
                + "extend Ticket {\n    mut fn f() -> int64 refuses int64 {\n        if not has spare {\n            return 0;\n        }\n\n"
                + "        return spare.bump() on_refused refuse (spare.value * 10);\n    }\n}\n"),
            new CSharpBackend());

        Assert.Matches(
            @"var refused = !global::Google\.Protobuf\.WellKnownTypes\.Int64ValueProtoCrossExtensions\.Bump\(wrapper, out var built, out _\);\s+"
            + @"self\.Spare = wrapper\.Value;\s+if \(refused\)\s+\{\s+result = default;\s+"
            + @"refusal = unchecked\(self\.Spare\.GetValueOrDefault\(\) \* 10L\);\s+return false;\s+\}\s+"
            + @"result = built;\s+refusal = default;\s+return true;",
            generated);
    }
}
