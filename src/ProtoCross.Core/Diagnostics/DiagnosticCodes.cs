namespace ProtoCross.Diagnostics;

/// <summary>
/// Every diagnostic the compiler raises: the front end's <c>PC0###</c> codes, the backends'
/// <c>PC1###</c> codes, and the driver and configuration file's <c>PC20##</c> codes, with the severity
/// and title each one always carries.
/// </summary>
/// <remarks>
/// <para>
/// <b>This is the allocation list.</b> Codes are published output (spec 26) and the spec names a
/// couple of dozen of them in prose, so the set has to be knowable. Before this table, allocating the
/// next code meant grepping for <c>PC0</c> and taking the maximum, and keeping two sites that share a
/// code in agreement meant noticing that they did -- which is how PC0015 came to render two different
/// titles, one of them wrong about the rule it was naming. The fields are in numeric order for that
/// reason: the next free code in a range is the one after its last field, and
/// <c>DiagnosticCodeTests</c> fails if a range ever acquires a gap or a duplicate.
/// </para>
/// <para>
/// <b>What is not here.</b> The <c>PC21##</c> host-configuration codes live in
/// <c>HostDiagnosticCodes</c> in the language server, because they are raised by an editor host and
/// this assembly carries nothing editor-specific. The backends' codes are here, because both backend
/// assemblies already depend on this one and a table each would be two more places to look.
/// </para>
/// </remarks>
public static class DiagnosticCodes
{
    /// <summary>
    /// Codes that a compiler once raised and that no longer exist, which must never be allocated to
    /// anything else.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A code is how a reader finds an explanation and how an editor client filters, so reusing one
    /// makes every older account of it wrong. Spec 17 still names PC1001 and PC1101 as the diagnostics
    /// the two backends raised for <c>virtual</c> before #10 dropped the keyword, which is history
    /// worth keeping; this set is what lets the test that every code the documentation names still
    /// exists tell that reference apart from a stale one.
    /// </para>
    /// <para>
    /// PC0062 refused a message field in a fixture given anything but a nested value. A message field
    /// takes any value of its type since #80 made a literal an expression, and a value of another
    /// type is PC0063, as it is for every other field.
    /// </para>
    /// <para>
    /// PC0038 refused every use of a map field, and PC0060 a map field in a message literal, until #11
    /// gave maps their operations. A use of a map the language still refuses -- iterating one, asking
    /// <c>has</c> of one, assigning one whole -- is refused under the code that refuses it for a repeated
    /// field, with help about maps.
    /// </para>
    /// <para>
    /// PC1002 and PC1102 were the C# and C++ backends' refusals of a message literal outside a test's
    /// fixture, from #80's second step until each backend learned to generate one: C# in #80's third
    /// step, and C++ in #81. Neither reached a release, but the decision log records both, and a code
    /// a reader can look up must not come to mean something else.
    /// </para>
    /// <para>
    /// PC0135 refused a refusal declared by a method of an extend block, from #84, which let only a
    /// factory's methods refuse, until #16 let every method refuse. It did not reach a release either.
    /// </para>
    /// <para>
    /// PC0151 refused <c>on_refused refuse value</c> after a call to a method a source declares, from #221,
    /// which let only a list's try method take a value there, until 0.9.2 let a caller refuse with a value of
    /// its own in place of any method's refusal. It reached 0.9.0.
    /// </para>
    /// </remarks>
    public static readonly IReadOnlySet<string> Retired =
        new HashSet<string>(StringComparer.Ordinal)
        {
            "PC0038", "PC0060", "PC0062", "PC0135", "PC0151", "PC1001", "PC1002", "PC1101", "PC1102",
        };

    // ------------------------------------------------------- sources and schemas

    /// <summary>A ProtoCross file imports no protobuf schema at all (spec 5.2).</summary>
    public static readonly DiagnosticDescriptor NoProtoImports =
        new("PC0001", DiagnosticSeverity.Error, "no proto imports");

    /// <summary>An imported schema is in none of the include directories (spec 5.2).</summary>
    public static readonly DiagnosticDescriptor ProtoFileNotFound =
        new("PC0002", DiagnosticSeverity.Error, "proto file not found");

    /// <summary>protoc refused the imported schemas, or could not be run at all (spec 21.1).</summary>
    public static readonly DiagnosticDescriptor SchemaLoadFailed =
        new("PC0003", DiagnosticSeverity.Error, "protobuf schema could not be loaded");

    // ------------------------------------------------------- lexical

    /// <summary>A block comment reached the end of the file unclosed (spec 6.2).</summary>
    public static readonly DiagnosticDescriptor UnterminatedBlockComment =
        new("PC0004", DiagnosticSeverity.Error, "unterminated block comment");

    /// <summary>A numeric literal spelled no way spec 6.6 allows, such as <c>0x</c> or <c>5u</c>.</summary>
    public static readonly DiagnosticDescriptor InvalidNumericLiteral =
        new("PC0005", DiagnosticSeverity.Error, "invalid numeric literal");

    /// <summary>An integer literal larger than uint64 MAX, which no integer type can hold (spec 6.6).</summary>
    public static readonly DiagnosticDescriptor IntegerLiteralOutOfRange =
        new("PC0006", DiagnosticSeverity.Error, "integer literal out of range");

    /// <summary>An escape sequence in a string literal that the language does not define (spec 11.1).</summary>
    public static readonly DiagnosticDescriptor UnrecognizedEscapeSequence =
        new("PC0007", DiagnosticSeverity.Error, "unrecognized escape sequence");

    /// <summary>A string literal that reached the end of its line unclosed (spec 11.1).</summary>
    public static readonly DiagnosticDescriptor UnterminatedStringLiteral =
        new("PC0008", DiagnosticSeverity.Error, "unterminated string literal");

    /// <summary>A character that begins no token in the language (spec 6.1).</summary>
    public static readonly DiagnosticDescriptor UnexpectedCharacter =
        new("PC0009", DiagnosticSeverity.Error, "unexpected character");

    // ------------------------------------------------------- syntax

    /// <summary>The token the grammar requires here is not the one that is here (spec 7.1).</summary>
    public static readonly DiagnosticDescriptor UnexpectedToken =
        new("PC0010", DiagnosticSeverity.Error, "unexpected token");

    /// <summary>A top-level declaration that is not an import, an extend, a factory or a test (spec 7.1).</summary>
    public static readonly DiagnosticDescriptor UnexpectedTopLevelDeclaration =
        new("PC0011", DiagnosticSeverity.Error, "unexpected top-level declaration");

    /// <summary>An extend block contains something that is not a method (spec 7.1).</summary>
    public static readonly DiagnosticDescriptor UnexpectedExtendMember =
        new("PC0012", DiagnosticSeverity.Error, "unexpected member in extend block");

    /// <summary>A type was required and the token there cannot begin one (spec 7.1).</summary>
    public static readonly DiagnosticDescriptor ExpectedType =
        new("PC0013", DiagnosticSeverity.Error, "expected a type");

    /// <summary>An expression was required and the token there cannot begin one (spec 7.1).</summary>
    public static readonly DiagnosticDescriptor ExpectedExpression =
        new("PC0014", DiagnosticSeverity.Error, "expected an expression");

    /// <summary>
    /// An <c>on_zero</c> clause on an operator that cannot fail on a zero operand: any operator other
    /// than <c>/</c> and <c>%</c>, and either of those on floating-point operands (spec 10.2.1).
    /// </summary>
    /// <remarks>
    /// One rule and one code covering both conditions is spec 10.2.1's own wording. The title is the
    /// binder's, because it is the one that is true of the rule: <c>on_zero</c> is valid on integer
    /// division and on nothing else. The parser used to raise the same code titled "on_zero is only
    /// valid on division", which told a reader that float division took it.
    /// </remarks>
    public static readonly DiagnosticDescriptor OnZeroOutsideIntegerDivision =
        new("PC0015", DiagnosticSeverity.Error, "on_zero is only valid on integer division");

    /// <summary>A test block contains something other than receiver, arg or expect (spec 25.3).</summary>
    public static readonly DiagnosticDescriptor UnexpectedTestMember =
        new("PC0016", DiagnosticSeverity.Error, "unexpected member in test block");

    /// <summary>A test declares no receiver fixture (spec 25.3).</summary>
    public static readonly DiagnosticDescriptor TestHasNoReceiver =
        new("PC0017", DiagnosticSeverity.Error, "test is missing a receiver");

    /// <summary>A test declares neither an expected return nor an expected failure (spec 25.3).</summary>
    public static readonly DiagnosticDescriptor TestHasNoExpectation =
        new("PC0018", DiagnosticSeverity.Error, "test is missing an expectation");

    /// <summary>An <c>expect</c> followed by something that is not <c>return</c> or <c>fail</c> (spec 25.3).</summary>
    public static readonly DiagnosticDescriptor ExpectedTestExpectation =
        new("PC0019", DiagnosticSeverity.Error, "expected a test expectation");

    // ------------------------------------------------------- declarations

    /// <summary>A simple message name that matches more than one imported message (spec 13).</summary>
    public static readonly DiagnosticDescriptor AmbiguousMessageName =
        new("PC0020", DiagnosticSeverity.Error, "ambiguous message name");

    /// <summary>An extend names a message no imported schema declares (spec 13).</summary>
    public static readonly DiagnosticDescriptor UnknownMessageType =
        new("PC0021", DiagnosticSeverity.Error, "unknown message type");

    /// <summary>Two methods with one name on one receiver; there is no overloading (spec 16.1).</summary>
    public static readonly DiagnosticDescriptor DuplicateMethod =
        new("PC0022", DiagnosticSeverity.Error, "duplicate method");

    /// <summary>A method named like a field of the message it extends (spec 16.1).</summary>
    public static readonly DiagnosticDescriptor MethodNameCollidesWithField =
        new("PC0023", DiagnosticSeverity.Error, "method name collides with a field");

    /// <summary>A parameter or variable declared <c>void</c>, which holds no value (spec 16.2).</summary>
    public static readonly DiagnosticDescriptor VoidIsNotAValueType =
        new("PC0024", DiagnosticSeverity.Error, "void is not a value type");

    /// <summary>A type name that is no protobuf scalar, message or enum (spec 8.1).</summary>
    public static readonly DiagnosticDescriptor UnknownType =
        new("PC0025", DiagnosticSeverity.Error, "unknown type");

    /// <summary>Two parameters of one method share a name (spec 16.2).</summary>
    public static readonly DiagnosticDescriptor DuplicateParameter =
        new("PC0026", DiagnosticSeverity.Error, "duplicate parameter");

    /// <summary>A method with a return type has a path that returns nothing (spec 16.2).</summary>
    public static readonly DiagnosticDescriptor MissingReturnStatement =
        new("PC0027", DiagnosticSeverity.Error, "missing return statement");

    // ------------------------------------------------------- statements and names

    /// <summary>A variable initialized with a value of another type (spec 8).</summary>
    public static readonly DiagnosticDescriptor VariableInitializerTypeMismatch =
        new("PC0028", DiagnosticSeverity.Error, "type mismatch in variable initializer");

    /// <summary>A variable declared where one of that name is already in scope (spec 15).</summary>
    public static readonly DiagnosticDescriptor DuplicateVariable =
        new("PC0029", DiagnosticSeverity.Error, "duplicate variable");

    /// <summary>A bare <c>return</c> in a method that declares a return type (spec 16.2).</summary>
    public static readonly DiagnosticDescriptor MissingReturnValue =
        new("PC0030", DiagnosticSeverity.Error, "missing return value");

    /// <summary>A <c>return</c> with a value in a method that declares no return type (spec 16.2).</summary>
    public static readonly DiagnosticDescriptor UnexpectedReturnValue =
        new("PC0031", DiagnosticSeverity.Error, "unexpected return value");

    /// <summary>A returned value whose type is not the declared one (spec 16.2).</summary>
    public static readonly DiagnosticDescriptor ReturnTypeMismatch =
        new("PC0032", DiagnosticSeverity.Error, "return type mismatch");

    /// <summary>A <c>for</c> over a value that is not a repeated field (spec 14.1).</summary>
    public static readonly DiagnosticDescriptor NotIterable =
        new("PC0033", DiagnosticSeverity.Error, "not iterable");

    /// <summary>An assignment to anything but a local variable (spec 18).</summary>
    public static readonly DiagnosticDescriptor InvalidAssignmentTarget =
        new("PC0034", DiagnosticSeverity.Error, "invalid assignment target");

    /// <summary>An assignment of a value whose type is not the local's (spec 18).</summary>
    public static readonly DiagnosticDescriptor AssignmentTypeMismatch =
        new("PC0035", DiagnosticSeverity.Error, "type mismatch in assignment");

    /// <summary>An integer literal outside the range of the type the context gives it (spec 10.3).</summary>
    public static readonly DiagnosticDescriptor LiteralOutOfRangeForItsType =
        new("PC0036", DiagnosticSeverity.Error, "integer literal out of range");

    /// <summary>A bare name that is no variable, parameter or field of the receiver (spec 13.1).</summary>
    public static readonly DiagnosticDescriptor UnknownName =
        new("PC0037", DiagnosticSeverity.Error, "unknown name");

    // ------------------------------------------------------- member access and calls

    /// <summary>A member read from a value that is not a message (spec 13.1).</summary>
    public static readonly DiagnosticDescriptor MemberAccessOnANonMessage =
        new("PC0039", DiagnosticSeverity.Error, "member access on a non-message value");

    /// <summary>A method named where a value is wanted, without calling it (spec 16).</summary>
    public static readonly DiagnosticDescriptor MethodUsedAsAValue =
        new("PC0040", DiagnosticSeverity.Error, "method used as a value");

    /// <summary>A member access or <c>has</c> operand that the message has no field for (spec 13.1).</summary>
    public static readonly DiagnosticDescriptor UnknownField =
        new("PC0041", DiagnosticSeverity.Error, "unknown field");

    /// <summary>A method called on a value that is not a message (spec 16.1).</summary>
    public static readonly DiagnosticDescriptor MethodCallOnANonMessage =
        new("PC0042", DiagnosticSeverity.Error, "method call on a non-message value");

    /// <summary>A call of something that is not a ProtoCross method (spec 16).</summary>
    public static readonly DiagnosticDescriptor ExpressionIsNotCallable =
        new("PC0043", DiagnosticSeverity.Error, "expression is not callable");

    /// <summary>A call naming a method the receiver does not have (spec 16.1).</summary>
    public static readonly DiagnosticDescriptor UnknownMethod =
        new("PC0044", DiagnosticSeverity.Error, "unknown method");

    /// <summary>A call with more or fewer arguments than the method declares (spec 16.2).</summary>
    public static readonly DiagnosticDescriptor WrongNumberOfArguments =
        new("PC0045", DiagnosticSeverity.Error, "wrong number of arguments");

    /// <summary>An argument whose type is not the parameter's (spec 16.2).</summary>
    public static readonly DiagnosticDescriptor ArgumentTypeMismatch =
        new("PC0046", DiagnosticSeverity.Error, "argument type mismatch");

    // ------------------------------------------------------- operators

    /// <summary><c>and</c> or <c>or</c> applied to something that is not a bool (spec 9.2).</summary>
    public static readonly DiagnosticDescriptor LogicalOperatorRequiresBoolOperands =
        new("PC0047", DiagnosticSeverity.Error, "logical operator requires bool operands");

    /// <summary>A binary operator whose two operands are of different types (spec 9.2).</summary>
    public static readonly DiagnosticDescriptor OperandTypeMismatch =
        new("PC0048", DiagnosticSeverity.Error, "operand type mismatch");

    /// <summary>A relational operator on operands that have no ordering (spec 9.2).</summary>
    public static readonly DiagnosticDescriptor OperandsAreNotOrdered =
        new("PC0049", DiagnosticSeverity.Error, "operands are not ordered");

    /// <summary>An arithmetic operator on a type that is not numeric (spec 9.2).</summary>
    public static readonly DiagnosticDescriptor ArithmeticOnANonNumericType =
        new("PC0050", DiagnosticSeverity.Error, "arithmetic on a non-numeric type");

    /// <summary>Unary <c>-</c> on a value that is not numeric (spec 9.2).</summary>
    public static readonly DiagnosticDescriptor NegationRequiresANumericOperand =
        new("PC0051", DiagnosticSeverity.Error, "negation requires a numeric operand");

    /// <summary>Unary <c>-</c> on an unsigned type, which cannot represent the result (spec 10.1).</summary>
    public static readonly DiagnosticDescriptor NegationOfAnUnsignedType =
        new("PC0052", DiagnosticSeverity.Error, "negation of an unsigned type");

    /// <summary><c>not</c> applied to a value that is not a bool (spec 9.2).</summary>
    public static readonly DiagnosticDescriptor LogicalNotRequiresABoolOperand =
        new("PC0053", DiagnosticSeverity.Error, "logical not requires a bool operand");

    /// <summary>Integer <c>/</c> or <c>%</c> by a divisor not proven non-zero, with no fallback (spec 10.2.1).</summary>
    public static readonly DiagnosticDescriptor MissingOnZeroClause =
        new("PC0054", DiagnosticSeverity.Error, "integer division requires an on_zero clause");

    /// <summary>An <c>on_zero</c> fallback of a type the division does not produce (spec 10.2.1).</summary>
    public static readonly DiagnosticDescriptor OnZeroTypeMismatch =
        new("PC0055", DiagnosticSeverity.Error, "on_zero type mismatch");

    /// <summary>An <c>on_zero</c> clause on a division by a non-zero literal, which cannot run (spec 10.2.1).</summary>
    public static readonly DiagnosticDescriptor UnnecessaryOnZeroClause =
        new("PC0056", DiagnosticSeverity.Warning, "unnecessary on_zero clause");

    // ------------------------------------------------------- author-written unit tests

    /// <summary>A test target that does not name a method (spec 25.3).</summary>
    public static readonly DiagnosticDescriptor InvalidTestTarget =
        new("PC0057", DiagnosticSeverity.Error, "invalid test target");

    /// <summary>A test target naming a method the receiver does not have (spec 25.3).</summary>
    public static readonly DiagnosticDescriptor UnknownTestTarget =
        new("PC0058", DiagnosticSeverity.Error, "unknown test target");

    // A fixture is a message literal (spec 25.3), so the five codes below are a literal's, wherever it
    // is written. They were titled for fixtures while a fixture was the only literal there was.

    /// <summary>A message literal setting a field the message does not declare (spec 13.2).</summary>
    public static readonly DiagnosticDescriptor UnknownLiteralField =
        new("PC0059", DiagnosticSeverity.Error, "unknown field in a message literal");

    /// <summary>A message literal setting one field more than once (spec 13.2).</summary>
    public static readonly DiagnosticDescriptor DuplicateLiteralField =
        new("PC0061", DiagnosticSeverity.Error, "duplicate field in a message literal");

    /// <summary>A value in a message literal whose type is not the field's (spec 13.2).</summary>
    public static readonly DiagnosticDescriptor LiteralFieldTypeMismatch =
        new("PC0063", DiagnosticSeverity.Error, "message literal field type mismatch");

    /// <summary>A message literal given to a field that is not a message (spec 13.2).</summary>
    public static readonly DiagnosticDescriptor LiteralForANonMessageField =
        new("PC0064", DiagnosticSeverity.Error, "message literal for a field that is not a message");

    /// <summary>A test supplying one argument more than once (spec 25.3).</summary>
    public static readonly DiagnosticDescriptor DuplicateTestArgument =
        new("PC0065", DiagnosticSeverity.Error, "duplicate test argument");

    /// <summary>A test supplying no value for a parameter the method declares (spec 25.3).</summary>
    public static readonly DiagnosticDescriptor MissingTestArgument =
        new("PC0066", DiagnosticSeverity.Error, "missing test argument");

    /// <summary>A test argument whose type is not the parameter's (spec 25.3).</summary>
    public static readonly DiagnosticDescriptor TestArgumentTypeMismatch =
        new("PC0067", DiagnosticSeverity.Error, "test argument type mismatch");

    /// <summary>A test argument naming no parameter of the method (spec 25.3).</summary>
    public static readonly DiagnosticDescriptor UnknownTestArgument =
        new("PC0068", DiagnosticSeverity.Error, "unknown test argument");

    /// <summary>An <c>expect return</c> on a method that returns nothing (spec 25.3).</summary>
    public static readonly DiagnosticDescriptor VoidMethodCannotExpectAReturnValue =
        new("PC0069", DiagnosticSeverity.Error, "void method cannot expect a return value");

    /// <summary>An expected value whose type is not the method's return type (spec 25.3).</summary>
    public static readonly DiagnosticDescriptor TestExpectationTypeMismatch =
        new("PC0070", DiagnosticSeverity.Error, "test expectation type mismatch");

    // ------------------------------------------------------- control flow

    /// <summary>An <c>if</c> or loop condition that is not a bool (spec 15.1).</summary>
    public static readonly DiagnosticDescriptor ConditionMustBeBool =
        new("PC0071", DiagnosticSeverity.Error, "condition must be bool");

    /// <summary>A <c>break</c> with no enclosing loop or <c>switch</c> to leave (spec 15.2).</summary>
    /// <remarks>
    /// Named for the rule it reported before a <c>switch</c> could hold one (#6), and kept, since the
    /// name is what other code reaches it by. The title says what it means now.
    /// </remarks>
    public static readonly DiagnosticDescriptor BreakOutsideALoop =
        new("PC0072", DiagnosticSeverity.Error, "'break' outside a loop or switch");

    /// <summary>A <c>continue</c> with no enclosing loop (spec 15.2).</summary>
    public static readonly DiagnosticDescriptor ContinueOutsideALoop =
        new("PC0073", DiagnosticSeverity.Error, "'continue' outside a loop");

    // ------------------------------------------------------- types, conversions and presence

    /// <summary>A simple type name that matches more than one imported type (spec 12).</summary>
    public static readonly DiagnosticDescriptor AmbiguousTypeName =
        new("PC0074", DiagnosticSeverity.Error, "ambiguous type name");

    /// <summary>An <c>as</c> conversion the language does not define (spec 10.3).</summary>
    public static readonly DiagnosticDescriptor InvalidConversion =
        new("PC0075", DiagnosticSeverity.Error, "invalid conversion");

    /// <summary>A name that is not a value of the enum it is qualified by (spec 12).</summary>
    public static readonly DiagnosticDescriptor UnknownEnumValue =
        new("PC0076", DiagnosticSeverity.Error, "unknown enum value");

    /// <summary>Behavior extended onto a message that comes from the protobuf runtime (spec 21.2).</summary>
    public static readonly DiagnosticDescriptor ExtendingAWellKnownType =
        new("PC0077", DiagnosticSeverity.Warning, "extending a well-known type");

    /// <summary>A message field read where its presence cannot be established (spec 13.1).</summary>
    public static readonly DiagnosticDescriptor MessageFieldMayBeUnset =
        new("PC0078", DiagnosticSeverity.Error, "message field may be unset");

    /// <summary><c>has</c> on a field that protobuf gives no presence (spec 8.4).</summary>
    public static readonly DiagnosticDescriptor FieldHasNoPresence =
        new("PC0079", DiagnosticSeverity.Error, "field has no presence");

    /// <summary><c>has</c> on something that is not a protobuf field (spec 8.4).</summary>
    public static readonly DiagnosticDescriptor HasNeedsAField =
        new("PC0080", DiagnosticSeverity.Error, "'has' needs a field");

    // ------------------------------------------------------- limits and the toolchain

    /// <summary>A construct nested deeper than the parser will descend or build (spec 28).</summary>
    public static readonly DiagnosticDescriptor NestingIsTooDeep =
        new("PC0081", DiagnosticSeverity.Error, "nesting is too deep");

    /// <summary>An include path that is malformed rather than merely missing (spec 5.2).</summary>
    public static readonly DiagnosticDescriptor IncludePathCouldNotBeUsed =
        new("PC0082", DiagnosticSeverity.Error, "include path could not be used");

    /// <summary>protoc was still running when the compiler stopped waiting for it (spec 21.1).</summary>
    public static readonly DiagnosticDescriptor ProtocDidNotFinish =
        new("PC0083", DiagnosticSeverity.Error, "protoc did not finish");

    // ------------------------------------------------------- numeric literals

    /// <summary>
    /// A floating-point literal too large for the type it takes: for a double as soon as it is read,
    /// and for a float where it is used as one (spec 10.3).
    /// </summary>
    public static readonly DiagnosticDescriptor FloatingPointLiteralOutOfRange =
        new("PC0084", DiagnosticSeverity.Error, "floating-point literal out of range");

    // ------------------------------------------------------- bitwise operators

    /// <summary>
    /// <c>&amp;</c>, <c>|</c>, <c>^</c>, <c>&lt;&lt;</c> or <c>&gt;&gt;</c> with an operand that is not
    /// an integer, which for a shift includes its count (spec 9.2).
    /// </summary>
    public static readonly DiagnosticDescriptor BitwiseOperatorRequiresIntegerOperands =
        new("PC0085", DiagnosticSeverity.Error, "bitwise operator requires integer operands");

    /// <summary><c>~</c> applied to a value that is not an integer (spec 9.2).</summary>
    public static readonly DiagnosticDescriptor BitwiseNotRequiresAnIntegerOperand =
        new("PC0086", DiagnosticSeverity.Error, "bitwise not requires an integer operand");

    // ------------------------------------------------------- sources and schemas, continued

    /// <summary>
    /// An import resolved to a schema other than the different one of that path beside its own
    /// source, because another directory in the one search order held it first (spec 5.2).
    /// </summary>
    public static readonly DiagnosticDescriptor SchemaBesideSourceIsShadowed =
        new("PC0087", DiagnosticSeverity.Warning, "schema beside the source is shadowed");

    /// <summary>
    /// A method of a production source that calls a method a test source declares, which is
    /// generated with the tests and not with the program (spec 25.3.1).
    /// </summary>
    public static readonly DiagnosticDescriptor ProductionMethodCallsTestHelper =
        new("PC0088", DiagnosticSeverity.Error, "production method calls a test helper");

    /// <summary>
    /// Production behavior naming a type only schemas the test sources bring declare, which the
    /// production build never loads (spec 25.3.1).
    /// </summary>
    public static readonly DiagnosticDescriptor ProductionNamesATestOnlyType =
        new("PC0089", DiagnosticSeverity.Error, "production behavior names a test-only type");

    /// <summary>
    /// A schema the production sources bring that was found through a directory only test sources
    /// bring, so the production build would not load it from there (spec 25.3.1).
    /// </summary>
    public static readonly DiagnosticDescriptor ProductionSchemaNeedsATestDirectory =
        new("PC0090", DiagnosticSeverity.Error, "production schema found through a test directory");

    // ------------------------------------------------------- message literals

    /// <summary><c>new T { ... }</c> naming a type that is not a message (spec 13.2).</summary>
    public static readonly DiagnosticDescriptor LiteralOfANonMessageType =
        new("PC0091", DiagnosticSeverity.Error, "literal of a type that is not a message");

    /// <summary>
    /// <c>expect return</c> on a method that returns a message, with a value that is not a literal, or on
    /// one that returns a list of messages, with a value that is not a list of literals written out. A
    /// literal is compared by the fields it sets, and nothing else can be until spec 13.3 says what
    /// message equality is (spec 25.3).
    /// </summary>
    public static readonly DiagnosticDescriptor MessageReturnCannotBeExpected =
        new("PC0092", DiagnosticSeverity.Error, "a returned message cannot be expected yet");

    // ------------------------------------------------------- author-written unit tests, continued

    /// <summary>
    /// A method called by its bare name in a test, which has no implicit receiver to call it on
    /// (spec 25.3).
    /// </summary>
    public static readonly DiagnosticDescriptor CallWithoutAReceiver =
        new("PC0093", DiagnosticSeverity.Error, "method called with no receiver");

    // ------------------------------------------------------- mutation

    /// <summary>
    /// A field assigned, or a <c>mut fn</c> called, on a message the method may not change: a
    /// parameter, the receiver of a method that is not <c>mut</c>, or a message nothing holds (spec 18).
    /// </summary>
    public static readonly DiagnosticDescriptor MessageIsReadOnly =
        new("PC0094", DiagnosticSeverity.Error, "message cannot be changed here");

    /// <summary>
    /// A call to a <c>mut fn</c> inside a larger expression, where the order it runs in beside the
    /// rest could be seen (spec 18, 9.3).
    /// </summary>
    public static readonly DiagnosticDescriptor MutatingCallInsideAnExpression =
        new("PC0095", DiagnosticSeverity.Error, "mutating call inside an expression");

    /// <summary>
    /// A change, inside a <c>for</c>, to the repeated field it traverses or to something holding it
    /// (spec 14.1).
    /// </summary>
    public static readonly DiagnosticDescriptor TraversedFieldChanged =
        new("PC0096", DiagnosticSeverity.Error, "traversed field may change");

    /// <summary>An argument to a <c>mut fn</c> that is part of the receiver it changes (spec 18).</summary>
    public static readonly DiagnosticDescriptor ArgumentIsPartOfTheReceiver =
        new("PC0097", DiagnosticSeverity.Error, "argument is part of the receiver");

    // ------------------------------------------------------- operators, continued

    /// <summary>
    /// <c>==</c> or <c>!=</c> on two messages or two repeated values, which compare nothing until spec
    /// 13.3 says what makes two of them equal (spec 9.2).
    /// </summary>
    public static readonly DiagnosticDescriptor OperandsHaveNoEquality =
        new("PC0098", DiagnosticSeverity.Error, "operands have no equality");

    // ------------------------------------------------------- statements and calls

    /// <summary>
    /// An expression written as a statement that is not a call, whose value would be thrown away
    /// (spec 7.1).
    /// </summary>
    public static readonly DiagnosticDescriptor ExpressionStatementIsNotACall =
        new("PC0099", DiagnosticSeverity.Error, "expression statement is not a call");

    /// <summary>
    /// A call to a method that returns nothing, written where a value is expected (spec 16.2).
    /// </summary>
    public static readonly DiagnosticDescriptor CallHasNoValue =
        new("PC0100", DiagnosticSeverity.Error, "call has no value");

    // ------------------------------------------------------- an enum's number

    /// <summary>
    /// An <c>on_unknown</c> clause on a conversion whose target is not an enum, where no number can
    /// lack a name (spec 12).
    /// </summary>
    public static readonly DiagnosticDescriptor OnUnknownOutsideEnumConversion =
        new("PC0101", DiagnosticSeverity.Error, "'on_unknown' outside a conversion to an enum");

    /// <summary>
    /// A conversion to a closed enum that says nothing about a number the enum does not name, which
    /// therefore ends the program (spec 12).
    /// </summary>
    public static readonly DiagnosticDescriptor ClosedEnumConversionHasNoFallback =
        new("PC0102", DiagnosticSeverity.Warning, "closed enum conversion has no fallback");

    /// <summary>An <c>on_unknown</c> fallback that is not a value of the enum converted to (spec 12).</summary>
    public static readonly DiagnosticDescriptor OnUnknownTypeMismatch =
        new("PC0103", DiagnosticSeverity.Error, "on_unknown fallback type mismatch");

    /// <summary><c>in</c> naming a type that is not an enum, which has no names to look in (spec 12.2).</summary>
    public static readonly DiagnosticDescriptor MembershipNeedsAnEnum =
        new("PC0104", DiagnosticSeverity.Error, "'in' needs an enum");

    /// <summary><c>in</c> asked of a value that is not of the enum it names (spec 12.2).</summary>
    public static readonly DiagnosticDescriptor MembershipTypeMismatch =
        new("PC0105", DiagnosticSeverity.Error, "value is not of the enum");

    // ------------------------------------------------------- switch

    /// <summary>A <c>switch</c> on a value that is neither an integer nor an enum (spec 15.3).</summary>
    public static readonly DiagnosticDescriptor SubjectCannotBeSwitchedOn =
        new("PC0106", DiagnosticSeverity.Error, "value cannot be switched on");

    /// <summary>
    /// A <c>case</c> listing something other than an integer literal or an enum value, which it cannot
    /// compare by number before the method runs (spec 15.3).
    /// </summary>
    public static readonly DiagnosticDescriptor CaseValueIsNotAConstant =
        new("PC0107", DiagnosticSeverity.Error, "case value is not a constant");

    /// <summary>A <c>case</c> value of a type other than the one switched on (spec 15.3).</summary>
    public static readonly DiagnosticDescriptor CaseValueTypeMismatch =
        new("PC0108", DiagnosticSeverity.Error, "case value type mismatch");

    /// <summary>
    /// A number one <c>switch</c> lists twice, written the same way or as two names an enum gives it
    /// (spec 15.3).
    /// </summary>
    public static readonly DiagnosticDescriptor CaseValueListedTwice =
        new("PC0109", DiagnosticSeverity.Error, "case value listed twice");

    /// <summary>A <c>default</c> arm with another arm after it, a second default included (spec 15.3).</summary>
    public static readonly DiagnosticDescriptor DefaultArmIsNotLast =
        new("PC0110", DiagnosticSeverity.Error, "default arm is not last");

    /// <summary>
    /// A <c>switch</c> with no <c>case</c> arm, which runs the same statements whatever its value
    /// (spec 15.3).
    /// </summary>
    public static readonly DiagnosticDescriptor SwitchListsNoCase =
        new("PC0111", DiagnosticSeverity.Error, "switch lists no case");

    /// <summary>
    /// A <c>switch</c> on a value built from literals and enum values alone, which runs the same arm
    /// every time (spec 15.3).
    /// </summary>
    public static readonly DiagnosticDescriptor SubjectIsAConstant =
        new("PC0112", DiagnosticSeverity.Error, "switch on a constant");

    // ------------------------------------------------------- maps

    /// <summary>
    /// <c>x[k]</c> on a value that is neither a map, which is looked up by a key, nor a list, which is read by an index
    /// (spec 14.1, 14.2).
    /// </summary>
    public static readonly DiagnosticDescriptor ValueCannotBeIndexed =
        new("PC0113", DiagnosticSeverity.Error, "value cannot be indexed");

    /// <summary>
    /// A key of a type other than the map's keys, in a lookup, an element or <c>in</c> (spec 14.2), or a list's index
    /// that is not an integer (spec 14.1).
    /// </summary>
    public static readonly DiagnosticDescriptor MapKeyTypeMismatch =
        new("PC0114", DiagnosticSeverity.Error, "key type mismatch");

    /// <summary>A map read without saying what a missing key gives (spec 14.2).</summary>
    public static readonly DiagnosticDescriptor LookupNeedsOnMissing =
        new("PC0115", DiagnosticSeverity.Error, "lookup needs on_missing");

    /// <summary>An <c>on_missing</c> fallback that is not a value of the map's values (spec 14.2).</summary>
    public static readonly DiagnosticDescriptor OnMissingTypeMismatch =
        new("PC0116", DiagnosticSeverity.Error, "on_missing fallback type mismatch");

    /// <summary>
    /// An <c>on_missing</c> clause on an element that is written to or through and never read, where a
    /// missing key is put there instead (spec 14.2).
    /// </summary>
    public static readonly DiagnosticDescriptor OnMissingWhereNothingIsRead =
        new("PC0117", DiagnosticSeverity.Error, "on_missing where nothing is read");

    /// <summary><c>key in x</c> where <c>x</c> is a value but not a map (spec 14.2).</summary>
    public static readonly DiagnosticDescriptor MembershipNeedsAMap =
        new("PC0118", DiagnosticSeverity.Error, "'in' needs a map");

    /// <summary>A value in a map field's list that is not an entry, <c>{ key: k, value: v }</c> (spec 13.2).</summary>
    public static readonly DiagnosticDescriptor MapListHoldsEntries =
        new("PC0119", DiagnosticSeverity.Error, "map field takes entries");

    /// <summary>An entry, <c>{ key: k, value: v }</c>, anywhere but a map field's list (spec 13.2).</summary>
    public static readonly DiagnosticDescriptor EntryOutsideAMap =
        new("PC0120", DiagnosticSeverity.Error, "entry outside a map field");

    /// <summary>An entry of a map field's list missing its key or its value (spec 13.2).</summary>
    public static readonly DiagnosticDescriptor EntryNeedsKeyAndValue =
        new("PC0121", DiagnosticSeverity.Error, "entry needs a key and a value");

    // ------------------------------------------------------- factories

    /// <summary>A factory block contains something that is not a method or a helper (spec 7.1).</summary>
    public static readonly DiagnosticDescriptor UnexpectedFactoryMember =
        new("PC0122", DiagnosticSeverity.Error, "unexpected member in factory block");

    /// <summary>
    /// A factory method that returns something other than the message its factory builds, nothing
    /// included (spec 16.3).
    /// </summary>
    public static readonly DiagnosticDescriptor FactoryMethodMustReturnItsMessage =
        new("PC0123", DiagnosticSeverity.Error, "factory method does not return its message");

    /// <summary>A second factory block for a message the compilation already has one for (spec 16.3).</summary>
    public static readonly DiagnosticDescriptor DuplicateFactory =
        new("PC0124", DiagnosticSeverity.Error, "duplicate factory");

    /// <summary>
    /// A factory for a message that declares a nested type named <c>factory</c>, which
    /// <c>Message.factory</c> would also name (spec 16.3).
    /// </summary>
    public static readonly DiagnosticDescriptor FactoryNameIsTaken =
        new("PC0125", DiagnosticSeverity.Error, "message has a nested type named factory");

    /// <summary>
    /// A factory whose generated class would have the name of another factory's, or of a schema's
    /// message, in the namespace it is declared in; or a project's helpers, whose class, namespace or
    /// functions a schema's name or a method would meet (spec 24).
    /// </summary>
    public static readonly DiagnosticDescriptor FactoryClassNameCollides =
        new("PC0126", DiagnosticSeverity.Error, "generated name collides");

    /// <summary>A method marked <c>helper</c> outside a factory block (spec 16.3).</summary>
    public static readonly DiagnosticDescriptor HelperOutsideAFactory =
        new("PC0127", DiagnosticSeverity.Error, "helper outside a factory");

    /// <summary>A factory method or helper marked <c>mut</c>, which has no receiver to change (spec 16.3).</summary>
    public static readonly DiagnosticDescriptor MutatingFactoryMethod =
        new("PC0128", DiagnosticSeverity.Error, "factory method marked mut");

    /// <summary>A helper called from outside its factory, or targeted by a test (spec 16.3, 25.3).</summary>
    public static readonly DiagnosticDescriptor HelperUsedOutsideItsFactory =
        new("PC0129", DiagnosticSeverity.Error, "helper used outside its factory");

    /// <summary>A factory method called on a message, which it has no receiver to take (spec 16.3).</summary>
    public static readonly DiagnosticDescriptor FactoryMethodCalledOnAValue =
        new("PC0130", DiagnosticSeverity.Error, "factory method called on a value");

    /// <summary><c>Message.factory</c> written where a value is expected rather than called through (spec 16.3).</summary>
    public static readonly DiagnosticDescriptor FactoryUsedAsAValue =
        new("PC0131", DiagnosticSeverity.Error, "factory used as a value");

    /// <summary>
    /// A test of a factory method or a project's helper, either called on nothing, that declares a receiver
    /// fixture it has no use for (spec 16.4, 25.3).
    /// </summary>
    public static readonly DiagnosticDescriptor FactoryTestDeclaresAReceiver =
        new("PC0132", DiagnosticSeverity.Error, "test of a method called on nothing declares a receiver");

    /// <summary>
    /// A factory for a message protobuf's runtime declares, whose generated class goes beside it
    /// without a project (spec 24).
    /// </summary>
    public static readonly DiagnosticDescriptor FactoryForAWellKnownType =
        new("PC0133", DiagnosticSeverity.Warning, "factory for a well-known type");

    /// <summary>
    /// A field of an expected message literal that a test cannot compare: a map, a message given by
    /// anything but a literal, or a repeated field given anything but a list written out, or a message
    /// element of one that is not a literal (spec 25.3).
    /// </summary>
    public static readonly DiagnosticDescriptor ExpectedFieldCannotBeCompared =
        new("PC0134", DiagnosticSeverity.Error, "expected field cannot be compared");

    // ------------------------------------------------------- refusals

    /// <summary>A <c>refuse</c> in a method that declares no refusal (spec 16.3).</summary>
    public static readonly DiagnosticDescriptor RefuseInAMethodThatCannotRefuse =
        new("PC0136", DiagnosticSeverity.Error, "refuse in a method that cannot refuse");

    /// <summary>A <c>refuse</c> whose value is not of the type the method refuses with (spec 16.3).</summary>
    public static readonly DiagnosticDescriptor RefusalTypeMismatch =
        new("PC0137", DiagnosticSeverity.Error, "refusal type mismatch");

    /// <summary>A call to a method that may refuse, with no <c>on_refused</c> clause to say what a refusal makes of it (spec 16.3).</summary>
    public static readonly DiagnosticDescriptor RefusalNotAnswered =
        new("PC0138", DiagnosticSeverity.Error, "call needs on_refused");

    /// <summary>An <c>on_refused</c> clause on a call to a method that cannot refuse, which cannot run (spec 16.3).</summary>
    public static readonly DiagnosticDescriptor UnnecessaryOnRefusedClause =
        new("PC0139", DiagnosticSeverity.Warning, "unnecessary on_refused clause");

    /// <summary>An <c>on_refused</c> fallback that is not a value of what the call gives (spec 16.3).</summary>
    public static readonly DiagnosticDescriptor OnRefusedTypeMismatch =
        new("PC0140", DiagnosticSeverity.Error, "on_refused fallback type mismatch");

    /// <summary>
    /// <c>on_refused refuse</c> in a method that cannot refuse, or that refuses with another type (spec 16.3).
    /// </summary>
    public static readonly DiagnosticDescriptor RefusalCannotBePassedOn =
        new("PC0141", DiagnosticSeverity.Error, "refusal cannot be passed on");

    /// <summary>
    /// A refusal from inside an expression, where the method cannot end before the rest of the expression is
    /// evaluated: <c>on_refused refuse</c> on a call, with a value or without, or <c>refuse</c> after
    /// <c>on_zero</c>, <c>on_unknown</c> or <c>on_missing</c> (spec 16.3.1).
    /// </summary>
    public static readonly DiagnosticDescriptor RefusalInsideAnExpression =
        new("PC0142", DiagnosticSeverity.Error, "refusal inside an expression");

    /// <summary><c>expect refuse</c> on a method that cannot refuse (spec 25.3).</summary>
    public static readonly DiagnosticDescriptor RefusalExpectedOfAMethodThatCannotRefuse =
        new("PC0143", DiagnosticSeverity.Error, "expected refusal of a method that cannot refuse");

    /// <summary>
    /// A construct that would end the program, in a project whose <c>protocross.config.xml</c> forbids it
    /// (spec 10.4, 19).
    /// </summary>
    public static readonly DiagnosticDescriptor TerminationForbidden =
        new("PC0144", DiagnosticSeverity.Error, "termination forbidden");

    /// <summary>A name holding a letter or digit outside ASCII (spec 6.3).</summary>
    public static readonly DiagnosticDescriptor NonAsciiIdentifier =
        new("PC0145", DiagnosticSeverity.Error, "identifier is not ASCII");

    /// <summary>A test's name that ends in whitespace (spec 25.3).</summary>
    public static readonly DiagnosticDescriptor TestNameEndsInWhitespace =
        new("PC0146", DiagnosticSeverity.Error, "test name ends in whitespace");

    // ------------------------------------------------------- lists

    /// <summary>
    /// A list of lists: a type written <c>repeated repeated T</c>, or a list whose element is itself a
    /// list (spec 8.1, 14.1).
    /// </summary>
    public static readonly DiagnosticDescriptor NestedList =
        new("PC0147", DiagnosticSeverity.Error, "lists do not nest");

    /// <summary>
    /// An element of a list whose type is not the list's element type, whether the list's type was
    /// expected where it is written or taken from its other elements (spec 14.1).
    /// </summary>
    public static readonly DiagnosticDescriptor ListElementTypeMismatch =
        new("PC0148", DiagnosticSeverity.Error, "list element has the wrong type");

    /// <summary>An empty list written where nothing says what it would hold (spec 14.1).</summary>
    public static readonly DiagnosticDescriptor EmptyListWithoutAType =
        new("PC0149", DiagnosticSeverity.Error, "empty list has no type");

    /// <summary>
    /// <c>on_refused refuse</c> after a list's try method, which refuses with no value of its own, so there is none to
    /// pass on (spec 14.1, 16.3.1).
    /// </summary>
    public static readonly DiagnosticDescriptor NothingToPassOn =
        new("PC0150", DiagnosticSeverity.Error, "no refusal to pass on");

    /// <summary>
    /// A list's index, <c>items[i]</c> or <c>items[^j]</c>, that the facts where it is written do not show to be in
    /// range (spec 14.1).
    /// </summary>
    public static readonly DiagnosticDescriptor IndexNotShownInRange =
        new("PC0152", DiagnosticSeverity.Error, "index not shown to be in range");

    /// <summary>A literal index no list has an element at: a negative one, or <c>^0</c> (spec 14.1).</summary>
    public static readonly DiagnosticDescriptor IndexNeverInRange =
        new("PC0153", DiagnosticSeverity.Error, "index is never in range");

    /// <summary>
    /// <c>on_missing</c> after a list's index, which is shown to be in range and has nothing missing to answer
    /// (spec 14.1).
    /// </summary>
    public static readonly DiagnosticDescriptor OnMissingAfterAListIndex =
        new("PC0154", DiagnosticSeverity.Error, "list index takes no on_missing");

    /// <summary><c>m[^k]</c> on a map, whose keys have no end to count from (spec 14.2).</summary>
    public static readonly DiagnosticDescriptor MapKeyFromTheEnd =
        new("PC0155", DiagnosticSeverity.Error, "map key counted from the end");

    /// <summary>
    /// A top-level <c>helper fn</c> in sources compiled without a project, which has no namespace to be
    /// declared in (spec 16.4).
    /// </summary>
    public static readonly DiagnosticDescriptor HelperOutsideAProject =
        new("PC0156", DiagnosticSeverity.Error, "helper outside a project");

    /// <summary>
    /// A bare call whose name is both a method the call could reach and a top-level helper (spec 16.4).
    /// </summary>
    public static readonly DiagnosticDescriptor CallNamesAMethodAndAHelper =
        new("PC0157", DiagnosticSeverity.Error, "call names a method and a helper");

    // ------------------------------------------------------- math functions

    /// <summary>
    /// <c>_pCrossMath</c>, or a math function through it, written anywhere but in a call,
    /// <c>_pCrossMath.name(…)</c> (spec 10.5).
    /// </summary>
    public static readonly DiagnosticDescriptor MathFunctionNotCalled =
        new("PC0158", DiagnosticSeverity.Error, "math function not called");

    /// <summary><c>_pCrossMath.name</c> where no math function has that name (spec 10.5).</summary>
    public static readonly DiagnosticDescriptor UnknownMathFunction =
        new("PC0159", DiagnosticSeverity.Error, "unknown math function");

    // ------------------------------------------------------- the configuration file

    /// <summary>An element <c>protocross.config.xml</c> has no setting for (spec 10.4).</summary>
    public static readonly DiagnosticDescriptor UnknownConfigurationElement =
        new("PC2001", DiagnosticSeverity.Error, "unknown configuration element");

    /// <summary>A configured value that is not one the setting accepts (spec 10.4).</summary>
    public static readonly DiagnosticDescriptor UnknownConfigurationValue =
        new("PC2002", DiagnosticSeverity.Error, "unknown configuration value");

    /// <summary>A configuration file that is missing, malformed, or not a ProtoCross one (spec 10.4).</summary>
    public static readonly DiagnosticDescriptor ConfigurationFileCouldNotBeRead =
        new("PC2003", DiagnosticSeverity.Error, "configuration file could not be read");

    /// <summary>A configuration file stating one setting more than once (spec 10.4).</summary>
    public static readonly DiagnosticDescriptor DuplicateConfigurationSetting =
        new("PC2004", DiagnosticSeverity.Error, "duplicate configuration setting");

    /// <summary>
    /// A configuration file stating two settings that cannot both hold: termination forbidden, and checked
    /// overflow or an enum fallback of <c>fail</c>, which end the program (spec 10.4).
    /// </summary>
    public static readonly DiagnosticDescriptor SettingsContradictEachOther =
        new("PC2015", DiagnosticSeverity.Error, "configuration settings contradict each other");

    // ------------------------------------------------------- the driver

    /// <summary>
    /// Two sources of one compilation find different configuration files, or one finds a file and
    /// another none (spec 10.4).
    /// </summary>
    public static readonly DiagnosticDescriptor SourcesDisagreeOnPolicy =
        new("PC2005", DiagnosticSeverity.Error, "sources disagree on policy");

    /// <summary>
    /// Two sources of one compilation would be generated under the same names, or one source is
    /// given twice (spec 5.3).
    /// </summary>
    public static readonly DiagnosticDescriptor SourcesShareGeneratedNames =
        new("PC2006", DiagnosticSeverity.Error, "sources share generated names");

    // ------------------------------------------------------- the project file

    /// <summary>
    /// A project file that is missing, malformed, or not a ProtoCross one, or a directory its
    /// patterns search that could not be listed (spec 5.4).
    /// </summary>
    public static readonly DiagnosticDescriptor ProjectCouldNotBeRead =
        new("PC2007", DiagnosticSeverity.Error, "project could not be read");

    /// <summary>An element or attribute a project file has no meaning for (spec 5.4).</summary>
    public static readonly DiagnosticDescriptor UnknownProjectElement =
        new("PC2008", DiagnosticSeverity.Error, "unknown project element or attribute");

    /// <summary>
    /// A project element that is known but unusable: a pattern or a path that is missing, empty, or
    /// cannot be one, or a setting stated twice (spec 5.4).
    /// </summary>
    public static readonly DiagnosticDescriptor InvalidProjectSetting =
        new("PC2009", DiagnosticSeverity.Error, "invalid project setting");

    /// <summary>A <c>&lt;Sources&gt;</c> or <c>&lt;Tests&gt;</c> element that matches no source (spec 5.4).</summary>
    public static readonly DiagnosticDescriptor ProjectPatternMatchesNothing =
        new("PC2010", DiagnosticSeverity.Warning, "project pattern matches no source");

    /// <summary>
    /// A source a project compiles that finds a configuration file above it other than the one the
    /// project compiles it under (spec 10.4).
    /// </summary>
    public static readonly DiagnosticDescriptor MemberUnderAnotherConfig =
        new("PC2011", DiagnosticSeverity.Warning, "project member is under another configuration file");

    /// <summary>A project whose <c>&lt;Sources&gt;</c> match no source, which no build of it can compile (spec 5.4).</summary>
    public static readonly DiagnosticDescriptor ProjectCompilesNothing =
        new("PC2012", DiagnosticSeverity.Error, "project compiles nothing");

    /// <summary>
    /// A project whose name cannot name the namespace its behavior is declared in (spec 5.4, 24).
    /// </summary>
    public static readonly DiagnosticDescriptor ProjectNameIsNotANamespace =
        new("PC2013", DiagnosticSeverity.Error, "project name is not a namespace");

    /// <summary>
    /// An <c>&lt;UnknownFallback&gt;</c> in <c>protocross.config.xml</c> that does not name one enum and
    /// one of its values, or <c>fail</c> (spec 10.4, 12.1).
    /// </summary>
    public static readonly DiagnosticDescriptor InvalidEnumFallback =
        new("PC2014", DiagnosticSeverity.Error, "invalid enum fallback");

    // ------------------------------------------------------- informational notes

    /// <summary>
    /// A conversion to an open enum that keeps a number the enum does not name, as nothing says
    /// otherwise (spec 12).
    /// </summary>
    public static readonly DiagnosticDescriptor UnnamedNumberIsKept =
        new("PC5000", DiagnosticSeverity.Information, "unnamed number is kept");

    /// <summary>
    /// A read of a field C++ parses as a closed enum and C# as an open one, which the two can read
    /// differently from the same bytes (spec 21.4).
    /// </summary>
    public static readonly DiagnosticDescriptor ClosedEnumReadsDifferByRuntime =
        new("PC5001", DiagnosticSeverity.Information, "closed enum reads differ by runtime");
}
