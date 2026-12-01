namespace ProofTrail.Services;

public static class AdminSearchSession
{
    // Scope keys to the user as well as the session, in case accounts change in one browser.
    public static string Key(string userId) => $"admin:{userId}:users-search";
    public static string Normalize(string? value)
    {
        var text = value?.Trim() ?? "";
        return text.Length > 256 ? text[..256] : text;
    }
    public static string Read(ISession session, string userId) => session.GetString(Key(userId)) ?? "";
    public static void Save(ISession session, string userId, string? search)
    {
        var value = Normalize(search);
        if (value.Length == 0) session.Remove(Key(userId));
        else session.SetString(Key(userId), value);
    }
}
