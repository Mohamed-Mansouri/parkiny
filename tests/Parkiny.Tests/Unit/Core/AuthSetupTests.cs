using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Parkiny.Api.Modules.Core.Auth;

namespace Parkiny.Tests.Unit.Core;

/// <summary>Google sign-in settings are required outside Development and Testing (PARK-97, T073).</summary>
public sealed class AuthSetupTests
{
    [Fact]
    public void Production_without_google_settings_refuses_to_start()
    {
        var error = Assert.Throws<InvalidOperationException>(
            () => new ServiceCollection().AddParkinyAuthentication(Config(), Env(Environments.Production)));

        Assert.Contains("Authentication:Google:ClientId", error.Message);
        Assert.Contains("Authentication:Google:ClientSecret", error.Message);
    }

    [Fact]
    public void Production_with_only_client_id_refuses_to_start()
    {
        var config = Config(("Authentication:Google:ClientId", "id"));

        Assert.Throws<InvalidOperationException>(
            () => new ServiceCollection().AddParkinyAuthentication(config, Env(Environments.Production)));
    }

    [Theory]
    [InlineData("Development")]
    [InlineData(AuthSetup.TestingEnvironment)]
    public async Task Development_and_testing_start_without_google_settings(string environment)
    {
        var services = new ServiceCollection().AddLogging().AddParkinyAuthentication(Config(), Env(environment));

        var schemes = services.BuildServiceProvider().GetRequiredService<IAuthenticationSchemeProvider>();
        Assert.Null(await schemes.GetSchemeAsync(AuthSetup.GoogleScheme));
    }

    [Fact]
    public async Task Production_with_google_settings_registers_google_scheme()
    {
        var config = Config(("Authentication:Google:ClientId", "id"), ("Authentication:Google:ClientSecret", "secret"));

        var services = new ServiceCollection().AddLogging().AddParkinyAuthentication(config, Env(Environments.Production));

        var schemes = services.BuildServiceProvider().GetRequiredService<IAuthenticationSchemeProvider>();
        Assert.NotNull(await schemes.GetSchemeAsync(AuthSetup.GoogleScheme));
    }

    private static IConfiguration Config(params (string Key, string Value)[] values) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(values.Select(v => new KeyValuePair<string, string?>(v.Key, v.Value)))
            .Build();

    private static IHostEnvironment Env(string name) => new TestHostEnvironment { EnvironmentName = name };

    private sealed class TestHostEnvironment : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = Environments.Production;

        public string ApplicationName { get; set; } = "Parkiny.Api";

        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;

        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
