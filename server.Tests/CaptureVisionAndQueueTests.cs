using System.Net;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging.Abstractions;
using Tenvora.Api.Common;
using Tenvora.Api.Controllers;
using Tenvora.Api.Data;
using Tenvora.Api.Domain.Entities;
using Tenvora.Api.Dtos;
using Tenvora.Api.Localization;
using Tenvora.Api.Models;
using Tenvora.Api.Services;
using Xunit;

namespace Tenvora.Tests;

public sealed class CaptureVisionAndQueueTests
{
    private static readonly byte[] ValidPngBytes = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==");

    private static readonly byte[] ValidPdfBytes = Encoding.ASCII.GetBytes("%PDF-1.4\n1 0 obj<<>>endobj\ntrailer<<>>\n%%EOF");

    private sealed class FakeEnv(string root) : IWebHostEnvironment
    {
        public string ApplicationName { get; set; } = "Tenvora.Tests";
        public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
        public string WebRootPath { get; set; } = Path.Combine(root, "wwwroot");
        public string EnvironmentName { get; set; } = "Testing";
        public string ContentRootPath { get; set; } = root;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    private sealed class CapturingHttpHandler(string responseJson) : HttpMessageHandler
    {
        public List<string> RequestBodies { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.Content != null)
            {
                RequestBodies.Add(await request.Content.ReadAsStringAsync(cancellationToken));
            }
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(responseJson, Encoding.UTF8, "application/json")
            };
        }
    }

    private sealed class FixedHttpClientFactory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
    }

    private static (
        CaptureController Controller,
        CaptureService Capture,
        AiActionService Actions,
        AppDbContext Db,
        CapturingHttpHandler Handler,
        string TempRoot,
        Guid TenantId,
        Guid UserId) Setup(string role = "TenantAdmin")
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), $"tenvora-capture-vision-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempRoot);

        var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var tenantId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        db.Tenants.Add(new Tenant
        {
            Id = tenantId,
            CompanyName = "Tiệm Tạp Hóa Minh",
            ApiKey = Guid.NewGuid().ToString("N"),
            BaseCurrency = "VND",
            PlanType = "Business",
            Status = "Active"
        });
        db.Users.Add(new User
        {
            Id = userId,
            TenantId = tenantId,
            Email = "owner@example.test",
            Role = role,
            IsActive = true,
            PreferredCurrency = "VND"
        });
        db.SaveChanges();

        var geminiReply = JsonSerializer.Serialize(new
        {
            candidates = new[]
            {
                new
                {
                    content = new
                    {
                        parts = new[]
                        {
                            new
                            {
                                text = JsonSerializer.Serialize(new
                                {
                                    vendor = "Highlands Supply",
                                    date = "2026-12-20",
                                    currency = "VND",
                                    totalAmount = 450000,
                                    taxAmount = 0,
                                    paidAmount = 0,
                                    paymentMethod = "Cash",
                                    category = "Inventory",
                                    notes = "Extracted from document",
                                    lineItems = new[]
                                    {
                                        new
                                        {
                                            description = "Coffee beans",
                                            unit = "kg",
                                            quantity = 2,
                                            unitCost = 225000,
                                            lineTotal = 450000
                                        }
                                    }
                                })
                            }
                        }
                    }
                }
            }
        });

        var handler = new CapturingHttpHandler(geminiReply);
        var httpFactory = new FixedHttpClientFactory(handler);
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["AI_PROVIDER"] = "gemini",
            ["AI_PROVIDER_API_KEY"] = "test-key",
            ["AI_CHAT_MODEL"] = "gemini-2.5-flash",
            ["SUPABASE_URL"] = "",
            ["SUPABASE_STORAGE_URL"] = "",
            ["SUPABASE_SERVICE_ROLE_KEY"] = ""
        }).Build();

        var localizer = new AppLocalizer();
        var storage = new ObjectStorageService(new FakeEnv(tempRoot), config, NullLogger<ObjectStorageService>.Instance, httpFactory);
        var business = new BusinessService(db, localizer);
        var assistant = new AiAssistantService(db, business, config, httpFactory, NullLogger<AiAssistantService>.Instance, localizer);
        var actions = new AiActionService(db, assistant, business, new HttpContextAccessor(), null, localizer);
        var capture = new CaptureService(db, storage, actions, localizer, config, httpFactory, NullLogger<CaptureService>.Instance);

        var controller = new CaptureController(capture, storage)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(new ClaimsIdentity(
                    [
                        new Claim("tenantId", tenantId.ToString("D")),
                        new Claim(ClaimTypes.NameIdentifier, userId.ToString("D")),
                        new Claim(ClaimTypes.Role, role)
                    ], "Test"))
                }
            }
        };

        return (controller, capture, actions, db, handler, tempRoot, tenantId, userId);
    }

    private static void Cleanup(string tempRoot)
    {
        try
        {
            if (Directory.Exists(tempRoot))
                Directory.Delete(tempRoot, recursive: true);
        }
        catch
        {
            // Ignore temp cleanup race on Windows
        }
    }

    [Fact]
    public async Task UploadAndAnalyze_WithPngImage_SendsInlineImageToGeminiAndStagesDraftWithFileUrl()
    {
        var (controller, _, _, db, handler, tempRoot, tenantId, _) = Setup();
        await using var _ = db;
        try
        {
            using var stream = new MemoryStream(ValidPngBytes);
            var formFile = new FormFile(stream, 0, ValidPngBytes.Length, "file", "receipt.png")
            {
                Headers = new HeaderDictionary(),
                ContentType = "image/png"
            };

            var actionResult = await controller.UploadAndAnalyze(formFile, "purchase", null, TestContext.Current.CancellationToken);
            var ok = Assert.IsType<OkObjectResult>(actionResult);
            var apiResult = Assert.IsType<ApiResult<CaptureResultDto>>(ok.Value);
            Assert.True(apiResult.Success, apiResult.Message);
            Assert.Equal(AiActionStatuses.PendingConfirmation, apiResult.Data!.Status);
            Assert.Equal(450000m, apiResult.Data.Draft.TotalAmount);
            Assert.StartsWith($"/api/media/files/{tenantId:D}/invoices/", apiResult.Data.Draft.InvoiceImageUrl);

            var outbound = Assert.Single(handler.RequestBodies);
            using var doc = JsonDocument.Parse(outbound);
            var inlineData = doc.RootElement
                .GetProperty("contents")[0]
                .GetProperty("parts")[1]
                .GetProperty("inlineData");
            Assert.Equal("image/png", inlineData.GetProperty("mimeType").GetString());
            Assert.Equal(Convert.ToBase64String(ValidPngBytes), inlineData.GetProperty("data").GetString());
        }
        finally
        {
            Cleanup(tempRoot);
        }
    }

    [Fact]
    public async Task UploadAndAnalyze_WithPdfDocument_SendsInlinePdfToGeminiAndStagesDraft()
    {
        var (controller, _, _, db, handler, tempRoot, tenantId, _) = Setup();
        await using var _ = db;
        try
        {
            using var stream = new MemoryStream(ValidPdfBytes);
            var formFile = new FormFile(stream, 0, ValidPdfBytes.Length, "file", "invoice.pdf")
            {
                Headers = new HeaderDictionary(),
                ContentType = "application/pdf"
            };

            var actionResult = await controller.UploadAndAnalyze(formFile, "purchase", null, TestContext.Current.CancellationToken);
            var ok = Assert.IsType<OkObjectResult>(actionResult);
            var apiResult = Assert.IsType<ApiResult<CaptureResultDto>>(ok.Value);
            Assert.True(apiResult.Success, apiResult.Message);
            Assert.Equal(450000m, apiResult.Data!.Draft.TotalAmount);
            Assert.StartsWith($"/api/media/files/{tenantId:D}/invoices/", apiResult.Data.Draft.InvoiceImageUrl);

            var outbound = Assert.Single(handler.RequestBodies);
            using var doc = JsonDocument.Parse(outbound);
            var inlineData = doc.RootElement
                .GetProperty("contents")[0]
                .GetProperty("parts")[1]
                .GetProperty("inlineData");
            Assert.Equal("application/pdf", inlineData.GetProperty("mimeType").GetString());
            Assert.Equal(Convert.ToBase64String(ValidPdfBytes), inlineData.GetProperty("data").GetString());
        }
        finally
        {
            Cleanup(tempRoot);
        }
    }

    [Fact]
    public async Task CrossUserReviewQueueApproval_AllowsColleagueManagerInSameTenantAndBlocksOtherTenant()
    {
        var (_, capture, actions, db, _, tempRoot, tenantId, userA) = Setup("OperationsManager");
        await using var _ = db;
        try
        {
            var userB = Guid.NewGuid();
            var otherTenantId = Guid.NewGuid();
            var userC = Guid.NewGuid();

            db.Tenants.Add(new Tenant
            {
                Id = otherTenantId,
                CompanyName = "Other Tenant",
                ApiKey = Guid.NewGuid().ToString("N"),
                BaseCurrency = "VND",
                Status = "Active"
            });
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);

            // Draft 1 staged by User A (OperationsManager) -> approved directly via ConfirmAsync by User B (TenantAdmin)
            var draft1 = await capture.AnalyzeAndStageAsync(
                tenantId,
                userA,
                new AnalyzeDocumentRequest(RawText: "spent 150k on electricity bill", DocumentTypeHint: "expense"),
                "OperationsManager",
                TestContext.Current.CancellationToken);
            Assert.True(draft1.Success, draft1.Message);

            // Tenant C cannot approve Tenant 1's draft
            var crossTenantAttempt = await actions.ConfirmAsync(
                otherTenantId, userC, draft1.Data!.ActionId, true, "TenantAdmin", TestContext.Current.CancellationToken);
            Assert.False(crossTenantAttempt.Success);
            Assert.Contains("not found", crossTenantAttempt.Message, StringComparison.OrdinalIgnoreCase);

            // Manager/Admin B in same tenant succeeds
            var confirmByB = await actions.ConfirmAsync(
                tenantId, userB, draft1.Data.ActionId, true, "TenantAdmin", TestContext.Current.CancellationToken);
            Assert.True(confirmByB.Success, confirmByB.Message);
            Assert.Equal(AiActionStatuses.Executed, confirmByB.Data!.Status);

            // Draft 2 staged by User A -> approved via BulkApproveAsync by User B
            var draft2 = await capture.AnalyzeAndStageAsync(
                tenantId,
                userA,
                new AnalyzeDocumentRequest(RawText: "spent 80k on water bill", DocumentTypeHint: "expense"),
                "OperationsManager",
                TestContext.Current.CancellationToken);
            Assert.True(draft2.Success, draft2.Message);

            var bulkRes = await capture.BulkApproveAsync(
                tenantId,
                userB,
                new BulkApproveCaptureRequest([draft2.Data!.ActionId]),
                "OperationsManager",
                TestContext.Current.CancellationToken);
            Assert.True(bulkRes.Success, bulkRes.Message);
            Assert.Equal(1, bulkRes.Data!.ApprovedCount);
            Assert.Equal(0, bulkRes.Data.FailedCount);
        }
        finally
        {
            Cleanup(tempRoot);
        }
    }
}
