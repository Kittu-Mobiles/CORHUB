namespace EstateHub.Utility.Security;

/// <summary>
/// One place that knows how a password is stored. Both the seeder and the
/// sign-in endpoint go through here, so the work factor can be raised later
/// without hunting for callers.
/// </summary>
public static class PasswordHasher
{
    /// <summary>
    /// BCrypt cost. Eleven is a reasonable 2026 default — slow enough to hurt
    /// an attacker, fast enough that a login is not noticeable.
    /// </summary>
    private const int WorkFactor = 11;

    public static string Hash(string password) =>
        BCrypt.Net.BCrypt.HashPassword(password, WorkFactor);

    /// <summary>False for a wrong password and for a malformed stored hash alike.</summary>
    public static bool Verify(string password, string hash)
    {
        try
        {
            return BCrypt.Net.BCrypt.Verify(password, hash);
        }
        catch (BCrypt.Net.SaltParseException)
        {
            return false;
        }
    }
}
