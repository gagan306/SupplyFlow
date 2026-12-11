using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;

namespace SupplyFlow.IntegrationTests;

public sealed class SupplyFlowApiFactory : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");

        // Program reads these while building the host, before WebApplicationFactory's
        // ConfigureAppConfiguration is applied. UseSetting feeds host configuration,
        // which is why the tests work on CI where no local appsettings exist.
        builder.UseSetting("Jwt:SigningKey", "IntegrationTest_Signing_Key_At_Least_32_Chars_Long!");
        builder.UseSetting(
            "ConnectionStrings:DefaultConnection",
            "Server=localhost;Database=SupplyFlowIntegrationTests;User Id=sa;Password=NotARealPassword1!;TrustServerCertificate=True;Encrypt=False;");
        builder.UseSetting("BackgroundJobs:Enabled", "false");
        builder.UseSetting("Outbox:DispatcherEnabled", "false");

        builder.ConfigureAppConfiguration((_, cfg) =>
        {
            cfg.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["SUPPLYFLOW_SKIP_MIGRATE"] = "true"
            });
        });
    }
}

public class SecurityAndHealthEndpointTests(SupplyFlowApiFactory factory) : IClassFixture<SupplyFlowApiFactory>
{
    private readonly HttpClient _client = factory.CreateClient();

    [Fact]
    public async Task Health_Endpoint_Returns_Healthy()
    {
        var resp = await _client.GetAsync("/health");
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
    }

    [Fact]
    public async Task System_Info_Returns_All_Ten_Modules()
    {
        var resp = await _client.GetAsync("/api/v1/system/info");
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        var json = await resp.Content.ReadAsStringAsync();
        Assert.Contains("Identity", json);
        Assert.Contains("Organization", json);
        Assert.Contains("Catalog", json);
        Assert.Contains("Barcode", json);
        Assert.Contains("Stock", json);
        Assert.Contains("Assets", json);
        Assert.Contains("Loans", json);
        Assert.Contains("Requests", json);
        Assert.Contains("Notifications", json);
        Assert.Contains("Audit", json);
    }

    [Theory]
    [InlineData("/api/v1/dashboard/summary")]
    [InlineData("/api/v1/organizations")]
    [InlineData("/api/v1/catalog/items")]
    [InlineData("/api/v1/stock/balances")]
    [InlineData("/api/v1/assets")]
    [InlineData("/api/v1/loans")]
    [InlineData("/api/v1/requests")]
    [InlineData("/api/v1/notifications")]
    [InlineData("/api/v1/audit/logs")]
    [InlineData("/api/v1/reports/summary")]
    [InlineData("/api/v1/reports/stock-by-branch")]
    [InlineData("/api/v1/reports/overdue-loans")]
    [InlineData("/api/v1/barcode/codes/1/image")]
    [InlineData("/api/v1/notifications/conversations")]
    public async Task Protected_Endpoints_Reject_Unauthenticated_Requests(string path)
    {
        var resp = await _client.GetAsync(path);
        Assert.Equal(HttpStatusCode.Unauthorized, resp.StatusCode);
    }
}
