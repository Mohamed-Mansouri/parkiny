using System.Security.Claims;
using Parkiny.Api.Modules.Core.Auth;

namespace Parkiny.Tests.Unit.Core;

/// <summary>Reading Google's claims into a <see cref="GoogleIdentity"/> (tasks.md T034).</summary>
public sealed class GoogleSignInEventsTests
{
    [Theory]
    [InlineData("true", true)]
    [InlineData("True", true)]
    [InlineData("false", false)]
    [InlineData("yes", false)]
    [InlineData(null, false)]
    public void Email_verified_is_true_only_for_true(string? emailVerified, bool expected)
    {
        var identity = GoogleSignInEvents.ReadIdentity(Principal(("sub", "g-1"), ("email", "a@example.com"), ("email_verified", emailVerified), ("name", "Ann")));

        Assert.NotNull(identity);
        Assert.Equal(new GoogleIdentity("g-1", "a@example.com", expected, "Ann"), identity);
    }

    [Fact]
    public void Missing_name_falls_back_to_email()
    {
        var identity = GoogleSignInEvents.ReadIdentity(Principal(("sub", "g-1"), ("email", "a@example.com")));

        Assert.Equal("a@example.com", identity!.Name);
    }

    [Theory]
    [InlineData(null, "a@example.com")]
    [InlineData("g-1", null)]
    [InlineData(" ", "a@example.com")]
    public void Missing_subject_or_email_gives_no_identity(string? sub, string? email)
    {
        Assert.Null(GoogleSignInEvents.ReadIdentity(Principal(("sub", sub), ("email", email))));
    }

    [Fact]
    public void No_principal_gives_no_identity()
    {
        Assert.Null(GoogleSignInEvents.ReadIdentity(null));
    }

    private static ClaimsPrincipal Principal(params (string Type, string? Value)[] claims) =>
        new(new ClaimsIdentity(claims.Where(c => c.Value is not null).Select(c => new Claim(c.Type, c.Value!)), "Google"));
}
