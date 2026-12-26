namespace IKVM.CoreLib.Compiler;

/// <summary>
/// A generic method of the runtime, with one type parameter, that compiled code calls.
/// </summary>
internal enum GenericHelperMethod
{

    /// <summary>
    /// <c>ByteCodeHelper.MapException&lt;T&gt;</c>: maps a caught exception to the one of type T that a handler catches.
    /// </summary>
    MapException,

    /// <summary>
    /// <c>ByteCodeHelper.anewarray_ghost&lt;T&gt;</c>: creates an array of a ghost interface, with elements of type T.
    /// </summary>
    AnewarrayGhost,

    /// <summary>
    /// <c>ByteCodeHelper.LoadMethodType&lt;T&gt;</c>: loads the method type that the delegate type T stands for.
    /// </summary>
    LoadMethodType,

    /// <summary>
    /// <c>ByteCodeHelper.LinkIndyCallSite&lt;T&gt;</c>: links an 'invokedynamic' whose target has the delegate type T to the
    /// 'java.lang.invoke.CallSite' that its bootstrap method returned.
    /// </summary>
    LinkIndyCallSite,

    /// <summary>
    /// <c>ByteCodeHelper.DynamicLinkIndyCallSite&lt;T&gt;</c>: does the same if the signature names a type that could not be
    /// loaded.
    /// </summary>
    DynamicLinkIndyCallSite,

    /// <summary>
    /// <c>ByteCodeHelper.DynamicBinderMemberLookup&lt;T&gt;</c>: looks up a member that is bound at run time, and returns a
    /// delegate of type T that calls it.
    /// </summary>
    DynamicBinderMemberLookup,

}
