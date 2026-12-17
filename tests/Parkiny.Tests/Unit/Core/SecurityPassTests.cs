using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Parkiny.Api.Bff;
using Microsoft.AspNetCore.RateLimiting;
using Parkiny.Api.Modules;
using Parkiny.Api.Modules.Bookings;
using Parkiny.Api.Modules.Core.Auth;
using Parkiny.Api.Modules.ParkingBuilder;

namespace Parkiny.Tests.Unit.Core;

/// <summary>
/// Security pass (tasks.md T070, FR-008, constitution principle II), kept as regression tests:
/// Google tokens not saved, session cookie flags, local return URLs only, nothing sensitive in browser
/// storage, no secrets in committed settings. 002 (T080): the Parking Builder uses no <c>IsInRole</c>,
/// every <c>/api/builder</c> endpoint has policy <c>ParkingOwner</c>, and its UI holds no hard-coded text.
/// 004 (T064): the same for M2 (policies <c>Driver</c> and <c>ParkingOwner</c>, rate limits on booking and
/// check-in lookup, no Driver email or phone in what Owners get).
/// </summary>
public sealed class SecurityPassTests
{
    [Fact]
    public void Google_sign_in_uses_code_flow_with_pkce_and_does_not_save_tokens()
    {
        var options = Services().GetRequiredService<IOptionsMonitor<OpenIdConnectOptions>>().Get(AuthSetup.GoogleScheme);

        Assert.False(options.SaveTokens);
        Assert.True(options.UsePkce);
        Assert.Equal("code", options.ResponseType);
        Assert.Equal(AuthSetup.CookieScheme, options.SignInScheme);
        Assert.Equal(["email", "openid", "profile"], options.Scope.Order());
    }

    [Fact]
    public void Session_cookie_is_host_prefixed_http_only_secure_and_same_site_lax()
    {
        var cookie = Services().GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>().Get(AuthSetup.CookieScheme).Cookie;

        Assert.Equal("__Host-parkiny", cookie.Name);
        Assert.True(cookie.HttpOnly);
        Assert.Equal(CookieSecurePolicy.Always, cookie.SecurePolicy);
        Assert.Equal(SameSiteMode.Lax, cookie.SameSite);
        Assert.Equal("/", cookie.Path);
        Assert.Null(cookie.Domain);
    }

    [Theory]
    [InlineData("/", true)]
    [InlineData("/vehicles?x=1", true)]
    [InlineData("//evil.example", false)]
    [InlineData("/\\evil.example", false)]
    [InlineData("https://evil.example/", false)]
    [InlineData("evil.example", false)]
    [InlineData("/\r\nLocation: https://evil.example", false)]
    [InlineData("", false)]
    public void Return_url_must_be_a_local_path(string url, bool local)
    {
        Assert.Equal(local, BffEndpoints.IsLocalUrl(url));
    }

    [Fact]
    public void Client_uses_browser_storage_only_for_the_language_choice()
    {
        var client = Path.Combine(RepoRoot(), "src", "Parkiny.Client");
        var storage = new Regex(@"localStorage|sessionStorage|indexedDB|document\.cookie", RegexOptions.IgnoreCase);
        var users = SourceFiles(client, "*.js", "*.razor", "*.cs", "*.html")
            .Where(f => File.ReadLines(f).Any(line => storage.IsMatch(line) && !IsComment(line)))
            .Select(f => Path.GetRelativePath(client, f).Replace('\\', '/'))
            .ToList();

        Assert.Equal(["wwwroot/js/culture.js"], users);
        var keys = Regex.Matches(File.ReadAllText(Path.Combine(client, "wwwroot", "js", "culture.js")), @"Storage\.\w+Item\(""([^""]+)""")
            .Select(m => m.Groups[1].Value)
            .Distinct();
        Assert.Equal(["parkiny.culture"], keys);
    }

    [Fact]
    public void Committed_settings_hold_no_google_secrets()
    {
        var files = SourceFiles(RepoRoot(), "appsettings*.json").ToList();

        Assert.NotEmpty(files);
        foreach (var file in files)
        {
            var text = File.ReadAllText(file);
            Assert.DoesNotContain("ClientSecret", text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("ClientId", text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("Password", text, StringComparison.OrdinalIgnoreCase);
        }
    }

    // ---- 002 Parking Builder (tasks.md T080) ------------------------------------------------------------

    [Fact]
    public void The_builder_module_never_uses_IsInRole()
    {
        // CLAUDE.md "Code rules": access checks use policies (IsInRole ignores suspension).
        var module = Path.Combine(RepoRoot(), "src", "Parkiny.Api", "Modules", "ParkingBuilder");
        var users = SourceFiles(module, "*.cs")
            .Where(f => File.ReadLines(f).Any(line => line.Contains("IsInRole", StringComparison.Ordinal) && !IsComment(line)))
            .Select(f => Path.GetRelativePath(module, f))
            .ToList();

        Assert.Empty(users);
    }

    [Fact]
    public void Every_builder_endpoint_requires_policy_ParkingOwner()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Services.AddParkingBuilder(new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:Parkiny"] = "Server=(none);Database=none" })
            .Build());
        builder.Services.AddScoped<ICurrentUser>(_ => throw new InvalidOperationException("not called"));
        var app = builder.Build();
        foreach (var module in app.Services.GetServices<IModuleEndpoints>())
        {
            module.Map(app);
        }

        var endpoints = ((IEndpointRouteBuilder)app).DataSources
            .SelectMany(d => d.Endpoints)
            .OfType<RouteEndpoint>()
            .Where(e => e.RoutePattern.RawText?.StartsWith(ParkingBuilderModule.BasePath, StringComparison.Ordinal) == true)
            .ToList();

        // 002 contracts/api.md: 7 parkings + 4 levels + 2 layout; 003 contracts/api.md: 5 level image + 2 detection.
        Assert.Equal(20, endpoints.Count);
        foreach (var endpoint in endpoints)
        {
            var policies = endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>().Select(a => a.Policy).ToList();
            Assert.True(policies.SequenceEqual([Policies.ParkingOwner]), $"{endpoint.DisplayName}: [{string.Join(", ", policies)}]");
            Assert.Null(endpoint.Metadata.GetMetadata<IAllowAnonymous>());
        }
    }

    /// <summary>
    /// 003 T060: <c>ClaudeCliRowDetector</c> starts <c>claude</c> itself with <c>ArgumentList</c> (each
    /// argument passed as it is) and never through a shell, so nothing in the request can become a command.
    /// </summary>
    [Fact]
    public void The_claude_detector_uses_ArgumentList_and_never_a_shell()
    {
        var file = Path.Combine(RepoRoot(), "src", "Parkiny.Api", "Modules", "ParkingBuilder", "Detection", "ClaudeCliRowDetector.cs");
        var code = File.ReadLines(file).Where(line => !IsComment(line)).ToList();

        Assert.Contains(code, line => line.Contains("ArgumentList.Add(", StringComparison.Ordinal));
        Assert.Contains(code, line => line.Contains("UseShellExecute = false", StringComparison.Ordinal));
        Assert.DoesNotContain(code, line => line.Contains(".Arguments =", StringComparison.Ordinal)); // one string a shell-like parser splits
        foreach (var shell in new[] { "cmd", "cmd.exe", "powershell", "pwsh", "/bin/sh", "/bin/bash", "bash" })
        {
            Assert.DoesNotContain(code, line => line.Contains($"\"{shell}\"", StringComparison.OrdinalIgnoreCase));
        }
    }

    /// <summary>
    /// The builder's pages and components take every text from <c>UiText</c> (FR + EN, checked key by key
    /// by <see cref="UiTextTests"/>): no letters between tags, and no literal text in the attributes people
    /// read (title, aria-label, placeholder, Label, HelperText, ErrorText, Text).
    /// </summary>
    [Fact]
    public void The_builder_razor_files_hold_no_hard_coded_text() =>
        Assert.Empty(HardCodedText(Path.Combine(RepoRoot(), "src", "Parkiny.Client", "Modules", "ParkingBuilder")));

    /// <summary>Literal text in the module's razor files (between tags, or in an attribute people read).</summary>
    private static List<string> HardCodedText(string module)
    {
        var comments = new Regex(@"@\*.*?\*@|<!--.*?-->", RegexOptions.Singleline);
        var code = new Regex(@"@code\s*\{.*", RegexOptions.Singleline);
        // Text between tags; C# comparisons in expressions (a > b ... c < d) hold code characters instead.
        var between = new Regex(@">([^<>@{}=;""()\[\]?]*\p{L}[^<>@{}=;""()\[\]?]*)<");
        var attribute = new Regex(@"\b(title|aria-label|placeholder|alt|Label|HelperText|ErrorText|Text)=""([^""@]*\p{L}[^""]*)""");

        var found = new List<string>();
        foreach (var file in SourceFiles(module, "*.razor"))
        {
            var markup = code.Replace(comments.Replace(File.ReadAllText(file), ""), "");
            found.AddRange(between.Matches(markup).Select(m => m.Groups[1].Value.Trim())
                .Concat(attribute.Matches(markup).Select(m => $"{m.Groups[1].Value}=\"{m.Groups[2].Value}\""))
                .Where(text => text.Length > 0)
                .Select(text => $"{Path.GetFileName(file)}: {text}"));
        }

        return found;
    }

    // ---- 004 Réservations (tasks.md T064) ------------------------------------------------------------------

    [Fact]
    public void The_bookings_module_never_uses_IsInRole()
    {
        var module = Path.Combine(RepoRoot(), "src", "Parkiny.Api", "Modules", "Bookings");
        var users = SourceFiles(module, "*.cs")
            .Where(f => File.ReadLines(f).Any(line => line.Contains("IsInRole", StringComparison.Ordinal) && !IsComment(line)))
            .Select(f => Path.GetRelativePath(module, f))
            .ToList();

        Assert.Empty(users);
    }

    [Fact]
    public void Every_bookings_endpoint_has_its_policy_and_the_rate_limits_are_on()
    {
        var builder = WebApplication.CreateSlimBuilder();
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:Parkiny"] = "Server=(none);Database=none" })
            .Build();
        builder.Services.AddParkingBuilder(config);
        builder.Services.AddBookings(config);
        builder.Services.AddScoped<ICurrentUser>(_ => throw new InvalidOperationException("not called"));
        var app = builder.Build();
        foreach (var module in app.Services.GetServices<IModuleEndpoints>())
        {
            module.Map(app);
        }

        var endpoints = ((IEndpointRouteBuilder)app).DataSources
            .SelectMany(d => d.Endpoints)
            .OfType<RouteEndpoint>()
            .Where(e => e.RoutePattern.RawText?.StartsWith(BookingsModule.BasePath, StringComparison.Ordinal) == true)
            .ToList();

        // 004 contracts/api.md: 6 Driver endpoints (search, parking, create, mine, detail, cancel) + 6 Owner endpoints;
        // 007 contracts/api.md: GET and POST /assist (Driver);
        // 005 contracts/api.md: GET /{id}/cancel-preview (Driver).
        Assert.Equal(15, endpoints.Count);
        foreach (var endpoint in endpoints)
        {
            var owner = endpoint.RoutePattern.RawText!.StartsWith(BookingsModule.BasePath + "/owner", StringComparison.Ordinal);
            var policies = endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>().Select(a => a.Policy).ToList();
            Assert.True(policies.SequenceEqual([owner ? Policies.ParkingOwner : Policies.Driver]), $"{endpoint.DisplayName}: [{string.Join(", ", policies)}]");
            Assert.Null(endpoint.Metadata.GetMetadata<IAllowAnonymous>());
        }

        string? LimitOf(string method, string pattern) => endpoints
            .Single(e => e.RoutePattern.RawText!.TrimEnd('/') == pattern && e.Metadata.GetMetadata<IHttpMethodMetadata>()!.HttpMethods.Contains(method))
            .Metadata.GetMetadata<EnableRateLimitingAttribute>()?.PolicyName;
        Assert.Equal(BookingsModule.CreateLimit, LimitOf("POST", BookingsModule.BasePath));
        Assert.Equal(BookingsModule.CheckInLimit, LimitOf("GET", BookingsModule.BasePath + "/owner/checkin/{code}"));
        Assert.Equal(BookingsModule.AssistLimit, LimitOf("POST", BookingsModule.BasePath + "/assist"));
    }

    /// <summary>
    /// 007 T010 (research.md R2): <c>ClaudeCliAssistant</c> starts <c>claude</c> with <c>ArgumentList</c>, never
    /// through a shell, and the prompt (which holds the Driver's text) goes on stdin, never on the command line.
    /// </summary>
    [Fact]
    public void The_claude_assistant_uses_ArgumentList_no_shell_and_stdin_for_the_prompt()
    {
        var file = Path.Combine(RepoRoot(), "src", "Parkiny.Api", "Modules", "Bookings", "Assistant", "ClaudeCliAssistant.cs");
        var code = File.ReadLines(file).Where(line => !IsComment(line)).ToList();

        Assert.Contains(code, line => line.Contains("ArgumentList.Add(argument)", StringComparison.Ordinal));
        Assert.Contains(code, line => line.Contains("UseShellExecute = false", StringComparison.Ordinal));
        Assert.Contains(code, line => line.Contains("StandardInput.WriteAsync(prompt", StringComparison.Ordinal));
        Assert.DoesNotContain(code, line => line.Contains(".Arguments =", StringComparison.Ordinal));
        Assert.DoesNotContain(code, line => line.Contains("ArgumentList.Add(prompt", StringComparison.Ordinal));
        Assert.DoesNotContain(Parkiny.Api.Modules.Bookings.Assistant.ClaudeCliAssistant.Arguments(), a => a.Contains("Sentence", StringComparison.Ordinal));
        foreach (var shell in new[] { "cmd", "cmd.exe", "powershell", "pwsh", "/bin/sh", "/bin/bash", "bash" })
        {
            Assert.DoesNotContain(code, line => line.Contains($"\"{shell}\"", StringComparison.OrdinalIgnoreCase));
        }
    }

    [Fact]
    public void Owners_never_get_a_drivers_email_or_phone()
    {
        Type[] owned = [typeof(Parkiny.Shared.Bookings.OwnerBookingDto), typeof(Parkiny.Shared.Bookings.OwnerDayParking), typeof(Parkiny.Shared.Bookings.CheckInLookup), typeof(Parkiny.Shared.Bookings.BookedSlotDto)];

        var properties = owned.SelectMany(t => t.GetProperties()).Select(p => $"{p.DeclaringType!.Name}.{p.Name}").ToList();

        Assert.DoesNotContain(properties, p => p.Contains("Email", StringComparison.OrdinalIgnoreCase) || p.Contains("Phone", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void The_bookings_razor_files_hold_no_hard_coded_text() =>
        Assert.Empty(HardCodedText(Path.Combine(RepoRoot(), "src", "Parkiny.Client", "Modules", "Bookings")));

    private static ServiceProvider Services()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Authentication:Google:ClientId"] = "id",
                ["Authentication:Google:ClientSecret"] = "secret",
            })
            .Build();
        return new ServiceCollection().AddLogging().AddParkinyAuthentication(config, new ProductionEnvironment()).BuildServiceProvider();
    }

    private static bool IsComment(string line)
    {
        var trimmed = line.TrimStart();
        return trimmed.StartsWith("//") || trimmed.StartsWith("///") || trimmed.StartsWith("@*") || trimmed.StartsWith('*');
    }

    private static IEnumerable<string> SourceFiles(string root, params string[] patterns) =>
        patterns.SelectMany(p => Directory.EnumerateFiles(root, p, SearchOption.AllDirectories))
            .Where(f => !f.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar).Any(part => part is "bin" or "obj" or "node_modules"));

    private static string RepoRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "Parkiny.sln")))
            {
                return dir.FullName;
            }
        }

        throw new InvalidOperationException("Parkiny.sln not found above " + AppContext.BaseDirectory);
    }

    private sealed class ProductionEnvironment : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = Environments.Production;

        public string ApplicationName { get; set; } = "Parkiny.Api";

        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;

        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
