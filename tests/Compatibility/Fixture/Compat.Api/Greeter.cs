using Compat.Core;

namespace Compat.Api;

public static class Greeter
{
    // Reads a public and an internal member of Compat.Core, so the call needs both the AssemblyRef and
    // InternalsVisibleTo.
    public static string Greet() => $"api->{CoreText.Name}/{CoreText.Secret}";
}
