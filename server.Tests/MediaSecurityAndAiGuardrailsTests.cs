using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Reflection;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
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
using Tenvora.Api.Models;
using Tenvora.Api.Repositories;
using Tenvora.Api.Services;
using Xunit;

namespace Tenvora.Tests;

public sealed class MediaSecurityAndAiGuardrailsTests
{
    private const string TestJwtSecret = "tenvora-media-security-test-jwt-secret-key-at-least-32-bytes";

    // Minimal valid 1x1 PNG
    private static readonly byte[] ValidPngBytes = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==");

    private sealed class MediaTestHost : IAsyncDisposable
    {
        public WebApplication App { get; }
        public HttpClient Client { get; }
        public TokenService Tokens { get; }
        public string TempRoot { get; }

        private MediaTestHost(WebApplication app, HttpClient client, TokenService tokens, string tempRoot)
        {
            App = app;
            Client = client;
            Tokens = tokens;
            TempRoot = tempRoot;
        }

        public static async Task<MediaTestHost> CreateAsync()
        {
            var tempRoot = Path.Combine(Path.GetTempPath(), $"tenvora-media-test-{Guid.NewGuid():N}");
            Directory.CreateDirectory(tempRoot);

            var builder = WebApplication.CreateBuilder(new WebApplicationOptions
            {
                ContentRootPath = tempRoot
            });
            builder.WebHost.UseUrls("http://127.0.0.1:0");
            builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["SUPABASE_URL"] = "",
                ["SUPABASE_STORAGE_URL"] = "",
                ["SUPABASE_SERVICE_ROLE_KEY"] = ""
            });

            builder.Services.AddHttpContextAccessor();
            builder.Services.AddControllers().AddApplicationPart(typeof(MediaController).Assembly);
            builder.Services.AddScoped<IObjectStorageService, ObjectStorageService>();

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

            var app = builder.Build();
            app.UseWhen(
                ctx => !ctx.Request.Path.StartsWithSegments("/uploads", StringComparison.OrdinalIgnoreCase),
                branch => branch.UseStaticFiles());
            app.UseAuthentication();
            app.UseAuthorization();
            app.MapControllers();

            await app.StartAsync();
            var address = app.Urls.First();
            var client = new HttpClient { BaseAddress = new Uri(address) };
            var tokens = app.Services.GetRequiredService<TokenService>();
            return new MediaTestHost(app, client, tokens, tempRoot);
        }

        public string IssueToken(Guid tenantId, string role) => Tokens.CreateAccessToken(new User
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            Email = $"{role.ToLowerInvariant()}@example.test",
            Role = role,
            IsActive = true,
            PreferredCurrency = "VND"
        });

        public async ValueTask DisposeAsync()
        {
            Client.Dispose();
            await App.StopAsync();
            await App.DisposeAsync();
            try
            {
                if (Directory.Exists(TempRoot))
                    Directory.Delete(TempRoot, recursive: true);
            }
            catch
            {
                // Ignore temp cleanup race on Windows
            }
        }
    }

    private sealed class StubHttpClientFactory : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new();
    }

    [Fact]
    public async Task ReadOnlyUser_CannotUploadMediaViaFormOrDataUrl_Returns403Forbidden()
    {
        await using var host = await MediaTestHost.CreateAsync();
        var tenantId = Guid.NewGuid();
        var readOnlyToken = host.IssueToken(tenantId, "ReadOnly");

        // 1. POST /api/media/upload
        using var form = new MultipartFormDataContent();
        var fileContent = new ByteArrayContent(ValidPngBytes);
        fileContent.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        form.Add(fileContent, "file", "receipt.png");

        using var formReq = new HttpRequestMessage(HttpMethod.Post, "/api/media/upload") { Content = form };
        formReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", readOnlyToken);
        var formResp = await host.Client.SendAsync(formReq, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.Forbidden, formResp.StatusCode);

        // 2. POST /api/media/upload-dataurl
        var dataUrl = $"data:image/png;base64,{Convert.ToBase64String(ValidPngBytes)}";
        using var dataReq = new HttpRequestMessage(HttpMethod.Post, "/api/media/upload-dataurl")
        {
            Content = JsonContent.Create(new { dataUrl, folder = "products", fileName = "item.png" })
        };
        dataReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", readOnlyToken);
        var dataResp = await host.Client.SendAsync(dataReq, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.Forbidden, dataResp.StatusCode);
    }

    [Theory]
    [InlineData("xss.html", "text/html", "<script>alert(1)</script>")]
    [InlineData("vector.svg", "image/svg+xml", "<svg xmlns='http://www.w3.org/2000/svg'><script>alert(1)</script></svg>")]
    [InlineData("spoofed.jpg", "image/jpeg", "<html><body>not a real jpeg</body></html>")]
    public async Task UploadForm_RejectsHtmlSvgAndSpoofedMagicBytes_With400BadRequest(
        string fileName,
        string contentType,
        string payloadText)
    {
        await using var host = await MediaTestHost.CreateAsync();
        var tenantId = Guid.NewGuid();
        var adminToken = host.IssueToken(tenantId, "TenantAdmin");

        using var form = new MultipartFormDataContent();
        var fileContent = new ByteArrayContent(Encoding.UTF8.GetBytes(payloadText));
        fileContent.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        form.Add(fileContent, "file", fileName);

        using var req = new HttpRequestMessage(HttpMethod.Post, "/api/media/upload") { Content = form };
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        var resp = await host.Client.SendAsync(req, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);
    }

    [Fact]
    public async Task LocalUploadedMedia_RequiresAuthenticationEnforcesTenantIsolationAndSetsNoSniff()
    {
        await using var host = await MediaTestHost.CreateAsync();
        var tenantA = Guid.NewGuid();
        var tenantB = Guid.NewGuid();
        var tokenA = host.IssueToken(tenantA, "TenantAdmin");
        var tokenB = host.IssueToken(tenantB, "TenantAdmin");

        // Upload valid PNG as Tenant A
        using var form = new MultipartFormDataContent();
        var fileContent = new ByteArrayContent(ValidPngBytes);
        fileContent.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        form.Add(fileContent, "file", "invoice.png");

        using var uploadReq = new HttpRequestMessage(HttpMethod.Post, "/api/media/upload") { Content = form };
        uploadReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", tokenA);
        var uploadResp = await host.Client.SendAsync(uploadReq, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, uploadResp.StatusCode);

        var body = await uploadResp.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
        var mediaUrl = body.GetProperty("data").GetProperty("url").GetString();
        Assert.NotNull(mediaUrl);
        Assert.StartsWith($"/api/media/files/{tenantA:D}/", mediaUrl, StringComparison.OrdinalIgnoreCase);

        // 1. Unauthenticated GET -> 401 Unauthorized
        var unauthResp = await host.Client.GetAsync(mediaUrl, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.Unauthorized, unauthResp.StatusCode);

        // 2. Tenant B GET -> 403 Forbidden
        using var crossTenantReq = new HttpRequestMessage(HttpMethod.Get, mediaUrl);
        crossTenantReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", tokenB);
        var crossTenantResp = await host.Client.SendAsync(crossTenantReq, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.Forbidden, crossTenantResp.StatusCode);

        // 3. Tenant A GET -> 200 OK with X-Content-Type-Options: nosniff
        using var ownerReq = new HttpRequestMessage(HttpMethod.Get, mediaUrl);
        ownerReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", tokenA);
        var ownerResp = await host.Client.SendAsync(ownerReq, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, ownerResp.StatusCode);
        Assert.True(ownerResp.Headers.TryGetValues("X-Content-Type-Options", out var noSniffValues));
        Assert.Contains("nosniff", noSniffValues);
        Assert.Equal("image/png", ownerResp.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task UploadDataUrl_OversizedBase64Payload_RejectedBeforeDecodingWith400()
    {
        await using var host = await MediaTestHost.CreateAsync();
        var tenantId = Guid.NewGuid();
        var adminToken = host.IssueToken(tenantId, "TenantAdmin");

        // > 20,000,000 base64 chars (> 15MB decoded) with non-base64 chars that would throw FormatException if decoded first
        var oversizedDataUrl = "data:image/png;base64," + new string('A', 20_010_000);
        using var req = new HttpRequestMessage(HttpMethod.Post, "/api/media/upload-dataurl")
        {
            Content = JsonContent.Create(new { dataUrl = oversizedDataUrl, folder = "uploads", fileName = "huge.png" })
        };
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        var resp = await host.Client.SendAsync(req, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);
        var text = await resp.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.Contains("15MB", text, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task AiChatAndAgentChat_RejectOversizedPrompts_With400()
    {
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var tenantId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        db.Tenants.Add(new Tenant
        {
            Id = tenantId,
            CompanyName = "Guardrail Shop",
            ApiKey = Guid.NewGuid().ToString("N"),
            BaseCurrency = "VND",
            Status = "Active"
        });
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>()).Build();
        var localizer = new AppLocalizer();
        var business = new BusinessService(db, localizer);
        var assistant = new AiAssistantService(db, business, config, new StubHttpClientFactory(), NullLogger<AiAssistantService>.Instance, localizer);
        var actionService = new AiActionService(db, assistant, business, new HttpContextAccessor(), null, localizer);
        var agent = new AiAgentService(db, business, actionService, config, new StubHttpClientFactory(), NullLogger<AiAgentService>.Instance, localizer);

        var oversizedPrompt = new string('x', 4_001);

        var chatRes = await assistant.ChatAsync(tenantId, oversizedPrompt, null, TestContext.Current.CancellationToken);
        Assert.False(chatRes.Success);
        Assert.Equal(400, chatRes.StatusCode);
        Assert.Equal("prompt_too_long", chatRes.ErrorCode);

        var agentRes = await agent.AgentChatAsync(tenantId, userId, new AiAgentChatRequest(oversizedPrompt), "TenantAdmin", TestContext.Current.CancellationToken);
        Assert.False(agentRes.Success);
        Assert.Equal(400, agentRes.StatusCode);
        Assert.Equal("prompt_too_long", agentRes.ErrorCode);
    }

    [Theory]
    [InlineData("void_sale", "ok")]
    [InlineData("void_sale", "yes")]
    [InlineData("update_settings", "ừ")]
    public async Task AgentChat_CasualReplyDoesNotExecuteDestructiveOrAdminAction_WhileExplicitConfirmStillWorks(
        string intent,
        string casualReply)
    {
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var tenantId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        db.Tenants.Add(new Tenant
        {
            Id = tenantId,
            CompanyName = "Guardrail Shop",
            ApiKey = Guid.NewGuid().ToString("N"),
            BaseCurrency = "VND",
            BusinessType = "retail",
            OnboardingCompleted = true,
            Status = "Active"
        });
        db.Users.Add(new User
        {
            Id = userId,
            TenantId = tenantId,
            Email = "owner@example.test",
            PasswordHash = "hash",
            Role = "TenantAdmin",
            IsActive = true,
            PreferredCurrency = "VND"
        });
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>()).Build();
        var localizer = new AppLocalizer();
        var business = new BusinessService(db, localizer);
        var tokenService = new TokenService(Options.Create(new JwtSettings
        {
            Secret = TestJwtSecret,
            Issuer = "Tenvora",
            Audience = "Tenvora",
            AccessTokenMinutes = 15,
            RefreshTokenDays = 7
        }));
        var authService = new AuthService(
            db,
            new UserRepository(db),
            new TenantRepository(db),
            new RefreshTokenRepository(db),
            tokenService,
            new TestGoogleAuthValidator(),
            config,
            NullLogger<AuthService>.Instance,
            localizer);

        var assistant = new AiAssistantService(db, business, config, new StubHttpClientFactory(), NullLogger<AiAssistantService>.Instance, localizer);
        var actionService = new AiActionService(db, assistant, business, new HttpContextAccessor(), authService, localizer);
        var agent = new AiAgentService(db, business, actionService, config, new StubHttpClientFactory(), NullLogger<AiAgentService>.Instance, localizer);

        string payloadJson;
        if (intent == "void_sale")
        {
            var customer = (await business.CreateCustomerAsync(tenantId, new CreateBusinessCustomerRequest("Anh Nam", null, null, null, null))).Data!;
            var product = (await business.CreateProductAsync(tenantId, new CreateProductRequest("Cà phê", null, "kg", 100000, null, 70000, 10, 1, true))).Data!;
            var sale = (await business.CreateSaleAsync(tenantId, "guard-sale-1", new CreateSaleRequest(
                customer.Id, [new CreateSaleItemRequest(product.Id, 1, 100000)], 0, "Cash"))).Data!;
            payloadJson = JsonSerializer.Serialize(new { saleId = sale.Id, saleNumber = sale.SaleNumber, reversePayments = false });
        }
        else
        {
            payloadJson = JsonSerializer.Serialize(new { name = "Guardrail Shop", currency = "USD", status = "retail" });
        }

        var action = new AiAction
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            UserId = userId,
            Intent = intent,
            Status = AiActionStatuses.PendingConfirmation,
            SourceText = intent,
            PayloadJson = payloadJson,
            IdempotencyKey = $"guard-key-{Guid.NewGuid():N}",
            RequiresConfirmation = true,
            CreatedAt = DateTime.UtcNow,
            ExpiresAt = DateTime.UtcNow.AddMinutes(15)
        };
        var conversation = new AiConversation
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            UserId = userId,
            Title = "Test",
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };
        db.AiActions.Add(action);
        db.AiConversations.Add(conversation);
        db.AiConversationMessages.Add(new AiConversationMessage
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            ConversationId = conversation.Id,
            Role = "assistant",
            Content = "Please review.",
            ActionProposalId = action.Id,
            CreatedAt = DateTime.UtcNow
        });
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Casual chat reply must NOT execute the pending destructive/admin action
        var chatRes = await agent.AgentChatAsync(
            tenantId,
            userId,
            new AiAgentChatRequest(casualReply, conversation.Id),
            "TenantAdmin",
            TestContext.Current.CancellationToken);

        Assert.True(chatRes.Success);
        Assert.Equal("explicit-confirmation-guard", chatRes.Data!.Model);

        var stillPending = await db.AiActions.AsNoTracking().SingleAsync(a => a.Id == action.Id, TestContext.Current.CancellationToken);
        Assert.Equal(AiActionStatuses.PendingConfirmation, stillPending.Status);

        // Explicit structured ConfirmAsync still executes cleanly
        var confirmed = await actionService.ConfirmAsync(tenantId, userId, action.Id, true, "TenantAdmin", TestContext.Current.CancellationToken);
        Assert.True(confirmed.Success);
        var executed = await db.AiActions.AsNoTracking().SingleAsync(a => a.Id == action.Id, TestContext.Current.CancellationToken);
        Assert.Equal(AiActionStatuses.Executed, executed.Status);
    }

    [Fact]
    public void AiControllers_ApplyAiRateLimitAttributeToExpensiveEndpoints()
    {
        static void AssertHasAiRateLimit(Type controllerType, string methodName)
        {
            var method = controllerType.GetMethod(methodName, BindingFlags.Public | BindingFlags.Instance);
            Assert.NotNull(method);
            var attr = method!.GetCustomAttribute<EnableRateLimitingAttribute>();
            Assert.NotNull(attr);
            Assert.Equal("ai-rate-limit", attr!.PolicyName);
        }

        AssertHasAiRateLimit(typeof(AiAssistantController), nameof(AiAssistantController.Chat));
        AssertHasAiRateLimit(typeof(AiAssistantController), nameof(AiAssistantController.ParseRecord));
        AssertHasAiRateLimit(typeof(AiAssistantController), nameof(AiAssistantController.AgentChat));
        AssertHasAiRateLimit(typeof(CaptureController), nameof(CaptureController.Analyze));
        AssertHasAiRateLimit(typeof(CaptureController), nameof(CaptureController.UploadAndAnalyze));
    }
}
