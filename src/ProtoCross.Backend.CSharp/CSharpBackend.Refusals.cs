using ProtoCross.Ir;
using ProtoCross.Semantics;
using ProtoCross.Types;

namespace ProtoCross.Backend.CSharp;

/// <summary>Methods that may refuse, and calls to them (spec 16.3, 24.1).</summary>
/// <remarks>
/// <para>
/// A method that may refuse is declared <c>bool Create(…, out Invoice? result, out InvoiceRefusal? refusal)</c>.
/// It returns true and sets the result where it builds one, and false and sets the refusal where it refuses.
/// The other parameter is set to its default, as C# requires of every <c>out</c> parameter on every path.
/// </para>
/// <para>
/// A call written for its value tests what the method returned in a conditional, with the result in an
/// <c>out var</c> the method gives out (<see cref="Placement.Built"/>): <c>(Create(o, out var built, out _) ?
/// built : fallback)</c>. The fallback is evaluated only where the method refused, as the language orders it.
/// A call that refuses in turn stands on its own (spec 16.3), so its statement tests it before anything else,
/// and leaves the method with the same refusal, or with the clause's value in its place.
/// </para>
/// <para>
/// A division, a conversion to an enum or a lookup whose clause refuses stands on its own too, and is tested the
/// same way: through the runtime's helper that gives null where it has no value, matched into a local of its own
/// (<see cref="EmitClauseRefusal"/>).
/// </para>
/// </remarks>
public sealed partial class CSharpBackend
{
    /// <summary>A call to a method that may refuse, written for its value: what it built, or what the clause gives instead.</summary>
    private static string EmitRefusableCall(IrRefusableCall refusable, Placement placement, string receiverName)
    {
        var built = placement.Built[refusable];
        var call = EmitCall(refusable.Call, placement, receiverName, $"out var {built}", placement.DiscardedOut);
        var otherwise = refusable.OnRefused switch
        {
            RefusalBehavior.Fallback => Returned(refusable.Fallback!, placement, localsAreCopies: false, receiverName),
            RefusalBehavior.Fail
                => $"{CSharpRuntime.RefusalsTypeName}.Fail<{TypeName(refusable.Type)}>({FormatString(refusable.Call.Target.QualifiedName)})",
            _ => throw new ArgumentOutOfRangeException(
                nameof(refusable), refusable.OnRefused, "A refusal answered in turn or left unanswered is never a value a backend writes."),
        };

        return $"({call} ? {built} : {otherwise})";
    }

    /// <summary>A call to a method that may refuse, standing as a statement of its own: its value is not used.</summary>
    private static void EmitStandingRefusableCall(SourceWriter writer, IrRefusableCall refusable, Body body)
    {
        if (refusable.OnRefused is RefusalBehavior.Refuse)
        {
            EmitRefusingInTurn(writer, refusable, body, built: body.Placement.DiscardedOut);
            return;
        }

        var placement = body.Placement;
        using var refused = writer.Block($"if (!{EmitCall(refusable.Call, placement, ReceiverName, DiscardedOuts(refusable.Call.Target, placement))})");
        writer.WriteLine(refusable.OnRefused switch
        {
            RefusalBehavior.Fail => $"{CSharpRuntime.RefusalsTypeName}.Fail({FormatString(refusable.Call.Target.QualifiedName)});",

            // Evaluated for what it does, as the language evaluates it where the method refused.
            RefusalBehavior.Fallback => placement.Discarding(Expression(refusable.Fallback!, placement)),
            _ => throw new ArgumentOutOfRangeException(
                nameof(refusable), refusable.OnRefused, "A refusal left unanswered never reaches a backend."),
        });
    }

    /// <summary>
    /// Tests a call whose clause refuses in turn, and leaves the method being written with a refusal where it
    /// refused, before anything after it runs (spec 16.3): the call's own, passed on, or the clause's value in its
    /// place.
    /// </summary>
    /// <param name="built">
    /// The <c>out</c> argument what the call builds goes to: a local the statement then reads, the method's own
    /// result, or a discard. A call to a method that returns nothing is handed none.
    /// </param>
    /// <remarks>
    /// A refusal passed on goes straight into the method's own <c>out</c> parameter, which the method being called
    /// sets as it refuses, so nothing copies it from one to the other (<see cref="RefusalOut"/>).
    /// </remarks>
    private static void EmitRefusingInTurn(SourceWriter writer, IrRefusableCall refusable, Body body, string built)
    {
        var refusal = RefusalOut(refusable, body);
        string[] handed = refusable.Call.Type is VoidType ? [refusal] : [built, refusal];

        using (writer.Block($"if (!{EmitCall(refusable.Call, body.Placement, ReceiverName, handed)})"))
        {
            EmitLeavingInTurn(writer, refusable, body);
        }
    }

    /// <summary>
    /// The <c>out</c> argument a call to a method that may refuse is handed for its refusal: the method being
    /// written's own parameter where the clause passes the refusal on, and a discard everywhere else.
    /// </summary>
    private static string RefusalOut(IrRefusableCall refusable, Body body)
        => refusable is { OnRefused: RefusalBehavior.Refuse, Fallback: null } ? $"out {body.Outs!.Refusal}" : body.Placement.DiscardedOut;

    /// <summary>
    /// Leaves the method being written where a call whose clause refuses in turn refused: with the refusal the call
    /// put in the method's parameter, or with the value the clause refuses with in its place.
    /// </summary>
    /// <remarks>The clause's value is evaluated only here, after the call refused, as the language orders it.</remarks>
    private static void EmitLeavingInTurn(SourceWriter writer, IrRefusableCall refusable, Body body)
    {
        if (refusable.Fallback is { } replacement)
        {
            EmitRefused(writer, replacement, body.Outs!, body.Placement, body.CopiesIntoLocals);
            return;
        }

        EmitLeaving(writer, body.Outs!);
    }

    /// <summary>The value <paramref name="refusable"/> built, held in its local, as a local stores it.</summary>
    private static string BuiltValue(IrRefusableCall refusable, string built, Body body)
        => body.ForLocal(new HeldCopy(built, refusable.Type));

    /// <summary>A method that may refuse ending with its result: <c>return</c>, with or without a value.</summary>
    /// <param name="localsAreCopies">Whether the method copies into its locals, as <see cref="Returned"/> asks.</param>
    private static void EmitBuilt(SourceWriter writer, IrExpression? value, Outs outs, Placement placement, bool localsAreCopies)
    {
        if (value is not null)
        {
            writer.WriteLine($"{outs.Result} = {Returned(value, placement, localsAreCopies)};");
        }

        writer.WriteLine($"{outs.Refusal} = default;");
        writer.WriteLine("return true;");
    }

    /// <summary>
    /// The end of a method that returns nothing and may refuse, which says there that it built what it builds,
    /// with the warning C# may give it suspended where a constant condition above may end the method first.
    /// </summary>
    /// <remarks>
    /// <see cref="IrFlow"/> never calls an end unreachable that C# can reach, but C# folds a constant condition
    /// and IrFlow does not, so C# may find this unreachable where IrFlow does not (CS0162), which a consumer
    /// building with warnings as errors refuses. It is the case a switch's section break is guarded for.
    /// </remarks>
    private static void EmitFallingOffTheEnd(SourceWriter writer, IrBlock body, Outs outs, Placement placement)
    {
        var guarded = IrConstants.HasAConstantCondition(body);
        if (guarded)
        {
            writer.WriteLine("#pragma warning disable CS0162 // A constant condition above may end the method first.");
        }

        EmitBuilt(writer, null, outs, placement, localsAreCopies: false);
        if (guarded)
        {
            writer.WriteLine("#pragma warning restore CS0162");
        }
    }

    /// <summary>A method that may refuse ending with <paramref name="refusal"/>: <c>refuse</c>, or a clause's.</summary>
    /// <remarks>
    /// The refusal is given as a result is (<see cref="Returned"/>): a list refused is the caller's own, as one
    /// returned is, which C++ makes it by assigning it into the caller's reference (spec 16.3.1).
    /// </remarks>
    /// <param name="localsAreCopies">Whether the method copies into its locals, as <see cref="Returned"/> asks.</param>
    private static void EmitRefused(SourceWriter writer, IrExpression refusal, Outs outs, Placement placement, bool localsAreCopies)
    {
        if (outs.Result is not null)
        {
            writer.WriteLine($"{outs.Result} = default;");
        }

        writer.WriteLine($"{outs.Refusal} = {Returned(refusal, placement, localsAreCopies)};");
        writer.WriteLine("return false;");
    }

    /// <summary>
    /// Tests <paramref name="operation"/>, a division, a conversion to an enum or a lookup whose clause refuses,
    /// and leaves the method with <paramref name="refusal"/> where it gave no value, before the statement it
    /// stands in does anything (spec 16.3.1).
    /// </summary>
    /// <remarks>
    /// What it gave is held in its local (<see cref="Placement.Built"/>), which the statement then reads. A
    /// pattern's local is in scope after the <c>if</c>, and definitely assigned there because the <c>if</c>
    /// leaves the method. The refusal is evaluated only where the operation gave nothing, as the language orders
    /// it.
    /// </remarks>
    private static void EmitClauseRefusal(SourceWriter writer, IrExpression operation, IrExpression refusal, Body body)
    {
        var placement = body.Placement;
        using var refused = writer.Block($"if ({OrNull(operation, placement)} is not {{ }} {placement.Built[operation]})");
        EmitRefused(writer, refusal, body.Outs!, placement, body.CopiesIntoLocals);
    }

    /// <summary>What <paramref name="operation"/> gives, or null where its clause would answer instead.</summary>
    private static string OrNull(IrExpression operation, Placement placement) => operation switch
    {
        IrIntegerDivision division => Divided(division, "OrNull", placement, ReceiverName),
        IrNumberToEnum conversion => NamedOrNull(conversion, placement, ReceiverName),
        IrMapLookup lookup => Found(lookup, placement, ReceiverName),
        IrElementLookup lookup => ElementFound(lookup, placement, ReceiverName),
        _ => throw new ArgumentOutOfRangeException(nameof(operation), operation, "Not an operation a clause may refuse from."),
    };

    /// <summary>Leaves a method that may refuse with the refusal already in its parameter.</summary>
    private static void EmitLeaving(SourceWriter writer, Outs outs)
    {
        if (outs.Result is not null)
        {
            writer.WriteLine($"{outs.Result} = default;");
        }

        writer.WriteLine("return false;");
    }

    /// <summary>The <c>out</c> arguments of a call to <paramref name="method"/> whose result and refusal are both unused.</summary>
    private static string[] DiscardedOuts(IrMethodSignature method, Placement placement)
        => method.ReturnType is VoidType ? [placement.DiscardedOut] : [placement.DiscardedOut, placement.DiscardedOut];
}
