using Xunit;

namespace ProtoCross.Tests;

public partial class MutationTests
{
    [Fact]
    public void ARefusalReplacementCannotUsePresenceProvedBeforeTheCall()
    {
        AssertTheReadAfterTheChangeIsRefused(
            """
            mut fn settle_and_refuse() -> int64 refuses string {
                settled_cents = 1;
                refuse "settled";
            }

            mut fn settlement() -> int64 refuses int64 {
                if has pending {
                    var before: int64 = pending.cents;
                    return settle_and_refuse() on_refused refuse pending.cents;
                }

                return 0;
            }
            """,
            "pending.cents");
    }

    [Fact]
    public void ARefusalReplacementCannotUseAnIndexProvedBeforeTheCall()
    {
        const string methods =
            """
            mut fn empty_and_refuse() -> int64 refuses string {
                amounts = [];
                refuse "emptied";
            }

            mut fn amount_or_refusal() -> int64 refuses int64 {
                if amounts.count() > 0 {
                    var before: int64 = amounts[0];
                    return empty_and_refuse() on_refused refuse amounts[0];
                }

                return 0;
            }
            """;

        var diagnostic = TheOnly(Compile(methods), "PC0152");
        Assert.Equal(Source(methods).LastIndexOf("amounts[0]", StringComparison.Ordinal), diagnostic.Span.Start.Offset);
    }

    /// <summary>A fallback is evaluated after the call too, as a replacement is, so a guard before the call does not reach it.</summary>
    [Fact]
    public void AFallbackCannotUsePresenceProvedBeforeTheCall()
    {
        AssertTheReadAfterTheChangeIsRefused(
            """
            mut fn settle_and_refuse() -> int64 refuses string {
                settled_cents = 1;
                refuse "settled";
            }

            mut fn settlement() -> int64 {
                if has pending {
                    var before: int64 = pending.cents;
                    return settle_and_refuse() on_refused pending.cents;
                }

                return 0;
            }
            """,
            "pending.cents");
    }

    [Fact]
    public void AFallbackCannotUseAnIndexProvedBeforeTheCall()
    {
        const string methods =
            """
            mut fn empty_and_refuse() -> int64 refuses string {
                amounts = [];
                refuse "emptied";
            }

            mut fn amount_or_fallback() -> int64 {
                if amounts.count() > 0 {
                    var before: int64 = amounts[0];
                    return empty_and_refuse() on_refused amounts[0];
                }

                return 0;
            }
            """;

        var diagnostic = TheOnly(Compile(methods), "PC0152");
        Assert.Equal(Source(methods).LastIndexOf("amounts[0]", StringComparison.Ordinal), diagnostic.Span.Start.Offset);
    }

    /// <summary>A call that changes nothing ends nothing, so a guard before it still holds in what its clause evaluates.</summary>
    [Fact]
    public void ARefusalReplacementAfterACallThatChangesNothingKeepsTheGuard()
        => AssertOk(Compile(
            """
            fn refuse_plainly() -> int64 refuses string {
                refuse "plain";
            }

            fn settlement() -> int64 refuses int64 {
                if has pending {
                    return refuse_plainly() on_refused refuse pending.cents;
                }

                return 0;
            }
            """));
}
