namespace IKVM.CoreLib.Compiler;

/// <summary>
/// What the code of an 'invokedynamic' call site refers to, once its helper type is defined.
/// </summary>
/// <typeparam name="TClrField">The representation of a .NET field.</typeparam>
/// <typeparam name="TClrMethod">The representation of a .NET method or constructor.</typeparam>
/// <param name="Field">
/// The static field that holds the call site, an <c>IKVM.Runtime.IndyCallSite&lt;D&gt;</c> over the delegate type of the
/// call site's target.
/// </param>
/// <param name="GetTargetMethod"><c>IndyCallSite&lt;D&gt;.GetTarget</c>, which returns the delegate the call site is linked to.</param>
/// <param name="StubParameterCount">
/// The number of parameters of the bootstrap stub. It is less than the number of the call site's arguments when those are
/// more than eight, because the delegate type packs them.
/// </param>
readonly record struct IndyCallSiteDefinition<TClrField, TClrMethod>(TClrField Field, TClrMethod GetTargetMethod, int StubParameterCount)
    where TClrField : class
    where TClrMethod : class;
