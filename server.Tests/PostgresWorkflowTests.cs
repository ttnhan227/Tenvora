using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using Npgsql;
using System.Net;
using System.Text.Json;
using Tenvora.Api.Common;
using Tenvora.Api.Data;
using Tenvora.Api.Domain.Entities;
using Tenvora.Api.Models;
using Tenvora.Api.Services;
using Xunit;
using System.Runtime.CompilerServices;

namespace Tenvora.Tests;

public sealed class PostgresFactAttribute : FactAttribute
{
    public PostgresFactAttribute([CallerFilePath] string? sourceFilePath = null, [CallerLineNumber] int sourceLineNumber = -1)
        : base(sourceFilePath, sourceLineNumber)
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("TENVORA_TEST_DATABASE_URL")))
            Skip = "Set TENVORA_TEST_DATABASE_URL to an isolated local PostgreSQL server; CI always supplies it.";
    }
}

public sealed class PostgresWorkflowTests
{
    // Each test owns a new database. Never migrate or clear the supplied database.
    internal sealed class Database : IAsyncDisposable
    {
        private readonly string admin;
        private readonly string name = "tenvora_readiness_" + Guid.NewGuid().ToString("N");
        public string ConnectionString { get; private set; } = "";
        public Database()
        {
            var settings = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("TENVORA_TEST_DATABASE_URL"));
            if (settings.Host is not ("localhost" or "127.0.0.1"))
                throw new InvalidOperationException("Readiness tests require an isolated localhost database, not a hosted database.");
            settings.Database = "postgres";
            settings.Pooling = false;
            admin = settings.ConnectionString;
            settings.Database = name;
            ConnectionString = settings.ConnectionString;
        }
        public AppDbContext Open() => new(new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(ConnectionString).Options);
        public async Task Initialize()
        {
            await using var connection = new NpgsqlConnection(admin);
            await connection.OpenAsync();
            await using var command = new NpgsqlCommand($"CREATE DATABASE \"{name}\"", connection);
            await command.ExecuteNonQueryAsync();
            await using var db = Open();
            await db.Database.MigrateAsync();
        }
        public async ValueTask DisposeAsync()
        {
            await using var connection = new NpgsqlConnection(admin);
            await connection.OpenAsync();
            await using var command = new NpgsqlCommand($"DROP DATABASE IF EXISTS \"{name}\" WITH (FORCE)", connection);
            await command.ExecuteNonQueryAsync();
        }
    }

    private static async Task<(Guid Tenant, Guid Customer, Guid Sale)> Seed(Database database)
    {
        await using var db = database.Open();
        var tenant = Guid.NewGuid();
        db.Tenants.Add(new Tenant { Id = tenant, CompanyName = "Readiness test", ApiKey = Guid.NewGuid().ToString("N"), BaseCurrency = "VND", PlanType = "Business", Status = "Active" });
        await db.SaveChangesAsync();
        var service = new BusinessService(db);
        var customer = await service.CreateCustomerAsync(tenant, new("Test customer", null, null, null, null));
        var product = await service.CreateProductAsync(tenant, new("Test product", null, "unit", 100m, null));
        Assert.True(customer.Success);
        Assert.True(product.Success);
        var sale = await service.CreateSaleAsync(tenant, "seed-sale", new(customer.Data!.Id, [new(product.Data!.Id, 1m, 100m)]));
        Assert.True(sale.Success);
        return (tenant, customer.Data.Id, sale.Data!.Id);
    }

    [PostgresFact]
    public async Task ConcurrentStockAdjustmentRetriesChangeInventoryOnlyOnce()
    {
        await using var database = new Database();
        await database.Initialize();
        var (tenant, _, _) = await Seed(database);
        Guid productId;
        await using (var db = database.Open())
        {
            productId = (await new BusinessService(db).CreateProductAsync(tenant,
                new("Retry adjustment", null, "pcs", 10m, null, StockQuantity: 10m, TrackInventory: true))).Data!.Id;
        }
        async Task Apply()
        {
            await using var db = database.Open();
            var result = await new BusinessService(db).CreateStockAdjustmentAsync(tenant, null,
                new(productId, -3m, "damaged", "fixture"), "concurrent-stock-retry");
            Assert.True(result.Success, result.Message);
        }
        await Task.WhenAll(Apply(), Apply());
        await using var verify = database.Open();
        var service = new BusinessService(verify);
        Assert.Equal(7m, (await service.GetProductAsync(tenant, productId)).Data!.StockQuantity);
        Assert.Single((await service.GetStockAdjustmentsAsync(tenant, productId)).Data!);
    }

    [PostgresFact]
    public async Task ConcurrentPaymentsCannotOverpayAndRetransmissionIsIdempotent()
    {
        await using var database = new Database();
        await database.Initialize();
        var (tenant, _, sale) = await Seed(database);
        async Task<bool> Pay(string key)
        {
            await using var db = database.Open();
            return (await new BusinessService(db).RecordPaymentAsync(tenant, sale, key, new(60m, "Cash"))).Success;
        }
        var competing = await Task.WhenAll(Pay("payment-a"), Pay("payment-b"));
        Assert.Single(competing.Where(success => success));
        var winningKey = competing[0] ? "payment-a" : "payment-b";
        var replays = await Task.WhenAll(Pay(winningKey), Pay(winningKey));
        Assert.All(replays, Assert.True);
        await using var check = database.Open();
        Assert.Equal(60m, await check.BusinessPayments.SumAsync(payment => payment.Amount));
        Assert.Equal(1, await check.BusinessPayments.CountAsync());
    }

    [PostgresFact]
    public async Task OtherTenantCannotReadCustomerOrPayAnotherTenantsSale()
    {
        await using var database = new Database();
        await database.Initialize();
        var (_, customer, sale) = await Seed(database);
        var (otherTenant, _, _) = await Seed(database);
        await using var db = database.Open();
        var service = new BusinessService(db);
        Assert.False((await service.GetCustomerAsync(otherTenant, customer)).Success);
        Assert.False((await service.RecordPaymentAsync(otherTenant, sale, "wrong-tenant", new(10m, "Cash"))).Success);
        Assert.Equal(0, await db.BusinessPayments.CountAsync());
        Assert.Equal(2, await db.Sales.CountAsync());
    }

    [PostgresFact]
    public async Task PostgreSql_RowLevelSecurityAndCheckConstraints_EnforcedAtEngineLevel()
    {
        await using var database = new Database();
        await database.Initialize();
        var (tenantA, customerA, _) = await Seed(database);
        var (tenantB, customerB, _) = await Seed(database);

        await using var db = database.Open();

        // 1. Check constraints on Products: negative stock in Postgres fails with CK_Products_StockQuantity_NonNegative
        await Assert.ThrowsAnyAsync<Exception>(async () =>
        {
            await db.Database.ExecuteSqlRawAsync(
                @"INSERT INTO ""Products"" (""Id"", ""TenantId"", ""Name"", ""Unit"", ""DefaultPrice"", ""CostPrice"", ""StockQuantity"", ""Currency"", ""IsActive"", ""CreatedAt"", ""TrackInventory"")
                  VALUES ({0}, {1}, 'Negative DB Stock', 'pcs', 100, 50, -10, 'VND', true, NOW(), true)",
                Guid.NewGuid(), tenantA);
        });

        // 2. Configure app role (non-superuser) to verify RLS enforcement
        await db.Database.ExecuteSqlRawAsync(@"
            DO $$
            BEGIN
                IF NOT EXISTS (SELECT FROM pg_roles WHERE rolname = 'tenvora_app_user') THEN
                    CREATE ROLE tenvora_app_user;
                END IF;
                GRANT USAGE ON SCHEMA public TO tenvora_app_user;
                GRANT ALL PRIVILEGES ON ALL TABLES IN SCHEMA public TO tenvora_app_user;
            END $$;");

        // Open connection and set role to non-superuser (as in production app pool)
        await db.Database.OpenConnectionAsync();
        try
        {
            await db.Database.ExecuteSqlRawAsync("SET ROLE tenvora_app_user");
            await db.Database.ExecuteSqlRawAsync("SELECT set_config('app.current_tenant_id', {0}, false)", tenantA.ToString());

            // Raw SQL query trying to read tenant B's customer must return 0 rows due to RLS
            var countB = await db.Customers.FromSqlRaw(@"SELECT * FROM ""Customers"" WHERE ""Id"" = {0}", customerB).CountAsync();
            Assert.Equal(0, countB);

            // Raw SQL query for tenant A's customer succeeds
            var countA = await db.Customers.FromSqlRaw(@"SELECT * FROM ""Customers"" WHERE ""Id"" = {0}", customerA).CountAsync();
            Assert.Equal(1, countA);

            // Raw insert trying to insert a customer belonging to tenant B while pinned to tenant A violates WITH CHECK policy
            await Assert.ThrowsAnyAsync<Exception>(async () =>
            {
                await db.Database.ExecuteSqlRawAsync(
                    @"INSERT INTO ""Customers"" (""Id"", ""TenantId"", ""Name"", ""Status"", ""CreatedAt"")
                      VALUES ({0}, {1}, 'Cross-tenant Intruder', 'Active', NOW())",
                    Guid.NewGuid(), tenantB);
            });

            // Reset role and tenant session
            await db.Database.ExecuteSqlRawAsync("RESET ROLE");
            await db.Database.ExecuteSqlRawAsync("SELECT set_config('app.current_tenant_id', '', false)");

            // Every tenant-scoped EF entity table (including AiTelemetryEvents, RecurringExpenseTemplates, TenantExtractionRules)
            // must have both rowsecurity and force rowsecurity enabled in PostgreSQL.
            var tenantTableNames = db.Model.GetEntityTypes()
                .Where(et => et.FindProperty("TenantId") != null)
                .Select(et => et.GetTableName())
                .Where(name => !string.IsNullOrWhiteSpace(name))
                .Distinct()
                .ToList();

            Assert.Contains("AiTelemetryEvents", tenantTableNames);
            Assert.Contains("RecurringExpenseTemplates", tenantTableNames);
            Assert.Contains("TenantExtractionRules", tenantTableNames);

            var conn = db.Database.GetDbConnection();
            foreach (var tableName in tenantTableNames)
            {
                await using var cmd = conn.CreateCommand();
                cmd.CommandText = @"
                    SELECT c.relrowsecurity, c.relforcerowsecurity
                    FROM pg_class c
                    JOIN pg_namespace n ON n.oid = c.relnamespace
                    WHERE n.nspname = 'public' AND c.relname = @tbl";
                var p = cmd.CreateParameter();
                p.ParameterName = "@tbl";
                p.Value = tableName;
                cmd.Parameters.Add(p);

                await using var reader = await cmd.ExecuteReaderAsync();
                Assert.True(await reader.ReadAsync(), $"Missing PostgreSQL table '{tableName}'.");
                Assert.True(reader.GetBoolean(0), $"relrowsecurity is false for '{tableName}'.");
                Assert.True(reader.GetBoolean(1), $"relforcerowsecurity is false for '{tableName}'.");
            }
        }
        finally
        {
            await db.Database.CloseConnectionAsync();
        }
    }

    [PostgresFact]
    public async Task Postgres_Rls_FailsClosed_WhenCurrentTenantIdIsUnsetOrEmpty()
    {
        await using var fixture = new Database();
        await fixture.Initialize();
        var (tenantA, customerA, _) = await Seed(fixture);

        await using var db = fixture.Open();

        await db.Database.ExecuteSqlRawAsync(@"
            DO $$
            BEGIN
                IF NOT EXISTS (SELECT FROM pg_roles WHERE rolname = 'tenvora_app_user') THEN
                    CREATE ROLE tenvora_app_user;
                END IF;
                GRANT USAGE ON SCHEMA public TO tenvora_app_user;
                GRANT ALL PRIVILEGES ON ALL TABLES IN SCHEMA public TO tenvora_app_user;
            END $$;");

        await db.Database.OpenConnectionAsync();
        try
        {
            await db.Database.ExecuteSqlRawAsync("SET ROLE tenvora_app_user");

            // Empty tenant GUC must fail closed (0 rows visible, inserts rejected)
            await db.Database.ExecuteSqlRawAsync("SELECT set_config('app.current_tenant_id', '', false)");
            var countEmpty = await db.Customers.FromSqlRaw(@"SELECT * FROM ""Customers"" WHERE ""Id"" = {0}", customerA).CountAsync();
            Assert.Equal(0, countEmpty);

            await Assert.ThrowsAnyAsync<Exception>(async () =>
            {
                await db.Database.ExecuteSqlRawAsync(
                    @"INSERT INTO ""Customers"" (""Id"", ""TenantId"", ""Name"", ""Status"", ""CreatedAt"")
                      VALUES ({0}, {1}, 'Unscoped Insert', 'Active', NOW())",
                    Guid.NewGuid(), tenantA);
            });

            // Reset/unset tenant GUC must also fail closed
            await db.Database.ExecuteSqlRawAsync("RESET app.current_tenant_id");
            var countUnset = await db.Customers.FromSqlRaw(@"SELECT * FROM ""Customers"" WHERE ""Id"" = {0}", customerA).CountAsync();
            Assert.Equal(0, countUnset);

            await Assert.ThrowsAnyAsync<Exception>(async () =>
            {
                await db.Database.ExecuteSqlRawAsync(
                    @"INSERT INTO ""Customers"" (""Id"", ""TenantId"", ""Name"", ""Status"", ""CreatedAt"")
                      VALUES ({0}, {1}, 'Unset GUC Insert', 'Active', NOW())",
                    Guid.NewGuid(), tenantA);
            });
        }
        finally
        {
            await db.Database.ExecuteSqlRawAsync("RESET ROLE");
            await db.Database.CloseConnectionAsync();
        }
    }

    [PostgresFact]
    public async Task ConfirmAsync_PostgreSql_RollsBackPartialMultiStepMutationsOnFailure()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var fixture = new Database();
        await fixture.Initialize();
        var (tenantId, _, _) = await Seed(fixture);

        var userId = Guid.NewGuid();
        var purchaseActionId = Guid.NewGuid();
        var batchProductActionId = Guid.NewGuid();

        await using (var seed = fixture.Open())
        {
            seed.Users.Add(new User
            {
                Id = userId,
                TenantId = tenantId,
                Email = "savepoint-owner@tenvora.test",
                PasswordHash = "hash",
                Role = "TenantAdmin",
                IsActive = true,
                PreferredCurrency = "VND"
            });

            // 1. Purchase action with an unknown supplier (auto-created via SaveChangesAsync)
            //    followed by CreatePurchaseAsync failing because TotalAmount == 0.
            seed.AiActions.Add(new AiAction
            {
                Id = purchaseActionId,
                TenantId = tenantId,
                UserId = userId,
                Intent = "purchase",
                RiskLevel = "Financial",
                Status = AiActionStatuses.PendingConfirmation,
                RequiresConfirmation = true,
                ExpiresAt = DateTime.UtcNow.AddMinutes(15),
                SourceText = "Buy from Rollback Supplier",
                IdempotencyKey = $"pg-sp-purchase-{Guid.NewGuid():N}",
                PayloadJson = JsonSerializer.Serialize(new
                {
                    supplierName = "Rollback Supplier",
                    productName = "Zero Cost Item",
                    unit = "kg",
                    quantity = 2m,
                    unitPrice = 0m
                })
            });

            // 2. Batch create_product action where item #1 succeeds (SaveChangesAsync)
            //    and item #2 fails CreateProductAsync scale validation (> 4 decimal places).
            seed.AiActions.Add(new AiAction
            {
                Id = batchProductActionId,
                TenantId = tenantId,
                UserId = userId,
                Intent = "create_product",
                RiskLevel = "Low",
                Status = AiActionStatuses.PendingConfirmation,
                RequiresConfirmation = true,
                ExpiresAt = DateTime.UtcNow.AddMinutes(15),
                SourceText = "Add two products",
                IdempotencyKey = $"pg-sp-batch-{Guid.NewGuid():N}",
                PayloadJson = JsonSerializer.Serialize(new
                {
                    products = new[]
                    {
                        new { name = "Rollback Batch Item 1", unit = "pcs", unitPrice = 10m },
                        new { name = "Rollback Batch Item 2", unit = "pcs", unitPrice = 10.12345m }
                    }
                })
            });

            await seed.SaveChangesAsync(ct);
        }

        await using (var execDb = fixture.Open())
        {
            var actions = new AiActionService(
                execDb,
                Mock.Of<IAiAssistantService>(),
                new BusinessService(execDb),
                new HttpContextAccessor { HttpContext = new DefaultHttpContext() });

            var purchaseResult = await actions.ConfirmAsync(tenantId, userId, purchaseActionId, confirmed: true, ct: ct);
            Assert.False(purchaseResult.Success);

            var batchResult = await actions.ConfirmAsync(tenantId, userId, batchProductActionId, confirmed: true, ct: ct);
            Assert.False(batchResult.Success);
        }

        await using var verify = fixture.Open();
        Assert.False(await verify.Suppliers.AnyAsync(s => s.TenantId == tenantId && s.Name == "Rollback Supplier", ct));
        Assert.False(await verify.Products.AnyAsync(p => p.TenantId == tenantId && p.Name == "Rollback Batch Item 1", ct));
        Assert.False(await verify.Products.AnyAsync(p => p.TenantId == tenantId && p.Name == "Rollback Batch Item 2", ct));

        var failedPurchase = await verify.AiActions.SingleAsync(a => a.Id == purchaseActionId, ct);
        Assert.Equal(AiActionStatuses.Failed, failedPurchase.Status);
        Assert.False(failedPurchase.RequiresConfirmation);
        Assert.Contains("error", failedPurchase.ResultJson ?? string.Empty, StringComparison.OrdinalIgnoreCase);

        var failedBatch = await verify.AiActions.SingleAsync(a => a.Id == batchProductActionId, ct);
        Assert.Equal(AiActionStatuses.Failed, failedBatch.Status);
        Assert.False(failedBatch.RequiresConfirmation);
        Assert.Contains("error", failedBatch.ResultJson ?? string.Empty, StringComparison.OrdinalIgnoreCase);
    }

    private sealed class StubWebhookHandler : HttpMessageHandler
    {
        public List<(Uri? Uri, string DeliveryId, string Signature, long Timestamp, string Body)> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content != null ? await request.Content.ReadAsStringAsync(cancellationToken) : string.Empty;
            var deliveryId = request.Headers.GetValues("X-Tenvora-Delivery-Id").Single();
            var signature = request.Headers.GetValues("X-Tenvora-Signature").Single();
            var timestamp = long.Parse(request.Headers.GetValues("X-Tenvora-Timestamp").Single());
            Requests.Add((request.RequestUri, deliveryId, signature, timestamp, body));
            return new HttpResponseMessage(HttpStatusCode.OK);
        }
    }

    private sealed class FixedHttpClientFactory(HttpClient client) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => client;
    }

    [PostgresFact]
    public async Task WebhookDelivery_PostgreSql_DeliversUnderNonSuperuserFailClosedRls_AndRecoversStaleLease()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var fixture = new Database();
        await fixture.Initialize();
        var (tenantA, _, _) = await Seed(fixture);
        var (tenantB, _, _) = await Seed(fixture);

        var secretA = WebhookSignature.GenerateSecret();
        var secretB = WebhookSignature.GenerateSecret();
        var now = DateTime.UtcNow;

        Guid pendingAId = Guid.NewGuid();
        Guid staleAId = Guid.NewGuid();
        Guid pendingBId = Guid.NewGuid();

        await using (var seed = fixture.Open())
        {
            var endpointA = new WebhookEndpoint
            {
                Id = Guid.NewGuid(),
                TenantId = tenantA,
                Url = "https://hooks.tenant-a.example/webhook",
                SigningSecret = secretA,
                EventTypes = WebhookEventTypes.SaleRecorded,
                IsActive = true,
                CreatedAt = now,
                UpdatedAt = now
            };
            var endpointB = new WebhookEndpoint
            {
                Id = Guid.NewGuid(),
                TenantId = tenantB,
                Url = "https://hooks.tenant-b.example/webhook",
                SigningSecret = secretB,
                EventTypes = WebhookEventTypes.PaymentReceived,
                IsActive = true,
                CreatedAt = now,
                UpdatedAt = now
            };
            seed.WebhookEndpoints.AddRange(endpointA, endpointB);
            seed.WebhookOutboxEvents.AddRange(
                new WebhookOutboxEvent
                {
                    Id = pendingAId,
                    TenantId = tenantA,
                    EndpointId = endpointA.Id,
                    EventType = WebhookEventTypes.SaleRecorded,
                    DeliveryId = "whd_pg_rls_a_pending",
                    PayloadJson = """{"eventType":"sale.recorded","tenant":"A"}""",
                    Status = WebhookOutboxStatuses.Pending,
                    AttemptCount = 0,
                    MaxAttempts = 5,
                    NextAttemptAt = now.AddSeconds(-5),
                    CreatedAt = now.AddSeconds(-10)
                },
                new WebhookOutboxEvent
                {
                    Id = staleAId,
                    TenantId = tenantA,
                    EndpointId = endpointA.Id,
                    EventType = WebhookEventTypes.SaleRecorded,
                    DeliveryId = "whd_pg_rls_a_stale",
                    PayloadJson = """{"eventType":"sale.recorded","tenant":"A-stale"}""",
                    Status = WebhookOutboxStatuses.Delivering,
                    AttemptCount = 1,
                    MaxAttempts = 5,
                    NextAttemptAt = now.AddMinutes(-5),
                    CreatedAt = now.AddMinutes(-10)
                },
                new WebhookOutboxEvent
                {
                    Id = pendingBId,
                    TenantId = tenantB,
                    EndpointId = endpointB.Id,
                    EventType = WebhookEventTypes.PaymentReceived,
                    DeliveryId = "whd_pg_rls_b_pending",
                    PayloadJson = """{"eventType":"payment.received","tenant":"B"}""",
                    Status = WebhookOutboxStatuses.Pending,
                    AttemptCount = 0,
                    MaxAttempts = 5,
                    NextAttemptAt = now.AddSeconds(-5),
                    CreatedAt = now.AddSeconds(-10)
                });
            await seed.SaveChangesAsync(ct);

            await seed.Database.ExecuteSqlRawAsync(@"
                DO $$
                BEGIN
                    IF NOT EXISTS (SELECT FROM pg_roles WHERE rolname = 'tenvora_app_user') THEN
                        CREATE ROLE tenvora_app_user;
                    END IF;
                    GRANT USAGE ON SCHEMA public TO tenvora_app_user;
                    GRANT ALL PRIVILEGES ON ALL TABLES IN SCHEMA public TO tenvora_app_user;
                END $$;", ct);
        }

        using var handler = new StubWebhookHandler();
        using var httpClient = new HttpClient(handler);

        await using (var workerDb = fixture.Open())
        {
            await workerDb.Database.OpenConnectionAsync(ct);
            try
            {
                await workerDb.Database.ExecuteSqlRawAsync("SET ROLE tenvora_app_user", ct);
                await workerDb.Database.ExecuteSqlRawAsync("RESET app.current_tenant_id", ct);

                // Verify fail-closed RLS hides outbox rows when tenant GUC is unset.
                Assert.Equal(0, await workerDb.WebhookOutboxEvents.CountAsync(ct));

                var deliveryService = new WebhookDeliveryService(
                    workerDb,
                    new FixedHttpClientFactory(httpClient),
                    new WebhookUrlValidator(resolveDns: false),
                    NullLogger<WebhookDeliveryService>.Instance,
                    TimeProvider.System,
                    Options.Create(new WebhookOptions { DeliveringLeaseTimeoutSeconds = 120 }));

                var processed = await deliveryService.ProcessPendingBatchAsync(20, ct);
                Assert.Equal(3, processed);

                // Transaction-local set_config must leave the connection fail-closed afterward.
                Assert.Equal(0, await workerDb.WebhookOutboxEvents.CountAsync(ct));
            }
            finally
            {
                await workerDb.Database.ExecuteSqlRawAsync("RESET ROLE", CancellationToken.None);
                await workerDb.Database.CloseConnectionAsync();
            }
        }

        Assert.Equal(3, handler.Requests.Count);
        var reqA = handler.Requests.Where(r => r.Uri?.Host == "hooks.tenant-a.example").ToList();
        var reqB = handler.Requests.Where(r => r.Uri?.Host == "hooks.tenant-b.example").ToList();
        Assert.Equal(2, reqA.Count);
        Assert.Single(reqB);
        Assert.All(reqA, r => Assert.True(WebhookSignature.Verify(secretA, r.Timestamp, r.Body, r.Signature)));
        Assert.True(WebhookSignature.Verify(secretB, reqB[0].Timestamp, reqB[0].Body, reqB[0].Signature));

        await using var verify = fixture.Open();
        var allEvents = await verify.WebhookOutboxEvents.AsNoTracking().ToListAsync(ct);
        Assert.Equal(3, allEvents.Count);
        Assert.All(allEvents, e =>
        {
            Assert.Equal(WebhookOutboxStatuses.Delivered, e.Status);
            Assert.NotNull(e.DeliveredAt);
        });
        Assert.Equal(2, allEvents.Single(e => e.Id == staleAId).AttemptCount);
    }

    [PostgresFact]
    public async Task FinancialWriteScope_PostgreSql_Uses64BitAdvisoryLockAndLocalLockTimeout()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var fixture = new Database();
        await fixture.Initialize();
        var (tenantId, _, _) = await Seed(fixture);

        await using var db = fixture.Open();
        await using var tx = await FinancialWriteScope.BeginAsync(db, tenantId);
        Assert.NotNull(tx);

        await using var cmd = db.Database.GetDbConnection().CreateCommand();
        cmd.CommandText = "SHOW lock_timeout";
        var localTimeout = (string?)await cmd.ExecuteScalarAsync(ct);
        Assert.Equal("5s", localTimeout);

        await tx!.CommitAsync(ct);

        await db.Database.OpenConnectionAsync(ct);
        await using var afterCmd = db.Database.GetDbConnection().CreateCommand();
        afterCmd.CommandText = "SHOW lock_timeout";
        var resetTimeout = (string?)await afterCmd.ExecuteScalarAsync(ct);
        Assert.NotEqual("5s", resetTimeout);
    }

    [PostgresFact]
    public async Task ConcurrentAccountPaymentAllocation_PreventsOverpaymentAndReplaysIdempotentlyUnderFailClosedRls()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var fixture = new Database();
        await fixture.Initialize();
        var (tenantId, customerId, _) = await Seed(fixture);

        Guid supplierId;
        await using (var setupDb = fixture.Open())
        {
            await setupDb.Database.ExecuteSqlRawAsync(@"
                DO $$
                BEGIN
                    IF NOT EXISTS (SELECT FROM pg_roles WHERE rolname = 'tenvora_app_user') THEN
                        CREATE ROLE tenvora_app_user;
                    END IF;
                    GRANT USAGE ON SCHEMA public TO tenvora_app_user;
                    GRANT ALL PRIVILEGES ON ALL TABLES IN SCHEMA public TO tenvora_app_user;
                END $$;", ct);

            var service = new BusinessService(setupDb);
            var product = (await service.CreateProductAsync(tenantId, new("FIFO PG Item", null, "unit", 50m, null))).Data!;
            // Seed already created 100m sale; add a second 50m sale -> 150m AR total
            var sale2 = await service.CreateSaleAsync(tenantId, "pg-fifo-sale-2", new(customerId, [new(product.Id, 1m, 50m)]));
            Assert.True(sale2.Success, sale2.Message);

            supplierId = (await service.CreateSupplierAsync(tenantId, new("FIFO PG Supplier", null, null, null, null))).Data!.Id;
            var purch1 = await service.CreatePurchaseAsync(tenantId, "pg-fifo-purch-1", new(supplierId, [new("Mat A", "unit", 1m, 100m)]));
            var purch2 = await service.CreatePurchaseAsync(tenantId, "pg-fifo-purch-2", new(supplierId, [new("Mat B", "unit", 1m, 50m)]));
            Assert.True(purch1.Success, purch1.Message);
            Assert.True(purch2.Success, purch2.Message);
        }

        async Task<bool> RunUnderTenantRlsAsync(Func<BusinessService, Task<bool>> action)
        {
            await using var db = fixture.Open();
            await db.Database.OpenConnectionAsync(ct);
            try
            {
                await db.Database.ExecuteSqlRawAsync("SET ROLE tenvora_app_user", ct);
                await db.Database.ExecuteSqlInterpolatedAsync($"SELECT set_config('app.current_tenant_id', {tenantId.ToString()}, false)", ct);
                return await action(new BusinessService(db));
            }
            finally
            {
                await db.Database.ExecuteSqlRawAsync("SELECT set_config('app.current_tenant_id', '', false)", CancellationToken.None);
                await db.Database.ExecuteSqlRawAsync("RESET ROLE", CancellationToken.None);
                await db.Database.CloseConnectionAsync();
            }
        }

        // Competing 120m AR account payments against 150m total -> only 1 can succeed (240m would overpay)
        var arCompeting = await Task.WhenAll(
            RunUnderTenantRlsAsync(async svc => (await svc.RecordCustomerAccountPaymentAsync(tenantId, customerId, "pg-ar-a", new(120m, "Cash"))).Success),
            RunUnderTenantRlsAsync(async svc => (await svc.RecordCustomerAccountPaymentAsync(tenantId, customerId, "pg-ar-b", new(120m, "Cash"))).Success));
        Assert.Single(arCompeting, ok => ok);

        var winningArKey = arCompeting[0] ? "pg-ar-a" : "pg-ar-b";
        var arReplays = await Task.WhenAll(
            RunUnderTenantRlsAsync(async svc => (await svc.RecordCustomerAccountPaymentAsync(tenantId, customerId, winningArKey, new(120m, "Cash"))).Success),
            RunUnderTenantRlsAsync(async svc => (await svc.RecordCustomerAccountPaymentAsync(tenantId, customerId, winningArKey, new(120m, "Cash"))).Success));
        Assert.All(arReplays, Assert.True);

        // Competing 120m AP account payments against 150m total -> only 1 can succeed
        var apCompeting = await Task.WhenAll(
            RunUnderTenantRlsAsync(async svc => (await svc.RecordSupplierAccountPaymentAsync(tenantId, supplierId, "pg-ap-a", new(120m, "Cash"))).Success),
            RunUnderTenantRlsAsync(async svc => (await svc.RecordSupplierAccountPaymentAsync(tenantId, supplierId, "pg-ap-b", new(120m, "Cash"))).Success));
        Assert.Single(apCompeting, ok => ok);

        var winningApKey = apCompeting[0] ? "pg-ap-a" : "pg-ap-b";
        var apReplays = await Task.WhenAll(
            RunUnderTenantRlsAsync(async svc => (await svc.RecordSupplierAccountPaymentAsync(tenantId, supplierId, winningApKey, new(120m, "Cash"))).Success),
            RunUnderTenantRlsAsync(async svc => (await svc.RecordSupplierAccountPaymentAsync(tenantId, supplierId, winningApKey, new(120m, "Cash"))).Success));
        Assert.All(apReplays, Assert.True);

        await using var checkDb = fixture.Open();
        Assert.Equal(120m, await checkDb.BusinessPayments.Where(p => p.TenantId == tenantId).SumAsync(p => p.Amount, ct));
        Assert.Equal(2, await checkDb.BusinessPayments.CountAsync(p => p.TenantId == tenantId, ct));
        Assert.Equal(120m, await checkDb.PurchasePayments.Where(p => p.TenantId == tenantId).SumAsync(p => p.Amount, ct));
        Assert.Equal(2, await checkDb.PurchasePayments.CountAsync(p => p.TenantId == tenantId, ct));
    }
}
