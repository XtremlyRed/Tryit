global using static System.Reflection.BindingFlags;
#if NETSTANDARD2_0
global using TaskEx = System.Threading.Tasks.Task;
global using TaskExIDisposable = System.Threading.Tasks.Task<System.IDisposable>;
global using TaskExBoolean = System.Threading.Tasks.Task<System.Boolean>;
#else
global using TaskEx = System.Threading.Tasks.ValueTask;
global using TaskExIDisposable = System.Threading.Tasks.ValueTask<System.IDisposable>;
global using TaskExBoolean = System.Threading.Tasks.ValueTask<bool>;
#endif

namespace System.Runtime.CompilerServices
{
    /// <summary>
    /// Represents a marker class used to enable the use of init-only properties in C#. It is part of the language's
    /// support for immutability.
    /// </summary>
    internal class IsExternalInit { }
}
