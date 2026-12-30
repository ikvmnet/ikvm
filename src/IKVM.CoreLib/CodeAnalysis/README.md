# Code analysis

`IKVM.CoreLib.CodeAnalysis` turns the bytecode of a Java method into something that a compiler can work with. It decodes the `Code` attribute, verifies it by the rules of the JVM specification, and returns what it has found out on the way: the type of every value, which instructions can be executed, and which variables the same method needs in .NET.

It writes no CIL, loads no class, and doesn't know IKVM's type system. What it wants to know about a type, a field or a constant, it asks an interface that the caller implements. Its user is the second compiler in [`Compiler2`](../Compiler2/README.md). Only `InstructionReader` and `StackMapTable` have another one: the code that reads class files, see [What it asks](#what-it-asks).

"JVMS" is The Java Virtual Machine Specification, in the edition for the latest JDK. Where the editions differ, that one counts, and the version of the class file decides which of its rules apply.

## The two steps

```csharp
JvmCode code = decoder.Decode(method);
MethodAnalysis<TJvmType> analysis = analyzer.Analyze(code, method);
```

`method` is whatever the caller uses to name a method. The decoder and the analyzer only pass it on when they ask something about it.

| Step | Goes in | Comes out |
|---|---|---|
| `BytecodeDecoder` | the bytes of the method | `JvmCode`: its instructions and its exception table |
| `MethodAnalyzer` | the `JvmCode` | `MethodAnalysis`: what is known about each instruction, each merge point and each variable |

A decoder and an analyzer work for one class, and do one method after the other. What they return never changes afterwards, so you can keep it for as long as you like.

## An example

```java
static String name(Object o)
{
    String s = "none";
    if (o != null)
        s = o.toString();
    return s;
}
```

This is what comes out for it. The bytes on the left are what `javac` writes, the rest comes from the analysis.

| Index | Bytes | Instruction | Operand stack before it | CIL variable |
|---|---|---|---|---|
| 0 | `12 02` | `ldc "none"` | | |
| 1 | `4c` | `astore 1` | `String` | 2 |
| 2 | `2a` | `aload 0` | | 1 |
| 3 | `c6 00 08` | `ifnull`, to 7 | `Object` | |
| 4 | `2a` | `aload 0` | | 1 |
| 5 | `b6 00 03` | `invokevirtual Object.toString` | `Object` | |
| 6 | `4c` | `astore 1` | `String` | 3 |
| 7 | `2b` | `aload 1` | | 2 |
| 8 | `b0` | `areturn` | `String` | |

Variable 1 is the parameter. Each of the two stores into local variable 1 made a new variable, 2 and 3. At instruction 7 two paths meet, and what it loads can come from either store. So 2 and 3 are one variable from then on, and the analysis says the same about both: a `String`, loaded once.

## Step 1: decoding

`InstructionReader` goes through the bytes, from one instruction to the next. `BytecodeDecoder` checks each instruction and adds it to a `JvmCodeBuilder`, which makes the `JvmCode`.

**There is one form for each operation.** Class files have several encodings for some of them. `JvmInstruction` has one:

- `iload_1`, `iload 1` and `wide iload 1` are all `Iload` with the local variable 1.
- `goto_w` is `Goto`, and `tableswitch` is `LookupSwitch`.
- Whatever pushes a constant other than null is `Ldc`: `iconst_1`, `sipush` and `ldc2_w` too. The value of a number is in the instruction. A string, a class or a method handle is only named by its constant.

What the operands of an instruction mean depends on its opcode. So they are only reachable through properties that say it, such as `LocalIndex`, `BranchTarget`, `Field`, `Method` and `Int32Constant`.

**An instruction is named by its index.** Branches, the exception table and the results use the index in `JvmCode`, which is an `int`. The position in the bytes (`pc` in the specification) is a type of its own, `BytecodeOffset`, so that nobody mixes up the two. It is still needed for error messages, for the line numbers, for the stack map frames and for the scopes of the variables. After the last instruction there is one more entry that stands for the end of the code.

**A constant is a handle of `IKVM.ByteCode`.** An instruction in the class file only contains the index of its constant. The decoder asks for the constant with that index and checks its kind. From then on it is a `FieldrefConstantHandle`, a `ClassConstantHandle` and so on, so that nobody can take one for the other. Where several kinds are possible, it is a `RefConstantHandle` (a field, or a method of a class or an interface) or a `ConstantHandle`, which know their kind. The exception table and the table of the local variables already contain handles, but their types only say what should be there. So the analyzer checks the kind of these, and that of the classes in the stack map frames.

**The static constraints are checked here** (JVMS 4.9.1). They hold for every instruction, even for one that can never be executed: the opcode exists, all operands are there, a local variable is below `max_locals`, a constant has the right kind, a branch leads to the beginning of an instruction.

**Every call of a subroutine gets a copy.** In old class files, the code of a finally block can be there once, as a subroutine: `jsr` calls it and `ret` returns. Class files since Java 7 must not do that any more, and .NET has nothing like it. `Subroutines` puts a copy of the subroutine after each `jsr` that calls it. All instructions that can't be reached without calling it belong to the subroutine. If it can't return, it isn't copied, because the call is no more than a branch then. Afterwards every `ret` returns to exactly one instruction, and the analyzer can treat both like a `goto`.

## Step 2: analyzing

### One walk over the instructions

The analyzer goes through the instructions once, from the first one to the last, and carries the type state with it: what each local variable holds, and what is on the operand stack. For each instruction it checks that the operands have the right types, and changes the type state as the specification says (JVMS 6.5). For most opcodes a table says what they pop and push (`InstructionSignature`). The others are in the parts of `MethodAnalyzer`, one file for each topic.

Every instruction that the exception table covers also leads to the handler, whether it can throw or not (JVMS 4.10.1.6 and 4.10.2.2). So the local variables are merged into the handlers where a range begins, and whenever they have changed.

### Merge points

Every instruction that a branch or an exception leads to is a merge point, because paths can meet there. If the class file has stack map frames, it is every instruction with a frame. The type state of each path is merged into it, and the walk goes on with what is true for all of them.

A branch backwards leads to a merge point that the walk has already passed. If it changes a type there, everything after that point was checked with the wrong type. Then the analyzer first finds the final types of all merge points (`VerifyUntilStable`, the algorithm of JVMS 4.10.2.2), and does the walk again. That is rare.

### Where the types at a merge point come from

| Version of the class file | Types at the merge points |
|---|---|
| up to 49 (Java 5) | The analyzer infers them: whatever the paths have in common (type inference, JVMS 4.10.2). |
| 50 (Java 6) | The class file declares them in stack map frames. If the method fails with those, they are inferred. |
| since 51 (Java 7) | The class file declares them, and what arrives has to be assignable to them (type checking, JVMS 4.10.1). |

Both use the same walk. Only `MethodAnalyzer.StackMapTable.cs`, which reads the frames, and the way in which two types are merged differ.

### CIL variables

Java compilers use one local variable for things that have nothing to do with each other: an `int` in one block, a `String` in the next. In .NET a local variable has one type. So the analyzer makes a new CIL variable for each store, and makes one of several where an instruction can load what any of them has stored. `CilVariables` does that with a union-find structure.

A value on the operand stack at a merge point gets a CIL variable as well, for the places where .NET needs an empty stack.

The analyzer also notes which variables get nothing but a new object, or null (`VariableOriginKind.NewObject`). They have a local variable of their own in .NET, see [The two stacks](../Compiler2/README.md#the-two-stacks).

If the class is compiled with debugging information, all variables that belong to the same variable of the source become one, and it gets the name (`MethodAnalyzer.LocalVariableNames.cs`).

### Types that aren't certain

A class that can't be loaded is no error here. It has a type like every other class, but it can't be compared with others. The specification also demands that an interface is treated like `Object`, so an object of any class can arrive where an interface is expected (JVMS 4.10.1.2). In both cases the analyzer accepts the value, and adds an `OperandConversion` to the instruction that needs more. Whoever compiles the instruction has to put a cast there. If the value arrives at a merge point where another type is known, that type is marked as `IsUnchecked`, and the instruction that uses it later gets the conversion.

A string constant is uncertain as well if `Unsafe.defineAnonymousClass` has put another object in its place. The class file still calls it a `String`, in its stack map frames, too. HotSpot verifies the class before it replaces the constant, and never checks whether the object is a `String`. Here its type is an unchecked `String`, so that there is a cast wherever a `String` is needed.

An `int` that is used as a `boolean` gets a conversion, too, because only its lowest bit counts (JVMS 6.5, `bastore`).

### New objects

Between `new` and the call of its constructor, an object is `Uninitialized`, and hardly any instruction may use it (JVMS 4.10.2.4). In .NET the object doesn't exist yet at this point, because the constructor call creates it. So these values are only there for the analyzer: they are never on .NET's stack (`IsOnEvaluationStack`), and need no variable.

### Before the result is handed out

Some instructions won't be executed as they are in the class file. The analyzer replaces them in a new `JvmCode`, which is the one in the result. The code that it was given stays as it is.

- `jsr` and `ret` become `goto`.
- If the class is compiled without assertions, a `goto` skips each of them, and `nop`s take the place of the instructions that initialize `$assertionsDisabled` (`Assertions`).

## The result

| Question | Answer in `MethodAnalysis` |
|---|---|
| Can instruction `i` be executed? | `analysis[i].IsReachable`. It is also true for code that nothing leads to, if a stack map frame stands there. |
| What is on the operand stack before it, and after it? | `GetIncomingStack(i)`, `GetOutgoingStack(i)` |
| Which instruction has pushed a value? | `GetProducer(entry)` |
| Which operands have to be converted? | `GetConversions(i)` |
| Which CIL variable does it use, and what is in there? | `analysis[i].Variable`, `GetVariable(variable)` |
| Does an instruction load the variable? | `GetLoadCount(variable)` |
| Does something else than the instruction before lead to it? | `analysis[i].MergePointNumber`, `GetMergePoint(i)`, `GetStackValues(mergePoint)` |
| Is it certain that it isn't executed twice in a call? | `IsExecutedOnce(i)`, which is only true before the first merge point |
| What are the variables called in the source, and where? | `Scopes` |

Only ask about instructions that can be executed. For the others there is nothing to know.

**An operand stack is a number.** All values that are on the stack anywhere in the method are in one array, and each knows the one below it. So the number of the topmost value stands for the whole stack. Pushing adds one entry, popping goes to the one below, and the stack before every instruction can still be looked at when the walk is over. `foreach` goes from the top down. `stack[n]` has to walk there, so don't use it in a loop.

## What it asks

Each class that needs something from outside has an interface for it, which is called its context. It lists what the class wants to know, and says nothing about who answers.

| Context | Who asks | About what |
|---|---|---|
| `IBytecodeDecoderContext` | `BytecodeDecoder` | the bytes of a method, and the kinds and values of its constants |
| `IVerificationTypeSystemContext` | `VerificationTypeSystem` | types: is this one an interface, what is its superclass, can it be loaded |
| `IMethodAnalyzerContext` | `MethodAnalyzer` | all of the line above, the parameters and tables of a method, and which field or method a constant names |

The types behind the type parameters `TJvmType`, `TJvmField`, `TJvmMethod` and `TJvmClassMethod` are opaque handles. The code here only passes them around. Whether two types are the same, or whether there is anything behind a handle at all, is a question for the context: `IsSameType` and `IsNil`. For example, `GetField` returns a nil handle if the class doesn't have the field. The default value of a handle is nil. The handles of constants aren't opaque: they come from `IKVM.ByteCode` and have an `IsNil` of their own.

A handle or a context can be a struct or a class. For structs, .NET compiles a version of its own of all this code, in which the questions are ordinary calls that can be inlined. With classes each question is a call through the interface. IKVM uses structs. The unit tests use both.

**Nothing here may load a class.** That can execute Java code, which may need the very class that is being compiled. So everything is loaded before. When a class file is read for this compiler, `MarkCodeConstants` (`src/IKVM.CoreLib/Linking/Method.CodeAttribute.cs`) goes through the instructions and the stack map frames, and marks the constants that they name. `ClassFile.Link` then loads what these stand for. An answer must not load anything either.

## Errors

| Exception | When | What Java throws |
|---|---|---|
| `BytecodeVerificationException` | The code breaks a rule of JVMS 4.9 or 4.10. | `VerifyError` |
| `MalformedAttributeException` | The exception table or an attribute can't be read. | `ClassFormatError` |

The first error ends the analysis, and there is no result. If the error belongs to an instruction, its bytecode offset is at the end of the message.

A method has at most 65,535 bytes of code, but it can be made so that an analysis of it would take hours or more memory than there is. A few limits stop that with a `BytecodeVerificationException`. They are constants whose names begin with `Max`, in `Subroutines`, `ReturningSubroutines`, `Reachability`, `MergePointList` and `MethodAnalyzer`. No method of a real program comes near them.

## Memory

Every method of every class goes through this code, so it creates few objects, and none for each instruction. Three rules:

- What a step hands out are arrays with just the right size, which nobody changes.
- What it needs while it works stays in its object, and is used again for the next method.
- What is only needed for a moment, and is small, is allocated with `stackalloc`.

There is no LINQ and no delegate in here for the same reason.

## Running it alone

You need no class file and no runtime to try out a part. The tests put the code together by hand, and a type is just the number of a row in a table (`FakeTables`):

```csharp
var tables = new FakeTables();
var a = tables.AddClass("A");
var code = new TestCode()
    .AddConstant(OpCode.New, tables.AddClassConstant(a))
    .Add(OpCode.Dup)
    .AddConstant(OpCode.InvokeSpecial, tables.AddMethod(a, "<init>", tables.Void))
    .Add(OpCode.Areturn)
    .ToCode();

var analyzer = new MethodAnalyzer<FakeAnalyzerContext, FakeClassMethod, FakeType, FakeField, FakeMethod>(new(tables, ClassFormatVersion.Java5));
var analysis = analyzer.Analyze(code, new() { ReturnType = a });

// the constructor has been called, so areturn gets an A
analysis.GetIncomingStack(3).Top.Type.Type.Should().Be(a);
```

The tests are in `src/IKVM.CoreLib.Tests/CodeAnalysis`. Those whose names begin with `Isolated` run one part alone, like this one. The others work with real class files.

## The files

| Topic | Files |
|---|---|
| Decoding | `BytecodeDecoder`, `InstructionReader`, `JvmCodeBuilder` |
| The code | `JvmCode`, `JvmInstruction`, `JvmSwitchCase`, `JvmExceptionTableEntry`, `BytecodeOffset`, `BranchTargets` |
| Subroutines | `Subroutines`, `SubroutineBody`, `SubroutineCopy`, `ReturningSubroutines` |
| The walk | `MethodAnalyzer.cs`, then its parts: `Instructions`, `Members`, `Objects`, `OperandStack`, `LocalVariables`, `MergePoints`, `StackMapTable`, `Subroutines`, `Assertions`, `LocalVariableNames`, `Notes` |
| What the walk collects | `MergePointList`, `StoredValue`, `CilVariables` |
| What instructions pop and push | `InstructionSignature`, `StackManagementForm`, `OperandKind` |
| Types | `VerificationType`, `VerificationTypeSystem`, `JvmTypeKind`, `ArrayComponentKind`, `Assignability` |
| Stack map frames | `StackMapTable`, which reads their numbers with the `ClassFormatReader` of `IKVM.ByteCode` |
| The result | `MethodAnalysis`, `InstructionState`, `OperandStack`, `OperandStackEntry`, `OperandConversion`, `MergePoint` |
| CIL variables in the result | `CilVariable`, `CilVariableInfo`, `VariableOrigin`, `VariableOriginKind`, `InitializedVariable`, `LocalVariableScope` |
| Which instructions can be executed | `Reachability` |
| What it asks | `IBytecodeDecoderContext`, `IVerificationTypeSystemContext`, `IMethodAnalyzerContext` |
| Errors | `BytecodeVerificationException`, `MalformedAttributeException` |

To get into the code, read `MethodAnalyzer.cs` from `Analyze` to `VerifyInstruction`, and then `MergeInto` in `MethodAnalyzer.MergePoints.cs`. These are the center of everything.

`IKVM.CoreLib.Verification` has some types with the same names. They belong to `MethodVerifier`, which the first compiler uses, and have nothing to do with these.
