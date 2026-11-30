## 22. IR and Compiler Architecture

This section is implementation-facing, not source-language syntax.

### 22.1 Implemented Pipeline

```text
ProtoCross source
    -> lexer/parser with recovery
    -> syntax tree
    -> import resolution
    -> protobuf descriptor loading
    -> binder: descriptor binding, name resolution, and type checking
    -> typed IR
    -> backend code generation
    -> target-language source
    -> target-language tests/conformance
```

Pipeline gates:

- Configuration-file errors stop before lexing or binding.
- Parse errors do not stop binding. The parser recovers and the binder produces a partial semantic
  model where it has descriptors to bind against.
- Unusable include paths, zero imports, unwritten imports, unresolved imports, missing default
  descriptor loader, and descriptor-load failures stop before binding.
- `CompilationResult.Module` is the partial semantic model. `CompilationResult.EmittableModule` is
  non-null only when the module exists and there are no errors.

### 22.2 Typed IR Requirements

The IR preserves:

- Source locations for diagnostics.
- Declaration sites and stable symbol identities for ProtoCross-declared methods, parameters, locals,
  and loop bindings.
- Descriptor identities for protobuf fields, enum values, message types, and enum types.
- Resolved protobuf type references.
- **Every place a name was written, and which symbol it resolved to**, spanning the name alone rather
  than the construct around it. Recorded as the binder resolves, because that is the only point
  holding both the identity and the range of the name: a type reference resolves to a type and leaves
  no node behind, and the spans a node does carry are extents. A reference that did not resolve is
  not recorded; it refers to nothing. Nor is `append`, which nothing declares
  ([14.1](./§14-Repeated%20Fields%20and%20Collections.md#141-supported-operations)): the append keeps where it was written instead.
- **What was in scope at each point of a method body**: one entry per name that entered a scope, with
  the range it can be written over and the offset it starts resolving from. Recorded where each name
  is declared, because whether a name won is decided there and nowhere else.
- Exact numeric operation kinds: the operator itself, and for a conversion the family it belongs to,
  which decides how each target spells it.
- **How each operation behaves, stamped where it was bound.** Arithmetic, integer division and
  explicit conversion each carry the behavior the project's policy
  ([10.4](./§10-Numeric%20Semantics.md#104-compile-time-policy)) selected, so a backend emits what
  the project asked for and never consults a policy of its own. **Carrying an annotation is not
  being governed by one.** Every arithmetic node carries an overflow behavior and only integer
  arithmetic is governed by it; a shift, a bitwise operator, a comparison and anything in floating
  point carry one that decides nothing. A consumer asks the node whether the annotation applies
  before describing it, which is 10.4's rule, and the node answers rather than each consumer
  re-deriving it.
- **What a name identifies, as an identity that outlives the compilation.** Identity is the
  declaration and never the spelling: for anything ProtoCross declares it is the source the
  declaring name is in together with its offset, and for anything the schema declares it is the
  protobuf fully qualified name. So two locals of one name in sibling blocks are two symbols, one
  field reached bare and through a receiver is one, and the same text recompiled yields the same
  identities. Every source in one compilation carries a distinct identity of its own, its
  `SourceIdentity` -- a path, or the name its caller gave an unsaved buffer -- because a declaration
  site is only unique within a source.
- **Which source each method and each test is declared in.** A module binds every source of a
  compilation together, because a call or a test may reach from one source into another, and it is
  divided back into its sources to emit each to a file of its own. A method says which source it is
  in through its declaration site; a test, which declares nothing a name could refer to, carries its
  source itself. A part divided out this way is not a module its source could have produced alone:
  a call in it may name a method another source declares.
- **A literal's value in one stated representation**: a 64-bit signed integer for a signed type and
  a 64-bit unsigned one for an unsigned type, whatever the width; a double-precision value for both
  floating-point types, and for a `float` literal the value its decimal rounds to in one rounding;
  a boolean or a string for those types; and no value at all where none could be bound. A negative
  integer literal is one literal rather than a negation of a positive one
  ([6.6](./§6-Lexical%20Structure.md#66-numeric-literals)), which is what lets the minimum of a signed type
  be written.
- **What was written, and where what was not written would go.** A node standing for a construct
  nobody wrote spans the empty point where it would be written: the receiver fixture or the
  expectation a `test` is missing stands just inside that test's braces. A node standing for a
  construct written in part spans what was written and *ends* at that point, so a member access
  whose name has not been typed runs from its receiver to the empty point after the dot. Widening
  either over text the author did write makes it the innermost node at every offset of that text,
  and a position query there answers with a construct nobody wrote -- which is what once told a
  caret on a test's header that it stood in the receiver fixture that test was missing.
- Presence checks. `IrFieldPresence` carries the field descriptor rather than a lowered boolean,
  because the two targets spell the test in unrelated ways.
- Field access: a read of a field of the receiver, or of a message reached through links, holding the
  field descriptor, which a presence guard must have established where the field is a message
  ([13.1](./§13-Messages.md#131-field-access)).
- **A message literal, and a test's fixture, as one node.** A literal holds the fields written, in the
  order written, which is the order their values are evaluated in ([9.3](./§9-Expressions%20and%20Operators.md#93-evaluation-order)). A repeated field's
  value is any expression of the field's repeated type: a list node holding its elements where a list
  is written in place, or a whole list the field stores a copy of, such as another message's field,
  a parameter, a local or a call's result ([13.2](./§13-Messages.md#132-message-construction)). A fixture is the same node, built for the message its
  test's target extends, so no consumer handles a fixture and a literal differently.
- **A list written as a value**, `[first, second]`, as the same list node wherever it stands: its
  elements in the order written, and its type, `repeated T`, which the binder takes from what is
  expected of the list or from its elements ([14.1](./§14-Repeated%20Fields%20and%20Collections.md#141-supported-operations)).
- **Whether storing a value copies it.** A message, or a repeated value, that is not a literal -- a
  message's or a list's -- is copied wherever it is stored, in a field or in a local ([13.2](./§13-Messages.md#132-message-construction)). The value answers, so that
  each backend asks rather than deciding what to copy.
- **Which block declared each method, and so whether it has a receiver.** A method's signature says
  whether it is an `extend` block's, a factory's, a factory's helper ([16.3](./§16-Methods.md#163-factories)), or a project's
  helper ([16.4](./§16-Methods.md#164-helpers)). A project's helper belongs to no message, and its signature names none,
  so a backend asks the signature where to declare it rather than reading a stand-in. A test of one
  holds no receiver fixture. A factory's
  method keeps the message it builds as its receiver type, because that is the message whose names it
  shares and whose class the backends generate it into, and a call to one has no receiver at all
  rather than a stand-in. A module lists each factory block, by the message it builds and where its
  `factory` word is written, so a reference to the factory can be followed to it; a factory declares
  no type.
- **A test of a message a method returns, by the fields that matter.** An `expect return` of a
  literal on a method that returns a message is a node of its own, holding the literal. Which fields
  it compares, in what order, and whether each must be set first are asked of the IR, so both
  backends read one answer ([25.3](./§25-Testing%20and%20Conformance%20Vectors.md#253-author-written-protocross-unit-tests)).
- **What a test expects**: a value, that the program ends (`expect fail`), a refusal, which holds what it
  expects the refusal to be, or the fields an expected literal sets. A test holds its target, its
  receiver fixture, whose fields are in the order written, and its named arguments, in the order the
  target declares its parameters rather than the order the test writes them. That is the order both
  backends evaluate them in.
- **Which methods may change their receiver.** A method's signature says whether it is a `mut fn`
  ([18](./§18-Mutability.md#18-mutability)), because a call reaches the signature rather than the method, and the call is
  where it matters: what the receiver is passed as, and whether an argument is passed as a copy.
- **What changes.** An assignment is to a local or to a field, and the two are nodes of their own.
  The target of an assignment to a field is a chain of places rather than reads: the receiver, a
  local, a parameter or a loop binding at its root, and a field at each link after it, none of which
  needed a guard. An append is a node of its own too, a statement holding what it adds to -- such a
  chain, or a local -- and the element. Which place a statement or a call changes, whether a loop changes the elements it
  is given, and whether anything in a method changes a message are asked of the IR rather than
  recorded beside it, so every backend has one answer to each.
- Assignment intent. A compound assignment is not a node of its own: `x += y` is the
  assignment of `x + y` to `x`, whose operation reads the target at the target's own span. It is
  the one place two nodes share a span without one standing inside the other, and a position query
  there answers with the target, which comes first. A compound store to a map's element is the
  same, its target holding the element where its read looked the key up
  ([14.2](./§14-Repeated%20Fields%20and%20Collections.md#142-maps)), and so is one to a list's element, its target holding the element where
  its read read it ([14.1](./§14-Repeated%20Fields%20and%20Collections.md#141-supported-operations)). The one thing the IR says of a
  compound is that its value reads its own target, because where that target is written through an
  element the read has to be evaluated before the target is reached. Which form was written is
  otherwise the syntax tree's to say.
- What a zero divisor does: the fallback, terminal failure for `on_zero fail`, or the refusal for
  `on_zero refuse`, which the division holds where it would hold a fallback.
- **An enum's number.** A conversion between an enum and its `int32` is a node of its own in each
  direction rather than a numeric conversion, since no conversion policy governs it. One to an enum
  carries what it makes of a number the enum does not name: keep it, a fallback, or fail. That is
  stamped by the binder, the default included, so a backend never asks whether an enum is closed
  ([12.1](./§12-Enums.md#121-an-enums-number)). A test of whether a value has a name carries the enum it asks about
  ([12.2](./§12-Enums.md#122-whether-a-value-has-a-name)).
- **Evaluation order, as written.** Every node holds its operands in the order they are written, which
  is the order they are evaluated in ([9.3](./§9-Expressions%20and%20Operators.md#93-evaluation-order)). The IR answers which operands may end the program or
  never finish, the only ones whose order can be seen (`IrEvaluationOrder`), so a backend whose target
  fixes no order of its own knows where to keep it.
- **A map's reads and writes, each as a node of its own.** A lookup holds the map, the key and what a
  missing key gives: a fallback, which it holds too, or `fail`. Whether a map holds a key, `count()`,
  `is_empty()` and two maps compared are nodes of their own or an operator on two maps. An element as a
  place, which is never read, is a node apart from a lookup: the target of a store, or a link of a
  chain of places, written through. A store to one, and the change each of a map's methods makes, are
  statements, and a literal's entries are a node holding them in the order written ([14.2](./§14-Repeated%20Fields%20and%20Collections.md#142-maps)).
  An entry missing its key or its value is refused and still kept, with an error in place of each part
  it lacks, so what was written in it is there to ask about while it is being typed.
  A compound store's place is a copy of what it reads, node for node, with each lookup made the
  element it looked up, so no node stands in two places.
- **A refusal.** A method that may refuse carries the type it refuses with, on its signature, since a
  call reaches the signature and not the method. `refuse` is a statement of its own that ends the method.
  Every call to a method that may refuse is a node around the call holding what a refusal makes of it: a
  fallback, which it holds too, `fail`, or `refuse`, with the value the clause refuses with in place of
  the call's own refusal, where it gives one, held where a fallback would be. A call written with no clause holds that it has
  none, so a backend never meets a call to such a method bare ([16.3.1](./§16-Methods.md#1631-refusals)). A division, a conversion to an
  enum and a lookup whose clause refuses carry that as their behavior, with the refusal where a fallback
  would be, and the IR answers which operation's clause refuses and what with, and which expression of a
  statement stands on its own, once for the binder and both backends.
- **A call to a math function**, holding which function it calls and its arguments, in the order
  written, of the type it gives. An integer `abs` carries the overflow behavior unary `-` carries,
  stamped where it was bound. A call the compiler removes is kept, and answers that it gives its
  argument back, so an editor can still find and describe it and a backend writes the argument alone
  ([10.5](./§10-Numeric%20Semantics.md#105-math-functions)).
- **A switch, as written.** It holds its subject and its arms in the order written. Each arm holds the
  constants it lists, of the subject's type, and its block, and the default arm is the one listing
  none ([15.3](./§15-Control%20Flow.md#153-switch)). A `break` in an arm is the same node as one in a loop: which construct it leaves is the
  shape of the tree around it. Whether an arm can reach its end, where a target writes its own
  `break`, is asked of the IR rather than recorded beside it. It is the question the missing-return
  check asks, so the two cannot disagree.
- Error placeholder nodes and types so one failed bind does not necessarily suppress later useful
  diagnostics: a member access whose name is not written yet, a call of something that cannot be
  called, and a call used for a value its method does not give, each keeping what was written.
- What was written in a construct the binder refused, bound and kept by the node standing where it
  was written. That covers the value of a field a literal or an entry refused, an element where a
  map's entry goes, an `on_unknown` fallback on a conversion whose target is not an enum, and the
  parts of a construct refused whole, such as a lookup of something that is not a map, a conversion
  that cannot be made, or an `in` asked of a value its enum cannot hold, which an error then stands
  for. A conversion's fallback is kept even where its target did not resolve, since the type meant
  may well have been an enum. So it is there to ask about while it is being typed, and every rule that applies to anything bound applies to it: a mutating call there is still one
  inside an expression ([18](./§18-Mutability.md#18-mutability)).

**Every node, and what it keeps.** Each IR type is named here beside the part of the list above that
describes it, and a test fails when one is not, so this contract cannot fall behind the code
unnoticed, as it did before #107 caught it up.

| IR types | What they keep |
|---|---|
| `IrModule`, `IrMethod`, `IrMethodSignature`, `IrParameter`, `IrLocal`, `IrFactory` | Declarations: each method's signature, with the block that declared it, whether it may change its receiver, and what it refuses with; parameters and locals by declaration site; and each factory block by the message it builds |
| `IrTest`, `IrTestArgument` | A test: its target, its source, its receiver fixture and its named arguments |
| `IrTestReturnExpectation`, `IrTestFailExpectation`, `IrTestRefusalExpectation`, `IrTestFieldsExpectation`, `IrTestElementsExpectation` | What a test expects |
| `IrBlock`, `IrVariableDeclaration`, `IrExpressionStatement`, `IrReturn`, `IrIf`, `IrWhile`, `IrForEach`, `IrBreak`, `IrContinue` | Statements and control flow, as written |
| `IrSwitch`, `IrSwitchArm` | A switch, as written |
| `IrAssignment`, `IrFieldAssignment`, `IrAppend`, `IrElementAssignment`, `IrListElementAssignment`, `IrMapUpdate` | What changes |
| `IrRefuse`, `IrRefusableCall` | A refusal |
| `IrThis`, `IrLocalReference`, `IrParameterReference`, `IrMethodCall` | References and calls, each to the identity it resolved to |
| `IrFieldAccess`, `IrFieldPresence` | Field access, and presence checks |
| `IrBinary`, `IrUnary`, `IrConversion`, `IrIntegerDivision` | Exact numeric operation kinds, how each operation behaves, and what a zero divisor does |
| `IrMathCall` | A call to a math function, how an integer `abs` behaves, and whether the call gives its argument back |
| `IrEnumValue`, `IrEnumToNumber`, `IrNumberToEnum`, `IrEnumMembership` | Descriptor identities for enum values, and an enum's number |
| `IrLiteral` | A literal's value in one stated representation |
| `IrMessageLiteral`, `IrFieldInitializer`, `IrList` | A message literal, and a test's fixture, as one node; a list written as a value |
| `IrMapLookup`, `IrMapContains`, `IrMapQuery`, `IrMapElement`, `IrMapEntries`, `IrMapEntry` | A map's reads and writes |
| `IrListQuery`, `IrElementLookup`, `IrElementRead`, `IrListElement`, `IrIndexProof` | A list's count and whether it is empty; an element read by a try method, with what its clause does where there is none; an element read, or written as a place, by an index the binder showed in range, with the facts that showed it |
| `IrMissingMemberAccess`, `IrUncallableInvocation`, `IrValuelessCall` | Error placeholder nodes, and what was written in part |

**Invariants a consumer may rely on.** The list above says what is kept; these say what is true of
all of it, which is what a backend or a host may write code against instead of checking. Each is
asserted over the conformance corpus rather than only stated here, because a promise nothing tests
is one the next change breaks silently.

- **Every node is somewhere, and inside what holds it.** A node carries a source range, and that
  range lies within the range of the node that holds it. So a caret's innermost node can be found by
  descending, and no node claims text belonging to something it is not part of. Two nodes may share
  one range without either standing inside the other -- one pair does, the target of a compound
  assignment and the read of it, and for a field each link of the chain each is reached through --
  which is a question for the position rules in 22.3 and not for this one. Neither holds a node of
  the other: no node is in two places.
- **Every expression has a type, and an error type is the trace of an error.** A bind that failed
  produces a node of the error type rather than a guess or a hole, so a consumer never meets a typed
  node that is quietly wrong. Nothing else produces one: a compilation that reported no error holds
  no error-typed expression, which is what makes it safe for a backend -- handed a module only when
  the compilation succeeded -- never to ask about one.
- **Every reference is resolved or is not a reference.** A node naming something ProtoCross declares
  carries the identity of a declaration the compilation holds; a name that resolved to nothing binds to
  an error-typed node instead of a stand-in symbol, and is not recorded as a use. A consumer
  therefore never holds an identity that answers nothing.
- **Every element read or written by an index rests on what showed it in range.** A backend reads or
  writes one with the target's own indexer and checks nothing ([14.1](./§14-Repeated%20Fields%20and%20Collections.md#141-supported-operations)), so one the binder could not
  show is an error and never reaches a backend, and each that does carries the facts it needed, as a
  condition would write them.
- **Every construct is reachable by one walk.** Each node the compiler can produce is yielded by the
  walk of the module that holds it, so a sweep over the IR -- an editor's, a backend's, a test's --
  sees all of it. A construct added to the language without being added to the walk leaves every
  such sweep silently passing over it.

### 22.3 What a Compilation Answers

**Decided: the model is addressable by position and by identity, and a schema element is answerable
from either side of the file boundary.**

22.2 says what the IR keeps. This says what a caller may ask of it, because a host that cannot ask is
in the same position as one handed nothing. Every question here is answered by walking what the
binder already produced; none of it is cached, and a keystroke produces a new compilation and a new
set of answers over it.

Normative Requirements:

- **What is at this offset**, in the syntax tree and in the typed IR, with the chain of nodes above
  the answer and a correspondence between the two trees by span. Containment includes both ends, so a
  caret that has just finished typing a name still finds it.
- **What a bare identifier written here could mean**: the names in scope, with their types and
  declarations, and the receiver they are looked up against. Everything offered binds and nothing that
  binds is missing, which is what makes the answer safe to accept without re-checking.
- **Which schema types a name written here may resolve to**: those of the production schema closure
  in production behavior, and every schema's anywhere else
  ([25.3.1](./§25-Testing%20and%20Conformance%20Vectors.md#2531-test-sources-and-the-two-builds)).
  In a compilation with test sources the two differ, and a type only a test source's schema declares
  is `PC0089` in a production method, so a host offering type names asks this rather than listing
  every type the compilation loaded. Whether two types share a simple name is asked of the same
  answer, since a production method cannot see the test schema's type to be confused by it.
- **A part nobody wrote answers only where it would be written.** 22.2's rule about recovered nodes,
  read from the caller's side: every offset is answered, and an offset over text the author did write
  is answered with something the author did write. A caret on the target of a `test` missing its
  receiver fixture stands in the test's header, so it is not inside a value-bearing part of that test
  and no bare name is looked up there.
- **Which symbol a name means, where it is declared, and everywhere it is used.** Identity is the
  declaration, never a spelling: two locals of one name in sibling blocks are two symbols, and one
  field reached bare and through a receiver is one.
- **Every name a file resolved, as one sequence in source order**, each spanning the name alone and
  saying what it resolved to and whether that use declared, read or wrote it. The same facts as the
  question above, asked of the file instead of of a symbol, because a caller describing the whole
  file -- classifying it ([6.5](./§6-Lexical%20Structure.md#65-source-classification)) -- would
  otherwise ask about a position once per name in it and scan the same answer each time.
- **Where a schema element is declared and what was written about it**, reachable both from the
  descriptor and from the identity the IR carries for it. The second is not a convenience: a name in
  type position leaves no IR node, so an identity is the only handle a caret there produces.
- A declaration answers with **two ranges** -- the whole construct and the name inside it -- on both
  sides of the file boundary, because an editor asks for both and derives neither. The name always
  lies inside the construct.
- **Absence is ordinary and is not an error.** A schema with no comments, a descriptor set built
  without source info, a well-known type `protoc` resolved from descriptors compiled into itself, a
  `.proto` that cannot be read, one edited since the descriptors were built: each yields a
  declaration with no site, or no documentation, or both. A caller that wants to navigate asks about
  the site and a caller that wants to explain asks about the documentation.

**Decided: the IR is public in-process types, with no compatibility promise in 1.0 and no serialized
format.** The backends and the editor in this repository consume it in process, and nothing outside it
can load a backend in 1.0, so a promise would restrict every 1.x change for nobody's benefit. The IR
has to stay free to change, for the Python backend above all. What has to stay consistent is the output
([27.2](./§27-Versioning%20and%20Compatibility.md#272-compatibility-policy)).

**Decided: third-party backends are not supported in version 1.**

- Ideally a new backend joins this project, though nothing can make one.
- There is no plan yet for a standard IR that compiles into any language one chooses. The IR is close
  to being one, and nothing fundamental stands in the way of it later, if there is demand to take the
  project that way.
- A promise about the IR comes with that support, not before it.

