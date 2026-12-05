using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Tenvora.Api.Common;
using Tenvora.Api.Controllers;
using Tenvora.Api.Data;
using Tenvora.Api.Dtos;
using Tenvora.Api.Localization;
using Tenvora.Api.Middleware;
using Tenvora.Api.Models;
using Tenvora.Api.Services;
using Xunit;

namespace Tenvora.Tests;

public sealed class QaFixRegressionTests
{
    private const string TestJwtSecret = "tenvora-qa-fix-regression-test-jwt-secret-key-32bytes";

    private sealed class MiniHttpHost : IAsyncDisposable
    {
        public WebApplication App { get; }
        public HttpClient Client { get; }
        public TokenService Tokens { get; }

        private MiniHttpHost(WebApplication app, HttpClient client, TokenService tokens)
        {
            App = app;
            Client = client;
            Tokens = tokens;
        }

        public static async Task<MiniHttpHost> CreateAsync()
        {
            var builder = WebApplication.CreateBuilder();
            builder.WebHost.UseUrls("http://127.0.0.1:0");

            builder.Services.AddLocalization();
            builder.Services.AddSingleton<IAppLocalizer, AppLocalizer>();
            builder.Services.AddControllers(options => options.Filters.Add<WorkflowExceptionFilter>())
                .AddApplicationPart(typeof(BusinessCustomersController).Assembly);
            builder.Services.Configure<ApiBehaviorOptions>(options =>
            {
                options.InvalidModelStateResponseFactory = context =>
                    new BadRequestObjectResult(ApiResult.Fail(
                        context.ModelState.Values.SelectMany(v => v.Errors).Select(e =>
                            string.IsNullOrWhiteSpace(e.ErrorMessage) ? "Check the submitted details." : e.ErrorMessage).ToList()));
            });

            var jwtSettings = new JwtSettings
            {
                Issuer = "Tenvora",
                Audience = "Tenvora",
                Secret = TestJwtSecret,
                AccessTokenMinutes = 60
            };
            builder.Services.AddSingleton(Options.Create(jwtSettings));
            builder.Services.AddSingleton<TokenService>();

            builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
                .AddJwtBearer(options =>
                {
                    options.RequireHttpsMetadata = false;
                    options.TokenValidationParameters = new TokenValidationParameters
                    {
                        ValidateIssuer = true,
                        ValidateAudience = true,
                        ValidateIssuerSigningKey = true,
                        ValidIssuer = jwtSettings.Issuer,
                        ValidAudience = jwtSettings.Audience,
                        IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtSettings.Secret)),
                        ClockSkew = TimeSpan.Zero
                    };
                });

            builder.Services.AddAuthorization();

            var dbName = $"tenvora_qa_fix_{Guid.NewGuid():N}";
            builder.Services.AddDbContext<AppDbContext>(options => options.UseInMemoryDatabase(dbName));
            builder.Services.AddScoped<IBusinessService, BusinessService>();

            var app = builder.Build();
            app.UseAuthentication();
            app.UseAuthorization();
            app.MapControllers();
            await app.StartAsync();

            var address = app.Urls.First();
            var client = new HttpClient { BaseAddress = new Uri(address) };
            var tokens = app.Services.GetRequiredService<TokenService>();
            return new MiniHttpHost(app, client, tokens);
        }

        public async Task<string> SeedTenantAndGetTokenAsync()
        {
            using var scope = App.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var tenantId = Guid.NewGuid();
            var userId = Guid.NewGuid();

            db.Tenants.Add(new Tenant
            {
                Id = tenantId,
                CompanyName = "QA Store",
                ApiKey = $"qa-{Guid.NewGuid():N}",
                BaseCurrency = "VND",
                PlanType = "Business",
                Status = "Active"
            });

            var user = new User
            {
                Id = userId,
                TenantId = tenantId,
                FullName = "QA Admin",
                Email = $"qa-{Guid.NewGuid():N}@example.com",
                PasswordHash = "hash",
                Role = "TenantAdmin",
                IsActive = true
            };
            db.Users.Add(user);
            await db.SaveChangesAsync();

            return Tokens.CreateAccessToken(user);
        }

        public async ValueTask DisposeAsync()
        {
            Client.Dispose();
            await App.DisposeAsync();
        }
    }

    private sealed class FailingHttpFactory(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> responder)
        : HttpMessageHandler, IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(this, disposeHandler: false);

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => responder(request, cancellationToken);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task CreateCustomer_WithBlankOrWhitespaceEmail_Returns200AndNullEmail(string email)
    {
        await using var host = await MiniHttpHost.CreateAsync();
        var token = await host.SeedTenantAndGetTokenAsync();
        host.Client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var response = await host.Client.PostAsJsonAsync(
            "/api/customers",
            new { name = "Blank Email Customer", phone = "0901234567", email, address = "", notes = "" },
            TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var payload = await response.Content.ReadFromJsonAsync<ApiResult<BusinessCustomerDto>>(TestContext.Current.CancellationToken);
        Assert.NotNull(payload);
        Assert.True(payload!.Success);
        Assert.Null(payload.Data!.Email);
    }

    [Fact]
    public async Task CreateCustomer_WithMalformedEmail_Returns400()
    {
        await using var host = await MiniHttpHost.CreateAsync();
        var token = await host.SeedTenantAndGetTokenAsync();
        host.Client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var response = await host.Client.PostAsJsonAsync(
            "/api/customers",
            new { name = "Bad Email Customer", phone = "", email = "invalid", address = "", notes = "" },
            TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task CreateSupplier_WithBlankOrWhitespaceEmail_Returns200AndNullEmail(string email)
    {
        await using var host = await MiniHttpHost.CreateAsync();
        var token = await host.SeedTenantAndGetTokenAsync();
        host.Client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var response = await host.Client.PostAsJsonAsync(
            "/api/suppliers",
            new { name = "Blank Email Supplier", phone = "0907654321", email, address = "", notes = "" },
            TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var payload = await response.Content.ReadFromJsonAsync<ApiResult<SupplierDto>>(TestContext.Current.CancellationToken);
        Assert.NotNull(payload);
        Assert.True(payload!.Success);
        Assert.Null(payload.Data!.Email);
    }

    [Fact]
    public async Task CreateSupplier_WithMalformedEmail_Returns400()
    {
        await using var host = await MiniHttpHost.CreateAsync();
        var token = await host.SeedTenantAndGetTokenAsync();
        host.Client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var response = await host.Client.PostAsJsonAsync(
            "/api/suppliers",
            new { name = "Bad Email Supplier", phone = "", email = "invalid", address = "", notes = "" },
            TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Theory]
    [InlineData("gemini", HttpStatusCode.NotFound)]
    [InlineData("gemini", HttpStatusCode.InternalServerError)]
    [InlineData("openai", HttpStatusCode.InternalServerError)]
    public async Task AgentChat_WhenUpstreamLlmReturnsErrorStatus_FallsBackToLocalAgent(string provider, HttpStatusCode statusCode)
    {
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase($"tenvora_agent_fallback_{Guid.NewGuid():N}").Options);

        var tenantId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        db.Tenants.Add(new Tenant
        {
            Id = tenantId,
            CompanyName = "Fallback Shop",
            ApiKey = "fallback-key",
            BaseCurrency = "VND",
            PlanType = "Business",
            Status = "Active"
        });
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["AI_PROVIDER"] = provider,
                ["AI_PROVIDER_API_KEY"] = "test-api-key"
            })
            .Build();

        var business = new BusinessService(db);
        var factory = new FailingHttpFactory((_, _) => Task.FromResult(new HttpResponseMessage(statusCode)));
        var assistant = new AiAssistantService(db, business, config, factory, NullLogger<AiAssistantService>.Instance);
        var actions = new AiActionService(db, assistant, business, new Microsoft.AspNetCore.Http.HttpContextAccessor());
        var agent = new AiAgentService(db, business, actions, config, factory, NullLogger<AiAgentService>.Instance);

        var result = await agent.AgentChatAsync(
            tenantId,
            userId,
            new AiAgentChatRequest("How are sales today?"),
            ct: TestContext.Current.CancellationToken);

        Assert.True(result.Success);
        Assert.NotNull(result.Data);
        Assert.True(result.Data!.IsFallback);
        Assert.Equal("Tenvora Local Agent", result.Data.Provider);
        Assert.False(string.IsNullOrWhiteSpace(result.Data.Reply));
    }

    [Fact]
    public async Task AgentChat_WhenUpstreamLlmTimesOut_FallsBackToLocalAgent()
    {
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase($"tenvora_agent_timeout_{Guid.NewGuid():N}").Options);

        var tenantId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        db.Tenants.Add(new Tenant
        {
            Id = tenantId,
            CompanyName = "Timeout Shop",
            ApiKey = "timeout-key",
            BaseCurrency = "VND",
            PlanType = "Business",
            Status = "Active"
        });
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["AI_PROVIDER"] = "gemini",
                ["AI_PROVIDER_API_KEY"] = "test-api-key"
            })
            .Build();

        var business = new BusinessService(db);
        var factory = new FailingHttpFactory((_, _) => Task.FromException<HttpResponseMessage>(new TaskCanceledException("Simulated HTTP client timeout")));
        var assistant = new AiAssistantService(db, business, config, factory, NullLogger<AiAssistantService>.Instance);
        var actions = new AiActionService(db, assistant, business, new Microsoft.AspNetCore.Http.HttpContextAccessor());
        var agent = new AiAgentService(db, business, actions, config, factory, NullLogger<AiAgentService>.Instance);

        var result = await agent.AgentChatAsync(
            tenantId,
            userId,
            new AiAgentChatRequest("Show today's summary"),
            ct: TestContext.Current.CancellationToken);

        Assert.True(result.Success);
        Assert.NotNull(result.Data);
        Assert.True(result.Data!.IsFallback);
        Assert.Equal("Tenvora Local Agent", result.Data.Provider);
        Assert.False(string.IsNullOrWhiteSpace(result.Data.Reply));
    }

    [Fact]
    public async Task AgentChat_EnglishExpensePrompt_UsesEnglishSummaryAndCategory()
    {
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase($"tenvora_agent_en_expense_{Guid.NewGuid():N}").Options);

        var tenantId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        db.Tenants.Add(new Tenant
        {
            Id = tenantId,
            CompanyName = "English Cafe",
            ApiKey = "en-key",
            BaseCurrency = "VND",
            PlanType = "Business",
            Status = "Active"
        });
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>()).Build();
        var httpContextAccessor = new Microsoft.AspNetCore.Http.HttpContextAccessor
        {
            HttpContext = new Microsoft.AspNetCore.Http.DefaultHttpContext()
        };
        httpContextAccessor.HttpContext.Request.Headers["Accept-Language"] = "en";
        var localizer = new AppLocalizer(httpContextAccessor);

        var business = new BusinessService(db);
        var factory = new FailingHttpFactory((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)));
        var assistant = new AiAssistantService(db, business, config, factory, NullLogger<AiAssistantService>.Instance, localizer);
        var actions = new AiActionService(db, assistant, business, httpContextAccessor, localizer: localizer);
        var agent = new AiAgentService(db, business, actions, config, factory, NullLogger<AiAgentService>.Instance, localizer);

        var result = await agent.AgentChatAsync(
            tenantId,
            userId,
            new AiAgentChatRequest("Add expense 15000 for ice"),
            ct: TestContext.Current.CancellationToken);

        Assert.True(result.Success);
        Assert.NotNull(result.Data);
        Assert.NotNull(result.Data!.Proposal);
        Assert.Equal("expense", result.Data.Proposal!.Intent);
        Assert.Equal("Operating Expenses", result.Data.Proposal.Details["Category"]);
        Assert.DoesNotContain("Chi phí vận hành", result.Data.Proposal.Summary, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Operating Expenses", result.Data.Proposal.Summary, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("prepared", result.Data.Reply, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Chi phí vận hành", result.Data.Reply, StringComparison.OrdinalIgnoreCase);
        // Tool call summary must not duplicate the full markdown reply
        Assert.NotNull(result.Data.ToolCalls);
        Assert.All(result.Data.ToolCalls!, tc => Assert.NotEqual(result.Data.Reply, tc.Summary));
    }

    [Fact]
    public async Task AgentChat_EnglishSalesQuestion_ReturnsEnglishSummary()
    {
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase($"tenvora_agent_en_sales_{Guid.NewGuid():N}").Options);

        var tenantId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        db.Tenants.Add(new Tenant
        {
            Id = tenantId,
            CompanyName = "English Cafe",
            ApiKey = "en-sales-key",
            BaseCurrency = "VND",
            PlanType = "Business",
            Status = "Active"
        });
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>()).Build();
        var httpContextAccessor = new Microsoft.AspNetCore.Http.HttpContextAccessor
        {
            HttpContext = new Microsoft.AspNetCore.Http.DefaultHttpContext()
        };
        httpContextAccessor.HttpContext.Request.Headers["Accept-Language"] = "en";
        var localizer = new AppLocalizer(httpContextAccessor);

        var business = new BusinessService(db);
        var factory = new FailingHttpFactory((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)));
        var assistant = new AiAssistantService(db, business, config, factory, NullLogger<AiAssistantService>.Instance, localizer);
        var actions = new AiActionService(db, assistant, business, httpContextAccessor, localizer: localizer);
        var agent = new AiAgentService(db, business, actions, config, factory, NullLogger<AiAgentService>.Instance, localizer);

        var result = await agent.AgentChatAsync(
            tenantId,
            userId,
            new AiAgentChatRequest("How much did I sell today?"),
            ct: TestContext.Current.CancellationToken);

        Assert.True(result.Success);
        Assert.NotNull(result.Data);
        Assert.Contains("Records for today", result.Data!.Reply, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Sales:", result.Data.Reply, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Sổ sách", result.Data.Reply, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task AgentChat_VietnameseExpensePrompt_PreservesVietnameseSummaryAndCategory()
    {
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase($"tenvora_agent_vi_expense_{Guid.NewGuid():N}").Options);

        var tenantId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        db.Tenants.Add(new Tenant
        {
            Id = tenantId,
            CompanyName = "Quán Cà Phê",
            ApiKey = "vi-key",
            BaseCurrency = "VND",
            PlanType = "Business",
            Status = "Active"
        });
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>()).Build();
        var httpContextAccessor = new Microsoft.AspNetCore.Http.HttpContextAccessor
        {
            HttpContext = new Microsoft.AspNetCore.Http.DefaultHttpContext()
        };
        httpContextAccessor.HttpContext.Request.Headers["Accept-Language"] = "vi";
        var localizer = new AppLocalizer(httpContextAccessor);

        var business = new BusinessService(db);
        var factory = new FailingHttpFactory((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)));
        var assistant = new AiAssistantService(db, business, config, factory, NullLogger<AiAssistantService>.Instance, localizer);
        var actions = new AiActionService(db, assistant, business, httpContextAccessor, localizer: localizer);
        var agent = new AiAgentService(db, business, actions, config, factory, NullLogger<AiAgentService>.Instance, localizer);

        var result = await agent.AgentChatAsync(
            tenantId,
            userId,
            new AiAgentChatRequest("Chi 15000 tiền mua đá"),
            ct: TestContext.Current.CancellationToken);

        Assert.True(result.Success);
        Assert.NotNull(result.Data);
        Assert.NotNull(result.Data!.Proposal);
        Assert.Equal("expense", result.Data.Proposal!.Intent);
        Assert.Equal("Nguyên liệu / Nước đá", result.Data.Proposal.Details["Category"]);
        Assert.Contains("Ghi khoản chi", result.Data.Proposal.Summary, StringComparison.OrdinalIgnoreCase);
    }
}
