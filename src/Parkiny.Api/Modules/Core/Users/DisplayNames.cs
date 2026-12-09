namespace Parkiny.Api.Modules.Core.Users;

/// <summary>data-model.md <c>User.DisplayName</c>: 2–100 characters after trim, pre-filled from Google once.</summary>
public static class DisplayNames
{
    public const int Min = 2;
    public const int Max = 100;

    /// <summary>
    /// The Google name trimmed and cut to 100; if shorter than 2, the part of the email before '@'
    /// (or "Parkiny user" if that is too short as well).
    /// </summary>
    public static string FromGoogle(string? googleName, string email)
    {
        var name = googleName?.Trim() ?? "";
        if (name.Length < Min)
        {
            var local = email.Split('@')[0].Trim();
            name = local.Length >= Min ? local : "Parkiny user";
        }

        return name.Length > Max ? name[..Max].TrimEnd() : name;
    }
}
