# C# backend reference

[Feature index](Feature-Index.md) · [Architecture](ARCHITECTURE.md) · [IR](IR.md) · [C++ backend](Cpp-Backend.md)

`CSharpBackend` consumes typed IR only. Follow IR behavior annotations, shared `IrMutation` / `IrFlow`, and protobuf name mapping in `NameConventions`. Preserve byte-for-byte output compatibility when refactoring. See [spec §23](../ProtoCross_Spec/§23-Backend%20Conformance%20Requirements.md) and [API strategy §24](../ProtoCross_Spec/§24-Generated%20API%20Strategy.md).

| Topic | Source and entry symbols | Relevant tests |
| --- | --- | --- |
| Production entry and files | [Emitter]: `CSharpBackend.Emit`, `EmitExtensionClass`, `EmitFactoryClass`, `EmitHelpersClass`, `EmitMethod`; extension methods, factory classes and a project's helpers in `<stem>.g.cs`, plus `ProtoCrossArithmetic.g.cs`. [Dispatch]: `SourceEmission.Emit` partitions sources and collects `GeneratedFile`. | [Backend tests]; [multiple sources] |
| Statements and control flow | [Statements]: `EmitStatement`, `EmitIf`, `EmitSwitch`; [flow]: `IrFlow.NeverFallsThrough` decides section breaks. | [Backend tests]; [switches] |
| Calls and placement | [Emitter]: `Expression`, `EmitCall`; [Context]: `Placement.NamespaceOf` (from `NameConventions.GetCSharpBehaviorNamespace`), `ClassOf`, `FactoryClassOf`, `MethodNameOf`; project namespace and partial class select call targets, a factory's static class its methods', and the helpers' namespace and class a helper's. | [project placement]; [multiple sources] |
| Numeric operations and conversions | [Numeric]: `EmitBinary`, `EmitIntegerDivision`, `EmitUnary`, `EmitConversion`, `EmitNumberToEnum`; [Formatting]: `EmitLiteral`, `FormatFloatingPoint`, `FormatInteger`, `FormatString`. | [Backend tests]; [arithmetic sweep]; [conformance] |
| Math functions | [Math]: `EmitMathCall`, a removed call as its argument alone, `Math`, or `MathF` for a `float`, otherwise, `Min` and `Max` nested from the left, and `Round` with `MidpointRounding.AwayFromZero`; [Runtime]: `EmitOverflowingOperations`, whose `*Abs` negates through the overflow mode's `*Negate`. | [MathFunctionTests](../tests/ProtoCross.Tests/MathFunctionTests.cs); [conformance] |
| Message literals and fixtures | [Literals]: `MessageLiteral`, `FieldInitializer`, `StoredValue`; object initializers preserve field order and copies. | [literal emission]; [fixture order] |
| Mutation, copies and append | [Context]: `Body.ForLocal`, `Body.Collection`, `NamesDeclaredIn`; [Statements]: `WritableMessage`, `WritableField`, `WritableCollection`; [mutation]: `IrMutation.ChangesAMessage`, `IsPassedAsACopy`. | [mutation emission]; [append emission] |
| A list's count and elements | [Lists]: `EmitListQuery`, `EmitElementLookup`, which reads through the runtime's `ElementValue`, `ElementNullable` or `ElementReference` under a fallback, and `ElementOrFail` under `fail`; a refusing one is what its clause's test held (`EmitClauseRefusal`); `EmitElementRead`, a proven index read with the list's own indexer, `^` from the end, and `ListElementPlace` and `EmitListElementAssignment`, the same indexer written to; [Runtime]: `EmitElementHelpers`, whose `Position` compares an index of any integer type with the count exactly. | [conformance] |
| Lists | [Literals]: `ListLiteral` writes a list as a collection initializer, `Held` gives a list parameter where something holds it, `StoredValue` copies one with `CopyOf`; [Context]: `ParameterTypeName` declares a list parameter `IReadOnlyList<T>`, `IsHeldAsAReadOnlyList`; [Statements]: a whole list assigned to a repeated field through `ProtoCrossCollections.Replace` in [Runtime]. | [conformance] |
| Methods that may refuse, and calls to them | [Refusals]: `EmitRefusableCall`, `EmitStandingRefusableCall`, `EmitRefusingInTurn`, `RefusalOut`, `EmitLeavingInTurn`, `EmitBuilt`, `EmitRefused`, `EmitClauseRefusal`, `OrNull`; [Context]: `Outs`, `BuiltNamesIn`, `HeldStemOf`, `Placement.Built`; [Wrappers]: `EmitRefusableChangeThroughACopy`; a refusing method returns `bool` with `out` parameters, each call's `out var` and each refusing clause's local is named once per method, and a clause that refuses is matched against its `…OrNull` helper before its statement. | [refusal emission]; [clause refusal emission]; [conformance] |
| Map reads and writes | [Maps]: `EmitMapLookup`, `EmitMapQuery`, `EmitMapEquality`, `EmitElementAssignment`, `EmitMapUpdate`, `MapEntries`. | [map emission] |
| Wrapper fields (`Int64Value` and the rest) | [Wrappers]: `WrappedScalar`, `IsHeldAsItsValue`, which a list's element is however it is read, `HeldValue`, `IsAValueAlready`, `MessageOf`, `FieldValue`, `HeldPlace`, `StoresThroughAReach`, `EmitStoreThroughAReach`, `EmitChangeThroughACopy`; [Statements]: `Traversed` binds each element of a repeated wrapper as a place, through `ProtoCrossWrappers` in [Runtime]. protoc's C# holds a wrapper field as its value, and the language as a message. | [wrapper emission]; [wrapper review]; [conformance] |
| Runtime support | [Runtime]: `CSharpRuntime.Source`, `Stem`, `EmitDivision`, `EmitMaps`, `EmitEnums`, `EmitWrappers`, `EmitRefusals`, `EmitCollections`, `EmitFloatToInteger`, `EmitFail`; IR behavior selects helpers, and a fallback follows a helper that gives null after `??`, so it is evaluated only where needed. | [Backend tests]; [conformance] |
| Schema type and property names | [Names]: `NameConventions.GetCSharpNamespace`, `GetCSharpTypeName`, `GetCSharpPropertyName`, `GetCSharpValueName`; [Context]: `TypeName`, `EnumValue`, `Escape`. | [namespaces]; [properties] |
| Generated tests and projects | [Tests]: `EmitTests`, `EmitTest`, `EmitRefusingTest`, `EmitRefusalExpectations`, `EmitFailTestDispatcher`, `EmitTestProject`, `UniqueTestMethodName`; [Test runtime]: `CSharpTestRuntime.Source`; [Project]: `CSharpTestProject.Build` writes `ProtoCrossTests.csproj`, or the project `ScaffoldOptions.Settings` names, for the framework they name (`FileNameFor`), compiling each behavior file `ScaffoldOptions.BehaviorFileNames` names and each test file, with the SDK's default items off, so nothing else beside them is compiled, such as protoc's own C# or an earlier build's tests (`EmitTests`, `EmitBehavior`). | [Backend tests]; [scaffolds]; [scaffold behavior files]; [scaffold execution]; [protoc output beside the behavior] |

[Emitter]: ../src/ProtoCross.Backend.CSharp/CSharpBackend.cs
[Statements]: ../src/ProtoCross.Backend.CSharp/CSharpBackend.Statements.cs
[Numeric]: ../src/ProtoCross.Backend.CSharp/CSharpBackend.Numeric.cs
[Formatting]: ../src/ProtoCross.Backend.CSharp/CSharpBackend.LiteralFormatting.cs
[Context]: ../src/ProtoCross.Backend.CSharp/CSharpBackend.EmissionContext.cs
[Tests]: ../src/ProtoCross.Backend.CSharp/CSharpBackend.Tests.cs
[Dispatch]: ../src/ProtoCross.Core/Backend/SourceEmission.cs
[flow]: ../src/ProtoCross.Core/Semantics/IrFlow.cs
[mutation]: ../src/ProtoCross.Core/Semantics/IrMutation.cs
[Literals]: ../src/ProtoCross.Backend.CSharp/CSharpBackend.MessageLiterals.cs
[Maps]: ../src/ProtoCross.Backend.CSharp/CSharpBackend.Maps.cs
[Math]: ../src/ProtoCross.Backend.CSharp/CSharpBackend.Math.cs
[Lists]: ../src/ProtoCross.Backend.CSharp/CSharpBackend.Lists.cs
[Refusals]: ../src/ProtoCross.Backend.CSharp/CSharpBackend.Refusals.cs
[Wrappers]: ../src/ProtoCross.Backend.CSharp/CSharpBackend.Wrappers.cs
[Runtime]: ../src/ProtoCross.Backend.CSharp/CSharpRuntime.cs
[Names]: ../src/ProtoCross.Core/Backend/NameConventions.cs
[Test runtime]: ../src/ProtoCross.Backend.CSharp/CSharpTestRuntime.cs
[Project]: ../src/ProtoCross.Backend.CSharp/CSharpTestProject.cs
[Backend tests]: ../tests/ProtoCross.Tests/BackendTests.cs
[multiple sources]: ../tests/ProtoCross.Tests/BackendTests.MultiFile.cs
[switches]: ../tests/ProtoCross.Tests/BackendTests.Switch.cs
[project placement]: ../tests/ProtoCross.Tests/BackendTests.ProjectNamespace.cs
[arithmetic sweep]: ../tests/ProtoCross.Tests/Conformance/ArithmeticSweepTests.cs
[conformance]: ../tests/ProtoCross.Tests/Conformance/ConformanceTests.cs
[literal emission]: ../tests/ProtoCross.Tests/BackendTests.CSharpLiterals.cs
[fixture order]: ../tests/ProtoCross.Tests/BackendTests.FixtureOrder.cs
[mutation emission]: ../tests/ProtoCross.Tests/BackendTests.Mutation.cs
[append emission]: ../tests/ProtoCross.Tests/BackendTests.Append.cs
[map emission]: ../tests/ProtoCross.Tests/BackendTests.Maps.cs
[refusal emission]: ../tests/ProtoCross.Tests/RefusalTests.cs
[clause refusal emission]: ../tests/ProtoCross.Tests/ClauseRefusalTests.cs
[wrapper emission]: ../tests/ProtoCross.Tests/BackendTests.Wrappers.cs
[wrapper review]: ../tests/ProtoCross.Tests/WrapperReviewRegressionTests.cs
[namespaces]: ../tests/ProtoCross.Tests/NameMappingTests.CSharpNamespaces.cs
[properties]: ../tests/ProtoCross.Tests/NameMappingTests.CSharpProperties.cs
[scaffolds]: ../tests/ProtoCross.Tests/ScaffoldTests.cs
[scaffold behavior files]: ../tests/ProtoCross.Tests/ScaffoldTests.BehaviorFiles.cs
[scaffold execution]: ../tests/ProtoCross.Tests/ScaffoldExecutionTests.cs
[protoc output beside the behavior]: ../tests/ProtoCross.Tests/CliTests.ProtocOutput.cs
