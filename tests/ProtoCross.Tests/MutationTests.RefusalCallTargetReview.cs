using Xunit;

namespace ProtoCross.Tests;

public partial class MutationTests
{
    /// <summary>
    /// A factory call cannot change a loop element, even if an unrelated mutating method has the same name.
    /// A guard on that element still holds when either form of clause evaluates its value.
    /// </summary>
    [Theory]
    [InlineData("on_refused new LedgerEntry { cents: entry.parent.cents }")]
    [InlineData("on_refused refuse entry.parent.cents")]
    public void ARefusalClauseKeepsLoopGuardsWhenTheResolvedCallIsPure(string clause)
    {
        var source = Prelude + $$"""
            factory LedgerEntry {
                fn check() -> LedgerEntry refuses string { refuse "factory"; }
            }

            extend Ledger {
                mut fn check() { balance += 1; }

                fn first_parent_cents() -> LedgerEntry refuses int64 {
                    for entry in entries {
                        if has entry.parent {
                            return LedgerEntry.factory.check() {{clause}};
                        }
                    }

                    return new LedgerEntry {};
                }
            }
            """;

        var control = source.Replace("mut fn check()", "mut fn update_balance()", StringComparison.Ordinal);
        AssertOk(Compilation.Compile(TestPaths.WriteTempScript(control), [ProtoDirectory]));
        AssertOk(Compilation.Compile(TestPaths.WriteTempScript(source), [ProtoDirectory]));
    }

    /// <summary>
    /// The statements after a factory call keep a loop element's guard too, whatever mutating method shares the
    /// factory method's name: the call changed nothing.
    /// </summary>
    [Fact]
    public void AStatementAfterAFactoryCallKeepsTheLoopGuard()
        => AssertOk(Compilation.Compile(
            TestPaths.WriteTempScript(Prelude + """
                factory LedgerEntry {
                    fn check() -> LedgerEntry refuses string { refuse "factory"; }
                }

                extend Ledger {
                    mut fn check() { balance += 1; }

                    fn first_parent_cents() -> int64 {
                        for entry in entries {
                            if has entry.parent {
                                var built: LedgerEntry = LedgerEntry.factory.check() on_refused fail;
                                return entry.parent.cents;
                            }
                        }

                        return 0;
                    }
                }
                """),
            [ProtoDirectory]));
}
