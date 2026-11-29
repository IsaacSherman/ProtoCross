using ProtoCross.Diagnostics;

namespace ProtoCross.Syntax;

public abstract record SyntaxNode(SourceSpan Span);

public sealed record CompilationUnit(
    IReadOnlyList<ImportDeclaration> Imports,
    IReadOnlyList<ExtendDeclaration> Extends,
    IReadOnlyList<TestDeclaration> Tests,
    SourceSpan Span) : SyntaxNode(Span)
{
    /// <summary>The source's <c>factory</c> blocks, in the order they are written (spec 16.3).</summary>
    /// <remarks>
    /// Init-only beside the positional members, as <see cref="MethodDeclaration.IsMutating"/> is, so
    /// every existing construction of a unit stays valid and describes a source with no factory, which
    /// every source was before #83.
    /// </remarks>
    public IReadOnlyList<FactoryDeclaration> Factories { get; init; } = [];

    /// <summary>
    /// The <c>helper fn</c> declarations written at the top level, in the order they are written: the
    /// project's helpers, which belong to no message (spec 16.4).
    /// </summary>
    /// <remarks>
    /// A method declaration like any other, because a helper is written exactly as a factory's is, and
    /// where it is written is what makes it one or the other. Init-only for the reason
    /// <see cref="Factories"/> gives, so every existing construction of a unit declares none.
    /// </remarks>
    public IReadOnlyList<MethodDeclaration> Helpers { get; init; } = [];
}

/// <summary>An <c>import proto "path.proto";</c> declaration (spec 5.2).</summary>
/// <param name="PathIsMissing">
/// Whether the path was never written, which is not the same as an empty one. The distinction
/// <see cref="SyntaxName"/> draws for names, for the same reason: a path that is absent has been
/// reported as a syntax error already, and looking for a schema called the empty string reports the
/// one mistake a second time.
/// </param>
public sealed record ImportDeclaration(
    string Path,
    SourceSpan Span,
    bool PathIsMissing = false) : SyntaxNode(Span);

/// <summary>An <c>extend MessageName { ... }</c> block (spec 16.1).</summary>
public sealed record ExtendDeclaration(
    SyntaxName MessageName,
    IReadOnlyList<MethodDeclaration> Methods,
    SourceSpan Span) : SyntaxNode(Span);

/// <summary>A <c>factory MessageName { ... }</c> block: the methods that build that message (spec 16.3).</summary>
/// <remarks>
/// A record of its own rather than an <see cref="ExtendDeclaration"/> with a flag, because the two
/// differ in what their methods are given: an extend block's methods are called on a message, and a
/// factory's are called on nothing. Everything that reads a declaration has to ask which it holds, and
/// a type answers that where a flag can be forgotten.
/// </remarks>
/// <param name="Keyword">
/// The <c>factory</c> word, which is what names the block: it declares no type, so a reference to it
/// is that word, written after the message, and navigating to it selects this one.
/// </param>
public sealed record FactoryDeclaration(
    SyntaxName Keyword,
    SyntaxName MessageName,
    IReadOnlyList<MethodDeclaration> Methods,
    SourceSpan Span) : SyntaxNode(Span);

public sealed record MethodDeclaration(
    SyntaxName Name,
    IReadOnlyList<ParameterDeclaration> Parameters,
    TypeReference? ReturnType,
    BlockStatement Body,
    SourceSpan Span) : SyntaxNode(Span)
{
    /// <summary>Whether the declaration begins <c>mut fn</c>, so the method may change its receiver (spec 18).</summary>
    /// <remarks>
    /// Init-only beside the positional members, as <see cref="BlockStatement.IsClosed"/> is, so every
    /// existing construction of a declaration stays valid and means a method that changes nothing,
    /// which is what every method was before.
    /// </remarks>
    public bool IsMutating { get; init; }

    /// <summary>
    /// Whether the declaration begins <c>helper fn</c>: in a factory, a member only that factory may call
    /// (spec 16.3), and at the top level, one of the project's helpers (spec 16.4).
    /// </summary>
    /// <remarks>Init-only beside the positional members for the reason <see cref="IsMutating"/> gives.</remarks>
    public bool IsHelper { get; init; }

    /// <summary>
    /// What the method may refuse with, written after its return type as <c>refuses T</c>, or null for a
    /// method that cannot refuse (spec 16.3).
    /// </summary>
    /// <remarks>Init-only beside the positional members for the reason <see cref="IsMutating"/> gives.</remarks>
    public TypeReference? Refusal { get; init; }
}

public sealed record ParameterDeclaration(SyntaxName Name, TypeReference Type, SourceSpan Span) : SyntaxNode(Span);

/// <summary>
/// A syntactic type reference. Names are resolved later against protobuf descriptors, since
/// spec 8.1 defines the ProtoCross type universe as exactly the protobuf type universe.
/// </summary>
public sealed record TypeReference(SyntaxName Name, SourceSpan Span) : SyntaxNode(Span)
{
    /// <summary>
    /// The <c>repeated</c> of <c>repeated double</c>, where the reference names a list of what
    /// <see cref="Name"/> names, or null where it names that type itself (spec 8.1).
    /// </summary>
    /// <remarks>
    /// A span beside the element's name rather than a reference to an element type, because lists do
    /// not nest: <c>repeated repeated double</c> is refused as it is parsed, so the element is always
    /// a name. Init-only, so the references that name a type itself are built as they always were.
    /// </remarks>
    public SourceSpan? RepeatedWord { get; init; }

    /// <summary>Whether the reference names a list, <c>repeated T</c>.</summary>
    public bool IsRepeated => RepeatedWord is not null;
}

/// <summary>
/// The <c>Invoice.total_cents</c> of a test declaration: which message, and which of its methods.
/// </summary>
/// <remarks>
/// <para>
/// One name for both halves is what this was until a reference index had to say which of the two a
/// position is on. Go-to-definition on <c>Invoice</c> should reach the message and on
/// <c>total_cents</c> the method, and a single range covering both can only ever answer for one of
/// them. The split is at the last dot, which is the rule the binder was applying to the joined
/// string; doing it here is what gives each half a range of its own.
/// </para>
/// <para>
/// <b>Which half is missing says what went wrong</b>, and the binder reads it that way rather than
/// re-examining the text. A target with no dot has named a method and no receiver, so its receiver
/// is the empty point before it and <c>PC0057</c> follows. A target the parser could not finish --
/// <c>Invoice.</c> -- has a receiver and no method, and the identifier that is missing has already
/// been reported where it is missing, so the binder says nothing further. A target that was never
/// written at all is missing on both halves.
/// </para>
/// </remarks>
public sealed record TestTarget(SyntaxName Receiver, SyntaxName Method, SourceSpan Span) : SyntaxNode(Span)
{
    /// <summary>
    /// The <c>factory</c> of <c>Invoice.factory.create</c>, when the target is a factory's method;
    /// null for a method an extend block declares (spec 25.3).
    /// </summary>
    /// <remarks>
    /// <para>
    /// The word is kept apart from <see cref="Receiver"/>, which then names the message alone, so that
    /// each of the three has a range of its own to navigate from, as the two halves already do.
    /// </para>
    /// <para>
    /// The parser sets it wherever <c>factory</c> is the segment before the method, because a test of a
    /// factory method has no receiver to declare and the parser is what asks for one. It cannot know
    /// whether the message has a factory, or instead a nested type named <c>factory</c> with methods
    /// of its own; the binder settles that, and a target that turns out to be the nested type's is
    /// bound as one, receiver and all.
    /// </para>
    /// <para>Init-only, so every existing construction of a target stays valid and names an extend method.</para>
    /// </remarks>
    public SyntaxName? Factory { get; init; }

    /// <summary>
    /// Whether the target is one name, <c>test clamp</c>, which names a top-level helper (spec 25.3).
    /// </summary>
    /// <remarks>
    /// A helper belongs to no message, so its test has no receiver to declare, and the parser is what asks
    /// for one. Whether a helper has the name is the binder's to say.
    /// </remarks>
    public bool IsOneName => Receiver.IsMissing && !Method.IsMissing;
}

/// <param name="Receiver">
/// The fixture the method is called on. A test that writes none holds an empty one at the point one
/// would be typed, which says so (<see cref="TestReceiverFixture.IsWritten"/>): a test of an extend
/// method that leaves it out has been reported, and a test of a factory's method has nothing to call
/// its method on and leaves it out as it should (spec 25.3).
/// </param>
public sealed record TestDeclaration(
    TestTarget Target,
    string Name,
    TestReceiverFixture Receiver,
    IReadOnlyList<TestArgumentDeclaration> Arguments,
    TestExpectation Expectation,
    SourceSpan Span) : SyntaxNode(Span);

/// <summary>A test's <c>receiver { ... }</c> block: the fields of the message the method is called on.</summary>
/// <remarks>
/// Its body is a message literal's field list, written the way a literal writes it (spec 25.3), so a
/// fixture and a literal are one spelling of one idea. The type is the one the test's target names,
/// which is why the block does not say <c>new T</c> itself.
/// </remarks>
public sealed record TestReceiverFixture(
    IReadOnlyList<FieldInitializer> Fields,
    SourceSpan Span) : SyntaxNode(Span)
{
    /// <summary>
    /// Whether the author wrote this fixture, rather than the parser standing it in for one that is not
    /// there.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A test of a factory's method declares no fixture, and one that declares one anyway is refused
    /// (spec 25.3). Only the binder knows which method a test targets, so it is the one that asks, and the
    /// stand-in is what a test that wrote none holds. An empty <c>receiver { }</c> has no fields either, so
    /// the fields cannot answer.
    /// </para>
    /// <para>Init-only with a default of true, so every existing construction of a fixture is one that was written.</para>
    /// </remarks>
    public bool IsWritten { get; init; } = true;
}

/// <summary>One field of a message literal or a fixture: <c>name: value</c> (spec 13.2).</summary>
/// <remarks>
/// The value is any expression the field's type accepts: a scalar expression, a
/// <see cref="MessageLiteralExpression"/> for a message field, or a <see cref="ListExpression"/>
/// for a repeated one. Which of those it may be is the binder's question, because only the field's
/// descriptor can answer it.
/// </remarks>
public sealed record FieldInitializer(SyntaxName Name, Expression Value, SourceSpan Span) : SyntaxNode(Span);

public sealed record TestArgumentDeclaration(SyntaxName Name, Expression Value, SourceSpan Span) : SyntaxNode(Span);

public abstract record TestExpectation(SourceSpan Span) : SyntaxNode(Span);

public sealed record TestReturnExpectation(Expression Value, SourceSpan Span) : TestExpectation(Span);

public sealed record TestFailExpectation(SourceSpan Span) : TestExpectation(Span);

/// <summary><c>expect refuse value;</c>: the method refuses, with that value (spec 25.3).</summary>
public sealed record TestRefusalExpectation(Expression Value, SourceSpan Span) : TestExpectation(Span);

public abstract record Statement(SourceSpan Span) : SyntaxNode(Span);

public sealed record BlockStatement(IReadOnlyList<Statement> Statements, SourceSpan Span) : Statement(Span)
{
    /// <summary>Whether the parser found the brace that closes this block.</summary>
    /// <remarks>
    /// <para>
    /// Only the parser can answer it, and only it holds the token that says so, so it is recorded
    /// here rather than inferred later. The inference that suggests itself -- a block whose span
    /// ends where the file ends was never closed -- is wrong for the case that matters most: a file
    /// being typed into ends mid-construct, and the last thing before the hole is very often a
    /// block that <em>was</em> closed. Its brace is then the final character of the file and the
    /// inference calls it open.
    /// </para>
    /// <para>
    /// What turns on it is where a block's names stop. A span is half-open, so its end is one past
    /// the closing brace and already outside; a block nothing closed ends at the point the author is
    /// typing at, which is inside. See <see cref="Symbols.ScopeEntry.LastOffsetInside"/>.
    /// </para>
    /// <para>
    /// Init-only and true by default, so every existing construction stays valid and a block built
    /// by hand is a whole one. A parser is the only thing that can have found a brace missing.
    /// </para>
    /// </remarks>
    public bool IsClosed { get; init; } = true;
}

public sealed record VariableDeclarationStatement(
    SyntaxName Name,
    TypeReference? DeclaredType,
    Expression Initializer,
    SourceSpan Span) : Statement(Span);

public sealed record ReturnStatement(Expression? Value, SourceSpan Span) : Statement(Span);

/// <summary><c>refuse value;</c>: ends a factory's method with its refusal rather than its message (spec 16.3).</summary>
public sealed record RefuseStatement(Expression Value, SourceSpan Span) : Statement(Span);

public sealed record ForInStatement(
    SyntaxName VariableName,
    Expression Collection,
    BlockStatement Body,
    SourceSpan Span) : Statement(Span);

/// <summary>
/// An <c>if</c> statement (spec 15.1). The condition is not parenthesized and the branches are
/// always braced. <paramref name="Else"/> is either a <see cref="BlockStatement"/> or a nested
/// <see cref="IfStatement"/>; the latter is how <c>else if</c> chains are represented.
/// </summary>
public sealed record IfStatement(
    Expression Condition,
    BlockStatement Then,
    Statement? Else,
    SourceSpan Span) : Statement(Span);

/// <summary>A <c>while</c> loop (spec 15.2).</summary>
public sealed record WhileStatement(
    Expression Condition,
    BlockStatement Body,
    SourceSpan Span) : Statement(Span);

/// <summary>
/// A <c>switch</c> (spec 15.3): an integer or an enum, and the arms it chooses between in the order
/// they were written.
/// </summary>
/// <remarks>
/// The subject is unparenthesized, as an <c>if</c> condition is, and is ended by the brace that opens
/// the arms for the same reason (see <see cref="Parser"/>). A default arm out of place is still an arm
/// here, in the place it was written, so that the binder can say where it should have gone.
/// </remarks>
/// <param name="Keyword">
/// Where <c>switch</c> was written, which is what a diagnostic about the switch as a whole points at.
/// </param>
public sealed record SwitchStatement(
    SourceSpan Keyword,
    Expression Subject,
    IReadOnlyList<SwitchArm> Arms,
    SourceSpan Span) : Statement(Span)
{
    /// <summary>Whether the parser found the brace that closes the arms.</summary>
    /// <remarks>
    /// What <see cref="BlockStatement.IsClosed"/> is to a block, and for the same reason: a caret at
    /// the end of a switch nothing closed is still between its arms, where only another arm can
    /// begin, and one after a closing brace is past it, where any statement can.
    /// </remarks>
    public bool IsClosed { get; init; } = true;

    /// <summary>Where the brace that opens the arms was written, or null where it is missing.</summary>
    /// <remarks>
    /// Arms begin after it, and nowhere before it. The subject's end is not that place: a caret in the
    /// space between the subject and the brace is in neither, and one after a subject with no brace yet
    /// is still writing the subject.
    /// </remarks>
    public SourceSpan? OpenBrace { get; init; }

    /// <summary>Whether everything between the braces was an arm, so the parser stepped over nothing.</summary>
    public bool HoldsOnlyArms { get; init; } = true;

    /// <summary>
    /// Whether the parser read the switch as written up to its closing brace: its opening brace was
    /// there, and everything between the braces was an arm.
    /// </summary>
    /// <remarks>
    /// A switch missing its opening brace, or holding anything but arms, is one still being written:
    /// the author is typing what the parser could not read yet. The parser has said so, and the binder
    /// does not say as well that the switch lists no case, as it says nothing more about a statement
    /// whose semicolon is missing. Whether the closing brace was found is <see cref="IsClosed"/>.
    /// </remarks>
    public bool IsWellFormed => OpenBrace is not null && HoldsOnlyArms;
}

/// <summary>One arm of a <c>switch</c>: <c>case A, B { ... }</c>, or <c>default { ... }</c>.</summary>
/// <param name="Keyword">
/// Where its <c>case</c> or <c>default</c> was written, which is what a diagnostic about the arm as a
/// whole points at rather than underlining all of it.
/// </param>
/// <param name="Values">
/// The values a <c>case</c> lists, in order, or none for the <c>default</c> arm. A <c>case</c> always
/// lists at least one: where the parser found none it holds an <see cref="ErrorExpression"/> at the
/// point the value would go, so an arm listing nothing is the default arm and nothing else.
/// </param>
/// <remarks>
/// Every arm is braced and none falls into the next (spec 15.3), so an arm is a list and a block
/// rather than a run of labels and the statements after them.
/// </remarks>
public sealed record SwitchArm(
    SourceSpan Keyword,
    IReadOnlyList<Expression> Values,
    BlockStatement Body,
    SourceSpan Span) : SyntaxNode(Span)
{
    /// <summary>Whether this is the <c>default</c> arm, which runs when no <c>case</c> lists the value.</summary>
    public bool IsDefault => Values.Count == 0;
}

public sealed record BreakStatement(SourceSpan Span) : Statement(Span);

public sealed record ContinueStatement(SourceSpan Span) : Statement(Span);

public sealed record AssignmentStatement(Expression Target, Expression Value, SourceSpan Span) : Statement(Span);

/// <summary>
/// A compound assignment, <c>x op= y</c>, which stores <c>x op y</c> in <c>x</c> (spec 9.2).
/// <paramref name="OnZero"/> is the <c>on_zero</c> clause of an integer <c>/=</c> or <c>%=</c>, which
/// follows the divisor as it does after <c>/</c>.
/// </summary>
/// <remarks>
/// A statement of its own rather than an <see cref="AssignmentStatement"/> whose value the parser
/// builds as a <see cref="BinaryExpression"/>, because that tree would hold the target twice, once as
/// something written to and once as something read, where the author wrote it once. The syntax tree
/// says what was written; the binder is where it becomes the long form.
/// </remarks>
public sealed record CompoundAssignmentStatement(
    Expression Target,
    BinaryOperatorKind Operator,
    Expression Value,
    SourceSpan Span,
    OnZeroClause? OnZero = null) : Statement(Span);

public sealed record ExpressionStatement(Expression Expression, SourceSpan Span) : Statement(Span)
{
    /// <summary>Whether the semicolon that ends the statement was written, rather than found missing.</summary>
    /// <remarks>
    /// <para>
    /// A statement nothing ended is one still being typed: <c>total</c>, on its way to
    /// <c>total += 1;</c>, is an expression statement until the operator arrives. The parser has said
    /// the semicolon is missing, and the binder does not say as well that a bare name is not a call
    /// (spec 7.1), because that is the same unfinished statement reported twice on every keystroke.
    /// </para>
    /// <para>
    /// Init-only and true by default, as <see cref="BlockStatement.IsClosed"/> is, so every existing
    /// construction stays valid. A parser is the only thing that can have found the semicolon missing.
    /// </para>
    /// </remarks>
    public bool IsTerminated { get; init; } = true;
}

public abstract record Expression(SourceSpan Span) : SyntaxNode(Span);

/// <summary>A bare identifier: a local, a parameter, or an implicit field of the receiver.</summary>
public sealed record NameExpression(SyntaxName Name, SourceSpan Span) : Expression(Span);

/// <summary>A field or method reached through a value: <c>customer.email</c>.</summary>
/// <remarks>
/// <c>Name.IsMissing</c> is the shape of a caret waiting for a completion list -- the author typed
/// the dot and stopped. It is a node rather than an absence precisely so that a consumer can ask
/// what the receiver is and get an answer, and <c>Name.Span</c> is the empty range where the member
/// name would go. See <see cref="SyntaxName"/>.
/// </remarks>
public sealed record MemberAccessExpression(Expression Receiver, SyntaxName Name, SourceSpan Span) : Expression(Span);

/// <summary>The word <c>_pCrossMath</c>, which qualifies a call to one of the math functions (spec 10.5).</summary>
/// <remarks>
/// <para>
/// A node of its own rather than a name, because it is a reserved word and names nothing a scope could hold. The
/// parser reads it wherever a value may begin and leaves the dot and the call after it to the postfix rules every
/// other receiver goes through, so <c>_pCrossMath.</c> with its name still being typed is the member access with a
/// missing name that completion already asks about after any other dot.
/// </para>
/// <para>
/// Only a call through it means anything. The binder reads <c>_pCrossMath.name(…)</c> as a math call, and refuses
/// the word anywhere else, alone or with a name it does not call.
/// </para>
/// </remarks>
public sealed record MathQualifierExpression(SourceSpan Span) : Expression(Span);

public sealed record InvocationExpression(
    Expression Callee,
    IReadOnlyList<Expression> Arguments,
    SourceSpan Span) : Expression(Span);

/// <summary>
/// A call with an <c>on_refused</c> clause, which says what a refusal from the method it calls makes of
/// the call (spec 16.3).
/// </summary>
/// <remarks>
/// A node around the call rather than a clause on it, as <see cref="IndexExpression.OnMissing"/> is on a
/// lookup, so that the call keeps the span it has always had. A call's diagnostics, its arguments
/// counted or its method not found, underline the call, and a call that took in its clause would
/// underline the fallback with them.
/// </remarks>
public sealed record OnRefusedExpression(InvocationExpression Call, OnRefusedClause Clause, SourceSpan Span)
    : Expression(Span);

/// <summary>
/// The <c>on_refused</c> clause of a call: a value to use when the method refuses, <c>fail</c>, which
/// terminates deterministically, or <c>refuse</c>, which ends the calling method with the same refusal or with
/// the value written after it (spec 16.3).
/// </summary>
/// <param name="Fallback">The replacement value, or null when the clause is <c>fail</c> or <c>refuse</c>.</param>
public sealed record OnRefusedClause(Expression? Fallback, SourceSpan Span) : SyntaxNode(Span)
{
    /// <summary>Whether the clause is <c>on_refused refuse</c>, which passes the refusal on.</summary>
    /// <remarks>Init-only, so a clause built without it is a fallback or <c>fail</c>, as one with only a fallback says.</remarks>
    public bool PassesItOn { get; init; }

    /// <summary>
    /// The value written after <c>refuse</c>, <c>on_refused refuse value</c>, which refuses with a value of the calling
    /// method's own, or null where the clause has none (spec 16.3.1).
    /// </summary>
    /// <remarks>
    /// After a call to a method a source declares, the value takes the place of the method's refusal. A list's try
    /// methods refuse with no type of their own, so nothing could be passed on from one, and the caller names what
    /// it refuses with, as <c>on_missing refuse value</c> does. Init-only, as <see cref="PassesItOn"/> is; a clause
    /// with a refusal does not pass one on.
    /// </remarks>
    public Expression? Refusal { get; init; }

    public bool IsFail => Fallback is null && !PassesItOn && Refusal is null;
}

public enum BinaryOperatorKind
{
    Add,
    Subtract,
    Multiply,
    Divide,
    Modulo,
    Equal,
    NotEqual,
    LessThan,
    LessThanOrEqual,
    GreaterThan,
    GreaterThanOrEqual,
    LogicalAnd,
    LogicalOr,
    BitwiseAnd,
    BitwiseOr,
    BitwiseXor,
    ShiftLeft,
    ShiftRight,
}

public enum UnaryOperatorKind
{
    Negate,
    LogicalNot,
    BitwiseNot,
}

/// <summary>
/// A binary operation. <paramref name="OnZero"/> carries the <c>on_zero</c> clause and is only ever
/// set for <c>/</c> and <c>%</c>.
/// </summary>
public sealed record BinaryExpression(
    BinaryOperatorKind Operator,
    Expression Left,
    Expression Right,
    SourceSpan Span,
    OnZeroClause? OnZero = null) : Expression(Span);

/// <summary>
/// The <c>on_zero</c> clause of an integer division: a fallback value, <c>fail</c>, which terminates
/// deterministically, or <c>refuse</c> and a value, which ends the method with that refusal (spec 16.3.1).
/// </summary>
/// <param name="Fallback">The replacement value, or null when the clause is <c>fail</c> or <c>refuse</c>.</param>
public sealed record OnZeroClause(Expression? Fallback, SourceSpan Span) : SyntaxNode(Span)
{
    /// <summary>The value written after <c>refuse</c>, or null where the clause is not <c>refuse</c>.</summary>
    /// <remarks>Init-only, so a clause built without it is a fallback or <c>fail</c>, as one with only a fallback says.</remarks>
    public Expression? Refusal { get; init; }

    /// <summary>The value the clause wrote, its fallback or its refusal, or null for <c>fail</c>.</summary>
    /// <remarks>
    /// A method rather than a property, so the record's own members hold each node once: what reflects over
    /// them, and the record's printing of them, would otherwise meet the value twice.
    /// </remarks>
    public Expression? WrittenValue() => Fallback ?? Refusal;

    public bool IsFail => WrittenValue() is null;
}

public sealed record UnaryExpression(
    UnaryOperatorKind Operator,
    Expression Operand,
    SourceSpan Span) : Expression(Span);

/// <summary>
/// A presence test, <c>has customer.email</c> (spec 8.4).
/// </summary>
/// <remarks>
/// Not a <see cref="UnaryExpression"/>, because its operand is not an expression in the usual
/// sense: <c>has</c> asks about a field rather than about a value, and reading the value is exactly
/// what it must not do. The binder enforces that the operand resolves to a field access.
/// </remarks>
public sealed record HasExpression(
    Expression Operand,
    SourceSpan Span) : Expression(Span);

/// <summary>
/// An explicit conversion, <c>x as int64</c> (spec 10.3), or between an enum and its number,
/// <c>n as OrderStatus</c> (spec 12). ProtoCross applies no implicit conversions, so this is the
/// only way an expression changes its type.
/// </summary>
/// <param name="OnUnknown">
/// What a conversion to an enum makes of a number the enum does not name, or null where nothing
/// is written.
/// </param>
public sealed record CastExpression(
    Expression Operand,
    TypeReference TargetType,
    SourceSpan Span,
    OnUnknownClause? OnUnknown = null) : Expression(Span);

/// <summary>
/// Whether an enum value is one its enum names, <c>status in OrderStatus</c> (spec 12.2).
/// </summary>
/// <remarks>
/// Not a <see cref="BinaryExpression"/>, because its right side is a type rather than a value: it
/// asks about the names a type declares, and a value written there would be a different question.
/// </remarks>
public sealed record EnumMembershipExpression(
    Expression Value,
    TypeReference EnumType,
    SourceSpan Span) : Expression(Span);

/// <summary>
/// The <c>on_unknown</c> clause of a conversion to an enum: a value to use instead of a number the
/// enum does not name, <c>fail</c>, which terminates deterministically (spec 12), or <c>refuse</c> and a
/// value, which ends the method with that refusal (spec 16.3.1).
/// </summary>
/// <param name="Fallback">The replacement value, or null when the clause is <c>fail</c> or <c>refuse</c>.</param>
public sealed record OnUnknownClause(Expression? Fallback, SourceSpan Span) : SyntaxNode(Span)
{
    /// <summary>The value written after <c>refuse</c>, or null where the clause is not <c>refuse</c>.</summary>
    /// <remarks>Init-only, so a clause built without it is a fallback or <c>fail</c>, as one with only a fallback says.</remarks>
    public Expression? Refusal { get; init; }

    /// <summary>The value the clause wrote, its fallback or its refusal, or null for <c>fail</c>.</summary>
    /// <remarks>
    /// A method rather than a property, so the record's own members hold each node once: what reflects over
    /// them, and the record's printing of them, would otherwise meet the value twice.
    /// </remarks>
    public Expression? WrittenValue() => Fallback ?? Refusal;

    public bool IsFail => WrittenValue() is null;
}

/// <summary>
/// <c>value in something</c> whose right side begins with a name: a key looked for in a map,
/// <c>sku in prices</c> (spec 14.2), or a value looked for among an enum's names,
/// <c>status in OrderStatus</c> (spec 12.2).
/// </summary>
/// <remarks>
/// <para>
/// One node for both, because the parser cannot tell them apart: <c>prices</c> and <c>OrderStatus</c>
/// are both a name. The binder settles it as it settles <c>Level.HIGH</c>: a dotted name whose first
/// part names a value is that value, and any other names a type. <see cref="EnumMembershipExpression"/>
/// is what a right side that cannot be a value still parses to, a scalar keyword or nothing at all,
/// so that what is said about those is what was always said.
/// </para>
/// <para>
/// The right side is an expression rather than a dotted name, so a map reached through a call or
/// another map is written as it is anywhere else.
/// </para>
/// </remarks>
public sealed record MembershipExpression(
    Expression Value,
    Expression Collection,
    SourceSpan Span) : Expression(Span);

/// <summary>
/// One element of a map, <c>prices[sku]</c> (spec 14.2): read with a clause saying what a missing key
/// gives, or written as a place.
/// </summary>
/// <param name="OnMissing">
/// What a read gives when the key is missing, or null where nothing is written. A read needs one, and
/// a place that is only written must not have one, which the binder says.
/// </param>
public sealed record IndexExpression(
    Expression Collection,
    Expression Key,
    SourceSpan Span,
    OnMissingClause? OnMissing = null) : Expression(Span)
{
    /// <summary>
    /// The <c>^</c> of <c>items[^1]</c>, where the index counts from the end of a list, or null where it counts from
    /// the start or looks up a map's key (spec 14.1).
    /// </summary>
    /// <remarks>Init-only beside the positional members, so every index built before it counts from the start.</remarks>
    public SourceSpan? FromEndMarker { get; init; }

    /// <summary>Whether the index counts from the end of the list, <c>items[^1]</c>.</summary>
    public bool IsFromEnd => FromEndMarker is not null;
}

/// <summary>
/// The <c>on_missing</c> clause of a map lookup: a value to use when the key is missing, <c>fail</c>,
/// which terminates deterministically (spec 14.2), or <c>refuse</c> and a value, which ends the method
/// with that refusal (spec 16.3.1).
/// </summary>
/// <param name="Fallback">The replacement value, or null when the clause is <c>fail</c> or <c>refuse</c>.</param>
public sealed record OnMissingClause(Expression? Fallback, SourceSpan Span) : SyntaxNode(Span)
{
    /// <summary>The value written after <c>refuse</c>, or null where the clause is not <c>refuse</c>.</summary>
    /// <remarks>Init-only, so a clause built without it is a fallback or <c>fail</c>, as one with only a fallback says.</remarks>
    public Expression? Refusal { get; init; }

    /// <summary>The value the clause wrote, its fallback or its refusal, or null for <c>fail</c>.</summary>
    /// <remarks>
    /// A method rather than a property, so the record's own members hold each node once: what reflects over
    /// them, and the record's printing of them, would otherwise meet the value twice.
    /// </remarks>
    public Expression? WrittenValue() => Fallback ?? Refusal;

    public bool IsFail => WrittenValue() is null;
}

/// <summary>
/// One entry of a map field's list, <c>{ key: "apple", value: 3 }</c>, written as protobuf models the
/// entries of a map (spec 13.2, 14.2).
/// </summary>
/// <remarks>
/// A value only where a map field is given one. It is braces without the <c>new T</c> a message literal
/// begins with, because the entry's type is the field's and has no name an author could write.
/// </remarks>
public sealed record MapEntryExpression(IReadOnlyList<FieldInitializer> Fields, SourceSpan Span) : Expression(Span);

/// <summary>
/// An integer literal as written: its magnitude, in any of the spellings spec 6.6 allows.
/// </summary>
/// <remarks>
/// Never negative, because a sign is never part of the token. A <c>-</c> written directly on the
/// literal is a <see cref="UnaryExpression"/> around it here, and the binder folds the two into one
/// negative literal (spec 10.3). A <see cref="ulong"/> rather than a <see cref="long"/>, so that
/// uint64 MAX, and the magnitude of int64 MIN, have somewhere to live.
/// </remarks>
public sealed record IntegerLiteralExpression(ulong Value, SourceSpan Span) : Expression(Span)
{
    /// <summary>Kept so that code building a literal from a <see cref="long"/> still compiles.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is negative, which no literal is.</exception>
    public IntegerLiteralExpression(long value, SourceSpan span)
        : this(value >= 0 ? (ulong)value : throw new ArgumentOutOfRangeException(nameof(value)), span)
    {
    }
}

/// <summary>
/// A floating-point literal: a decimal with a fraction or an exponent, or <c>__INF</c> or <c>__NAN</c>.
/// </summary>
public sealed record FloatLiteralExpression(double Value, SourceSpan Span) : Expression(Span)
{
    /// <summary>The same literal rounded once, straight from its decimal to a float.</summary>
    /// <remarks>
    /// Not <c>(float)Value</c>, which rounds twice; see <see cref="FloatingPointValue"/>. It falls back
    /// to that only for a node built without it, which the parser never does.
    /// </remarks>
    public float SingleValue { get; init; } = (float)Value;
}

/// <summary>
/// A message built in place, <c>new Invoice { number: 5, customer: new Customer { ... } }</c>
/// (spec 13.2).
/// </summary>
/// <remarks>
/// <para>
/// <c>new</c> is contextual rather than reserved. It starts a literal only when a type name follows
/// it, which no expression can otherwise do, so a schema field named <c>new</c> still reads as one:
/// <c>new.this</c> and <c>has new</c> are field accesses.
/// </para>
/// <para>
/// The leading word is what makes the braces unambiguous. An <c>if</c> or <c>while</c> condition is
/// not parenthesized, so <c>Invoice { ... }</c> in expression position could as well be a condition
/// followed by the block it guards.
/// </para>
/// </remarks>
public sealed record MessageLiteralExpression(
    TypeReference Type,
    IReadOnlyList<FieldInitializer> Fields,
    SourceSpan Span) : Expression(Span);

/// <summary>A list, in order: <c>[first, second]</c> (spec 14.1, 13.2).</summary>
/// <remarks>
/// A value wherever a value is: a repeated field's contents, a local's, an argument or a result. Lists
/// do not nest, because no protobuf field holds a list of lists, so a list of them is refused where it
/// is bound.
/// </remarks>
public sealed record ListExpression(IReadOnlyList<Expression> Elements, SourceSpan Span) : Expression(Span);

public sealed record BooleanLiteralExpression(bool Value, SourceSpan Span) : Expression(Span);

public sealed record StringLiteralExpression(string Value, SourceSpan Span) : Expression(Span);

/// <summary>Placeholder produced at a parse error so later phases can keep walking the tree.</summary>
public sealed record ErrorExpression(SourceSpan Span) : Expression(Span);
