using System.Diagnostics;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Tenvora.Api.Common;
using Tenvora.Api.Data;
using Tenvora.Api.Domain.Entities;
using Tenvora.Api.Dtos;

namespace Tenvora.Api.Services;

public sealed class WebhookOptions
{
    public const string HttpClientName = "TenvoraWebhooks";

    public bool EnableBackgroundWorker { get; set; } = true;
    public int PollIntervalSeconds { get; set; } = 5;
    public int BatchSize { get; set; } = 20;
    public int DeliveringLeaseTimeoutSeconds { get; set; } = 120;
    public bool ResolveDns { get; set; } = true;
}

public interface IWebhookDeliveryService
{
    Task<int> ProcessPendingBatchAsync(int batchSize = 20, CancellationToken cancellationToken = default);
    Task<ApiResult<WebhookDeliveryDto>> ReplayDeliveryAsync(Guid tenantId, Guid outboxEventId, CancellationToken cancellationToken = default);
}

public sealed class WebhookDeliveryService(
    AppDbContext db,
    IHttpClientFactory httpClientFactory,
    IWebhookUrlValidator urlValidator,
    ILogger<WebhookDeliveryService> logger,
    TimeProvider? timeProvider = null,
    IOptions<WebhookOptions>? options = null) : IWebhookDeliveryService
{
    private readonly TimeProvider _timeProvider = timeProvider ?? TimeProvider.System;
    private readonly WebhookOptions _options = options?.Value ?? new WebhookOptions();

    private sealed record ClaimedWebhookWork(
        Guid EventId,
        Guid TenantId,
        Guid EndpointId,
        string EventType,
        string DeliveryId,
        string PayloadJson,
        string? TraceParent,
        int AttemptCount,
        int MaxAttempts,
        string? EndpointUrl,
        string? EndpointSigningSecret,
        bool EndpointIsActive);

    private enum DeliveryOutcomeKind
    {
        Delivered,
        RetryOrDeadLetter,
        DeadLetter,
        RevertCancelled
    }

    private sealed record DeliveryOutcome(
        DeliveryOutcomeKind Kind,
        DateTime CompletedAtUtc,
        int? StatusCode,
        string? Error);

    public static TimeSpan ComputeBackoff(int attemptCount)
    {
        var exponent = Math.Max(0, attemptCount - 1);
        var seconds = Math.Min(1800d, 30d * Math.Pow(2d, exponent));
        return TimeSpan.FromSeconds(seconds);
    }

    public async Task<int> ProcessPendingBatchAsync(int batchSize = 20, CancellationToken cancellationToken = default)
    {
        var remainingBudget = Math.Clamp(batchSize, 1, 200);
        var utcNow = _timeProvider.GetUtcNow().UtcDateTime;

        var tenantIds = await GetCandidateTenantIdsAsync(utcNow, cancellationToken);
        if (tenantIds.Count == 0)
            return 0;

        var httpClient = httpClientFactory.CreateClient(WebhookOptions.HttpClientName);
        var processed = 0;

        foreach (var tenantId in tenantIds)
        {
            if (remainingBudget <= 0)
                break;

            var claimedWork = await ClaimDueEventsForTenantAsync(tenantId, remainingBudget, utcNow, cancellationToken);
            if (claimedWork.Count == 0)
                continue;

            foreach (var work in claimedWork)
            {
                await DeliverClaimedAsync(httpClient, work, cancellationToken);
                processed++;
                remainingBudget--;
            }
        }

        return processed;
    }

    public async Task<ApiResult<WebhookDeliveryDto>> ReplayDeliveryAsync(
        Guid tenantId,
        Guid outboxEventId,
        CancellationToken cancellationToken = default)
    {
        var outboxEvent = await db.WebhookOutboxEvents
            .FirstOrDefaultAsync(e => e.TenantId == tenantId && e.Id == outboxEventId, cancellationToken);

        if (outboxEvent == null)
            return ApiResult<WebhookDeliveryDto>.Fail("Webhook delivery not found.");

        if (string.Equals(outboxEvent.Status, WebhookOutboxStatuses.Delivered, StringComparison.Ordinal))
            return ApiResult<WebhookDeliveryDto>.Fail("Delivered webhook events cannot be replayed.");

        var utcNow = _timeProvider.GetUtcNow().UtcDateTime;
        outboxEvent.Status = WebhookOutboxStatuses.Pending;
        outboxEvent.AttemptCount = 0;
        outboxEvent.NextAttemptAt = utcNow;
        outboxEvent.DeadLetteredAt = null;
        outboxEvent.LastError = null;

        await db.SaveChangesAsync(cancellationToken);

        return ApiResult<WebhookDeliveryDto>.Ok(MapDelivery(outboxEvent));
    }

    private async Task<List<Guid>> GetCandidateTenantIdsAsync(DateTime utcNow, CancellationToken cancellationToken)
    {
        if (db.Database.IsRelational())
        {
            return await db.Tenants
                .AsNoTracking()
                .Where(t => t.Status == "Active")
                .OrderBy(t => t.Id)
                .Select(t => t.Id)
                .ToListAsync(cancellationToken);
        }

        return await db.WebhookOutboxEvents
            .AsNoTracking()
            .Where(e =>
                (e.Status == WebhookOutboxStatuses.Pending || e.Status == WebhookOutboxStatuses.Delivering)
                && e.NextAttemptAt <= utcNow)
            .Select(e => e.TenantId)
            .Distinct()
            .ToListAsync(cancellationToken);
    }

    private async Task<List<ClaimedWebhookWork>> ClaimDueEventsForTenantAsync(
        Guid tenantId,
        int maxCount,
        DateTime utcNow,
        CancellationToken cancellationToken)
    {
        var leaseTimeout = TimeSpan.FromSeconds(Math.Max(5, _options.DeliveringLeaseTimeoutSeconds));
        var leaseUntil = utcNow.Add(leaseTimeout);

        if (db.Database.IsRelational())
        {
            await using var tx = await db.Database.BeginTransactionAsync(cancellationToken);
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT set_config('app.current_tenant_id', {tenantId.ToString()}, true)",
                cancellationToken);

            // 1. Recover stale Delivering rows whose lease expired.
            var staleEvents = await db.WebhookOutboxEvents
                .FromSqlInterpolated($@"
                    SELECT * FROM ""WebhookOutboxEvents""
                    WHERE ""TenantId"" = {tenantId}
                      AND ""Status"" = {WebhookOutboxStatuses.Delivering}
                      AND ""NextAttemptAt"" <= {utcNow}
                    ORDER BY ""NextAttemptAt"", ""CreatedAt""
                    FOR UPDATE SKIP LOCKED")
                .ToListAsync(cancellationToken);

            foreach (var stale in staleEvents)
            {
                if (stale.AttemptCount >= stale.MaxAttempts)
                {
                    MarkDeadLettered(
                        stale,
                        utcNow,
                        stale.LastHttpStatusCode,
                        "Webhook delivery lease expired after maximum attempts.");
                }
                else
                {
                    stale.Status = WebhookOutboxStatuses.Pending;
                    stale.NextAttemptAt = utcNow;
                    stale.LastError = "Recovered from expired delivery lease.";
                }
            }

            if (staleEvents.Count > 0)
            {
                await db.SaveChangesAsync(cancellationToken);
            }

            // 2. Atomically claim up to maxCount due Pending rows without blocking peer workers.
            var dueEvents = await db.WebhookOutboxEvents
                .FromSqlInterpolated($@"
                    SELECT * FROM ""WebhookOutboxEvents""
                    WHERE ""TenantId"" = {tenantId}
                      AND ""Status"" = {WebhookOutboxStatuses.Pending}
                      AND ""NextAttemptAt"" <= {utcNow}
                    ORDER BY ""NextAttemptAt"", ""CreatedAt""
                    LIMIT {maxCount}
                    FOR UPDATE SKIP LOCKED")
                .ToListAsync(cancellationToken);

            if (dueEvents.Count == 0)
            {
                await tx.CommitAsync(cancellationToken);
                db.ChangeTracker.Clear();
                return [];
            }

            foreach (var ev in dueEvents)
            {
                ev.Status = WebhookOutboxStatuses.Delivering;
                ev.AttemptCount += 1;
                ev.NextAttemptAt = leaseUntil;
            }

            var endpointIds = dueEvents.Select(e => e.EndpointId).Distinct().ToList();
            var endpoints = await db.WebhookEndpoints
                .AsNoTracking()
                .Where(ep => ep.TenantId == tenantId && endpointIds.Contains(ep.Id))
                .ToDictionaryAsync(ep => ep.Id, cancellationToken);

            await db.SaveChangesAsync(cancellationToken);
            await tx.CommitAsync(cancellationToken);
            db.ChangeTracker.Clear();

            return dueEvents.Select(ev =>
            {
                endpoints.TryGetValue(ev.EndpointId, out var endpoint);
                return new ClaimedWebhookWork(
                    ev.Id,
                    ev.TenantId,
                    ev.EndpointId,
                    ev.EventType,
                    ev.DeliveryId,
                    ev.PayloadJson,
                    ev.TraceParent,
                    ev.AttemptCount,
                    ev.MaxAttempts,
                    endpoint?.Url,
                    endpoint?.SigningSecret,
                    endpoint?.IsActive == true);
            }).ToList();
        }

        // Non-relational (InMemoryDatabase) path with identical lease-recovery and claim semantics.
        var staleInMemory = await db.WebhookOutboxEvents
            .Where(e =>
                e.TenantId == tenantId
                && e.Status == WebhookOutboxStatuses.Delivering
                && e.NextAttemptAt <= utcNow)
            .OrderBy(e => e.NextAttemptAt)
            .ThenBy(e => e.CreatedAt)
            .ToListAsync(cancellationToken);

        foreach (var stale in staleInMemory)
        {
            if (stale.AttemptCount >= stale.MaxAttempts)
            {
                MarkDeadLettered(
                    stale,
                    utcNow,
                    stale.LastHttpStatusCode,
                    "Webhook delivery lease expired after maximum attempts.");
            }
            else
            {
                stale.Status = WebhookOutboxStatuses.Pending;
                stale.NextAttemptAt = utcNow;
                stale.LastError = "Recovered from expired delivery lease.";
            }
        }

        if (staleInMemory.Count > 0)
        {
            await db.SaveChangesAsync(cancellationToken);
        }

        var dueInMemory = await db.WebhookOutboxEvents
            .Include(e => e.Endpoint)
            .Where(e =>
                e.TenantId == tenantId
                && e.Status == WebhookOutboxStatuses.Pending
                && e.NextAttemptAt <= utcNow)
            .OrderBy(e => e.NextAttemptAt)
            .ThenBy(e => e.CreatedAt)
            .Take(maxCount)
            .ToListAsync(cancellationToken);

        if (dueInMemory.Count == 0)
            return [];

        foreach (var ev in dueInMemory)
        {
            ev.Status = WebhookOutboxStatuses.Delivering;
            ev.AttemptCount += 1;
            ev.NextAttemptAt = leaseUntil;
        }

        await db.SaveChangesAsync(cancellationToken);

        return dueInMemory.Select(ev => new ClaimedWebhookWork(
            ev.Id,
            ev.TenantId,
            ev.EndpointId,
            ev.EventType,
            ev.DeliveryId,
            ev.PayloadJson,
            ev.TraceParent,
            ev.AttemptCount,
            ev.MaxAttempts,
            ev.Endpoint?.Url,
            ev.Endpoint?.SigningSecret,
            ev.Endpoint?.IsActive == true)).ToList();
    }

    private async Task DeliverClaimedAsync(
        HttpClient httpClient,
        ClaimedWebhookWork work,
        CancellationToken cancellationToken)
    {
        var utcNow = _timeProvider.GetUtcNow().UtcDateTime;

        ActivityContext originContext = default;
        var hasOriginContext = !string.IsNullOrWhiteSpace(work.TraceParent)
            && ActivityContext.TryParse(work.TraceParent, null, out originContext);

        var links = hasOriginContext ? new[] { new ActivityLink(originContext) } : null;
        using var activity = TenvoraTelemetry.ActivitySource.StartActivity(
            "tenvora.webhook.deliver",
            ActivityKind.Client,
            parentContext: hasOriginContext ? originContext : default,
            links: links);

        activity?.SetTag("webhook.event_type", work.EventType);
        activity?.SetTag("webhook.attempt", work.AttemptCount);

        DeliveryOutcome outcome;
        var rethrowCancellation = false;

        if (!work.EndpointIsActive || string.IsNullOrWhiteSpace(work.EndpointUrl) || string.IsNullOrWhiteSpace(work.EndpointSigningSecret))
        {
            outcome = new DeliveryOutcome(
                DeliveryOutcomeKind.DeadLetter,
                utcNow,
                null,
                "Webhook endpoint is inactive or unavailable.");
        }
        else
        {
            var urlCheck = await urlValidator.ValidateAsync(work.EndpointUrl, cancellationToken);
            if (!urlCheck.IsValid || urlCheck.Uri == null)
            {
                outcome = new DeliveryOutcome(
                    DeliveryOutcomeKind.DeadLetter,
                    utcNow,
                    null,
                    SanitizeError(urlCheck.Error ?? "Webhook URL failed safety validation."));
            }
            else
            {
                var unixTimestamp = new DateTimeOffset(utcNow).ToUnixTimeSeconds();
                var signature = WebhookSignature.Compute(work.EndpointSigningSecret, unixTimestamp, work.PayloadJson);

                using var request = new HttpRequestMessage(HttpMethod.Post, urlCheck.Uri)
                {
                    Content = new StringContent(work.PayloadJson, Encoding.UTF8, "application/json")
                };

                request.Headers.TryAddWithoutValidation("X-Tenvora-Event", work.EventType);
                request.Headers.TryAddWithoutValidation("X-Tenvora-Delivery-Id", work.DeliveryId);
                request.Headers.TryAddWithoutValidation("X-Tenvora-Timestamp", unixTimestamp.ToString());
                request.Headers.TryAddWithoutValidation("X-Tenvora-Signature", signature);

                var traceParent = activity?.Id ?? work.TraceParent;
                if (!string.IsNullOrWhiteSpace(traceParent))
                {
                    request.Headers.TryAddWithoutValidation("traceparent", traceParent);
                }

                try
                {
                    using var response = await httpClient.SendAsync(request, cancellationToken);
                    var statusCode = (int)response.StatusCode;
                    activity?.SetTag("http.status_code", statusCode);
                    var completedAt = _timeProvider.GetUtcNow().UtcDateTime;

                    if (statusCode is >= 200 and <= 299)
                    {
                        outcome = new DeliveryOutcome(DeliveryOutcomeKind.Delivered, completedAt, statusCode, null);
                    }
                    else if (IsPermanentClientError(statusCode))
                    {
                        outcome = new DeliveryOutcome(
                            DeliveryOutcomeKind.DeadLetter,
                            completedAt,
                            statusCode,
                            $"Permanent HTTP {statusCode} response from webhook receiver.");
                    }
                    else
                    {
                        outcome = new DeliveryOutcome(
                            DeliveryOutcomeKind.RetryOrDeadLetter,
                            completedAt,
                            statusCode,
                            $"Transient HTTP {statusCode} response from webhook receiver.");
                    }
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    rethrowCancellation = true;
                    outcome = new DeliveryOutcome(DeliveryOutcomeKind.RevertCancelled, utcNow, null, null);
                }
                catch (Exception ex)
                {
                    var errorMessage = ex is TaskCanceledException
                        ? "Webhook delivery timed out."
                        : $"Webhook delivery failed: {ex.GetType().Name}.";

                    logger.LogWarning(ex, "Webhook delivery attempt {Attempt} failed for event {EventId}", work.AttemptCount, work.EventId);
                    outcome = new DeliveryOutcome(
                        DeliveryOutcomeKind.RetryOrDeadLetter,
                        _timeProvider.GetUtcNow().UtcDateTime,
                        null,
                        errorMessage);
                }
            }
        }

        var finalStatus = await FinalizeDeliveryAsync(
            work,
            outcome,
            rethrowCancellation ? CancellationToken.None : cancellationToken);

        if (!string.IsNullOrWhiteSpace(finalStatus))
        {
            activity?.SetTag("webhook.status", finalStatus);
        }

        if (rethrowCancellation)
        {
            throw new OperationCanceledException(cancellationToken);
        }
    }

    private async Task<string?> FinalizeDeliveryAsync(
        ClaimedWebhookWork work,
        DeliveryOutcome outcome,
        CancellationToken cancellationToken)
    {
        if (db.Database.IsRelational())
        {
            await using var tx = await db.Database.BeginTransactionAsync(cancellationToken);
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT set_config('app.current_tenant_id', {work.TenantId.ToString()}, true)",
                cancellationToken);

            var outboxEvent = await db.WebhookOutboxEvents
                .FirstOrDefaultAsync(e => e.TenantId == work.TenantId && e.Id == work.EventId, cancellationToken);

            if (outboxEvent == null
                || !string.Equals(outboxEvent.Status, WebhookOutboxStatuses.Delivering, StringComparison.Ordinal)
                || outboxEvent.AttemptCount != work.AttemptCount)
            {
                await tx.CommitAsync(cancellationToken);
                db.ChangeTracker.Clear();
                return outboxEvent?.Status;
            }

            ApplyOutcome(outboxEvent, outcome);
            var finalStatus = outboxEvent.Status;
            await db.SaveChangesAsync(cancellationToken);
            await tx.CommitAsync(cancellationToken);
            db.ChangeTracker.Clear();
            return finalStatus;
        }

        var inMemoryEvent = await db.WebhookOutboxEvents
            .FirstOrDefaultAsync(e => e.TenantId == work.TenantId && e.Id == work.EventId, cancellationToken);

        if (inMemoryEvent == null
            || !string.Equals(inMemoryEvent.Status, WebhookOutboxStatuses.Delivering, StringComparison.Ordinal)
            || inMemoryEvent.AttemptCount != work.AttemptCount)
        {
            return inMemoryEvent?.Status;
        }

        ApplyOutcome(inMemoryEvent, outcome);
        await db.SaveChangesAsync(cancellationToken);
        return inMemoryEvent.Status;
    }

    private static void ApplyOutcome(WebhookOutboxEvent outboxEvent, DeliveryOutcome outcome)
    {
        switch (outcome.Kind)
        {
            case DeliveryOutcomeKind.Delivered:
                outboxEvent.LastHttpStatusCode = outcome.StatusCode;
                outboxEvent.Status = WebhookOutboxStatuses.Delivered;
                outboxEvent.DeliveredAt = outcome.CompletedAtUtc;
                outboxEvent.DeadLetteredAt = null;
                outboxEvent.LastError = null;
                break;

            case DeliveryOutcomeKind.DeadLetter:
                MarkDeadLettered(outboxEvent, outcome.CompletedAtUtc, outcome.StatusCode, outcome.Error ?? "Webhook delivery failed.");
                break;

            case DeliveryOutcomeKind.RetryOrDeadLetter:
                ScheduleRetryOrDeadLetter(outboxEvent, outcome.CompletedAtUtc, outcome.StatusCode, outcome.Error ?? "Transient webhook delivery failure.");
                break;

            case DeliveryOutcomeKind.RevertCancelled:
                outboxEvent.Status = WebhookOutboxStatuses.Pending;
                outboxEvent.AttemptCount = Math.Max(0, outboxEvent.AttemptCount - 1);
                outboxEvent.NextAttemptAt = outcome.CompletedAtUtc;
                break;
        }
    }

    private static bool IsPermanentClientError(int statusCode) =>
        statusCode is >= 400 and <= 499 and not 408 and not 429;

    private static void ScheduleRetryOrDeadLetter(
        WebhookOutboxEvent outboxEvent,
        DateTime utcNow,
        int? statusCode,
        string error)
    {
        outboxEvent.LastHttpStatusCode = statusCode;
        outboxEvent.LastError = SanitizeError(error);

        if (outboxEvent.AttemptCount >= outboxEvent.MaxAttempts)
        {
            outboxEvent.Status = WebhookOutboxStatuses.DeadLettered;
            outboxEvent.DeadLetteredAt = utcNow;
        }
        else
        {
            outboxEvent.Status = WebhookOutboxStatuses.Pending;
            outboxEvent.NextAttemptAt = utcNow.Add(ComputeBackoff(outboxEvent.AttemptCount));
        }
    }

    private static void MarkDeadLettered(
        WebhookOutboxEvent outboxEvent,
        DateTime utcNow,
        int? statusCode,
        string error)
    {
        outboxEvent.Status = WebhookOutboxStatuses.DeadLettered;
        outboxEvent.DeadLetteredAt = utcNow;
        outboxEvent.LastHttpStatusCode = statusCode;
        outboxEvent.LastError = SanitizeError(error);
    }

    private static string SanitizeError(string error) =>
        error.Length <= 500 ? error : error[..500];

    public static WebhookDeliveryDto MapDelivery(WebhookOutboxEvent e) =>
        new(
            e.Id,
            e.EndpointId,
            e.EventType,
            e.DeliveryId,
            e.Status,
            e.AttemptCount,
            e.MaxAttempts,
            e.NextAttemptAt,
            e.LastHttpStatusCode,
            e.LastError,
            e.CreatedAt,
            e.DeliveredAt,
            e.DeadLetteredAt);
}
