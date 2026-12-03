using System.Runtime.CompilerServices;

namespace Milvasoft.UnitTests;

/// <summary>
/// Functional tests use entities whose properties are not marked with <c>[Filterable]</c>. The library default is opt-in; the
/// test project keeps the previous baseline (opt-in off) and the opt-in behaviour is verified by dedicated tests that set the flag explicitly.
/// </summary>
internal static class TestModuleInitializer
{
    [ModuleInitializer]
    internal static void Initialize() => Milvasoft.Components.Rest.Request.RequestQueryOptions.RequireExplicitOptIn = false;
}
