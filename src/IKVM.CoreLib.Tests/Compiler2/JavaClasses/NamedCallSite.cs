namespace IKVM.CoreLib.Tests.Compiler2.JavaClasses;

/// <summary>
/// A call site whose constructor is a bootstrap method.
/// </summary>
/// <param name="lookup"></param>
/// <param name="name"></param>
/// <param name="type"></param>
public class NamedCallSite(Lookup lookup, string name, MethodType type) : CallSite(Bootstrap.plain(lookup, name, type).Target);
