# ProtoCross

Write the business methods of your protobuf messages once, and generate them as C# and C++ with
defined, tested cross-language semantics. Each construct the language supports has one specified
meaning, down to integer overflow, and the same tests check it in both backends.

C# and C++ are the backends today. Python is planned but **not yet supported**.

## What it looks like

Methods are written against the messages a `.proto` file declares. These two are from
[examples/simpleScript.pcross](examples/simpleScript.pcross), over the `Invoice` and `InvoiceItem`
messages in [invoice.proto](examples/protos/invoice.proto):

```protocross
extend InvoiceItem {
    fn line_total_cents() -> int64 {
        return quantity * unit_price_cents;
    }
}

extend Invoice {
    fn total_cents() -> int64 {
        var total: int64 = 0;

        for item in items {
            total = total + item.line_total_cents();
        }

        return total;
    }
}
```

The compiler generates C# extension methods, in `simpleScript.g.cs`:

```csharp
public static long LineTotalCents(this global::ProtoCross.Examples.InvoiceItem self)
{
    return unchecked(self.Quantity * self.UnitPriceCents);
}

public static long TotalCents(this global::ProtoCross.Examples.Invoice self)
{
    long total = 0L;
    foreach (var item in self.Items)
    {
        total = unchecked(total + global::ProtoCross.Examples.InvoiceItemProtoCrossExtensions.LineTotalCents(item));
    }
    return total;
}
```

and header-only C++ free functions, in `simpleScript.pc.h`:

```cpp
inline ::std::int64_t line_total_cents(const ::protocross::examples::InvoiceItem& self)
{
  return ::protocross_runtime::wrap_mul_i64(self.quantity(), self.unit_price_cents());
}

inline ::std::int64_t total_cents(const ::protocross::examples::Invoice& self)
{
  ::std::int64_t total = 0LL;
  for (const auto& item : self.items())
  {
    total = ::protocross_runtime::wrap_add_i64(total, ::protocross::examples::line_total_cents(item));
  }
  return total;
}
```

So C# calls `invoice.TotalCents()` and C++ calls `protocross::examples::total_cents(invoice)`. The
`unchecked` and `wrap_mul_i64` are the point: what an overflow does is decided once, wrapping unless
the project chooses checked or saturating, and each backend spells that out rather than leaving it to
the target. Signed overflow is undefined behavior in C++, so its arithmetic goes through a small
runtime header instead of the built-in operators.

## Install

ProtoCross is a .NET tool on [nuget.org](https://www.nuget.org/packages/ProtoCross). Installing it
needs the [.NET 10 SDK](https://dotnet.microsoft.com/download) or newer, and running it needs
[`protoc`](https://protobuf.dev/installation/) on `PATH`; a `Grpc.Tools` package already in your NuGet
cache will do instead of the latter.

```bash
dotnet tool install --global ProtoCross
```

That puts `protocross` on your `PATH`, and `dotnet tool update --global ProtoCross` moves it to the
newest release. To pin the version a repository builds with, install it as a local tool instead and
run it as `dotnet protocross`:

```bash
dotnet new tool-manifest
```

```bash
dotnet tool install ProtoCross
```

On .NET 10 it also runs without being installed, as `dnx ProtoCross`. [Building](#building) covers
running it from a clone of this repository.

## Try it

The example is in this repository, so clone it:

```bash
git clone https://github.com/IsaacSherman/ProtoCross.git
```

```bash
cd ProtoCross
```

```bash
protocross examples/simpleScript.pcross -I examples/protos -o generated
```

That writes the C# to `generated/csharp/` and the C++ to `generated/cpp/`. ProtoCross generates only
the behavior; the message classes still come from `protoc --csharp_out` and `--cpp_out`.

To build and run the example's twelve tests in both backends, which also needs CMake, a C++20 compiler
and a protobuf C++ install (see [Optional C++ Smoke Test Dependencies](#optional-c-smoke-test-dependencies)):

```bash
protocross test examples/simpleScript.pcross -I examples/protos -o generated
```

```text
csharp: dotnet test in generated\tests\csharp
cpp: cmake and ctest in generated\tests\cpp
csharp: 12 passed
cpp: 12 passed
every declared test passed in csharp and cpp
```

For a real codebase, a [`.pcproj` project file](#running-the-compiler) names the sources and schemas
so that building is one command, and the [VS Code extension](editors/vscode/README.md) gives live
diagnostics, completion, hover and go to definition.

## Why not protoc and hand-written code?

Protocol Buffers are excellent at defining shared data contracts, but they deliberately stop at data. A `.proto` file can tell C#, C++, Python, and other languages what a message looks like, but it cannot define the behavior that should live with that message. In practice, teams reimplement the same methods in every target language, write parallel test suites using similar-but-not-identical frameworks and extension points, and hope both the implementations and their tests stay semantically identical.

ProtoCross makes that shared behavior a shared, executable contract. Define a method and its declarative tests once; the compiler generates native behavior and test artifacts for each backend, while the conformance suite requires the same observable results everywhere. The goal is not merely similar code in several languages, but behavior we can verify is equivalent as closely as the targets allow, without turning protobuf into a full programming platform.

Hand-writing a method twice, once in C# and once in C++, gives two methods that agree on the cases
someone thought to test. Underneath, the languages disagree: a C# `long` wraps on overflow where C++
signed overflow is undefined, an integer division by zero throws in one and is undefined in the other,
and `MIN / -1` throws in C# even under `unchecked` while C++ traps. ProtoCross gives each such
operation one meaning and holds both backends to it:

- **Defined semantics, tested in both backends.** [docs/reference-semantics.md](docs/reference-semantics.md)
  lists the operations the targets are known to disagree about, what ProtoCross specifies for each,
  and how each backend gets there. One meaning often takes deliberately different code: C++ routes
  signed integer arithmetic through helpers and fixes the order operands run in, and C# converts
  protobuf's wrapper types where they meet a message. The
  [conformance suite](tests/conformance/README.md) compiles the same vectors to both languages, builds
  and runs them, and requires the results to agree, in CI as well as locally. A construct a backend
  cannot emit with the same meaning is refused at compile time rather than emitted differently
  (spec 23).
- **Tests written once, run in every backend.** A `test` declared beside a method is generated into
  xUnit tests and a C++ test executable, and `protocross test` builds and runs both. It passes only
  when every declared test passed in every backend.
- **A deliberately small language.** No I/O, exceptions, inheritance or threads (see
  [Non-Goals](#non-goals)): just enough types and control flow for domain behavior, so that every
  construct can mean the same thing in every target.
- **Where the promise stops.** It covers what a ProtoCross method computes and how it ends. What the
  two protobuf runtimes hand a method after parsing is each runtime's own, and they can read one
  closed enum field differently (spec 21.4). Time and memory are each target's too: a method that
  recurses without end runs out of stack the way its host process does, not the way `fail` does
  (spec 28).

## Status

The language planned for 1.0 is complete. Everything listed below is specified in
[ProtoCross_Spec/](ProtoCross_Spec/README.md), implemented in both the C# and the C++ backend,
and exercised in both by the [conformance suite](#conformance-suite).

Implemented:

- Lexer and recursive-descent parser
- Protobuf descriptor binding via `protoc`
- Name resolution and type checking against real descriptors, including enum types and values
- Typed IR carrying resolved types, source locations, and per-operation arithmetic behavior
- Control flow: `if` / `else if` / `else`, `while`, `break`, `continue`, and `for`-`in`
- `switch` on an integer or an enum. Its arms are braced, `case A, B { ... }`, none falls into the
  next, and `default { ... }` is optional and comes last. A case lists literals and enum values, each
  number once. A `break` in an arm leaves the switch, never the loop around it. The spec has the
  rules in section 15.3, and `default` is now a reserved word.
- Explicit numeric conversions, `x as int64`, which is what makes mixed-width arithmetic writable
- An enum's number, `status as int32`, and an enum from a number, `n as OrderStatus`. A number the
  enum does not name is kept by an open enum and ends the program for a closed one, unless the
  conversion says otherwise with `on_unknown OrderStatus.UNSPECIFIED` or `on_unknown fail`, or the
  project says it once for the enum in `protocross.config.xml`. The fallback is evaluated only for a
  number with no name, as an `on_zero` fallback is only for a zero divisor.
  `status in OrderStatus` asks whether a value has a name. The spec has the rules in sections 12.1
  and 12.2.
- Field presence, `has field`, over proto2, proto3 with and without `optional`, and editions up to
  2023. A schema in a newer edition is refused as it loads; the spec has the rule in section 21.3.
- Maps, read and changed by key and never iterated. Every read says what a missing key gives,
  `prices[sku] on_missing 0` or `on_missing fail`, and the fallback is evaluated only when the key is
  missing. `sku in prices`, `count()` and `is_empty()` ask about a map; `prices[sku] = 5;`,
  `counts[word] on_missing 0 += 1;`, `remove`, `clear`, `add_if_absent`, `replace_if_present` and
  `merge` change one; and writing through a missing key, `items[id].label = "x";`, puts a message
  there first. Two maps compare by keys and values, in any order. A literal gives a map its entries,
  `prices: [{ key: "apple", value: 3 }]`. The spec has the rules in section 14.2, and `on_missing` is
  now a reserved word.
- Message construction, `new InvoiceItem { quantity: 2, unit_price_cents: 300 }`, wherever an
  expression can stand, and a test's fixture is written the same way. A repeated field takes a list,
  `items: [a, b]` or any list of its type, and the values are evaluated in the order written. A
  literal shows no field to be present, so a message field read straight off one still needs a guard.
  The spec has the rules in section 13.2.
- Lists. `var products: repeated double = [low * scale, high * scale];` holds a list in a local, and
  `repeated T` is a parameter's, a result's or a refusal's type too. A list is written wherever a
  value can be, takes its element type from what is expected of it or from its elements, and is
  iterated with `for`. A stored list is a copy, messages and all, and a repeated field takes a whole
  one, `values: products` in a literal or `values = products;`. A test expects a list element by
  element. A list has `count()` and `is_empty()`. `items[i]` and `items[^j]` read an element from
  the start or from the end, and compile only where a guard shows the index is in range:
  `if i >= 0 and i < items.count() { return items[i]; }`. An element at such an index is written
  as a field is, `items[i] = v;` or `boxes[i].grams = 3;`, though not replaced inside a loop over its
  list. `items.try_get_index(i)` and
  `items.try_get_backward_index(j)` read any index, with `on_refused` saying what an index out of
  range gives. The spec has the rules in section 14.1.
- Mutation. A `mut fn` may change its receiver, every other method is read-only, and no method may
  change a parameter. Any method may change its own locals. A singular field is assigned, through
  nested messages if need be, setting each unset one on the way, and `items.append(item);` adds an
  element to a repeated value. A repeated field is assigned a whole list, which it stores a copy of.
  Nothing else clears a repeated value or removes its elements, though a map has `remove` and `clear`,
  as above. A mutating call stands on its own rather
  than inside a larger expression, and nothing inside a `for` may change the field it traverses. The
  spec has the rules in section 18.
- Copies. Storing a message stores a copy unless it is a literal, whether into a local, a field, a
  list or an append. A local holds a copy of the message or repeated value it is given, so changing
  the local never changes what it was copied from, in either backend.
- Factories. `factory Invoice { fn create(options: InvoiceOptions) -> Invoice { ... } }` declares
  the methods that build a message. Every one returns the message and is called on nothing, as
  `Invoice.factory.create(options)`, and a `helper fn` in the block is one only the factory may call.
  A message has one factory. C# generates it as a static class, `InvoiceFactory`, and C++ as a struct
  of static members, in the project's namespace or beside the message. A test targets one as
  `test Invoice.factory.create`, with no receiver, and may expect the message it builds as a literal,
  which is compared by the fields it sets. The spec has the rules in sections 16.3, 24 and 25.3.
- Helpers. `helper fn clamp(level: double, low: double, high: double) -> double { ... }` written at the
  top level of a source is a project's helper: it belongs to no message, and any method or test of the
  project calls it by its bare name, `clamp(rate, 0.0, 1.0)`. Its body follows a factory's rules, and
  it may refuse. Helpers need a `.pcproj`. C# generates them as static methods of `ProtoCrossHelpers`
  in `<Project>.Helpers`, and C++ as free functions in `<project>::helpers`. A test targets one by its
  name alone, `test clamp`. The spec has the rules in sections 16.4 and 24.
- Math functions. `_pCrossMath.min(low, high)`, `_pCrossMath.sqrt(a * a + b * b)` and
  `_pCrossMath.round(ratio)` call one of eight functions, `abs`, `min`, `max`, `sqrt`, `floor`, `ceil`,
  `trunc` and `round`, each with one correct answer that both targets give to the bit. `min` and `max`
  give a NaN for a NaN, `round` takes a tie away from zero, and an integer `abs` of the minimum follows
  the overflow policy. A call that gives its argument back, such as `abs` of a `uint32`, generates
  nothing. `_pCrossMath` is reserved. The spec has the rules in section 10.5.
- Refusals. Any method may refuse, `fn create(options: InvoiceOptions) -> Invoice refuses
  InvoiceRefusal`, ending with `refuse value;` instead of its result, with a type of the author's
  choosing. Every call to one says what a refusal makes of it: `on_refused <fallback>`,
  `on_refused fail`, `on_refused refuse` to pass it on, or `on_refused refuse value` to refuse with a
  value of the caller's own type in its place. A method that only returns is called as
  before. A division, a conversion to an enum and a map lookup may refuse where they have no value:
  `count / seconds on_zero refuse value`, and likewise `on_unknown refuse` and `on_missing refuse`.
  C# and C++ both generate the method as `bool Create(…, out result, out refusal)`, references in C++,
  and a test expects a refusal with `expect refuse`. The spec has the rules in section 16.3.1.
- A compile-time policy file, `protocross.config.xml`, selecting wrapping, checked, or saturating
  integer overflow, what each enum's unnamed numbers become, and whether generated code may end the
  program at all
- C# backend (extension methods, a static class per factory, and one for a project's helpers) and C++
  backend (header-only free functions, a struct per factory, and a namespace for a project's helpers)
- Author-written `test` declarations, generated into xUnit tests and a C++ test executable,
  with `--scaffold` emitting the `.csproj` and `CMakeLists.txt` that build and run them
- A cross-language conformance suite that runs the same vectors in both backends
- Several sources compiled as one program, and a `.pcproj` project file that names them; see
  [Running the compiler](#running-the-compiler)
- A language server, `protocross-server`, and a VS Code extension in
  [editors/vscode](editors/vscode/README.md): live diagnostics, completion, hover, go to definition,
  find all references, highlighting, signature help, the outline, and colouring by meaning

Not implemented: `==` between two messages or two lists (a test compares an expected literal by the
fields it sets, and an expected list element by element, a list of messages by a literal at each
index, instead), asking which member of a `oneof` is set, and the Python backend, which is planned
but not yet started. A `oneof`'s members
are ordinary fields otherwise: each can be read, tested with `has` and assigned, and assigning one
unsets the others. The compiler refuses what it does not implement, such as iterating a map, rather
than emitting something whose semantics differ from the spec.

Not planned: `Result` types, or any other value that holds a refusal. A method that cannot give its
result refuses, and each call says what a refusal makes of it. The spec has the rule in section 19.

## Using ProtoCross

### Running the compiler

```bash
protocross examples/simpleScript.pcross -I examples/protos -o generated
```

That writes `generated/csharp/` and `generated/cpp/`. Pass `-t csharp` or `-t cpp` for one target.

That is the `build` command, which a command line runs when it names no other: `protocross build
examples/simpleScript.pcross …` is the same build. A command is read only from the first argument,
so a source named `build` is written as a path, `./build`.

Several sources are compiled together by naming each of them:

```bash
protocross billing/pricing.pcross billing/discounts.pcross -I protos -o generated
```

They are one program, so a method in either may call one declared in the other, and each is still
generated into files named after it: `pricing.g.cs` and `discounts.g.cs`, `pricing.pc.h` and
`discounts.pc.h`. Nothing is written unless every source compiles.

A project file names them instead, so that building is one command however many there are. This is
`billing/billing.pcproj`:

```xml
<?xml version="1.0" encoding="utf-8"?>
<ProtoCrossProject>
  <Sources Include="src/**/*.pcross" />
  <Tests Include="tests/**/*.pcross" />
  <ProtoPath>../protos</ProtoPath>
</ProtoCrossProject>
```

```bash
protocross billing/billing.pcproj -o generated
```

Patterns and paths are relative to the project's directory. `<ProtoPath>` directories are searched
before any `-I`, and output goes where `-o` says, because a project says what is compiled and not
where it goes. `<Tests>` names sources that are there only to test with: they are compiled, and
their methods generated beside the tests, only when `--test-out` asks for the tests. A project is
built only when it is named, one at a time, and never beside sources of its own (spec 5.4). Its
behavior is declared in a namespace named after it; see
[Calling the generated behavior](#calling-the-generated-behavior).

The compiler needs a `protoc` executable, because it consumes protobuf descriptors rather than
reparsing `.proto` files itself (spec 21.1). It looks at `PROTOCROSS_PROTOC`, then `PATH`, then a
restored `Grpc.Tools` NuGet package, so a separate protoc install is usually unnecessary.

The well-known schemas -- `google/protobuf/timestamp.proto`, `duration.proto`, and the rest -- are
found automatically beside whichever protoc is used, so a schema that imports one needs no `-I` of
its own. They are resolved for the compiler without being generated: both runtimes already ship
them, so they never appear in an emitted project.

A field of one of the wrapper types, such as `google.protobuf.Int64Value`, is the message the schema
declares, in ProtoCross and in C++. protoc's C# declares the value instead, `long?` for an
`Int64Value`, so the generated C# turns one into the other wherever a wrapper moves between a field
and a message. `has limit`, `limit.value`, literals, writes, loops, maps and a `mut fn` called on one
all behave the same in both backends. The spec has the rules in section 24.1.

### Project Configuration

Some questions have more than one defensible answer, and which one you want is a property of your
project rather than of the language. Those answers live in `protocross.config.xml`, next to the code
they govern. The compiler looks for it in the source file's directory and every directory above it,
nearest first -- the way `.editorconfig` is found -- so a repository states its policy once. Sources
compiled together must all find the same file, because one program runs under one policy. A project
settles that for its sources: it compiles under the file its `<Config>` names, or else the nearest one
at or above the project file, and a source under a different file of its own is compiled under the
project's with a warning.

```xml
<?xml version="1.0" encoding="utf-8"?>
<ProtoCross>
  <Arithmetic>
    <Overflow>Wrapping</Overflow>             <!-- Wrapping | Checked | Saturating -->
    <Conversion>WrapOrSaturate</Conversion>
    <DivideByZero>RequireOnZero</DivideByZero>
  </Arithmetic>
  <Presence>
    <UnsetMessageRead>RequireGuard</UnsetMessageRead>
  </Presence>
  <Enums>
    <!-- What a number an enum does not name becomes: a value name, or fail -->
    <UnknownFallback Type="shop.OrderStatus">ORDER_STATUS_UNSPECIFIED</UnknownFallback>
  </Enums>
  <Failure>
    <Termination>Allowed</Termination>        <!-- Allowed | Forbidden -->
  </Failure>
</ProtoCross>
```

Commit it. That is the point: the semantics of your generated code should travel with the
repository, not with whoever remembered which flags to type.

Three of those settings have exactly one legal value today. They are listed anyway, so the whole
language-dependent contract is readable in one file rather than spread between a specification and
a set of defaults nobody wrote down.

**The file wins.** Overflow also has a command-line flag, for trying something without
committing to it, but a flag that contradicts the file is refused rather than quietly applied:

```
error: --arithmetic-overflow saturating contradicts Arithmetic/Overflow = Checked in ...
       The config file wins, so that a build means the same thing however it was run.
       Pass --override-config to use the flag anyway.
```

**Code that runs inside someone else's process can forbid ending it.** `fail` ends the program with
exit code 70, which is right for a command-line tool and wrong for a library loaded into a server.
`<Termination>Forbidden</Termination>` makes every construct that would end the program a compile
error where it is written, each with help that says what to write instead: a fallback, or a refusal
from a method that declares one. Nothing is reinterpreted, so a source that compiles means the same
thing under either setting. Checked overflow ends the program on an overflow, so a file that states
it and forbids termination is refused.

Every mode of every setting is defined for both backends, and the conformance suite tests it in
each. No mode means "whatever C# or C++ happens to do" -- `checked` overflow terminates with the same
exit code and the same message in both, and `saturating` clamps to the same bound. See
[docs/reference-semantics.md](docs/reference-semantics.md) for what each value means in each target,
and spec 10.4 for the rules.

### Generation Commands

The ProtoCross compiler generates behavior and test artifacts. Protobuf message classes are still
generated by `protoc`.

| Artifact | Command |
|---|---|
| C# and C++ ProtoCross behavior | `protocross examples/simpleScript.pcross -I examples/protos -o generated` |
| C# ProtoCross behavior only | `protocross examples/simpleScript.pcross -I examples/protos -t csharp -o generated` |
| C++ ProtoCross behavior only | `protocross examples/simpleScript.pcross -I examples/protos -t cpp -o generated` |
| C# behavior plus generated xUnit tests | `protocross examples/simpleScript.pcross -I examples/protos -t csharp -o generated --test-out generated/tests` |
| C++ behavior plus generated standalone tests | `protocross examples/simpleScript.pcross -I examples/protos -t cpp -o generated --test-out generated/tests` |
| All current ProtoCross behavior and tests | `protocross examples/simpleScript.pcross -I examples/protos -o generated --test-out generated/tests` |
| The same, plus build files that run the tests | `protocross examples/simpleScript.pcross -I examples/protos -o generated --test-out generated/tests --scaffold` |

Output layout:

| Path | Contents |
|---|---|
| `generated/csharp/ProtoCrossArithmetic.g.cs` | C# runtime helpers for ProtoCross arithmetic semantics |
| `generated/csharp/simpleScript.g.cs` | C# extension methods generated from ProtoCross behavior |
| `generated/cpp/protocross_runtime.h` | C++ runtime helpers for ProtoCross arithmetic semantics |
| `generated/cpp/simpleScript.pc.h` | C++ header-only free functions generated from ProtoCross behavior |
| `generated/tests/csharp/simpleScript.tests.g.cs` | C# xUnit tests generated from ProtoCross `test` declarations |
| `generated/tests/csharp/ProtoCrossTestSupport.g.cs` | C# support for `expect fail` tests. Emitted only when the source has one |
| `generated/tests/cpp/simpleScript.tests.cc` | C++ standalone test executable source generated from ProtoCross `test` declarations |
| `generated/tests/csharp/ProtoCrossTests.csproj` | Project that builds and runs the C# tests. Emitted only with `--scaffold`, and named otherwise where a setting says (see [Naming the test projects](#naming-the-test-projects)) |
| `generated/tests/cpp/CMakeLists.txt` | CMake project that builds and runs the C++ tests. Emitted only with `--scaffold` |

The compiler options used in those commands are:

| Option | Meaning |
|---|---|
| `-I`, `--proto_path <dir>` | Directory searched for imported `.proto` files. May be repeated. |
| `-o`, `--out <dir>` | Root directory for generated behavior artifacts. Each backend writes below `<dir>/<target>/`. |
| `--test-out <dir>` | Build the tests too, into this root directory. Each test backend writes below `<dir>/<target>/`. Without it, tests are neither checked nor generated. |
| `--scaffold` | Also write the build file that builds and runs the generated tests. Requires `--test-out`. |
| `--csharp-target-framework <tfm>` | With `--scaffold`: the C# test project's framework, `net8.0` or later. Defaults to `net10.0`. |
| `--csharp-project-name <name>` | With `--scaffold`: the C# test project's name, and so its `.csproj`'s. Defaults to `ProtoCrossTests`. |
| `--cpp-project-name <name>` | With `--scaffold`: the CMake project's name. Defaults to `protocross_tests`. |
| `--cpp-target-prefix <prefix>` | With `--scaffold`: what begins each CMake target, followed by `_`. Defaults to none. |
| `-t`, `--target <list>` | Comma-separated backend list: `csharp`, `cpp`. Defaults to all current backends. |
| `--config <file>` | Use this `protocross.config.xml` instead of searching for one. Not with a project, which settles its own. |
| `--no-config` | Ignore any config file and use the built-in defaults. Not with a project. |
| `--arithmetic-overflow <mode>` | `wrapping` (default), `checked`, or `saturating`. |
| `--override-config` | Let a policy flag win over a setting the config file states. |

To generate the protobuf message classes consumed by generated ProtoCross code, run `protoc`
separately. For example:

```bash
protoc -I examples/protos --csharp_out generated/protobuf/csharp examples/protos/invoice.proto
protoc -I examples/protos --cpp_out generated/protobuf/cpp examples/protos/invoice.proto
```

The C# generated ProtoCross behavior and tests must compile in a project that also includes the
C# protobuf output. The C++ generated ProtoCross behavior and tests must compile with the C++
protobuf output, protobuf headers, and protobuf libraries.

The test projects `--scaffold` writes generate their own message classes, and build only the files
the compiler wrote. So protoc's output can be kept beside the behavior, in `generated/csharp/` or
`generated/cpp/`, and takes no part in `protocross test`. Nor does a file an earlier build left in
either folder.

### Calling the generated behavior

A project declares its behavior in a namespace of its own, named after the project, whichever
messages it extends. The behavior of `acme.billing.pcproj` is in `Acme.Billing` in C# and in
`acme::billing` in C++, spelled as protoc would spell a package of that name:

```csharp
using Acme.Billing;

long cents = invoice.TotalCents();
```

```cpp
#include "pricing.pc.h"

std::int64_t cents = acme::billing::total_cents(invoice);
```

A C# project's extension methods are all in one class, `Acme.Billing.ProtoCrossExtensions`, so a
call can also be written `ProtoCrossExtensions.TotalCents(invoice)`. That is how you choose between
two libraries that each declare a method of one name for one message, and it is why they never
collide: a library declares nothing in a namespace it does not own. Behavior for a well-known type
such as `google.protobuf.Timestamp`, or for a schema another team publishes, is declared in the
project's namespace like any other.

Name a project after the package of its own schemas, `acme.billing.pcproj` for `package
acme.billing;`, and its behavior is declared beside their messages, so the namespace you already
import for the messages brings the behavior with it. A project's name has to be one a package could
have: identifiers separated by periods, each starting with a letter. Renaming the project renames the
namespace.

Sources compiled without a project are not a library, so their behavior is declared beside each
message it extends, in the namespace protoc declares that message in. The example's is in
`ProtoCross.Examples`, beside `Invoice`, so `invoice.TotalCents()` needs only the `using` the
message already did, and in C++ it is `protocross::examples::total_cents(invoice)`.

### Generating ProtoCross Unit Tests

ProtoCross source can include declarative test blocks. The example script includes an Invoice test:

```protocross
test Invoice.total_cents "sums line totals" {
    receiver {
        items: [
            new InvoiceItem {
                quantity: 2,
                unit_price_cents: 300,
            },
            new InvoiceItem {
                quantity: 4,
                unit_price_cents: 125,
            },
        ],
    }

    expect return 1100;
}
```

Generate C# behavior and xUnit test source with:

```bash
protocross examples/simpleScript.pcross -I examples/protos -t csharp -o generated --test-out generated/tests
```

That writes production C# to `generated/csharp/` and generated xUnit tests to
`generated/tests/csharp/`.

Tests are built only when `--test-out` asks for them. Without it the program alone is built, and
its tests are neither checked nor generated, so a test left behind by a rename never stops a release.
With it the tests are part of the build, and nothing is written unless all of it compiles: the
production output of a build whose tests failed would look like a finished one.

Generated test source is not runnable on its own: it needs a project that also compiles the
generated behavior and the protobuf message classes. Adding `--scaffold` writes that project too,
so there is nothing left to wire up by hand:

```bash
protocross examples/simpleScript.pcross -I examples/protos -t csharp -o generated --test-out generated/tests --scaffold
```

```bash
dotnet test generated/tests/csharp/ProtoCrossTests.csproj
```

The emitted project pins the packages it needs, compiles the behavior directory, and generates the
protobuf C# types during the build through `Grpc.Tools`, so no separate `protoc` run is required.
Visual Studio discovers the generated `[Fact]` tests from it normally.

Without `--scaffold` the same result takes a hand-written SDK-style xUnit project referencing the
generated protobuf C# types, the generated ProtoCross behavior source, `xunit.v3`, and
`xunit.runner.visualstudio`.

For C++, the same flags generate a small standalone test program and a CMake project that builds
and runs it:

```bash
protocross examples/simpleScript.pcross -I examples/protos -t cpp -o generated --test-out generated/tests --scaffold
```

```bash
cmake -S generated/tests/cpp -B generated/tests/cpp/build
```

The emitted `CMakeLists.txt` locates protobuf with `find_package(Protobuf CONFIG REQUIRED)`, which
carries the Abseil and `utf8_range` libraries protobuf 4.x split out, and generates the protobuf C++
sources during the build. Point it at an install CMake cannot find on its own with
`-DCMAKE_PREFIX_PATH=<prefix>`; for this repository's vcpkg install that is
`vcpkg_installed/x64-windows`. Then:

```bash
cmake --build generated/tests/cpp/build --config Debug
```

```bash
ctest --test-dir generated/tests/cpp/build -C Debug --output-on-failure
```

The executable prints one line per test and a summary, and returns `0` when all generated ProtoCross
tests pass and non-zero otherwise:

```text
[ok] protocross.examples.Invoice.total_cents: sums line totals
protocross: 12 test(s), 0 failed
```

Passing `--run <name>` runs a single test instead; that is how the driver observes a test that
expects the process to terminate, described next.

### Running the Tests in Every Backend

`test` does all of that for every backend, then runs what it built and says whether each declared
test passed in each:

```bash
protocross test examples/simpleScript.pcross -I examples/protos -o generated
```

```text
csharp: dotnet test in generated\tests\csharp
cpp: cmake and ctest in generated\tests\cpp
csharp: 12 passed
cpp: 12 passed
every declared test passed in csharp and cpp
```

It passes only when every declared test passed in every backend tested.
- **Each backend is held up against the tests the sources declare,** not only against the other.
  So a backend that ran fewer fails the run, whether its test project did not build or its driver
  stopped.
- **A tool that reports a failure fails the run,** even after every test passed: `dotnet test`
  failing in a step after its tests, say.
- **Each step may take 30 minutes** before it is stopped as hung, which fails the run: `dotnet test`,
  or one of cmake's configure, build and `ctest`. A project sets another limit with
  `<TestRun StepTimeout="45m" />`, in seconds, minutes or hours (`90s`, `45m`, `2h`), up to `24h`.
- **A missing tool ends the run before anything is written,** with exit code 2 and what to install.
  `-t csharp` or `-t cpp` tests one backend on purpose.
- **It writes into the usual directories.** The tests go to `--test-out`, which defaults to
  `<out>/tests`, and each project builds beside them, so a second run builds on the first.
- **Exit codes:**
  - 0 when every test passed;
  - 1 for a compile error, or a test that failed or did not run;
  - 2 for a usage or configuration error, or a missing tool.

### Naming the Test Projects

A test project dropped into an existing repository may need another name, an older .NET, or CMake
targets that cannot collide with the repository's own. A project states that once, in `<Scaffold>`:

```xml
<ProtoCrossProject>
  <Sources Include="src/**/*.pcross" />
  <Scaffold>
    <CSharp TargetFramework="net8.0" ProjectName="Acme.Billing.Tests" />
    <Cpp ProjectName="billing_tests" TargetPrefix="billing" />
  </Scaffold>
</ProtoCrossProject>
```

That writes `Acme.Billing.Tests.csproj` targeting `net8.0`, and a CMake project `billing_tests` whose
targets all begin `billing_`. Every setting is optional, and one left out keeps its default. The
same four settings are flags for one build: `--csharp-target-framework`, `--csharp-project-name`,
`--cpp-project-name` and `--cpp-target-prefix`. A flag stands over the project for the setting it
states, and needs `--scaffold` and its target in `-t`.

A value is refused, not rewritten: a framework older than `net8.0`, which the pinned test SDK does not
support, or a name that is not letters, digits and underscores (and, for the C# project, periods
between them). The package versions and the test frameworks are fixed: Google.Protobuf has to match
the protoc that Grpc.Tools runs, and the C# tests are xUnit tests (spec 25.3.2).

### Tests That Expect Failure

`on_zero fail` says no substitute value is correct, so the program stops. A test can assert that:

```protocross
test InvoiceItem.strict_ratio "a zero divisor stops the program" {
    receiver {
        quantity: 0,
        unit_price_cents: 100,
    }

    expect fail;
}
```

A stopped program writes its reason to standard error and exits with code **70** (`EX_SOFTWARE`),
the same in every backend. That is `Environment.Exit` in C# and `std::_Exit` in C++, deliberately
not `Environment.FailFast` or `std::abort`: those are crash-reporting primitives, so on Windows
they hand the process to Windows Error Reporting and to whatever postmortem debugger is registered
-- meaning generated library code could put a dialog on a user's screen. `abort` is also catchable
through `SIGABRT`, so it would not even guarantee the program stops.

Nothing inside a process can observe the process ending, so both backends generate this as an
out-of-process test. The C# backend emits an extra `ProtoCrossTestSupport.g.cs` and a module
initializer that lets the test assembly be relaunched for one named test; the generated `[Fact]`
starts that child and checks its exit code. The C++ driver reruns itself with `--run <name>` and
does the same. Neither needs any wiring from you beyond building the generated files as usual.

## Design

### Vision

The goal is simple: define behavior and its tests once, then transpile both into the languages where the protobuf messages are used.

ProtoCross should let a team write small, explicit methods against protobuf message types:

```protocross
extend InvoiceItem {
    fn line_total_cents() -> int64 {
        return quantity * unit_price_cents;
    }
}
```

That behavior is generated for C# and C++ today. Python is not yet supported; it and potentially other languages are meant to follow, with the same core semantics in each target. Its tests travel with it, so each backend proves the same cases rather than relying on separately maintained test suites to stay aligned.

This is not meant to be a clever language. It is meant to be deliberately plain: old-fashioned pseudocode with enough type information and control flow to express common domain behavior clearly.

### Scope

ProtoCross is built around a small semantic core:

- Protocol Buffer messages and fields are the foundation of the type system.
- Methods are attached to protobuf message types.
- Methods are public.
- Semantics should be explicit and portable across target languages.
- The compiler should lower source code into a typed intermediate representation before emitting target-language code.
- Each target language should have its own backend with documented conformance requirements.

The first target backends are:

- C#, implemented
- C++, implemented
- Python, planned and not yet supported

Other languages may be possible later if the core semantics remain small enough.

### Non-Goals

ProtoCross is intentionally not a general-purpose programming language.

It does not aim to support:

- Exceptions
- Inheritance as a language feature
- Private, protected, or internal methods
- LINQ-style query syntax
- Lambdas or anonymous functions
- Target-language syntactic sugar
- Threading, locks, async, or scheduling primitives
- File, network, console, database, or other I/O
- Reflection-dependent behavior
- A replacement for `.proto` schemas

These omissions are part of the design. The more ProtoCross depends on target-language-specific features, the harder it becomes to guarantee equivalent behavior across C#, C++, Python, and future backends.

### No Overridable Behavior

A ProtoCross method means one thing, stated once. There are no virtual methods and no override mechanism: a method whose behavior could be replaced from outside would be a second source of truth, which is what the language exists to prevent. The spec records the decision in section 17.

### Compiler Direction

The intended architecture is:

```text
ProtoCross source
    -> parser
    -> protobuf descriptor binding
    -> type checking
    -> typed IR
    -> language-specific backend
    -> generated C# / C++ / Python / ...
```

The typed IR is important. It gives the project a place to define semantics once before target-language code generation begins. Backend output should be judged against the IR and the language specification, not against whatever is convenient in a particular target language.

### Specification

The current draft specification is in:

[ProtoCross_Spec/](ProtoCross_Spec/README.md), one file per numbered section

That document separates:

- Normative language semantics
- Backend and implementation details
- Open design questions

Every question it asked on the way to 1.0 is settled:
[section 30](ProtoCross_Spec/§30-Unresolved%20Questions%20Index.md) records each one as decided or
deferred past 1.0, and [section 31](ProtoCross_Spec/§31-Decision%20Log.md) dates the decisions.

Alongside it, [docs/reference-semantics.md](docs/reference-semantics.md) collects the behavior of
the operations the targets are known to disagree about, in one table: what C# does, what ProtoCross
guarantees, and what each other backend has to emit to match. C# is the reference, and the rows that
depart from it say why. The spec stays normative; that file is the reference the spec's decisions are
read out of.

## Developing ProtoCross

### Building

```bash
dotnet test ProtoCross.slnx
```

That is the whole gate. It builds and runs real generated projects in both backends rather than
asserting about strings, so it takes about 7 minutes, and about 15 with the long editing soak below
(`PROTOCROSS_SOAK=1`), which CI always runs. It needs `protoc`, the .NET SDK and a
C++ toolchain on the machine; a test that cannot find what it needs says so and declines rather than
failing, so a short run with a lot of skips means a missing dependency rather than a passing suite.

The SDK feature band is pinned in [`global.json`](global.json), and CI installs whatever it names, so
a build here and a build there are the same build. Warnings are errors in this repository, which is
what makes the pin worth having: an SDK that ships one new analyzer rule would otherwise turn a green
change red on a schedule nobody here controls.

To run the command line from a clone instead of the installed tool, write
`dotnet run --project src/ProtoCross.Cli --` where this README writes `protocross`. The suite packs
the tool and installs it from a scratch feed, then holds what the installed tool writes against what
the built one does, so the package is tested as well as the project. Every assembly and the package
take their version from [`editors/vscode/package.json`](editors/vscode/package.json), and
`protocross --version` prints it.

Three checks are switched off by default, because none is what a person mid-iteration wants to wait
for:

```bash
PROTOCROSS_SWEEP=1 dotnet test ProtoCross.slnx   # every completion item, at every caret, over the whole corpus
PROTOCROSS_SOAK=1 dotnet test ProtoCross.slnx    # a long editing session, watched for leaked work
PROTOCROSS_BENCH=1 dotnet test ProtoCross.slnx -c Release   # the latency budgets, against a fixed corpus
```

The first two are switched on by CI. The third is not, and deliberately: it measures wall-clock
latency, which on a shared runner flakes until the threshold stops describing anything. It also
requires `-c Release` and refuses to run without it, because a Debug reading is not a Release reading
with a constant factor missing. What CI
checks of that work instead is counted work -- compilations per caret move, protoc invocations --
which is deterministic and runs unconditionally. [`docs/performance.md`](docs/performance.md) has the
budgets, the corpus, the procedure and the measured results, and a benchmark run writes
`artifacts/perf/report.md` whether it passes or fails.

In PowerShell the variable is set separately -- `$env:PROTOCROSS_SWEEP = 1` -- and stays set for the
rest of the session, so unset it with `$env:PROTOCROSS_SWEEP = $null` when you want the short run back.

Continuous integration turns both on. [`.github/workflows/ci.yml`](.github/workflows/ci.yml) runs the
full suite on Windows and Linux, both switches thrown, for **changes beyond Markdown in pull requests to `main` or a
sprint branch (`sprints/**`), and pushes to `main`** -- and for nothing else. macOS joins only a pull
request into `main`, which each sprint makes once, because its runner costs about ten times a Linux
one. Pushing to a
feature branch triggers no build, and a pull request left in draft is not tested until it is marked
ready for review. So the cost of ordinary work
is nothing, and the cost of proposing a change is one run of the same suite you would run yourself.

When every changed file is Markdown, the required checks pass after checking the changed paths,
without building or running the suites. This applies to both pull requests and pushes to `main`;
a documentation-only update to a pull request that includes code reuses each suite's successful
validation of the same non-Markdown tree. The record includes code, build inputs, workflows and the
merged base, and is separate for each suite and platform. A changed tree or a missing record runs
the suite; a failed run never records success. Rerunning a workflow explicitly runs the suites again.
Documentation and any tests that read it are checked locally before merging.

A run that skips a gated test fails, rather than passing quickly. A switch that quietly stayed shut
produces a green build indistinguishable from a thorough one, which is the failure this arrangement
exists to prevent; [`report.ps1`](.github/workflows/report.ps1) names the gated tests and refuses a
run that did not perform them.

### Conformance Suite

The compiler's own cross-language test suite lives in
[tests/conformance/](tests/conformance/README.md). Each vector is a `.pcross` file whose `test`
declarations state an expected result once; every backend then compiles, builds, and executes them,
and all backends must agree. It runs the language's constructs in both backends, and above all the
cases where the targets natively disagree: integer overflow wrapping, `on_zero` and `on_zero fail`,
`MIN / -1`, truncating integer division, and IEEE 754 division by zero.

It runs as part of `dotnet test`, and skips with a message naming the missing tool when protoc, a
C++ compiler, or a protobuf C++ install is not available.

```powershell
dotnet test tests\ProtoCross.Tests\ProtoCross.Tests.csproj --filter "FullyQualifiedName~Conformance"
```

### Optional C++ Smoke Test Dependencies

The test suite includes optional C++ smoke tests for generated code:

- a syntax-only test that parses generated ProtoCross headers with generated protobuf headers
- a link-and-run test that builds a tiny executable and verifies generated behavior

They need:

- a C++20 compiler: `clang++`, `g++`, or Visual Studio C++ Build Tools
- protobuf C++ runtime headers containing `google/protobuf/message.h`
- for the tests that link and run, CMake and a protobuf install with its CMake package
  (`protobuf-config.cmake`) and the `protoc` built with it

The repo includes a vcpkg manifest for the native dependency. On macOS, `brew install protobuf` is
enough too. Ubuntu's `libprotobuf-dev` is not, because it ships no CMake package; use vcpkg there.

```powershell
vcpkg install
```

If `vcpkg` is not on `PATH`, run it by full path instead, for example:

```powershell
C:\vcpkg\vcpkg.exe install --triplet x64-windows
```

When using vcpkg manifest mode, the tests look under `vcpkg_installed/<triplet>/include` in the
repository root and in each directory above it, nearest first. They also check `VCPKG_INSTALLED_DIR`,
`VCPKG_ROOT`, each `CMAKE_PREFIX_PATH` prefix, common system install paths, and the explicit override:

```powershell
$env:PROTOCROSS_PROTOBUF_CPP_INCLUDE = "C:\path\to\protobuf\include"
```

Point that at the `include` directory of a complete install rather than at a bare copy of the
headers. The CMake package and matching `protoc` are located beside it, and the tests that build and
execute generated C++ need both. Given headers alone, those tests skip and say which pieces were
missing.

To run only the C++ smoke tests:

```powershell
dotnet test tests\ProtoCross.Tests\ProtoCross.Tests.csproj --filter "FullyQualifiedName~CppSyntaxSmokeTests" --logger "console;verbosity=normal"
```

To run the full suite, including the C++ smoke test when its native prerequisites are available:

```powershell
dotnet test tests\ProtoCross.Tests\ProtoCross.Tests.csproj
```

On Windows, the syntax test can find Visual Studio C++ Build Tools even when `cl.exe` is not already
on `PATH`; it runs MSVC through `VsDevCmd.bat`. The tests that link and run build through CMake and
`find_package(Protobuf CONFIG)`, as `protocross test` does, so they work wherever CMake finds a
compiler and the install: MSVC, gcc or clang, against vcpkg, Homebrew, or protobuf's own CMake install.
If the C++ compiler or protobuf C++ install is not available, the relevant test is skipped with a
message. A fully active local run skips only the gated checks described under
[Building](#building) that were not switched on.

### Architecture

| Project | Role |
|---|---|
| `src/ProtoCross.Core` | Lexer, parser, descriptor binding, type checker, typed IR |
| `src/ProtoCross.Backend.CSharp` | C# code generation |
| `src/ProtoCross.Backend.Cpp` | C++ code generation |
| `src/ProtoCross.Cli` | `protocross` command-line driver, packed as the `ProtoCross` .NET tool |
| `src/ProtoCross.Projects` | Reading a `.pcproj` and settling what each build compiles |
| `src/ProtoCross.LanguageServer` | `protocross-server`, the language server |
| `editors/vscode` | The VS Code extension ([README](editors/vscode/README.md)) |
| `tests/ProtoCross.Tests` | Tests of all of the above, plus the conformance harness |
| `tests/conformance` | Cross-language conformance vectors ([README](tests/conformance/README.md)) |

Backends depend only on the IR, never on the AST.
