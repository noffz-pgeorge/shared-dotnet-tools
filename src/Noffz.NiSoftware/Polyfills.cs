#if NETFRAMEWORK
namespace System.Runtime.CompilerServices
{
    // Enables C# records and init-only setters when targeting .NET Framework.
    internal static class IsExternalInit
    {
    }
}
#endif
