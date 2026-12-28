#if NETFRAMEWORK

namespace System.Runtime.CompilerServices;

/// <summary>
/// The compiler needs this type for records, and .NET Framework doesn't have it.
/// </summary>
static class IsExternalInit
{

}

#endif
