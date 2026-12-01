namespace JIT.NuGetStrongName.Inspection;

/// <summary>
///     One InternalsVisibleTo entry: the friend's simple name and, when given, its full public key (hex).
/// </summary>
public sealed record FriendAssembly(string Name, string? PublicKey)
{
    /// <summary>
    ///     Parses "Name" or "Name, PublicKey=hex". Anything else (other name parts, a malformed key) returns null and
    ///     is left alone by the planner and the rewriter alike.
    /// </summary>
    public static FriendAssembly? Parse(string value)
    {
        string[] parts = value.Split(',', StringSplitOptions.TrimEntries);
        if (parts[0].Length == 0 || parts.Length > 2)
        {
            return null;
        }

        if (parts.Length == 1)
        {
            return new FriendAssembly(parts[0], null);
        }

        const string prefix = "PublicKey=";
        if (!parts[1].StartsWithIgnoreCase(prefix))
        {
            return null;
        }

        string key = parts[1][prefix.Length..].Trim();
        try
        {
            return key.Length == 0
                ? null
                : new FriendAssembly(parts[0], Convert.ToHexStringLower(Convert.FromHexString(key)));
        }
        catch (FormatException)
        {
            return null;
        }
    }
}
