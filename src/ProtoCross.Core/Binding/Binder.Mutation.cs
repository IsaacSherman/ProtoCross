using System.Diagnostics.CodeAnalysis;
using Google.Protobuf.Reflection;
using ProtoCross.Diagnostics;
using ProtoCross.Ir;
using ProtoCross.Semantics;
using ProtoCross.Symbols;
using ProtoCross.Syntax;
using ProtoCross.Types;

namespace ProtoCross.Binding;

public sealed partial class Binder
{
    // --- mutation ---
    //
    // A 'mut fn' may change its receiver, and any method may change the messages it holds in locals
    // (spec 18). A parameter never changes. Every rule here asks one question of a place -- the
    // receiver, a local, a parameter, a loop binding, or a chain of fields from one of those -- and
    // answers it once, so assignment and a mutating call cannot come to disagree about what may change.

    /// <summary>
    /// What each loop binding in this method is an element of, so a change made through one can be
    /// traced to the field it changes.
    /// </summary>
    /// <remarks>
    /// Keyed by the binding's identity, which is unique in a compilation. A binding is declared once,
    /// before its body is bound, and everything that asks about it is in that body.
    /// </remarks>
    private readonly Dictionary<SymbolId, IrExpression> _elementsOf = new();

    /// <summary>What <c>mut fn</c> marks a method as able to change, in the words of a diagnostic.</summary>
    private const string MutKeyword = ContextualKeywords.Mut;

    // ------- places

    /// <summary>
    /// A key for the storage <paramref name="place"/> names, or null when it names none: a call's
    /// result, a literal, or anything read from one.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The presence key's shape (see <see cref="PresencePath"/>), with one difference. A loop binding
    /// is keyed by the field it is an element of, so two bindings over one field have one key. Either
    /// may be the element the other is on, and a key that told them apart would let a change through
    /// one pass where it could change the other's field. Repeated steps are written <c>[]</c>, so the
    /// tags of every line of <c>lines</c> are <c>this.lines[].tags</c>.
    /// </para>
    /// <para>
    /// Only singular fields extend a key. A repeated field's elements are reached by a loop, and a loop
    /// binding is where the <c>[]</c> comes from.
    /// </para>
    /// </remarks>
    private string? StorageOf(IrExpression place) => place switch
    {
        IrLocalReference { Local: var binding } when IsLoopBinding(binding)
            => _elementsOf.TryGetValue(binding.Id, out var collection) && StorageOf(collection) is { } field
                ? field + ElementStep
                : null,
        IrFieldAccess field => StorageOf(field.Receiver) is { } receiver ? Through(receiver, field.Field) : null,

        // Every element of a map is keyed as one, as every element of a repeated field is: which key it
        // is depends on a value the binder does not know. So is an element of a list at an index, which
        // may be the one a loop's binding is on.
        IrMapElement element => StorageOf(element.Map) is { } map ? map + ElementStep : null,
        IrListElement element => StorageOf(element.List) is { } list ? list + ElementStep : null,
        _ => NamedRoot(place),
    };

    private const string ElementStep = "[]";

    /// <summary>Whether the storage <paramref name="outer"/> names holds the storage <paramref name="inner"/> names, or is it.</summary>
    private static bool Holds(string outer, string inner)
        => inner.StartsWith(outer, StringComparison.Ordinal)
            && (inner.Length == outer.Length
                || inner[outer.Length] == PresencePathSeparator
                || inner.AsSpan(outer.Length).StartsWith(ElementStep, StringComparison.Ordinal));

    private static bool IsLoopBinding(IrLocal local) => local.Declaration.Kind == SymbolKind.LoopBinding;

    /// <summary>
    /// The place <paramref name="place"/> belongs to that the method may not change, or null when it
    /// may change all of it.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A method owns its locals, every one of which holds a message of its own (spec 13.2), and the
    /// receiver if it is a <c>mut fn</c>. It owns the fields of what it owns, and the elements of a
    /// repeated field it owns. It owns nothing else: not a parameter, which is the caller's (spec 18),
    /// and not a call's result or a literal, which nothing holds once the statement is over, so a
    /// change to one would be lost.
    /// </para>
    /// <para>
    /// What is returned is the reason: the parameter, the receiver, or the value nothing holds. A loop
    /// binding answers for the collection it iterates, so a binding over a parameter's field answers
    /// with the parameter.
    /// </para>
    /// </remarks>
    private IrExpression? ReadOnlyPartOf(IrExpression place, MethodContext context) => place switch
    {
        IrThis => context.ChangesReceiver ? null : place,
        IrLocalReference { Local: var binding } when IsLoopBinding(binding)
            => _elementsOf.TryGetValue(binding.Id, out var collection) ? ReadOnlyPartOf(collection, context) : place,
        IrLocalReference => null,
        IrFieldAccess field => ReadOnlyPartOf(field.Receiver, context),
        IrMapElement element => ReadOnlyPartOf(element.Map, context),
        IrListElement element => ReadOnlyPartOf(element.List, context),
        _ => place,
    };

    /// <summary>
    /// Reports <c>PC0094</c> when <paramref name="place"/> is not the method's to change, and says
    /// whether it was.
    /// </summary>
    /// <param name="change">What the author was trying to do, as the start of a sentence: "This assigns 'total'".</param>
    private bool ReportIfReadOnly(IrExpression place, string change, SourceSpan span, MethodContext context)
    {
        if (ReadOnlyPartOf(place, context) is not { } readOnly)
        {
            return false;
        }

        var (reason, help) = readOnly switch
        {
            IrThis => (
                $"'{context.Method?.Name}' is not declared '{MutKeyword}', so it cannot change its receiver",
                $"Declare it '{MutKeyword} fn {context.Method?.Name}' to let it change '{context.Receiver?.Name}' (spec 18)."),
            IrParameterReference parameter => (
                $"'{parameter.Parameter.Name}' is a parameter, and a method cannot change a message it was given",
                $"Copy it into a local and change the copy: 'var copy: {parameter.Type.DisplayName} = {parameter.Parameter.Name};'."),
            _ => (
                "nothing holds the message it changes, so the change would be lost",
                "Hold the message in a local first, and change the local."),
        };

        _diagnostics.Report(DiagnosticCodes.MessageIsReadOnly, $"{change}, but {reason}.", span, help);
        return true;
    }

    /// <summary>A place as the author wrote it, quoted, for a diagnostic: <c>'customer.name'</c>, or the receiver.</summary>
    private static string Spelled(IrExpression place)
        => place is IrThis ? "the receiver" : $"'{Unquoted(place)}'";

    private static string Unquoted(IrExpression place) => place switch
    {
        IrFieldAccess { Receiver: IrThis } field => field.Field.Name,
        IrFieldAccess field => $"{Unquoted(field.Receiver)}.{field.Field.Name}",
        IrLocalReference local => local.Local.Name,
        IrParameterReference parameter => parameter.Parameter.Name,
        IrMethodCall call => $"{call.Target.Name}(…)",
        IrMapElement element => $"{Unquoted(element.Map)}[…]",
        IrMapLookup lookup => $"{Unquoted(lookup.Map)}[…]",
        IrElementRead read => $"{Unquoted(read.List)}[…]",
        IrListElement element => $"{Unquoted(element.List)}[…]",
        IrElementLookup lookup => $"{Unquoted(lookup.List)}.{RepeatedMethods.NameOf(lookup.Method)}(…)",
        IrMessageLiteral literal => $"new {literal.MessageType.Descriptor.Name} {{ … }}",
        _ => "this",
    };

    // ------- assignment

    /// <summary>
    /// Whether an assignment to <paramref name="target"/> writes a field: a member access, or a bare
    /// name that is a field of the receiver rather than a local or a parameter.
    /// </summary>
    /// <remarks>
    /// Asked of the syntax before anything is bound, because the answer decides how the target is
    /// bound: a field written is a place, which needs no guard, and anything else is bound once, as
    /// the expression it is, by whichever path refuses it.
    /// </remarks>
    private static bool WritesAField(Expression target, Scope scope, MethodContext context) => target switch
    {
        MemberAccessExpression member => !member.Name.IsMissing,
        NameExpression name => Resolve(name.Name.Text, scope, context) is { Field: not null },
        _ => false,
    };

    /// <summary>Binds <c>place = value;</c> where the place is a field (spec 18).</summary>
    private IrStatement BindFieldAssignment(AssignmentStatement statement, Scope scope, MethodContext context)
    {
        var place = BindPlace(statement.Target, scope, context);
        MarkWritten(AssignedNameOf(statement.Target));

        if (place is not IrFieldAccess field)
        {
            // An enum value, say, which names something but nothing that holds a value. A place that
            // failed to bind has been reported where it failed.
            if (place.Type is not ErrorType)
            {
                _diagnostics.Report(
                    DiagnosticCodes.InvalidAssignmentTarget,
                    UnassignableMessage,
                    statement.Target.Span,
                    UnassignableHelp);
            }

            return Refused(place, [BindExpression(statement.Value, scope, context, null)], statement.Span);
        }

        var value = BindExpression(statement.Value, scope, AfterReaching(statement.Target, scope, context), field.Type);
        CheckFieldWrite(field, statement.Span, context);

        if (value.Type is not ErrorType && field.Type is not ErrorType && !TypesMatch(field.Type, value.Type))
        {
            _diagnostics.Report(
                DiagnosticCodes.AssignmentTypeMismatch,
                $"Cannot assign a value of type '{value.Type.DisplayName}' to '{field.Field.Name}' "
                + $"of type '{field.Type.DisplayName}'.",
                statement.Span,
                "ProtoCross does not apply implicit numeric conversions.");
        }

        return new IrFieldAssignment(field, value, statement.Span);
    }

    /// <summary>Binds <c>place op= value;</c> where the place is a field, as <c>place = place op value</c>.</summary>
    /// <remarks>
    /// <para>
    /// The long form reads the field, so it is bound as a read, guard and all: <c>customer.visits += 1</c>
    /// reads <c>customer</c>, and needs <c>has customer</c> as any read of it does. The field it reads
    /// is the field it writes, so the place is taken from the operation rather than bound a second time,
    /// which would record every name in it twice and report every mistake in it twice.
    /// </para>
    /// <para>
    /// The target is a copy of the read, node for node, as a local's target is a reference of its own
    /// at the read's span (spec 22.2). Sharing the read's nodes would put one node in two places, and a
    /// walk of the tree would reach it twice. A lookup the read goes through is the element it looked
    /// up in the copy (<see cref="PlaceOf"/>), so <c>(orders[id] on_missing fail).count += 1</c> stores
    /// into the order at that key. A read that begins at something other than a place has no target to
    /// copy: a change to it is refused, and nothing is assigned.
    /// </para>
    /// </remarks>
    private IrStatement BindCompoundFieldAssignment(
        CompoundAssignmentStatement statement,
        Scope scope,
        MethodContext context)
    {
        var operation = BindBinary(LongFormOf(statement), scope, context, null, OperatorForm.Compound);
        MarkWritten(AssignedNameOf(statement.Target));

        var read = operation switch
        {
            IrBinary binary => binary.Left,
            IrIntegerDivision division => division.Left,
            _ => null,
        };

        // The long form did not bind to an operation on the field, and has said why.
        if (read is not IrFieldAccess)
        {
            return new IrExpressionStatement(operation, statement.Span);
        }

        var place = (IrFieldAccess)PlaceOf(read);
        CheckFieldWrite(place, statement.Span, context);

        return IrMutation.IsPlace(place)
            ? new IrFieldAssignment(place, operation, statement.Span) { ReadsItsTarget = true }
            : new IrExpressionStatement(operation, statement.Span);
    }

    /// <summary>
    /// Everything that can make a field unwritable here: being a map, being reached through something the
    /// method may not change, and holding a field a loop is traversing.
    /// </summary>
    /// <remarks>
    /// A repeated field may be assigned whole, and stores a copy of the list it is given (spec 18). Assigning
    /// the field a loop traverses replaces what it traverses, which the traversal check refuses as it refuses
    /// assigning any message the field is in.
    /// </remarks>
    private void CheckFieldWrite(IrFieldAccess field, SourceSpan span, MethodContext context)
    {
        if (field.Field.IsMap)
        {
            _diagnostics.Report(
                DiagnosticCodes.InvalidAssignmentTarget,
                $"'{field.Field.Name}' is a map field, which cannot be assigned whole.",
                span,
                $"A map is changed by key: '{field.Field.Name}[key] = value;', or through '{MapMethods.NameOf(MapMethod.Clear)}' "
                + $"and '{MapMethods.NameOf(MapMethod.Merge)}' (spec 14.2).");
            return;
        }

        if (ReportIfReadOnly(field, $"This assigns {Spelled(field)}", span, context))
        {
            return;
        }

        ReportIfTraversalChanges(FieldsReplacedBy(field), $"This assigns {Spelled(field)}", span, context);
    }

    /// <summary>
    /// The field a change writes -- an assignment's target, or what an append adds to -- and every field
    /// the change unsets: each other member of the <c>oneof</c> of that field, or of any message it
    /// writes through.
    /// </summary>
    /// <remarks>
    /// Writing through a message sets it when it is unset, and setting a member of a <c>oneof</c> unsets
    /// the others, so <c>pending.cents = 1;</c> unsets <c>pending</c>'s siblings as surely as assigning
    /// <c>pending</c> would.
    /// </remarks>
    private static IEnumerable<IrExpression> FieldsReplacedBy(IrFieldAccess field)
    {
        yield return field;

        for (IrExpression? link = field; link is not null; link = NextLinkOut(link))
        {
            if (link is not IrFieldAccess access)
            {
                continue;
            }

            foreach (var sibling in OneofSiblingsOf(access.Field))
            {
                yield return new IrFieldAccess(access.Receiver, sibling, TypeFactory.FromField(sibling), access.Span);
            }
        }
    }

    /// <summary>
    /// The link a place is reached through: a field's message, or an element's map or list. Null at the
    /// root, which nothing reaches.
    /// </summary>
    private static IrExpression? NextLinkOut(IrExpression link) => link switch
    {
        IrFieldAccess field => field.Receiver,
        IrMapElement element => element.Map,
        IrListElement element => element.List,
        _ => null,
    };

    /// <summary>The other members of the <c>oneof</c> <paramref name="field"/> is in, which setting it unsets.</summary>
    private static IEnumerable<FieldDescriptor> OneofSiblingsOf(FieldDescriptor field)
        => field.RealContainingOneof?.Fields.Where(sibling => sibling != field) ?? [];

    /// <summary>
    /// Binds the target of an assignment that writes a field: the same names a read resolves, without
    /// the guard a read needs.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Writing <c>customer.name</c> sets <c>customer</c> when it is unset, as protobuf's mutable
    /// accessors do, and as a message literal sets a field it is given (spec 13.1, 18). So no link of
    /// the chain is a read, and none needs <c>has</c>. Whatever the chain begins at -- a local, a
    /// parameter, a call -- is bound as the expression it is, and whether it may be changed is asked
    /// of the place once it is bound.
    /// </para>
    /// <para>
    /// Every failure is the one a read of the same text reports, through the same code: a name that
    /// is not a field, a method used as one, a member of something that is not a message.
    /// </para>
    /// </remarks>
    private IrExpression BindPlace(Expression expression, Scope scope, MethodContext context)
    {
        switch (expression)
        {
            case NameExpression name when Resolve(name.Name.Text, scope, context) is { Field: { } field }
                && context.ImplicitReceiver is { } receiver:
                Use(SymbolId.ForField(field), name.Name.Span);
                return PlaceField(new IrThis(new MessageType(receiver), name.Span), field, name.Span);

            case MemberAccessExpression { Name.IsMissing: false } member:
            {
                if (TryBindEnumValue(member, scope, context) is { } enumValue)
                {
                    return enumValue;
                }

                var receiver = BindPlace(member.Receiver, scope, context);
                return Member(receiver, member, field => PlaceField(receiver, field, member.Span));
            }

            case IndexExpression index:
                return BindElement(index, scope, context);

            default:
                return BindExpression(expression, scope, context, null);
        }
    }

    /// <summary>A field written to, or written through.</summary>
    private static IrExpression PlaceField(IrExpression receiver, FieldDescriptor field, SourceSpan span)
        => new IrFieldAccess(receiver, field, TypeFactory.FromField(field), span);

    // ------- mutating calls

    /// <summary>Checks a call to a <c>mut fn</c>, which changes the message it is called on (spec 18).</summary>
    /// <remarks>
    /// The receiver has to be something the method may change. Once it is, the call may change
    /// anything inside it, so it may change nothing a loop around it is traversing, and no argument
    /// may be part of it: the callee's parameters are read-only, and one that was part of its receiver
    /// would change under it.
    /// </remarks>
    private void CheckMutatingCall(IrMethodCall call, InvocationExpression invocation, MethodContext context)
    {
        // Only an extend block's method is ever a mut fn, so only a call with a receiver reaches here.
        if (call.Receiver is not { } receiver)
        {
            return;
        }

        var change = $"'{call.Target.Name}' may change {Spelled(receiver)}";

        if (ReportIfReadOnly(receiver, change, invocation.Span, context))
        {
            return;
        }

        ReportIfTraversalChanges([receiver], change, invocation.Span, context);

        if (StorageOf(receiver) is not { } changed)
        {
            return;
        }

        for (var i = 0; i < call.Arguments.Count; i++)
        {
            var argument = call.Arguments[i];
            if (IsPassedByReference(argument.Type)
                && StorageOf(argument) is { } passed
                && (Holds(changed, passed) || Holds(passed, changed)))
            {
                _diagnostics.Report(
                    DiagnosticCodes.ArgumentIsPartOfTheReceiver,
                    $"{Spelled(argument)} shares a message with {Spelled(call.Receiver)}, which "
                    + $"'{call.Target.Name}' changes, so the method could see its own argument change.",
                    invocation.Arguments[i].Span,
                    $"Copy it into a local first, and pass the copy: 'var copy: {argument.Type.DisplayName} = {Unquoted(argument)};'.");
            }
        }
    }

    /// <summary>
    /// Whether a value of <paramref name="type"/> reaches a method as a reference to where it is
    /// stored, so that a change to the storage would show through the parameter.
    /// </summary>
    /// <remarks>
    /// A message and a repeated value do in both targets. A string and bytes do in C++, which passes
    /// them by <c>const&amp;</c> (spec 24.2), though C# strings cannot change. A number never does.
    /// </remarks>
    private static bool IsPassedByReference(PlType type)
        => type is MessageType or RepeatedType or ScalarType { Kind: ScalarKind.String or ScalarKind.Bytes };

    /// <summary>
    /// Reports <c>PC0095</c> for every call to a <c>mut fn</c> that <paramref name="statement"/> makes
    /// inside a larger expression.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A mutating call may be a statement of its own, a local's initializer, a local's new value, or
    /// what a <c>return</c> returns (spec 18). In each, nothing else is evaluated beside it. Anywhere
    /// else -- an operand, an argument, a condition, a field's new value -- something else is, and
    /// which of the two runs first is an order spec 9.3 does not settle and C++ does not promise.
    /// A call that changes nothing cannot be seen running early or late, which is why this rule is
    /// about mutating calls only.
    /// </para>
    /// <para>
    /// Asked of each statement's own expressions, after it is bound. A statement inside a branch or a
    /// loop body is bound, and asked, on its own.
    /// </para>
    /// <para>
    /// A call that returns nothing, wherever it stands but a statement of its own, has already been
    /// told it has no value (<c>PC0100</c>). Using it where a value goes is the one mistake, and being
    /// inside an expression is that same mistake told a second time.
    /// </para>
    /// <para>
    /// Each call is reported once, where it is written. A compound store's place is a copy of what it
    /// reads (<see cref="IrCopy"/>), so a call in a key it reads through is in the statement twice,
    /// once in the read and once in the place, and was reported twice. A copy keeps the span it was
    /// copied from, and two calls written apart never share one, so the span is what says a call has
    /// been reported already. Leaving the place out of the question was rejected: a store that is not
    /// a compound has a place of its own, whose calls are reported nowhere else.
    /// </para>
    /// </remarks>
    private void ReportMutatingCallsInsideExpressions(IrStatement statement)
    {
        var reported = new HashSet<SourceSpan>();

        foreach (var (expression, mayBeOne) in ExpressionsOf(statement))
        {
            // Gathered only once a mutating call turns up, since a call with no value exists only in a
            // method that is already wrong, and every statement of every method passes through here.
            HashSet<object?>? valueless = null;

            foreach (var call in IrWalk.DescendantsAndSelf(expression).OfType<IrMethodCall>())
            {
                if (!call.Target.IsMutating || (mayBeOne && IsTheCallOf(expression, call)))
                {
                    continue;
                }

                valueless ??= IrWalk.DescendantsAndSelf(expression)
                    .OfType<IrValuelessCall>()
                    .Select(refused => refused.Call)
                    .ToHashSet(ReferenceEqualityComparer.Instance);
                if (valueless.Contains(call) || !reported.Add(call.Span))
                {
                    continue;
                }

                _diagnostics.Report(
                    DiagnosticCodes.MutatingCallInsideAnExpression,
                    $"'{call.Target.Name}' may change its receiver, so a call to it has to stand on its own.",
                    call.Span,
                    "Call it as a statement, a 'var' initializer, a local's new value or a 'return' value, "
                    + "and use what it returns from there (spec 18).");
            }
        }
    }

    /// <summary>
    /// Whether <paramref name="expression"/> is <paramref name="call"/>, or a call to a method that may refuse
    /// that is <paramref name="call"/> with what a refusal makes of it (spec 16.3.1).
    /// </summary>
    /// <remarks>
    /// The clause is answered after the call returns, as the rest of a statement runs after a call that
    /// stands on its own, so a <c>mut fn</c> that may refuse stands wherever one that cannot may.
    /// </remarks>
    private static bool IsTheCallOf(IrExpression expression, IrMethodCall call)
        => ReferenceEquals(expression, call) || (expression is IrRefusableCall refusable && ReferenceEquals(refusable.Call, call));

    /// <summary>
    /// The expressions a statement holds directly, and whether each may itself be a mutating call.
    /// </summary>
    private static IEnumerable<(IrExpression Expression, bool MayBeAMutatingCall)> ExpressionsOf(IrStatement statement)
        => statement switch
        {
            _ when IrMutation.StandingExpressionOf(statement) is { } standing => [(standing, true)],

            // A refusal's value is evaluated as the method ends, so it may not end it first, nor change anything.
            IrRefuse refusal => [(refusal.Value, false)],
            IrFieldAssignment assignment => [(assignment.Target, false), (assignment.Value, false)],
            IrAppend append => [(append.Collection, false), (append.Value, false)],
            IrElementAssignment assignment => [(assignment.Target, false), (assignment.Value, false)],
            IrMapUpdate update => [(update.Map, false), .. update.Arguments.Select(argument => (argument, false))],
            IrIf branch => [(branch.Condition, false)],
            IrWhile loop => [(loop.Condition, false)],
            IrSwitch choice => [(choice.Subject, false)],
            IrForEach loop => [(loop.Collection, false)],
            _ => [],
        };

    // ------- append

    /// <summary>
    /// Binds an expression written as a statement, which has to be a call (spec 7.1), and is where an
    /// append is written (spec 14.1).
    /// </summary>
    private IrStatement BindExpressionStatement(ExpressionStatement statement, Scope scope, MethodContext context)
    {
        // A math function only gives a value, so a call to one is refused as a statement as 'x;' is (spec 10.5).
        if (StandingCallOf(statement.Expression) is not var (invocation, handled) || MathCalleeOf(invocation) is not null)
        {
            return RefuseExpressionStatement(statement, scope, context);
        }

        // An append or a map's update with a clause after it is bound as a call, and told there what is wrong.
        if (handled is null && AppendCallee(invocation, scope, context) is { } callee)
        {
            return BindAppend(invocation, callee, statement.Span, scope, context);
        }

        return handled is null && MapUpdateCallee(invocation, scope, context) is { } update
            ? BindMapUpdate(invocation, update.Callee, update.Method, statement.Span, scope, context)
            : new IrExpressionStatement(BindStandingCall(invocation, handled, scope, context), statement.Span);
    }

    /// <summary>
    /// The call <paramref name="expression"/> is, with the <c>on_refused</c> clause written after it if there is
    /// one, or null where it is not a call.
    /// </summary>
    private static (InvocationExpression Invocation, OnRefusedExpression? Handled)? StandingCallOf(Expression expression)
        => expression switch
        {
            InvocationExpression invocation => (invocation, null),
            OnRefusedExpression handled => (handled.Call, handled),
            _ => null,
        };

    /// <summary>
    /// Binds a call that stands where its value is not used, as a statement or a void method's <c>return</c>
    /// value, so a method that returns nothing may be called, and answers a refusal from it.
    /// </summary>
    private IrExpression BindStandingCall(
        InvocationExpression invocation,
        OnRefusedExpression? handled,
        Scope scope,
        MethodContext context)
        => AnswerRefusal(BindInvocation(invocation, scope, context), handled, standsOnItsOwn: true, scope, context);

    /// <summary>
    /// Reports a statement that is an expression but not a call, whose value would be computed and
    /// thrown away (spec 7.1).
    /// </summary>
    /// <remarks>
    /// <para>
    /// Nearly always a slip: <c>total + 1;</c> written for <c>total += 1;</c>. It is not always free of
    /// effects, since <c>count / divisor;</c> can end the program under <c>on_zero fail</c>, so it is
    /// refused rather than dropped, which would also have changed what the program did. The backends
    /// had disagreed about it too: C# accepts only a call or an object creation as a statement, so
    /// the generated project did not build, while C++ evaluated the value and discarded it.
    /// </para>
    /// <para>
    /// The expression is still bound, for the names in it and for whatever else is wrong with it. A
    /// value that failed to bind has said why, and a statement whose semicolon is missing is one still
    /// being typed, which the parser has reported. Neither is told as well that it is not a call.
    /// </para>
    /// </remarks>
    private IrExpressionStatement RefuseExpressionStatement(ExpressionStatement statement, Scope scope, MethodContext context)
    {
        var value = BindExpression(statement.Expression, scope, context, null);
        if (value.Type is not ErrorType && statement.IsTerminated)
        {
            _diagnostics.Report(
                DiagnosticCodes.ExpressionStatementIsNotACall,
                value is IrMathCall call
                    ? $"'{MathFunctions.NameOf(call.Function)}' only gives a value, and nothing uses this one."
                    : "Only a call can stand as a statement, and this computes a value nothing uses.",
                statement.Expression.Span,
                "To change something, assign it: 'x = …;' or 'x += …;'. To keep the value, store it: "
                + "'var x = …;'. Otherwise delete the statement (spec 7.1).");
        }

        return new IrExpressionStatement(value, statement.Span);
    }

    /// <summary>
    /// The callee of <paramref name="invocation"/> when it appends to a place, <c>place.append</c>, or
    /// null for any other call.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Asked of the syntax before anything is bound, as <see cref="WritesAField"/> is and for the same
    /// reason: the answer decides how the receiver is bound. A place appended to is written through,
    /// so its links need no guard, and a message with a method of its own called <c>append</c> is read
    /// as the receiver of any other call is. Binding the receiver to find out which would bind it one
    /// way, and then half the time again the other, recording every name in it twice.
    /// </para>
    /// <para>
    /// What this cannot trace to a place -- a call's result, a literal, something read from one -- is
    /// bound as a call is, and refused there as a change to a value nothing holds.
    /// </para>
    /// </remarks>
    private MemberAccessExpression? AppendCallee(InvocationExpression invocation, Scope scope, MethodContext context)
        => invocation.Callee is MemberAccessExpression member
            && IsAppendTo(member.Name.Text, TracePlace(member.Receiver, scope, context))
                ? member
                : null;

    /// <summary>Whether calling <paramref name="method"/> on the place <paramref name="trace"/> traced is an append.</summary>
    private static bool IsAppendTo(string method, [NotNullWhen(true)] PlaceTrace? trace)
        => method == IrAppend.MethodName && trace is { HoldsARepeatedValue: true };

    /// <summary>Binds <c>place.append(value);</c>, which adds an element to the end of a repeated value (spec 14.1).</summary>
    /// <remarks>
    /// <para>
    /// The place is bound as an assignment's target is, a chain of places needing no guard, and the
    /// value once the place is reached (<see cref="AfterReaching"/>): appending to
    /// <c>pending.splits</c> sets <c>pending</c>, which unsets the other members of its <c>oneof</c>
    /// before the value is evaluated, so a guard on one of those says nothing about it any more.
    /// </para>
    /// <para>
    /// The value is checked against the element type as an argument is checked against its
    /// parameter, under the same codes, because that is how it is written.
    /// </para>
    /// </remarks>
    private IrStatement BindAppend(
        InvocationExpression invocation,
        MemberAccessExpression callee,
        SourceSpan span,
        Scope scope,
        MethodContext context)
    {
        var collection = BindPlace(callee.Receiver, scope, context);
        MarkWritten(AssignedNameOf(callee.Receiver));

        var element = (collection.Type as RepeatedType)?.ElementType;
        var reached = AfterReaching(callee.Receiver, scope, context);
        var arguments = invocation.Arguments
            .Select((argument, index) => BindExpression(argument, scope, reached, index == 0 ? element : null))
            .ToList();

        // A place that failed to bind has said why where it failed.
        if (element is null)
        {
            return new IrExpressionStatement(new IrUncallableInvocation(collection, arguments, invocation.Span), span);
        }

        if (arguments.Count != 1)
        {
            _diagnostics.Report(
                DiagnosticCodes.WrongNumberOfArguments,
                $"'{IrAppend.MethodName}' takes 1 argument, the element it adds, but {arguments.Count} were supplied.",
                invocation.Span,
                "Append one element at a time (spec 14.1).");
            return new IrExpressionStatement(new IrUncallableInvocation(collection, arguments, invocation.Span), span);
        }

        var value = arguments[0];
        if (value.Type is not ErrorType && element is not ErrorType && !TypesMatch(element, value.Type))
        {
            _diagnostics.Report(
                DiagnosticCodes.ArgumentTypeMismatch,
                $"Cannot append a value of type '{value.Type.DisplayName}' to {Spelled(collection)}, whose "
                + $"elements are '{element.DisplayName}'.",
                invocation.Arguments[0].Span,
                element is ScalarType { IsNumeric: true } && value.Type is ScalarType { IsNumeric: true }
                    ? "ProtoCross does not apply implicit numeric conversions."
                    : $"Append a value of type '{element.DisplayName}', or append to a field whose elements are "
                        + $"'{value.Type.DisplayName}'.");
        }

        CheckAppend(collection, span, context);
        return new IrAppend(collection, value, callee.Name.Span, span);
    }

    /// <summary>
    /// Everything that can refuse an append here: a place the method may not change, and one holding a
    /// field a loop is traversing.
    /// </summary>
    private void CheckAppend(IrExpression collection, SourceSpan span, MethodContext context)
        => CheckCollectionChange(collection, Appending(collection), span, context);

    /// <summary>
    /// Refuses an append that is not a statement of its own: one inside an expression, or one to a value
    /// nothing holds, which the statement could not trace to a place.
    /// </summary>
    /// <remarks>
    /// An append has no value and changes what it adds to, so it is a statement as a call to a
    /// <c>mut fn</c> is (spec 18), and is refused under the same code. A value nothing holds is refused
    /// as any change to one is, wherever the append is written.
    /// </remarks>
    private void RefuseAppend(IrExpression collection, InvocationExpression invocation, MethodContext context)
    {
        if (!IrMutation.IsPlace(collection))
        {
            ReportIfReadOnly(collection, Appending(collection), invocation.Span, context);
            return;
        }

        _diagnostics.Report(
            DiagnosticCodes.MutatingCallInsideAnExpression,
            $"'{IrAppend.MethodName}' changes {Spelled(collection)} and has no value, so it has to stand on its own.",
            invocation.Span,
            $"Write it as a statement of its own: '{Unquoted(collection)}.{IrAppend.MethodName}(…);' (spec 14.1).");
    }

    /// <summary>An append to <paramref name="collection"/>, as the start of a sentence saying what is refused.</summary>
    private static string Appending(IrExpression collection) => $"This appends to {Spelled(collection)}";

    // ------- the loop rule

    /// <summary>
    /// Reports <c>PC0096</c> when changing <paramref name="changed"/> could change a repeated field an
    /// enclosing <c>for</c> is traversing (spec 14.1).
    /// </summary>
    /// <param name="changed">
    /// Each place the change replaces or may change: an assigned field and its <c>oneof</c> siblings,
    /// a reassigned local, or the receiver of a mutating call.
    /// </param>
    /// <remarks>
    /// <para>
    /// While a loop traverses a field, nothing may change that field's membership, order or identity.
    /// A change to a place that holds the field might, so it is refused whether or not it would: a
    /// mutating call on the receiver could append to the field, and assigning the message that holds
    /// it replaces it. Whether a method does is a question about its body, and an answer that changed
    /// whenever the body did would break a loop somewhere else. Relaxing this later breaks nothing.
    /// </para>
    /// <para>
    /// A change inside the element is allowed: the field still holds the same elements, in the same
    /// order. Two bindings over one field have one key (<see cref="StorageOf"/>), so a change to one
    /// is checked against the other's fields as though it were the same element, which it may be.
    /// </para>
    /// </remarks>
    private void ReportIfTraversalChanges(
        IEnumerable<IrExpression> changed,
        string change,
        SourceSpan span,
        MethodContext context)
    {
        if (TraversalChangedBy(changed, context) is not { } traversal)
        {
            return;
        }

        _diagnostics.Report(
            DiagnosticCodes.TraversedFieldChanged,
            $"{change}, and a 'for' around it is traversing {Spelled(traversal.Collection)}, which "
            + "that could change.",
            span,
            "A loop may change the element it is given, but nothing that could add to, remove from, "
            + "reorder or replace what it traverses. Make the change after the loop (spec 14.1).");
    }

    /// <summary>
    /// The loop around here traversing something a change to one of <paramref name="changed"/> could change, or null
    /// where none is: what <see cref="ReportIfTraversalChanges"/> refuses a change for.
    /// </summary>
    private Traversal? TraversalChangedBy(IEnumerable<IrExpression> changed, MethodContext context)
        => changed
            .Select(StorageOf)
            .OfType<string>()
            .SelectMany(storage => context.Traversing.Where(traversal => Holds(storage, traversal.Storage)))
            .FirstOrDefault();

    /// <summary>What a store into <paramref name="place"/> changes, as the store's own check asks a loop around it.</summary>
    /// <remarks>
    /// Replacing an element changes the list or map it is in, as <see cref="CheckCollectionChange"/> asks, and assigning a
    /// field changes the field and what it unsets (<see cref="FieldsReplacedBy"/>).
    /// </remarks>
    private static IEnumerable<IrExpression> PlacesAStoreChanges(IrExpression place) => place switch
    {
        IrListElement element => PlacesChangedIn(element.List),
        IrMapElement element => PlacesChangedIn(element.Map),
        IrFieldAccess field => FieldsReplacedBy(field),
        _ => [place],
    };

    /// <summary>A repeated field a <c>for</c> is traversing, which nothing inside the loop may change.</summary>
    /// <param name="Storage">Its key (<see cref="StorageOf"/>).</param>
    /// <param name="Collection">The field, as the loop's header wrote it.</param>
    private sealed record Traversal(string Storage, IrExpression Collection);

    /// <summary>
    /// <paramref name="context"/> for the body of a loop over <paramref name="collection"/>, with the
    /// field added to those being traversed when it is one the method could change.
    /// </summary>
    /// <remarks>
    /// A field the method cannot change needs no protecting: nothing inside the loop may change a
    /// parameter, and a temporary is the loop's alone.
    /// </remarks>
    private MethodContext Traversing(IrExpression collection, MethodContext context)
        => StorageOf(collection) is { } storage && ReadOnlyPartOf(collection, context) is null
            ? context with { Traversing = [.. context.Traversing, new Traversal(storage, collection)] }
            : context;

    // ------- what a change ends

    /// <summary>
    /// <paramref name="facts"/> without the ones a change anywhere inside <paramref name="statement"/>
    /// could end.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A guard proves something about the message it tested, and a change can make it false (#151,
    /// #13). Assigning a local gives it another message, and ends every fact reached through it, however
    /// deep: <c>c = b;</c> ends <c>c.inner</c> and <c>c.inner.stamp</c> alike. Assigning a field ends
    /// what was shown inside the field, since the message there is a new one, and what was shown about
    /// the other members of its <c>oneof</c>, which the assignment unsets. A call to a <c>mut fn</c>
    /// ends everything shown inside its receiver, since it may assign any of it. Nothing ends a fact
    /// about a field becoming set, because nothing in the language unsets a field but a <c>oneof</c>
    /// sibling, and that one is ended here.
    /// </para>
    /// <para>
    /// Asked of the syntax, and of the whole statement rather than of each branch's IR. A loop has
    /// to ask before its body is bound, because the body is bound once and stands for every pass,
    /// and at that point there is no IR to ask. A change in a branch that returns counts too, although
    /// nothing after the statement can see it. That costs a guard the author writes again, never a read
    /// the analysis lets through, which is the trade <see cref="PresenceFacts"/> makes for a condition
    /// it does not recognise.
    /// </para>
    /// <para>
    /// <see cref="SyntaxWalk"/> finds the changes rather than a recursion here, because it is the one
    /// place that says what each node holds, and a test holds it to the records. A statement kind
    /// added later is searched without anyone remembering this method, and a statement it missed would
    /// reopen #151 without a single test noticing.
    /// </para>
    /// <para>
    /// A change through a loop binding ends the same facts about every loop binding, because two
    /// bindings may be on one element. So does a change this cannot trace to a place, such as one
    /// through a local declared inside the statement, which may be a binding of a loop inside it.
    /// Nothing ends a fact about a parameter, which nothing may change.
    /// </para>
    /// </remarks>
    private IReadOnlySet<string> ForgetChangedIn(
        Statement statement,
        Scope scope,
        MethodContext context,
        IReadOnlySet<string> facts)
    {
        // Most methods prove nothing, and then there is nothing to forget and no reason to walk.
        if (facts.Count == 0)
        {
            return facts;
        }

        var ended = SyntaxWalk.DescendantsAndSelf(statement)
            .SelectMany(node => FactsEndedBy(node, scope, context).Select(end => end with { Cause = ChangeAt(node) }))
            .ToList();

        return Without(facts, ended);
    }

    /// <summary><paramref name="facts"/> without the ones <paramref name="ended"/> ends, each recorded with what ended it.</summary>
    private IReadOnlySet<string> Without(IReadOnlySet<string> facts, IReadOnlyCollection<EndedFacts> ended)
    {
        if (ended.Count == 0)
        {
            return facts;
        }

        var kept = new HashSet<string>(StringComparer.Ordinal);
        foreach (var fact in facts)
        {
            if (ended.FirstOrDefault(end => end.Ends(fact)) is { } end)
            {
                _factsEnded.Add(new EndedFact(fact, end.Cause));
            }
            else
            {
                kept.Add(fact);
            }
        }

        return kept;
    }

    /// <summary>A fact a change ended, and the change, as a sentence's subject names it, which a diagnostic may cite.</summary>
    private sealed record EndedFact(string Fact, ChangeSite? Cause);

    /// <summary>A change that ended a fact: what it is, as a sentence's subject, and where it is.</summary>
    private sealed record ChangeSite(string Described, SourceSpan Span);

    /// <summary>
    /// Every fact ended in the method or test being bound, in the order each ended, for a diagnostic that has to say
    /// why a fact it needed is not there. Cleared as each body begins.
    /// </summary>
    /// <remarks>
    /// Kept beside the facts rather than in <see cref="MethodContext"/>, because it answers nothing the analysis asks,
    /// only what a diagnostic says, and threading it through every place facts flow would change each of them for a
    /// sentence. A fact ended in a branch the read is not in is recorded too, which the diagnostic weighs by position.
    /// </remarks>
    private readonly List<EndedFact> _factsEnded = [];

    /// <summary>The change <paramref name="node"/> is, as the subject of a sentence saying what it ended.</summary>
    private static ChangeSite? ChangeAt(SyntaxNode node) => node switch
    {
        AssignmentStatement or CompoundAssignmentStatement => new($"the assignment on line {node.Span.Start.Line}", node.Span),
        InvocationExpression => new($"the call on line {node.Span.Start.Line}", node.Span),
        _ => null,
    };

    /// <summary>
    /// <paramref name="context"/> as it stands once an assignment has reached <paramref name="target"/>,
    /// which is where its value is evaluated.
    /// </summary>
    /// <remarks>
    /// <para>
    /// An assignment reaches its target before it evaluates its value (spec 9.3, 18), and reaching it
    /// sets every message it writes through, which unsets the other members of each one's
    /// <c>oneof</c>. So <c>pending.cents = disputed.cents;</c> has unset <c>disputed</c> by the time it
    /// reads it, and a guard before the statement no longer says anything about it. Ending those facts
    /// only after the statement, with everything else it changes, let that read through.
    /// </para>
    /// <para>
    /// The field itself is set after the value is evaluated, so what was shown about it and about the
    /// other members of its own <c>oneof</c> still holds while the value is: <c>pending = disputed;</c>
    /// reads the <c>disputed</c> a guard tested. A compound assignment needs no such step. It reads its
    /// target, so every message it writes through is guarded, and writing through one that is set sets
    /// nothing.
    /// </para>
    /// </remarks>
    private MethodContext AfterReaching(Expression target, Scope scope, MethodContext context)
    {
        if (context.Present.Count == 0 || TracePlace(target, scope, context) is not { IsReadOnly: false } trace)
        {
            return context;
        }

        var cause = new ChangeSite($"the assignment on line {target.Span.Start.Line}", target.Span);
        var reached = trace.Links.Count - 1;
        IEnumerable<EndedFacts> ended = trace.ListElementAt is { } list && list < reached
            ? [EndedFacts.Untraced, .. SiblingsUnsetThrough(trace, list)]
            : SiblingsUnsetThrough(trace, reached);
        return context with { Present = Without(context.Present, [.. ended.Select(end => end with { Cause = cause })]) };
    }

    /// <summary>
    /// <paramref name="context"/> as it stands once <paramref name="invocation"/> has returned, which is where what
    /// its <c>on_refused</c> clause gives or refuses with is evaluated.
    /// </summary>
    /// <remarks>
    /// A <c>mut fn</c> may change its receiver and then refuse, and the change stands (spec 16.3.1), so a guard before
    /// the call says nothing about what the clause reads: <c>settle() on_refused refuse pending.cents</c> reads a
    /// <c>pending</c> the call may have unset, and <c>empty() on_refused items[0]</c> a list it may have emptied.
    /// Ending those facts only after the statement, with everything else it changes, let both reads through, as it
    /// let an assignment's value read what reaching its target unset (<see cref="AfterReaching"/>).
    /// </remarks>
    private MethodContext AfterCalling(InvocationExpression invocation, Scope scope, MethodContext context)
    {
        if (context.Present.Count == 0)
        {
            return context;
        }

        var cause = ChangeAt(invocation);
        var ended = FactsEndedByCalling(invocation, scope, context).Select(end => end with { Cause = cause });
        return context with { Present = Without(context.Present, [.. ended]) };
    }

    private IEnumerable<EndedFacts> FactsEndedBy(SyntaxNode node, Scope scope, MethodContext context) => node switch
    {
        AssignmentStatement assignment => FactsEndedByAssigning(assignment.Target, scope, context),
        CompoundAssignmentStatement assignment => FactsEndedByAssigning(assignment.Target, scope, context),
        InvocationExpression invocation => FactsEndedByCalling(invocation, scope, context),
        _ => [],
    };

    private IEnumerable<EndedFacts> FactsEndedByAssigning(Expression target, Scope scope, MethodContext context)
    {
        if (target is NameExpression name && Resolve(name.Name.Text, scope, context) is { Local: { } local })
        {
            // A loop binding cannot be assigned (PC0034), so assigning one ends nothing.
            return IsLoopBinding(local) ? [] : [EndedFacts.Below(LocalPresenceRoot(local.Name), string.Empty)];
        }

        if (TracePlace(target, scope, context) is not { } trace)
        {
            return [EndedFacts.Untraced];
        }

        if (trace.IsReadOnly)
        {
            return [];
        }

        if (trace.ListElementAt is { } list)
        {
            return FactsEndedThroughAListElement(trace, list);
        }

        // Only a parameter is traced to its root alone, since a local was settled above, and nothing
        // may change a parameter.
        if (trace.Links.Count == 0)
        {
            return [];
        }

        // The field assigned holds a new message, and each link written through is set, which unsets
        // the other members of its oneof as surely as assigning the field does (FieldsReplacedBy).
        return [EndedFacts.Below(trace.Root, trace.Path), .. SiblingsUnsetThrough(trace, trace.Links.Count)];
    }

    /// <summary>
    /// The facts a change through <paramref name="trace"/>, which reaches an element of a list after its first
    /// <paramref name="list"/> links, ends: what each message on the way to the list unsets, and, where the change is
    /// made inside the element, what every loop's binding showed.
    /// </summary>
    /// <remarks>
    /// <para>
    /// An element at an index may be the one a binding is on, and which binding cannot be told from the syntax, so a
    /// change inside one ends what any binding showed, as a change this cannot trace does (<see cref="EndedFacts.Untraced"/>),
    /// though not what is shown about an integer one holds, which an element may be read by but no change reaches.
    /// Replacing the element itself ends nothing of a binding's: one that could be on it is refused, since replacing an
    /// element changes what the loop traverses (spec 14.1).
    /// </para>
    /// <para>
    /// Nothing ends what was shown about the list's count, since neither changes how many elements it holds.
    /// </para>
    /// </remarks>
    private static IEnumerable<EndedFacts> FactsEndedThroughAListElement(PlaceTrace trace, int list)
        => trace.Links.Count > list
            ? [EndedFacts.Untraced, .. SiblingsUnsetThrough(trace, list)]
            : SiblingsUnsetThrough(trace, list);

    /// <summary>
    /// The facts ended by setting the first <paramref name="count"/> links of <paramref name="trace"/>:
    /// those about every other member of each link's <c>oneof</c>.
    /// </summary>
    private static IEnumerable<EndedFacts> SiblingsUnsetThrough(PlaceTrace trace, int count)
        => trace.Links.Take(count).SelectMany((link, depth) => OneofSiblingsOf(link).Select(sibling =>
            EndedFacts.AtOrBelow(trace.Root, $"{trace.PathTo(depth)}{PresencePathSeparator}{sibling.Name}")));

    private IEnumerable<EndedFacts> FactsEndedByCalling(InvocationExpression invocation, Scope scope, MethodContext context)
    {
        // The method the call was bound to says whether it changes anything, whatever else shares its name.
        var target = _callTargets.GetValueOrDefault(invocation);
        if (target is { IsMutating: false })
        {
            return [];
        }

        switch (invocation.Callee)
        {
            case NameExpression name when context.ImplicitReceiver is { } receiver:
                return IsMutating(receiver, name.Name.Text) ? [EndedFacts.Below(ReceiverPresenceRoot, string.Empty)] : [];

            case MemberAccessExpression { Name.IsMissing: false } member:
            {
                var method = member.Name.Text;
                var traced = TracePlace(member.Receiver, scope, context);

                // An append changes no element already there, so it ends nothing a guard showed about
                // one. Each message it writes through is set, which unsets the other members of that
                // one's oneof, as an assignment's links do. A change to a map ends the same, and no
                // more: nothing a guard can show is reached through a map's element.
                if (IsAppendTo(method, traced) || IsMapUpdateOf(method, traced))
                {
                    return traced.IsReadOnly ? []
                        : traced.ListElementAt is { } list ? [EndedFacts.Untraced, .. SiblingsUnsetThrough(traced, list)]
                        : SiblingsUnsetThrough(traced, traced.Links.Count);
                }

                // A receiver this cannot trace may be a binding of a loop inside the statement, which is
                // out of scope from here, and may be on the element another binding's guard tested. So
                // an untraced call that could change anything ends what every binding showed, as an
                // untraced assignment does: an append, which may write through a oneof member, or a
                // call to a mut fn, which is any of that name where the call bound to none.
                if (traced is not { Message: { } message } trace)
                {
                    return method == IrAppend.MethodName
                        || MapMethods.Named(method) is { } changes && MapMethods.Changes(changes)
                        || target is { IsMutating: true }
                        || _methods.Any(entry => entry.Key.Method == method && entry.Value.IsMutating)
                            ? [EndedFacts.Untraced]
                            : [];
                }

                if (trace.IsReadOnly || !IsMutating(message, method))
                {
                    return [];
                }

                return trace.ListElementAt is { } element
                    ? [EndedFacts.Untraced, .. SiblingsUnsetThrough(trace, element)]
                    : [EndedFacts.Below(trace.Root, trace.Path)];
            }

            default:
                return [];
        }
    }

    /// <summary>Whether calling <paramref name="method"/> on the place <paramref name="trace"/> traced changes a map.</summary>
    private static bool IsMapUpdateOf(string method, [NotNullWhen(true)] PlaceTrace? trace)
        => trace is { HoldsAMap: not null } && MapMethods.Named(method) is { } update && MapMethods.Changes(update);

    private bool IsMutating(MessageDescriptor receiver, string method)
        => _methods.TryGetValue((receiver.FullName, method), out var signature) && signature.IsMutating;

    /// <summary>
    /// The presence key of the place <paramref name="expression"/> names, worked out from the syntax,
    /// or null when it names none that this can trace.
    /// </summary>
    /// <remarks>
    /// A bare name is resolved by <see cref="Resolve"/>, as the binder resolves it, so this traces the
    /// place the statement will be bound to.
    /// </remarks>
    private PlaceTrace? TracePlace(Expression expression, Scope scope, MethodContext context)
    {
        switch (expression)
        {
            case NameExpression name:
                return Resolve(name.Name.Text, scope, context) switch
                {
                    { Local: { } local } => new PlaceTrace(
                        IsLoopBinding(local) ? LoopPresenceRoot(local.Name) : LocalPresenceRoot(local.Name),
                        [],
                        (local.Type as MessageType)?.Descriptor)
                    {
                        HoldsAList = local.Type as RepeatedType,
                        HoldsAMap = local.Type as MapType,
                    },
                    { Parameter: { } parameter } => new PlaceTrace(
                        ParameterPresenceRoot(parameter.Name),
                        [],
                        (parameter.Type as MessageType)?.Descriptor)
                    {
                        HoldsAList = parameter.Type as RepeatedType,
                        HoldsAMap = parameter.Type as MapType,
                    },
                    { Field: { } field } => new PlaceTrace(ReceiverPresenceRoot, [], context.Receiver).Through(field),
                    _ => null,
                };

            case MemberAccessExpression { Name.IsMissing: false } member
                    when TracePlace(member.Receiver, scope, context) is { Message: { } message } trace
                    && MessageFields.Named(message, member.Name.Text) is { } field:
                return trace.Through(field);

            case IndexExpression index when TracePlace(index.Collection, scope, context) is { HoldsAMap: not null } trace:
                return trace.ThroughElement();

            case IndexExpression index when TracePlace(index.Collection, scope, context) is { HoldsAList: not null } trace:
                return trace.ThroughListElement();

            default:
                return null;
        }
    }

    /// <summary>A place traced from the syntax: its presence root, the fields after it, and what it holds.</summary>
    /// <param name="Links">The fields after the root, outermost first.</param>
    /// <param name="Message">The message the place holds, when it holds one a field can be read from.</param>
    private sealed record PlaceTrace(string Root, IReadOnlyList<FieldDescriptor> Links, MessageDescriptor? Message)
    {
        public bool IsReadOnly => Root.StartsWith(ParameterPresenceRootPrefix, StringComparison.Ordinal);

        /// <summary>Whether the place holds a repeated value, which an append may add to.</summary>
        public bool HoldsARepeatedValue => HoldsAList is not null;

        /// <summary>The list the place holds, whose elements may be written by index, or null when it holds none.</summary>
        public RepeatedType? HoldsAList { get; init; }

        /// <summary>
        /// How many of <see cref="Links"/> reach the list whose element the place is in, or null where it is in none.
        /// The first such, since every link after it is inside an element (<see cref="FactsEndedThroughAListElement"/>).
        /// </summary>
        public int? ListElementAt { get; init; }

        /// <summary>The map the place holds, which its methods may change, or null when it holds none.</summary>
        public MapType? HoldsAMap { get; init; }

        /// <summary>The fields after the root, each after a separator, as a presence key writes them: <c>.customer.card</c>.</summary>
        public string Path => PathTo(Links.Count);

        /// <summary>The path through the first <paramref name="count"/> links.</summary>
        public string PathTo(int count)
            => string.Concat(Links.Take(count).Select(link => $"{PresencePathSeparator}{link.Name}"));

        public PlaceTrace Through(FieldDescriptor field)
            => new(Root, [.. Links, field], IsSingularMessage(field) ? field.MessageType : null)
            {
                HoldsAList = field.IsRepeated && !field.IsMap ? (RepeatedType)TypeFactory.FromField(field) : null,
                HoldsAMap = field.IsMap ? (MapType)TypeFactory.FromField(field) : null,
                ListElementAt = ListElementAt,
            };

        /// <summary>
        /// The element of the map this place holds. It adds no link, because nothing a guard shows is
        /// ever about an element: one is reached only through a key, which no guard names.
        /// </summary>
        public PlaceTrace ThroughElement()
            => new(Root, Links, (HoldsAMap?.ValueType as MessageType)?.Descriptor) { ListElementAt = ListElementAt };

        /// <summary>
        /// The element at an index of the list this place holds. It adds no link, as a map's element does not: no
        /// guard shows anything about an element, which is reached only through an index.
        /// </summary>
        public PlaceTrace ThroughListElement()
            => new(Root, Links, (HoldsAList?.ElementType as MessageType)?.Descriptor) { ListElementAt = ListElementAt ?? Links.Count };
    }

    /// <summary>The facts one change ends.</summary>
    /// <param name="Root">
    /// The presence root they are reached from, or null for every loop binding's. A change through
    /// one binding is a change through any other that may be on the same element.
    /// </param>
    /// <param name="Path">The fields after the root, as <see cref="PlaceTrace.Path"/> writes them.</param>
    /// <param name="Itself">
    /// Whether the fact about the path itself ends too, as it does for a <c>oneof</c> sibling the
    /// change unsets, and not only the facts below it.
    /// </param>
    private sealed record EndedFacts(string? Root, string Path, bool Itself)
    {
        /// <summary>The change that ends them, where one is known, for a diagnostic to cite.</summary>
        public ChangeSite? Cause { get; init; }

        /// <summary>
        /// Every fact a change this could not trace might end: anything reached through any loop binding, though not
        /// what is shown about an integer one holds, which no change reaches.
        /// </summary>
        public static EndedFacts Untraced { get; } = new(null, string.Empty, false);

        public static EndedFacts Below(string root, string path) => new(AnyBindingFor(root), path, false);

        public static EndedFacts AtOrBelow(string root, string path) => new(AnyBindingFor(root), path, true);

        public bool Ends(string fact)
        {
            // Every fact is a root and at least one field, since a guard tests a field.
            var separator = fact.IndexOf(PresencePathSeparator, StringComparison.Ordinal);
            var root = fact[..separator];
            var rest = fact[separator..];

            // A binding is never assigned (PC0034), so no change through any binding's message ends what is shown about
            // the integer a binding holds: a write inside a list's element changes no index that element is read by.
            var sameRoot = Root is null ? IsLoopPresenceRoot(root) && !IsAboutAnIndexItself(rest) : Root == root;

            return sameRoot
                && (rest.StartsWith(Path + PresencePathSeparator, StringComparison.Ordinal) || (Itself && rest == Path));
        }

        private static string? AnyBindingFor(string root) => IsLoopPresenceRoot(root) ? null : root;
    }
}
