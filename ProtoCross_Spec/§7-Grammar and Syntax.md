## 7. Grammar and Syntax

This section describes the grammar implemented by the parser. The grammar is still summarized rather
than mechanically exhaustive.

### 7.1 Implemented Grammar

```ebnf
source_file       = { import_decl | extend_decl | factory_decl | helper_decl | test_decl };

import_decl       = "import" "proto" string_literal ";";

extend_decl       = "extend" qualified_name "{" { method_decl } "}";

factory_decl      = "factory" qualified_name "{" { method_decl } "}";

helper_decl       = method_decl;                                     (* one written "helper fn" *)

method_decl       = [ "mut" | "helper" ] "fn" identifier
                    "(" [ parameter_list ] ")"
                    [ "->" type_ref ]
                    [ "refuses" type_ref ]
                    block;

parameter_list    = parameter { "," parameter };
parameter         = identifier ":" type_ref;
type_ref          = [ "repeated" ] qualified_name;                  (* a type keyword, or a message's or enum's name *)

block             = "{" { statement } "}";

statement         = var_decl
                  | return_stmt
                  | refuse_stmt
                  | if_stmt
                  | while_stmt
                  | for_in_stmt
                  | switch_stmt
                  | break_stmt
                  | continue_stmt
                  | block
                  | assignment_stmt
                  | compound_stmt
                  | expression_stmt;

var_decl          = "var" identifier [ ":" type_ref ] "=" expression ";";
return_stmt       = "return" [ expression ] ";";
refuse_stmt       = "refuse" expression ";";
if_stmt           = "if" expression block [ "else" ( if_stmt | block ) ];
while_stmt        = "while" expression block;
for_in_stmt       = "for" identifier "in" expression block;
switch_stmt       = "switch" expression "{" { switch_arm } "}";
switch_arm        = "case" expression { "," expression } block
                  | "default" block;
break_stmt        = "break" ";";
continue_stmt     = "continue" ";";
assignment_stmt   = expression "=" expression ";";
compound_stmt     = expression compound_op expression
                    [ "on_zero" ( expression | "fail" | "refuse" expression ) ] ";";
compound_op       = "+=" | "-=" | "*=" | "/=" | "%=" | "&=" | "|=" | "^=" | "<<=" | ">>=";
expression_stmt   = expression ";";                                  (* a call; see below *)

test_decl         = "test" test_target string_literal
                    "{" { receiver_fixture | test_arg | test_expectation } "}";
receiver_fixture  = "receiver" "{" [ field_list ] "}";
test_arg          = "arg" identifier "=" expression ";";
test_expectation  = "expect" ( "return" expression | "refuse" expression | "fail" ) ";";
test_target       = identifier                                      (* a project's helper *)
                  | qualified_name [ "." "factory" ] "." identifier;

conversion        = expression "as" type_ref                       (* an expression *)
                    [ "on_unknown" ( postfix_expr | "fail" | "refuse" postfix_expr ) ];
membership        = expression "in" ( postfix_expr | type_ref );    (* an expression *)
lookup            = postfix_expr "[" [ "^" ] expression "]"        (* a postfix expression; "^" counts a list's index from the end *)
                    [ "on_missing" ( unary_expr | "fail" | "refuse" unary_expr ) ];
answered_call     = call "on_refused"                              (* a postfix expression *)
                    ( unary_expr | "fail" | "refuse" [ unary_expr ] );
message_literal   = "new" qualified_name "{" [ field_list ] "}";   (* an expression *)
field_list        = field_init { "," field_init } [ "," ];
field_init        = identifier ":" field_value;
field_value       = list_value | expression;
list_value        = "[" [ list_element { "," list_element } [ "," ] ] "]";   (* a primary expression too *)
list_element      = map_entry | expression;
map_entry         = "{" [ field_list ] "}";                         (* a map field's entry *)
```

Normative Requirement:

- The final grammar must be unambiguous.
- Backend code generation must not depend on parser quirks or target-language parsing.
- Semicolons are mandatory after imports, variable declarations, `return`, `refuse`, `break`, `continue`,
  assignment and compound assignment statements, expression statements, test arguments, and test
  expectations.
- The fields of a fixture or a message literal, and the elements of a list, are separated by commas,
  and a comma after the last one is allowed ([13.2](./§13-Messages.md#132-message-construction)).
- `new` is not a keyword. It begins a message literal only when an identifier follows it, and is an
  identifier anywhere else ([6.4](./§6-Lexical%20Structure.md#64-keywords)). A message literal is a primary expression, so it may appear
  wherever an expression may, an unparenthesized `if` or `while` condition included: the brace after
  `new` and a type name is the literal's, and the body's is the first one after it. A list is a
  primary expression too, so it may appear wherever an expression may
  ([14.1](./§14-Repeated%20Fields%20and%20Collections.md#141-supported-operations)).
- `repeated` is not a keyword. It begins a list's type, `repeated double`, only where a type follows
  it, a name or a type keyword, and is an identifier anywhere else
  ([6.4](./§6-Lexical%20Structure.md#64-keywords), [8.1](./§8-Type%20System.md#81-type-sources)). A second `repeated` after the first, `repeated repeated
  double`, is `PC0147`, because lists do not nest.
- `mut` is not a keyword. It marks a method only when `fn` follows it, and is an identifier
  anywhere else ([6.4](./§6-Lexical%20Structure.md#64-keywords), [18](./§18-Mutability.md#18-mutability)).
- `factory` is not a keyword. At the start of a top-level declaration it begins a factory block,
  whatever follows it, and anywhere else it is an identifier ([6.4](./§6-Lexical%20Structure.md#64-keywords), [16.3](./§16-Methods.md#163-factories)). A factory
  block is read as an `extend` block is, and recovers as one does: a member that is not a method is
  `PC0122`, and is skipped with everything up to the next method. A top-level token that begins no
  declaration is `PC0011`, and recovery skips to the next `import`, `extend` or `test`, to a
  `factory` with a name after it, or to `helper fn`.
- `helper` is not a keyword. It marks a method only when `fn` follows it, and is an identifier
  anywhere else. It is read wherever a method is, and at the top level, where `helper fn` begins a
  project's helper ([16.4](./§16-Methods.md#164-helpers)). The binder refuses it in an `extend` block
  ([16.3](./§16-Methods.md#163-factories)).
- A test's target of one name, with no dot, names a project's helper
  ([25.3](./§25-Testing%20and%20Conformance%20Vectors.md#253-author-written-protocross-unit-tests)).
- In a test's target, `factory` as the segment before the method's name says the method is the
  factory's, and the test then needs no receiver fixture. Whether the message has a factory is the
  binder's to say: a target whose message has none, but has a nested type named `factory`, names that
  type's method, receiver and all ([25.3](./§25-Testing%20and%20Conformance%20Vectors.md#253-author-written-protocross-unit-tests)).
- A switch's subject is ended by the brace that opens its arms, as an `if` condition is by its body's,
  and a case's values by the brace that opens the arm. Only an arm may stand between two arms:
  anything else there is reported once and stepped over, braces and all, to the next arm. An arm
  whose brace is missing has an empty body, and inside an arm the next `case` or `default` ends it,
  so an arm still being typed never takes the switch's closing brace for its own. A `case` or
  `default` arm with no switch around it is reported, and its body read as a block
  ([15.3](./§15-Control%20Flow.md#153-switch)).
- `[` after a postfix expression looks up a key, and an `on_missing` clause after the `]` belongs to
  that lookup. Its fallback is a unary expression, as `on_zero`'s is, and the clause ends the postfix
  chain, so `(items[id] on_missing fail).quantity` reads a member of what the lookup gives
  ([14.2](./§14-Repeated%20Fields%20and%20Collections.md#142-maps)). The right side of `in` is a postfix expression when it begins with a name, which the
  binder reads as a map or an enum, and a type otherwise.
- `refuses` is not a keyword. After a method's parameters and return type it begins the method's
  refusal, whatever follows it, and anywhere else it is an identifier. `refuse` and `on_refused` are
  reserved ([6.4](./§6-Lexical%20Structure.md#64-keywords)). An `on_refused` clause after a call's closing parenthesis belongs to that call.
  Its fallback is a unary expression, as `on_missing`'s is, and the clause ends the postfix chain, so
  `(Invoice.factory.create(o) on_refused fail).total` reads a member of what the call gives
  ([16.3.1](./§16-Methods.md#1631-refusals)). A value after `on_refused refuse` is the refusal to refuse with
  instead, a unary expression as a fallback is, after a call to any method that may refuse and after a list's
  try method ([14.1](./§14-Repeated%20Fields%20and%20Collections.md#141-supported-operations)). The clause's statement, or
  the expression around it, ends with a token that begins no value, so `refuse` alone passes the
  refusal on.
- `_pCrossMath` is reserved ([6.4](./§6-Lexical%20Structure.md#64-keywords)). It is a primary expression,
  which the binder accepts only as the receiver of a call: `_pCrossMath.name(…)` calls a math function
  ([10.5](./§10-Numeric%20Semantics.md#105-math-functions)). While the name after its dot is being
  typed, `_pCrossMath.` is a member access awaiting a name, as any other is.
- Braces in a list are an entry of a map field, `{ key: k, value: v }`, with fields written as a
  literal's are ([13.2](./§13-Messages.md#132-message-construction)).
- `on_unknown` is not a keyword. It begins a conversion's clause only when `fail` or a name follows
  it, and is an identifier anywhere else. The clause belongs to the one conversion it follows, and
  its fallback is a postfix expression, so a conversion after it converts the whole conversion
  ([6.4](./§6-Lexical%20Structure.md#64-keywords), [12.1](./§12-Enums.md#121-an-enums-number)).
- A semicolon between fields -- before another field or before the closing brace -- is reported as
  one written where a comma goes, because it was the separator fixtures used before #80. Outside a
  fixture, a semicolon anywhere else among a literal's fields ends them, and the statement the
  literal is in: no expression contains one, so the literal's closing brace is what is missing.
- **An expression statement is a call**: a method call, an `append` included
  ([14.1](./§14-Repeated%20Fields%20and%20Collections.md#141-supported-operations)), or one written in parentheses. Any other expression standing as a statement is
  `PC0099`, a message literal included, and its help says to assign the value or delete the
  statement. Such a statement is nearly always a slip, `total + 1;` written for `total += 1;`, and it
  is refused rather than dropped, because it is not always free of effects: `count / divisor;` can end
  the program under `on_zero fail` ([10.2.1](./§10-Numeric%20Semantics.md#1021-the-on_zero-clause)). An expression that failed to bind has already said why,
  and a statement whose semicolon is missing is one still being typed, which the parser has
  reported. Neither is told as well that it is not a call. A call to a math function only gives a
  value, so one standing as a statement is `PC0099` too, a call the compiler removes included
  ([10.5](./§10-Numeric%20Semantics.md#105-math-functions)).
- Variable declarations may state an explicit type or infer from the initializer.
- Every binary operator is left-associative, and operators bind in the order
  [9.2](./§9-Expressions%20and%20Operators.md#92-operators) gives.
- A compound operator is one token, the longest spelling that fits, so `a>>=b` is `>>=` and never
  `>` followed by `>=`. The right side of a compound assignment is a whole expression, and its
  `on_zero` clause binds as [10.2.1](./§10-Numeric%20Semantics.md#1021-the-on_zero-clause) says a division's does.
- A test declaration must contain an expectation, and a receiver fixture unless it targets a
  factory's method or a project's helper. The parser accepts `receiver`, `arg`, and `expect` members in any order and
  reports missing required members after the block is parsed.
- Parser recovery synthesizes missing tokens and missing names so later compiler stages can continue
  reporting useful diagnostics and editor tooling can still anchor completion points.
- How deeply a construct may nest is bounded, and a chain of member accesses, calls, conversions,
  operators or `else if` branches counts one level per link; see
  [28](./§28-Security%20and%20Determinism.md#28-security-and-determinism).

Open Questions:

- [An exact grammar](./§30-Unresolved%20Questions%20Index.md#3073-an-exact-grammar), post-1.0
