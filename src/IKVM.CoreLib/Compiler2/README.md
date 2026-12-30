# The second compiler

`IKVM.CoreLib.Compiler2` compiles the methods of a Java class from bytecode to CIL. It stands beside the first compiler (`src/IKVM.Runtime/compiler.cs`) and does the same job. It is off unless you turn it on:

- at run time with `IKVM_COMPILER2=true` in the environment,
- for `ikvmc` with the option `-compiler2`.

It knows neither `System.Reflection` nor `IKVM.Reflection`, and not even IKVM's own type system. All of that is behind type parameters and interfaces. So the same code compiles classes at run time and in `ikvmc`, and the unit tests can run it without either.

The type parameters with `TJvm` stand for Java's types and members, those with `TClr` for .NET's. `TContext` answers the questions, `TCilGenerator` takes the CIL, and `TLabel` and `TLocal` are what that one has for a label and a local variable. Only the list of CIL instructions, `ILOpCode`, comes from `System.Reflection.Metadata`.

It builds on [`CodeAnalysis`](../CodeAnalysis/README.md), which decodes and verifies a method. Read about that first.

## The four steps

This is the core of `MethodCompiler.Compile`, without the lines for errors and tracing:

```csharp
var code = _decoder.Decode(method);
var analysis = _analyzer.Analyze(code, method);
var layout = MethodLayout<TJvmType>.Create(analysis, _layoutBuffers);
_writer.Write(layout, method, il);
```

| Step | Comes out | What it says |
|---|---|---|
| 1. Decode | `JvmCode` | which instructions there are |
| 2. Analyze | `MethodAnalysis` | the types and the variables at every instruction. The code is correct if it gets this far. |
| 3. Lay out | `MethodLayout` | the order in which the instructions are written, and where try blocks begin and end |
| 4. Write | the CIL | |

Each step gets the result of the one before and makes a new one. Nobody changes a result after it has been handed out. Each result also leads to the ones before: `layout.Analysis.Code` is the code.

One `MethodCompiler` compiles one method of a class after the other. In IKVM, `CompileMethodBody` in `src/IKVM.Runtime/RuntimeByteCodeJavaType.FinishContext.cs` calls it for each method when a class is written, or the first compiler instead. That is a good place for a first breakpoint.

## An example

```java
static void run()
{
    try
    {
        work();
    }
    finally
    {
        close();
    }
}
```

`javac` writes the finally block twice: once for the normal way out, and once in a handler that catches everything and throws it again. The exception table has one entry: for instruction 0, go to 3.

| Index | Instruction | |
|---|---|---|
| 0 | `invokestatic work` | the try block |
| 1 | `invokestatic close` | the normal way out |
| 2 | `goto 7` | |
| 3 | `astore 0` | the handler |
| 4 | `invokestatic close` | |
| 5 | `aload 0` | |
| 6 | `athrow` | |
| 7 | `return` | |

The layout sees that the handler only cleans up. .NET has fault handlers for that, which throw the exception again by themselves. So the handler moves behind its try block, and the instructions that store, load and throw the exception are left out.

The two numbers of an item are its first instruction and the one after its last: `Instructions 1-3` are 1 and 2. For the `goto` at 2 nothing is written, because its target comes next.

| Layout item | CIL |
|---|---|
| `TryBegin 0` | `try` |
| `Instructions 0-1` | `call work`<br>`leave L0` |
| `FaultBegin 4-7` | `fault` |
| `Instructions 4-5` | `call close` |
| `FaultExit 5` | `endfinally` |
| `TryEnd` | |
| `Instructions 1-3` | `L0:`<br>`call close` |
| `Instructions 7-8` | `leave L1`<br>`L1:`<br>`ret` |

The `leave` before `ret` looks useless. It keeps the method in stack traces, see below.

## Step 3: the layout

An exception table and the try blocks of .NET are different things:

| Java | .NET |
|---|---|
| An entry protects any range of instructions. | Blocks are nested, or lie side by side. |
| The code can branch into the middle of a range. | A block can only be entered at its beginning. |
| The first entry that fits counts. | The innermost block that fits counts. |
| A handler can be anywhere, and several ranges can share it. | `ILGenerator` writes a handler directly after its block. |
| A handler is ordinary code, and can go on anywhere. | A catch handler is left with `leave`, a fault or finally handler with `endfinally`. |
| The operand stack can have values where a range begins or ends. | The evaluation stack is empty where a block begins or ends. |

The rules for .NET are in ECMA-335, I.12.4.2.

`MethodLayout.Create` gets from one to the other. If the method has no exception table, as nine out of ten, most of this is skipped.

1. `FaultHandlers.FindCandidates` finds the handlers that throw the same exception again and do nothing else with it. Until then it can be in a local variable or stay on the operand stack.
2. `TryBlocks.Create` makes nested blocks from the exception table (`TryBlockTree`). An entry becomes several blocks side by side if it overlaps with another one, or if something branches into its middle.
3. `FaultHandlers.RemoveUnsuitable` takes out the handlers that can't stand after their block after all, and some of those that call a method (see below). If there are any, step 2 is done again without them.
4. `SynchronizedBlocks.Find` finds the blocks of `synchronized` statements. They get a finally handler, which releases the lock on every way out. Java's own releases on the normal ways out are left out then. With a fault handler, a thread of .NET Framework that is aborted right after Java's own release would release the lock twice.
5. `LayoutItems.TryCreate` puts everything in order.
6. `EvaluationStack.FindEmptyMergePoints` says at which merge points the evaluation stack has to be empty.

A catch handler stays where it is. After the try block there are only a few instructions, which store the exception in a variable and leave to the handler. The instructions of a fault handler are copied to every block that needs them.

A fault handler is executed before the runtime has seen the exception, and while the stack of the code that threw is still there. A program can notice that:

- In the handler, an exception that comes from `throw new` has no stack trace yet. If somebody asks for it there, it never gets one.
- If a static initializer has failed and the handler uses the class again, `ExceptionInInitializerError` and `NoClassDefFoundError` change places.
- In a stack trace, the method has the line that threw, not the one in the handler.
- If a .NET caller has an exception filter (`catch ... when`), the filter is executed before the handler. It doesn't see yet what the `finally` block does.
- If a handler calls its own method, and that throws again, and so on, the stack overflows after 70 to 300 levels. That ends the process. The same happens if an exception goes up through that many methods, and the handler in each of them throws another one.

So a handler that calls a method doesn't become a fault handler in two cases:

- Its try block is inside of another one. That can also be the block of a `synchronized` statement.
- It has a `throw` in a try block of its own. The `javac` of Java 8 writes that for every try-with-resources, a current one only if there are several resources, or a `catch` or `finally` block.

The exception is caught instead, and the Java code throws it again at the end. The stack of the code that threw is free before the handler begins, so there can be thousands of levels. The other differences are gone as well.

This has some disadvantages:

- It takes 2 to 6 µs every time, while a fault handler takes next to nothing. The first handler that catches an exception also records its stack trace, which takes another 7 to 14 µs, and more if the stack is deep.
- .NET's own stack trace (`Exception.StackTrace`), which a .NET caller can look at, begins at the handler, because the exception is thrown again there. Java's stack trace is complete.
- If a thread of .NET Framework is stopped while it is in the catch handler, the `finally` block isn't executed, because .NET raises the abort at the first instruction of the Java code after it. Often the class file lets the handler protect this instruction, which only stores the exception. Then the handler is executed again, so the try block around it isn't useless.
- A `synchronized` statement can lose its finally handler (step 4), as in `try { synchronized (lock) { try { return work(); } finally { close(); } } } finally { close(); }`. In front of the `return` there is a copy of the outer `finally` block, which isn't in the block of the lock any more. The handler of the inner `try` statement comes after that, so it isn't in this block either. The way to it leaves the block, but the handler still needs the lock, and a finally handler would release it there.

With the first compiler, the handlers in these two cases are catch handlers, whether they call something or not. So only the second compiler ends the process if such a handler calls nothing, but fails by itself at every level, for example with a wrong array index. That hardly ever happens, and it isn't worth catching every exception for it. All other handlers are fault or finally handlers with the first compiler, and the stack can overflow there, too.

All of these are static methods that take data and return data. Nearly all lists that they need meanwhile are in `LayoutBuffers`, which is used again for the next method.

## Step 4: the writer

`MethodWriter` goes through the layout and writes the CIL for each instruction. The switch over all opcodes is in `MethodWriter.Instructions.cs`. Each of the other files is about one topic. Methods that begin with `Compile` write an instruction of the Java code or a part of the method. Those that begin with `Emit` only write some CIL.

### The two stacks

Values stay on the evaluation stack of .NET as they are on Java's operand stack, as far as that is possible. The most important exceptions:

- An object whose constructor hasn't been called yet isn't there, because .NET creates it with the constructor call.
- At some merge points the evaluation stack has to be empty: at the border of a try block, where a branch leads backwards, and where a stack map frame declares a value as unusable. Each value gets there in a CIL variable: it is stored before the branch and loaded again after the label. A value that can't be used any more is only popped.
- .NET can only convert the topmost value. If an operand further down needs a cast, everything above it is popped into local variables first and pushed again afterwards (`Spill` and `Reload`).
- .NET has nothing like `swap`, `dup_x1` or a `dup2` of two values. The values are popped into local variables and pushed again in the new order (`RearrangeStack`), for example for `a[i]++`.
- Sometimes something has to be below values that are already there: a delegate below the arguments of an `invokedynamic`, or the array with the lengths for `multianewarray`. Then these values wait in local variables as well.

The CIL variable of a parameter stays an argument of the .NET method, unless its value has to be converted first (see below), or the code stores something of another type in it. Every other one becomes a local variable. Variables that come from the same local variable of the Java code and have the same type share one. Two kinds have one of their own: a variable that has a name for a debugger, and one whose only value is a new object. The JIT knows the exact class of what is in a local variable if a single instruction stores into it, and can then call the methods of the object directly, or do without the object. More than 50 of them in a method would cost more than they bring. For the same reason null isn't stored in a variable that still has the null it begins with. That is only certain before the first merge point, because after it the code may be in a loop.

### The two forms of a value

Some values look different in a field, a parameter or a result than on the stack. The context knows both types: `TypeAsSignatureType` and `TypeAsLocalOrStackType`.

- A `byte` of Java is a `System.Byte` in signatures, which is unsigned.
- A value type of .NET is a boxed object for Java code.
- A **ghost interface** is an interface that a .NET type has for Java, although it doesn't implement it in .NET. `java.lang.CharSequence` is one, because Java's `String` is `System.String`. In signatures it is a value type with a field for the object, and on the stack it is just the object.
- A class that can't be loaded is `System.Object`.

`EmitConversionToSignature` and `EmitConversionFromSignature` get from one to the other.

### Where .NET is different

| What | What the writer does | File |
|---|---|---|
| `new` creates an object, and the constructor is called later. | `newobj` does both at the constructor call. Then the object is put wherever the Java code already has a reference to it. | `Objects` |
| Java only finds out when an instruction is executed that a field or a method is missing or private. | The CIL throws that error in the same place (`LinkageError`), and `ikvmc` warns about it. | `LinkageErrors` |
| A class may only be there when the program runs. | The first time, a stub looks for the member and keeps a delegate for it. | `DynamicBinding` |
| `invokedynamic` | Most lambda expressions become a class of their own, which the context writes (`EmitLambdaMetafactory`). Every other call goes through a delegate in a static field. At first that is a stub, which calls the bootstrap method. | `CallSites` |
| Some exceptions of .NET stand for exceptions of Java. | They are mapped when they are caught, and mapped back when they are thrown. | `Exceptions` |
| The JIT can drop a method from stack traces, if its last instruction is a call. | A `leave` stands between the call and `ret`, or a `nop` if the method has a result. The JIT of .NET Framework overlooks a `nop`, so there it is `ldnull` and `pop`. | `Returns` |
| A conditional branch may lead to the next instruction, because nothing is written for what it skips, such as `n++` if nobody needs `n` any more. If two try blocks begin there, the JIT of .NET 9 to 11 ends the process. | A `nop` stands between the branch and its target. | `DirectCodeEmitter` |
| .NET may finalize an object while its constructor is still running. | If the class has a finalizer, `GC.KeepAlive` stands at every exit and in every loop of the constructor. | `Branches` |
| .NET has no `bne`, only `bne.un`. After that, the JIT of .NET 8 and 9 can make an unsigned comparison by mistake: if `x > 0` follows after `x != 0`, a negative number is greater than 0. | `ceq` and `brfalse`. Only a division still compares its divisor with -1 by a `bne.un`, because the mistake only happens with 0. | `Branches` |
| All threads agree on one order of the accesses to volatile fields (JLS 17.4.4). In .NET, a load can come before an earlier store in another field, although both are `volatile.`. | A memory barrier stands after every volatile store. If another one follows and nothing up to there can throw, a single barrier after both is enough. A `long` or a `double` is stored by `Interlocked.Exchange`, which is a barrier itself. A load needs none. | `Fields` |
| Division, shifts, conversions and comparisons have different corner cases. | A few more instructions. | `Arithmetic`, and `CilGenerator` |

### Combining instructions

Some instructions become better CIL together: a comparison and the branch after it, or `bytes[i] & 255`. `MethodWriter.Combining.cs` lists these patterns, each as a whole:

```csharp
// bytes[i] & 255
case [{ OpCode: OpCode.Baload }, { Int32Constant: byte.MaxValue }, { OpCode: OpCode.Iand }, ..]:
    _il.Emit(ILOpCode.Ldelem_u1);
    return 3;
```

`BeginsPattern` has to name the first opcode of each pattern, or else nobody looks for it. A pattern can have up to four instructions (`MaxPatternLength`).

Nothing else may lead into the middle of a pattern, and all of its instructions have to be on the same line of the source, so that a stack trace has the right one. Only a condition that just decides between 0 and 1 can have several lines (`PushesBoolean`), because nothing in it can throw. It has merge points of its own, which are gone afterwards. So it stays a branch if a stack map frame there declares a value as unusable, because such a value has to leave the evaluation stack at a merge point.

## Where the CIL goes

The writer calls a `CilGenerator` (in `IKVM.CoreLib.Cil`) for each instruction. That is an abstract class around a real generator. It keeps nothing, so what has been written can't be taken back.

| | Generator |
|---|---|
| IKVM's runtime | `DirectCodeEmitter`, around `System.Reflection.Emit.ILGenerator` |
| `ikvmc` | the same source, around the `ILGenerator` of `IKVM.Reflection`. When a method is complete, that one gives each branch the short form if its target is near enough. |
| Unit tests | `TestCodeGenerator` lists the instructions and makes a real method of them, `ListingGenerator` only lists them |

`DirectCodeEmitter` also records which line of the source each instruction comes from. In code for debugging, a `nop` stands at the beginning of every line, at which a debugger can stop. Optimized code has none, because the JIT counts the bytes of a method when it decides whether to inline it. It inlines more methods then, so Java's stack traces of optimized code contain fewer frames.

## What it asks

Everything outside is behind one interface, `IMethodCompilerContext`. It consists of the interfaces of the steps, so each step only sees its own part:

| Context | Who asks |
|---|---|
| `IBytecodeDecoderContext` | the decoder |
| `IMethodAnalyzerContext` | the analyzer |
| `IMethodWriterContext` | the writer: what a type, field or method is in .NET, whether the current class can use it, and what has to be added to the class |

There is one context for the class that is being compiled, so nobody has to say which class a question is about. A constant is one of the handles of `IKVM.ByteCode`, such as `FieldrefConstantHandle`.

The writer writes the code itself. Only what is special about a type, a field or a method is written by the context, into the same generator, such as the cast to a ghost interface (`EmitCheckcast`) or the call of a method that is static in .NET (`EmitCall`).

In IKVM, `RuntimeMethodCompilerContext` answers everything. It is in `src/IKVM.Runtime/Compiler2`, together with the handles for types, fields and methods, and with the intrinsics: methods whose calls are replaced by other code. That is only done if the class of every argument is certain. How handles and contexts work is in the [README of `CodeAnalysis`](../CodeAnalysis/README.md#what-it-asks).

## When something is wrong

| What | What happens |
|---|---|
| The bytecode is wrong. | The method gets code that throws a `VerifyError` or a `ClassFormatError` when it is called, and `CompileResult.Error` says why. The other methods of the class can be used. Java would refuse the whole class. |
| An instruction refers to something that can't be used. | Only that instruction becomes the throw of an error. |
| A mistake in the compiler, or in the context | The exception comes out of `Compile`. |

## Tracing

`CompilerEventSource` is an `EventSource` with the name `IKVM.Compiler`. PerfView, `dotnet-trace` and Visual Studio can record it. The start and the stop of each method have the level Informational, those of its steps have Verbose. For example, for a program with the process ID 1234:

```
dotnet-trace collect --process-id 1234 --providers IKVM.Compiler
```

If nobody listens, an event costs next to nothing.

## Not done yet

A dynamic constant (Java 11, JVMS 4.4.10) is decoded and verified, but there is no CIL for it. That makes no difference so far, because IKVM refuses the class file before.

## The tests

They are in `src/IKVM.CoreLib.Tests/Compiler2`.

- Most of them derive from `CompilerTestBase`. They write a class file with `CodeBuilder`, compile a method to a real .NET method, compare the CIL with a listing, and call it. The JIT compiles every one of them, so a test fails if the CIL isn't valid.
- Those that begin with `Isolated` run one part alone. In `IsolatedWriterTests`, for example, a .NET type is only a name and a label only a number.
- `src/IKVM.Tests/Runtime/Compiler2*.cs` run compiled Java classes in the real runtime with this compiler.

To see the CIL of a method, compile its class with `ikvmc -compiler2` and open the DLL in ILSpy or `ildasm`. Without the option you get the CIL of the first compiler, to compare it with.

## The files

| Topic | Files |
|---|---|
| The outline | `MethodCompiler`, `IMethodCompilerContext`, `CompilerEventSource` |
| The layout | `MethodLayout`, `LayoutItems`, `LayoutItem`, `LayoutItemKind`, `LayoutBuffers`, `EvaluationStack` |
| Try blocks | `TryBlocks`, `TryBlockTree`, `TryBlock`, `ProtectedRange`, `Branch` |
| Handlers | `FaultHandlers`, `FaultHandler`, `SynchronizedBlocks` |
| The writer | `MethodWriter.cs` and one file for each topic, `IMethodWriterContext` |
| Small types of the writer | `BranchCondition`, `ComparisonOperand`, `ComparisonResults`, `LineNumberLookup`, `LinkageError`, `CallSiteDefinition`, `IntrinsicArgument`, `FieldAccessKind` |

To get into the code, begin with `MethodCompiler.Compile`, then `MethodLayout.Create`, then `CompileItems` and `CompileInstructions` in `MethodWriter.Body.cs`.
