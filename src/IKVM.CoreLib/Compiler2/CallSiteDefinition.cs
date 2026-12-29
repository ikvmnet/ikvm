namespace IKVM.CoreLib.Compiler2;

/// <summary>
/// The helper type of an invokedynamic instruction. Its static field holds the call site, which calls the stub at first. The stub links the call
/// site, so that it calls the right method from then on.
/// </summary>
/// <param name="Field">The static field with the call site.</param>
/// <param name="GetTargetMethod">The method that gets the delegate which the call site calls now.</param>
/// <param name="CreateMethod">The method that creates the call site for the delegate of the stub.</param>
/// <param name="Stub">The stub, a static method.</param>
/// <param name="StubParameterCount">
/// The number of its parameters. The call site can have more arguments, because the delegate type packs them if there are too many.
/// </param>
/// <param name="StubGenerator">What the code of the stub is written to.</param>
/// <param name="InitializerGenerator">What the code of the static initializer is written to, which creates the call site.</param>
/// <typeparam name="TCilGenerator">What the CIL is written to.</typeparam>
/// <typeparam name="TClrField">The representation of a .NET field.</typeparam>
/// <typeparam name="TClrMethod">The representation of a .NET method or constructor.</typeparam>
readonly record struct CallSiteDefinition<TCilGenerator, TClrField, TClrMethod>(TClrField Field, TClrMethod GetTargetMethod, TClrMethod CreateMethod, TClrMethod Stub, int StubParameterCount, TCilGenerator StubGenerator, TCilGenerator InitializerGenerator)
    where TCilGenerator : notnull
    where TClrField : notnull
    where TClrMethod : notnull;
