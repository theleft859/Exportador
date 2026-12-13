using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Skaphe.Exporter.Api.Services;
using Xunit;

namespace Skaphe.Exporter.Tests;

public sealed class SecurityTests
{
    [Theory]
    [InlineData("SKAPHE\\Expor_Admin", "PUT", "/api/v1/projects/x", true)]
    [InlineData("SKAPHE\\Expor_Oper", "PUT", "/api/v1/projects/x", false)]
    [InlineData("SKAPHE\\Expor_Oper", "POST", "/api/v1/exports", true)]
    [InlineData("SKAPHE\\Expor_Oper", "POST", "/api/v1/jobs/x/retry", true)]
    [InlineData("SKAPHE\\Expor_Audit", "GET", "/api/v1/projects", true)]
    [InlineData("SKAPHE\\Expor_Audit", "GET", "/api/v1/audit", true)]
    [InlineData("SKAPHE\\Expor_Audit", "POST", "/api/v1/jobs/x/retry", false)]
    [InlineData("SKAPHE\\Other", "GET", "/api/v1/projects", false)]
    public async Task DomainGroupsEnforcePermissions(string group, string method, string path, bool allowed)
    {
        var cfg = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?> {
            ["Security:Mode"] = "Windows", ["Security:Groups:Admin:0"] = "SKAPHE\\Expor_Admin",
            ["Security:Groups:Operator:0"] = "SKAPHE\\Expor_Oper", ["Security:Groups:Auditor:0"] = "SKAPHE\\Expor_Audit" }).Build();
        using var services = new ServiceCollection().AddSingleton<IConfiguration>(cfg).AddSingleton<IHostEnvironment>(new TestEnvironment()).BuildServiceProvider();
        var ctx = new DefaultHttpContext { RequestServices = services, User = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim(ClaimTypes.Name, "SKAPHE\\test"), new Claim(ClaimTypes.Role, group) }, "test-domain")) };
        ctx.Request.Method = method; ctx.Request.Path = path;
        bool invoked = false;
        await ApiSecurity.Authenticate(ctx, _ => { invoked = true; return Task.CompletedTask; });
        Assert.Equal(allowed, invoked);
        if (!allowed) Assert.Equal(403, ctx.Response.StatusCode);
    }

    [Fact]
    public async Task WorkerListUsesUiAuthenticationInsteadOfWorkerKey()
    {
        var cfg = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> {
            ["Security:Mode"] = "ApiKey", ["Security:ApiKey"] = "A".PadRight(32, 'A'),
            ["Security:WorkerKeys:worker-linux-01"] = "W".PadRight(32, 'W'),
            ["Security:AllowedOrigins:0"] = "https://exportador.skaphe.com"
        }).Build();
        using var services = new ServiceCollection().AddSingleton<IConfiguration>(cfg).AddSingleton<IHostEnvironment>(new TestEnvironment()).BuildServiceProvider();
        var ctx = new DefaultHttpContext { RequestServices = services };
        ctx.Request.Method = "GET"; ctx.Request.Path = "/api/v1/workers";
        ctx.Request.Headers["X-API-Key"] = "A".PadRight(32, 'A');
        var invoked = false;
        await ApiSecurity.Authenticate(ctx, _ => { invoked = true; return Task.CompletedTask; });
        Assert.True(invoked);
        Assert.Equal(200, ctx.Response.StatusCode);
    }

    private sealed class TestEnvironment : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Development";
        public string ApplicationName { get; set; } = "tests";
        public string ContentRootPath { get; set; } = ".";
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
