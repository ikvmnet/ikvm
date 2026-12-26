#if IMPORTER
using IKVM.Reflection;
#else
using System.Reflection;
#endif

namespace IKVM.Runtime;

/// <summary>
/// What the code of an 'invokedynamic' call site refers to, once its helper type is defined.
/// </summary>
readonly struct IndyCallSiteDefinition
{

    /// <summary>
    /// Initializes a new instance.
    /// </summary>
    public IndyCallSiteDefinition(FieldInfo field, MethodInfo getTargetMethod, int stubParameterCount)
    {
        Field = field;
        GetTargetMethod = getTargetMethod;
        StubParameterCount = stubParameterCount;
    }

    /// <summary>
    /// Gets the static field that holds the call site, an <c>IKVM.Runtime.IndyCallSite&lt;D&gt;</c> over the delegate
    /// type of the call site's target.
    /// </summary>
    public FieldInfo Field { get; }

    /// <summary>
    /// Gets <c>IndyCallSite&lt;D&gt;.GetTarget</c>, which returns the delegate the call site is linked to.
    /// </summary>
    public MethodInfo GetTargetMethod { get; }

    /// <summary>
    /// Gets the number of parameters of the bootstrap stub. It is less than the number of the call site's arguments when
    /// those are more than eight, because the delegate type packs them.
    /// </summary>
    public int StubParameterCount { get; }

}
