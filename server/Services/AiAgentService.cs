using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Tenvora.Api.Common;
using Tenvora.Api.Data;
using Tenvora.Api.Dtos;
using Tenvora.Api.Localization;
using Tenvora.Api.Models;

namespace Tenvora.Api.Services;

public sealed class AiAgentService : IAiAgentService
{
    public const int MaxPromptLength = 4_000;
    private const int MaxOutputTokens = 1024;

    private static readonly HashSet<string> ExplicitButtonConfirmIntents = new(StringComparer.OrdinalIgnoreCase)
    {
        "void_sale",
        "void_purchase",
        "archive_customer",
        "archive_product",
        "archive_supplier",
        "update_settings"
    };

    private readonly AppDbContext _context;
    private readonly IBusinessService _businessService;
    private readonly IAiActionService _actionService;
    private readonly IConfiguration _config;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ILogger<AiAgentService> _logger;
    private readonly IAppLocalizer _localizer;

    private static readonly JsonSerializerOptions JsonOpts = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public AiAgentService(
        AppDbContext context,
        IBusinessService businessService,
        IAiActionService actionService,
        IConfiguration config,
        IHttpClientFactory httpClientFactory,
        ILogger<AiAgentService> logger,
        IAppLocalizer? localizer = null)
    {
        _context = context;
        _businessService = businessService;
        _actionService = actionService;
        _config = config;
        _httpClientFactory = httpClientFactory;
        _logger = logger;
        _localizer = localizer ?? new AppLocalizer();
    }

    public async Task<ApiResult<AiAgentChatResponse>> AgentChatAsync(
        Guid tenantId,
        Guid userId,
        AiAgentChatRequest request,
        string userRole = "TenantAdmin",
        CancellationToken ct = default)
    {
        var rawText = request.Message?.Trim();
        if (string.IsNullOrWhiteSpace(rawText))
        {
            return ApiResult<AiAgentChatResponse>.Fail("Message cannot be empty.");
        }

        if (rawText.Length > MaxPromptLength)
        {
            return ApiResult<AiAgentChatResponse>.Validation($"Message cannot exceed {MaxPromptLength:N0} characters.", "prompt_too_long");
        }

        var tenant = await _context.Tenants.AsNoTracking().FirstOrDefaultAsync(t => t.Id == tenantId, ct);
        if (tenant == null)
        {
            return ApiResult<AiAgentChatResponse>.Fail("Store not found.");
        }

        var currency = tenant.BaseCurrency ?? "VND";

        // 1. Resolve or create conversation thread
        AiConversation conversation;
        if (request.ConversationId.HasValue && request.ConversationId.Value != Guid.Empty)
        {
            conversation = await _context.AiConversations
                .Include(c => c.Messages)
                .FirstOrDefaultAsync(c => c.Id == request.ConversationId.Value && c.TenantId == tenantId && c.UserId == userId, ct)
                ?? await CreateConversationAsync(tenantId, userId, rawText, ct);
        }
        else
        {
            conversation = await CreateConversationAsync(tenantId, userId, rawText, ct);
        }

        // 2. Persist user message
        var userMessage = new AiConversationMessage
        {
            TenantId = tenantId,
            ConversationId = conversation.Id,
            Role = "user",
            Content = rawText,
            CreatedAt = DateTime.UtcNow
        };
        _context.AiConversationMessages.Add(userMessage);
        await _context.SaveChangesAsync(ct);

        // 3. Check if user is confirming or canceling a pending proposal directly
        var recentPending = await _context.AiConversationMessages
            .Where(m => m.ConversationId == conversation.Id && m.ActionProposalId != null)
            .OrderByDescending(m => m.CreatedAt)
            .FirstOrDefaultAsync(ct);

        if (recentPending?.ActionProposalId != null)
        {
            var pendingAction = await _context.AiActions
                .FirstOrDefaultAsync(a => a.Id == recentPending.ActionProposalId.Value && a.Status == AiActionStatuses.PendingConfirmation, ct);

            if (pendingAction != null)
            {
                var lower = rawText.ToLowerInvariant();
                var isConfirm = Regex.IsMatch(lower, @"^(yes|y|confirm|confirmed|ok|okay|đồng ý|dong y|xác nhận|xac nhan|ừ|uh|có|chốt|thực hiện)$");
                var isCancel = Regex.IsMatch(lower, @"^(no|n|cancel|stop|không|khong|hủy|huỷ|huy|thôi|bỏ qua)$");

                if (isConfirm && ExplicitButtonConfirmIntents.Contains(pendingAction.Intent))
                {
                    var isViPrompt = Regex.IsMatch(lower, @"^(đồng ý|dong y|xác nhận|xac nhan|ừ|uh|có|chốt|thực hiện)$")
                        || Regex.IsMatch(rawText, "[ăâđêôơưáàảãạấầẩẫậắằẳẵặéèẻẽẹếềểễệíìỉĩịóòỏõọốồổỗộớờởỡợúùủũụứừửữựýỳỷỹỵ]")
                        || (_localizer.CurrentCultureCode == "vi" && !Regex.IsMatch(lower, @"^(yes|y|confirm|confirmed|ok|okay)$"));

                    var explicitMsg = isViPrompt
                        ? "Thao tác quan trọng này không thể xác nhận qua tin nhắn ngắn. Vui lòng bấm nút **Xác nhận** trên thẻ đề xuất bên trên để thực hiện."
                        : "This sensitive action cannot be confirmed via a short chat reply. Please click the **Confirm** button on the proposal card above to proceed.";

                    var assistantGuardMsg = new AiConversationMessage
                    {
                        TenantId = tenantId,
                        ConversationId = conversation.Id,
                        Role = "assistant",
                        Content = explicitMsg,
                        ActionProposalId = pendingAction.Id,
                        CreatedAt = DateTime.UtcNow
                    };
                    _context.AiConversationMessages.Add(assistantGuardMsg);
                    conversation.UpdatedAt = DateTime.UtcNow;
                    await _context.SaveChangesAsync(ct);

                    return ApiResult<AiAgentChatResponse>.Ok(new AiAgentChatResponse(
                        conversation.Id,
                        assistantGuardMsg.Id,
                        explicitMsg,
                        MapActionToProposal(pendingAction),
                        null,
                        "Tenvora Agent",
                        "explicit-confirmation-guard",
                        false
                    ));
                }

                if (isConfirm || isCancel)
                {
                    var execResult = await _actionService.ConfirmAsync(tenantId, userId, pendingAction.Id, isConfirm, userRole, ct);
                    var isViConfirm = Regex.IsMatch(lower, @"^(đồng ý|dong y|xác nhận|xac nhan|ừ|uh|có|chốt|thực hiện|không|khong|hủy|huỷ|huy|thôi|bỏ qua)$")
                        || Regex.IsMatch(rawText, "[ăâđêôơưáàảãạấầẩẫậắằẳẵặéèẻẽẹếềểễệíìỉĩịóòỏõọốồổỗộớờởỡợúùủũụứừửữựýỳỷỹỵ]");
                    var replyCulture = isViConfirm ? "vi" : (_localizer.CurrentCultureCode == "vi" && !Regex.IsMatch(lower, @"^(yes|y|confirm|confirmed|ok|okay|no|n|cancel|stop)$") ? "vi" : "en");

                    var replyMsg = execResult.Success
                        ? (isConfirm ? _localizer.GetStringForCulture(replyCulture, "agent.confirmed_and_executed", execResult.Data?.Message ?? "") : _localizer.GetStringForCulture(replyCulture, "agent.action_cancelled"))
                        : _localizer.GetStringForCulture(replyCulture, "agent.action_failed", execResult.Message ?? "");

                    var assistantConfirmMsg = new AiConversationMessage
                    {
                        TenantId = tenantId,
                        ConversationId = conversation.Id,
                        Role = "assistant",
                        Content = replyMsg,
                        CreatedAt = DateTime.UtcNow
                    };
                    _context.AiConversationMessages.Add(assistantConfirmMsg);
                    conversation.UpdatedAt = DateTime.UtcNow;
                    await _context.SaveChangesAsync(ct);

                    await _context.Entry(pendingAction).ReloadAsync(ct);
                    var settledProposal = MapActionToProposal(pendingAction);

                    return ApiResult<AiAgentChatResponse>.Ok(new AiAgentChatResponse(
                        conversation.Id,
                        assistantConfirmMsg.Id,
                        replyMsg,
                        settledProposal,
                        null,
                        "Tenvora Agent",
                        "interactive-executor",
                        false
                    ));
                }
            }
        }

        // 4. Fetch recent history for multi-turn context
        var history = await _context.AiConversationMessages
            .Where(m => m.ConversationId == conversation.Id)
            .OrderByDescending(m => m.CreatedAt)
            .Take(12)
            .OrderBy(m => m.CreatedAt)
            .ToListAsync(ct);

        // A clarification reply is part of the previous action, not a brand-new
        // dashboard question. Recover older dead-end product clarifications and
        // turn the supplied product description into an inline catalog draft.
        var clarificationRecovery = TryRecoverMissingProductClarification(history, rawText, currency);

        // 5. Run Agent: Execute configured AI provider (Gemini, OpenAI, Mistral, Ollama, Custom), or Local Agent when unconfigured
        var provider = AiProviderConfig.Resolve(_config);
        string reply;
        AiActionProposalResponse? proposal = null;
        List<AiAgentToolCallInfo> toolCalls = new();
        string providerName = provider.DisplayName;
        string model = provider.Model;
        bool isFallback = false;

        if (clarificationRecovery != null)
        {
            reply = clarificationRecovery.Reply;
            proposal = clarificationRecovery.Proposal;
            toolCalls = clarificationRecovery.ToolCalls;
            providerName = "Tenvora Local Agent";
            isFallback = true;
        }
        else
        {
            AgentTurnResult? agentResult = null;

            if (provider.HasApiKey)
            {
                try
                {
                    if (provider.IsGemini)
                    {
                        agentResult = await RunGeminiAgentLoopAsync(
                            tenantId, userId, userRole, tenant, currency, history, rawText, request.UiContext,
                            provider.ApiKey!, provider.Endpoint, provider.Model, ct);
                    }
                    else if (provider.IsOpenAiCompatible)
                    {
                        agentResult = await RunOpenAiCompatibleAgentLoopAsync(
                            tenantId, userId, userRole, tenant, currency, history, rawText, request.UiContext,
                            provider.ApiKey ?? "", provider.Endpoint, provider.Model, ct);
                    }
                }
                catch (Exception ex) when (!ct.IsCancellationRequested)
                {
                    _logger.LogWarning(
                        ex,
                        "AI agent provider {Provider} ({Model}) failed; falling back to local agent.",
                        provider.DisplayName,
                        provider.Model);
                    agentResult = null;
                }
            }

            if (agentResult == null)
            {
                agentResult = await RunLocalAgentAsync(tenantId, userId, userRole, tenant, currency, rawText, request.UiContext, ct);
                providerName = "Tenvora Local Agent";
                model = "rule-grounded-agent";
                isFallback = true;
            }

            reply = agentResult.Reply;
            proposal = agentResult.Proposal;
            toolCalls = agentResult.ToolCalls;
        }
        // 6. Save assistant message and update conversation timestamp
        var assistantMessage = new AiConversationMessage
        {
            TenantId = tenantId,
            ConversationId = conversation.Id,
            Role = "assistant",
            Content = reply,
            ActionProposalId = proposal?.ActionId,
            ToolCallsJson = toolCalls.Count > 0 ? JsonSerializer.Serialize(toolCalls, JsonOpts) : null,
            CreatedAt = DateTime.UtcNow
        };
        _context.AiConversationMessages.Add(assistantMessage);

        conversation.UpdatedAt = DateTime.UtcNow;
        if ((conversation.Title == "Cuộc trò chuyện mới" || conversation.Title == "New conversation" || conversation.Title == _localizer.GetString("agent.new_conversation")) && rawText.Length > 0)
        {
            conversation.Title = rawText.Length > 40 ? rawText.Substring(0, 37) + "..." : rawText;
        }
        await _context.SaveChangesAsync(ct);

        return ApiResult<AiAgentChatResponse>.Ok(new AiAgentChatResponse(
            conversation.Id,
            assistantMessage.Id,
            reply,
            proposal,
            toolCalls.Count > 0 ? toolCalls : null,
            providerName,
            model,
            isFallback
        ));
    }

    public async Task<ApiResult<List<AiConversationSummaryDto>>> GetConversationsAsync(
        Guid tenantId,
        Guid userId,
        CancellationToken ct = default)
    {
        var list = await _context.AiConversations
            .AsNoTracking()
            .Where(c => c.TenantId == tenantId && c.UserId == userId)
            .OrderByDescending(c => c.UpdatedAt)
            .Take(30)
            .Select(c => new AiConversationSummaryDto(
                c.Id,
                c.Title,
                c.CreatedAt,
                c.UpdatedAt,
                c.Messages.Count,
                c.Messages.OrderByDescending(m => m.CreatedAt).Select(m => m.Content).FirstOrDefault()
            ))
            .ToListAsync(ct);

        return ApiResult<List<AiConversationSummaryDto>>.Ok(list);
    }

    public async Task<ApiResult<AiConversationDetailDto>> GetConversationAsync(
        Guid tenantId,
        Guid userId,
        Guid conversationId,
        CancellationToken ct = default)
    {
        var conv = await _context.AiConversations
            .AsNoTracking()
            .Include(c => c.Messages.OrderBy(m => m.CreatedAt))
            .FirstOrDefaultAsync(c => c.Id == conversationId && c.TenantId == tenantId && c.UserId == userId, ct);

        if (conv == null)
            return ApiResult<AiConversationDetailDto>.Fail("Conversation not found.");

        var proposalIds = conv.Messages
            .Where(m => m.ActionProposalId.HasValue)
            .Select(m => m.ActionProposalId!.Value)
            .Distinct()
            .ToList();

        var proposals = await _context.AiActions
            .AsNoTracking()
            .Where(a => proposalIds.Contains(a.Id))
            .ToDictionaryAsync(a => a.Id, a => MapActionToProposal(a), ct);

        var messageDtos = conv.Messages.Select(m =>
        {
            AiActionProposalResponse? prop = null;
            if (m.ActionProposalId.HasValue && proposals.TryGetValue(m.ActionProposalId.Value, out var found))
            {
                prop = found;
            }

            List<AiAgentToolCallInfo>? tools = null;
            if (!string.IsNullOrWhiteSpace(m.ToolCallsJson))
            {
                try { tools = JsonSerializer.Deserialize<List<AiAgentToolCallInfo>>(m.ToolCallsJson, JsonOpts); } catch { }
            }

            return new AiConversationMessageDto(
                m.Id,
                m.Role,
                m.Content,
                m.CreatedAt,
                prop,
                tools
            );
        }).ToList();

        return ApiResult<AiConversationDetailDto>.Ok(new AiConversationDetailDto(
            conv.Id,
            conv.Title,
            conv.CreatedAt,
            conv.UpdatedAt,
            messageDtos
        ));
    }

    public async Task<ApiResult<bool>> DeleteConversationAsync(
        Guid tenantId,
        Guid userId,
        Guid conversationId,
        CancellationToken ct = default)
    {
        var conv = await _context.AiConversations
            .FirstOrDefaultAsync(c => c.Id == conversationId && c.TenantId == tenantId && c.UserId == userId, ct);

        if (conv == null)
            return ApiResult<bool>.Fail("Conversation not found.");

        _context.AiConversations.Remove(conv);
        await _context.SaveChangesAsync(ct);
        return ApiResult<bool>.Ok(true);
    }

    private async Task<AiConversation> CreateConversationAsync(Guid tenantId, Guid userId, string firstMessage, CancellationToken ct)
    {
        var title = firstMessage.Length > 40 ? firstMessage.Substring(0, 37) + "..." : firstMessage;
        var conversation = new AiConversation
        {
            TenantId = tenantId,
            UserId = userId,
            Title = string.IsNullOrWhiteSpace(title) ? _localizer.GetString("agent.new_conversation") : title,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };
        _context.AiConversations.Add(conversation);
        await _context.SaveChangesAsync(ct);
        return conversation;
    }

    #region Gemini Tool-Calling Agent Loop

    private sealed record AgentTurnResult(string Reply, AiActionProposalResponse? Proposal, List<AiAgentToolCallInfo> ToolCalls);

    private async Task<AgentTurnResult> RunGeminiAgentLoopAsync(
        Guid tenantId,
        Guid userId,
        string userRole,
        Tenant tenant,
        string currency,
        List<AiConversationMessage> history,
        string currentPrompt,
        AiUiContext? uiContext,
        string apiKey,
        string endpoint,
        string model,
        CancellationToken ct)
    {
        var client = _httpClientFactory.CreateClient();
        client.Timeout = TimeSpan.FromSeconds(25);

        var toolDefs = GetFunctionDeclarations();
        var systemInstruction = $@"You are Tenvora Agent, an autonomous, highly reliable AI Business Manager for small local businesses.
You have access to live database tools to query business metrics, inventory, customers, suppliers, and sales history.
Store Name: {tenant.CompanyName ?? "Cửa hàng"}
Base Currency: {currency}
User Role: {userRole}

RULES:
1. Always use available tools when the user asks about facts, balances, inventory, or financial summaries. Do NOT guess numbers.
2. If the user asks to record or perform a transaction (e.g. sale, purchase, expense, customer debt payment, supplier payment, creating customer/supplier/product), call 'propose_transaction' with the full instruction so the user receives a safe preview card to confirm. When the user asks to create multiple products or generate sample/themed/random products, understand the requested quantity and theme, dynamically generate the requested number of distinct candidate products with meaningful names into the 'products' array parameter of 'propose_transaction'.
3. Be concise (2-4 sentences or clear bullet points), polite, professional, and friendly.
4. Answer naturally in the language of the user's question, including English, Vietnamese, Spanish, French, German, Brazilian Portuguese and Indonesian. Do not translate record identifiers or user-entered business names.
5. Format monetary amounts with comma separators and currency (e.g. 150,000 {currency}).
6. Stay within shop recordkeeping and factual business summaries. Do not provide personalized investment, lending, insurance, tax or legal advice. Explain that such requests require a qualified professional.
7. Do not generate hateful, sexually exploitative, violent, fraudulent or otherwise harmful content. Refuse requests for those purposes and redirect to legitimate business recordkeeping.";

        var contents = new List<object>();

        // Build history turns
        foreach (var msg in history.Take(history.Count - 1))
        {
            contents.Add(new
            {
                role = msg.Role == "assistant" ? "model" : "user",
                parts = new object[] { new { text = msg.Content } }
            });
        }

        // Add current turn
        contents.Add(new
        {
            role = "user",
            parts = new object[] { new { text = currentPrompt } }
        });

        AiActionProposalResponse? capturedProposal = null;
        var executedTools = new List<AiAgentToolCallInfo>();

        // Run multi-step agent loop (up to 3 tool call turns)
        for (int step = 0; step < 3; step++)
        {
            var requestBody = new
            {
                systemInstruction = new { parts = new[] { new { text = systemInstruction } } },
                contents,
                safetySettings = AiProviderSafety.GeminiSettings,
                tools = new[] { new { functionDeclarations = toolDefs } },
                generationConfig = new { temperature = 0.2, maxOutputTokens = MaxOutputTokens }
            };

            var url = $"{endpoint.TrimEnd('/')}/{model}:generateContent";
            using var providerRequest = new HttpRequestMessage(HttpMethod.Post, url);
            providerRequest.Headers.Add("x-goog-api-key", apiKey);
            providerRequest.Content = JsonContent.Create(requestBody);
            using var response = await client.SendAsync(providerRequest, ct);

            if (!response.IsSuccessStatusCode)
            {
                var errorBody = await response.Content.ReadAsStringAsync(ct);
                _logger.LogWarning("Gemini API call failed: {StatusCode} {Body}", response.StatusCode, Truncate(errorBody, 500));
                throw new InvalidOperationException($"Gemini API returned {response.StatusCode}");
            }

            var resJson = await response.Content.ReadFromJsonAsync<JsonElement>(ct);
            if (!resJson.TryGetProperty("candidates", out var candidates) || candidates.GetArrayLength() == 0)
            {
                throw new InvalidOperationException("Gemini returned empty candidates.");
            }

            var candidate = candidates[0];
            var parts = candidate.GetProperty("content").GetProperty("parts");

            // Check if model returned a functionCall
            JsonElement? functionCallPart = null;
            var answerParts = new List<string>();

            foreach (var part in parts.EnumerateArray())
            {
                if (part.TryGetProperty("functionCall", out var fc))
                {
                    functionCallPart = fc;
                    break;
                }
                if (!(part.TryGetProperty("thought", out var thought) && thought.ValueKind == JsonValueKind.True)
                    && part.TryGetProperty("text", out var t) && t.ValueKind == JsonValueKind.String)
                {
                    answerParts.Add(t.GetString() ?? "");
                }
            }

            if (functionCallPart == null)
            {
                // Terminal response: no further tool calls
                var answer = string.Join("\n", answerParts).Trim();
                if (string.IsNullOrWhiteSpace(answer)) throw new InvalidOperationException("Gemini returned no answer text.");
                return new AgentTurnResult(answer, capturedProposal, executedTools);
            }

            // Execute Tool Call
            var fnName = functionCallPart.Value.GetProperty("name").GetString() ?? "";
            var fnArgs = functionCallPart.Value.TryGetProperty("args", out var args) ? args : default;

            var (toolResultObj, toolSummary, toolProp) = await ExecuteToolAsync(
                tenantId, userId, userRole, currency, fnName, fnArgs, uiContext, ct);

            if (toolProp != null)
            {
                capturedProposal = toolProp;
            }

            executedTools.Add(new AiAgentToolCallInfo(fnName, toolSummary, toolResultObj));

            // Append model's exact content to preserve thought_signature, functionCall, and thoughts
            contents.Add(candidate.GetProperty("content"));

            contents.Add(new
            {
                role = "user",
                parts = new object[]
                {
                    new
                    {
                        functionResponse = new
                        {
                            name = fnName,
                            response = new { output = toolResultObj }
                        }
                    }
                }
            });
        }

        return new AgentTurnResult(_localizer.GetString("agent.query_completed"), capturedProposal, executedTools);
    }

    private async Task<(object Result, string Summary, AiActionProposalResponse? Proposal)> ExecuteToolAsync(
        Guid tenantId,
        Guid userId,
        string userRole,
        string currency,
        string toolName,
        JsonElement args,
        AiUiContext? uiContext,
        CancellationToken ct)
    {
        switch (toolName)
        {
            case "get_business_overview":
            {
                var period = args.TryGetProperty("period", out var p) ? p.GetString() : "today";
                var dashResult = await _businessService.GetDashboardAsync(tenantId, period);
                var d = dashResult.Data;
                var res = new
                {
                    period,
                    todaySales = d?.TodaySales ?? 0,
                    todayPayments = d?.TodayPayments ?? 0,
                    todayExpenses = d?.TodayExpenses ?? 0,
                    todayPurchases = d?.TodayPurchases ?? 0,
                    periodSales = d?.PeriodSales ?? 0,
                    periodCogs = d?.PeriodCogs ?? 0,
                    periodExpenses = d?.PeriodExpenses ?? 0,
                    periodPurchases = d?.PeriodPurchases ?? 0,
                    estimatedNetProfit = d?.PeriodNetProfit ?? 0,
                    outstandingCustomers = d?.OutstandingCustomers ?? 0,
                    outstandingSuppliers = d?.OutstandingSuppliers ?? 0,
                    currency
                };
                return (res, $"Lấy tổng quan tình hình kinh doanh ({period})", null);
            }

            case "query_inventory_and_products":
            {
                var search = args.TryGetProperty("search", out var s) ? s.GetString() ?? "" : "";
                var lowStockOnly = args.TryGetProperty("lowStockOnly", out var ls) && ls.GetBoolean();
                var productsResult = await _businessService.GetProductsAsync(tenantId, search, true);
                var prods = productsResult.Data ?? new();
                if (lowStockOnly)
                {
                    prods = prods.Where(p => p.StockQuantity <= (p.MinStockLevel ?? 0)).ToList();
                }
                var list = prods.Take(15).Select(p => new
                {
                    p.Id,
                    p.Name,
                    p.Unit,
                    p.DefaultPrice,
                    p.CostPrice,
                    p.StockQuantity,
                    p.MinStockLevel,
                    Status = p.StockQuantity <= 0 ? "Hết hàng" : (p.MinStockLevel.HasValue && p.StockQuantity <= p.MinStockLevel ? "Sắp hết hàng" : "Còn hàng")
                }).ToList();
                return (list, $"Kiểm tra danh sách hàng hoá & tồn kho ({list.Count} mặt hàng)", null);
            }

            case "query_customers_and_debt":
            {
                var search = args.TryGetProperty("search", out var s) ? s.GetString() ?? "" : "";
                var hasDebtOnly = args.TryGetProperty("hasDebtOnly", out var hd) && hd.GetBoolean();
                var customersResult = await _businessService.GetCustomersAsync(tenantId, search, null);
                var custs = (customersResult.Data ?? new())
                    .Where(c => !hasDebtOnly || c.OutstandingBalance > 0)
                    .Take(15).Select(c => new
                {
                    c.Id,
                    c.Name,
                    c.OutstandingBalance,
                    DebtStatus = c.OutstandingBalance > 0 ? "Đang nợ" : "Đã thanh toán đủ"
                }).ToList();
                return (custs, $"Kiểm tra danh sách khách hàng & công nợ ({custs.Count} khách)", null);
            }

            case "query_suppliers_and_payables":
            {
                var search = args.TryGetProperty("search", out var s) ? s.GetString() ?? "" : "";
                var hasDebtOnly = args.TryGetProperty("hasDebtOnly", out var hd) && hd.GetBoolean();
                var suppliersResult = await _businessService.GetSuppliersAsync(tenantId, search, null);
                var supps = (suppliersResult.Data ?? new())
                    .Where(s => !hasDebtOnly || s.OutstandingBalance > 0)
                    .Take(15).Select(s => new
                {
                    s.Id,
                    s.Name,
                    s.OutstandingBalance,
                    PayableStatus = s.OutstandingBalance > 0 ? "Còn nợ nhà cung cấp" : "Đã trả đủ"
                }).ToList();
                return (supps, $"Kiểm tra danh sách nhà cung cấp & nợ phải trả ({supps.Count} NCC)", null);
            }

            case "query_sales_history":
            {
                var search = args.TryGetProperty("search", out var s) ? s.GetString() ?? "" : "";
                var salesResult = await _businessService.GetSalesAsync(tenantId, search, null, null, null);
                var sales = (salesResult.Data ?? new()).Take(10).Select(x => new
                {
                    x.SaleNumber,
                    x.CustomerName,
                    x.TotalAmount,
                    x.PaidAmount,
                    x.OutstandingBalance,
                    x.PaymentStatus,
                    Date = x.SoldAt.ToString("yyyy-MM-dd HH:mm")
                }).ToList();
                return (sales, $"Tra cứu lịch sử đơn bán hàng ({sales.Count} đơn)", null);
            }

            case "query_expenses_history":
            {
                var category = args.TryGetProperty("category", out var c) ? c.GetString() ?? "" : "";
                var search = args.TryGetProperty("search", out var s) ? s.GetString() ?? "" : "";
                var expResult = await _businessService.GetBusinessExpensesAsync(tenantId, search, string.IsNullOrWhiteSpace(category) ? null : category, null, null);
                var exps = (expResult.Data ?? new()).Take(10).Select(x => new
                {
                    x.Category,
                    x.Amount,
                    x.Description,
                    Date = x.ExpenseDate.ToString("yyyy-MM-dd")
                }).ToList();
                return (exps, $"Tra cứu lịch sử chi phí ({exps.Count} khoản)", null);
            }

            case "query_purchases_history":
            {
                var search = args.TryGetProperty("search", out var s) ? s.GetString() ?? "" : "";
                var purchasesResult = await _businessService.GetPurchasesAsync(tenantId, search, null, null, null);
                var purchases = (purchasesResult.Data ?? new()).Take(10).Select(x => new
                {
                    x.PurchaseNumber,
                    x.SupplierName,
                    x.TotalAmount,
                    x.PaidAmount,
                    x.OutstandingBalance,
                    x.PaymentStatus,
                    Date = x.PurchasedAt.ToString("yyyy-MM-dd HH:mm")
                }).ToList();
                return (purchases, $"Tra cứu lịch sử đơn nhập hàng ({purchases.Count} đơn)", null);
            }

            case "query_stock_adjustments":
            {
                var adjResult = await _businessService.GetStockAdjustmentsAsync(tenantId, null);
                var adjs = (adjResult.Data ?? new()).Take(10).Select(x => new
                {
                    x.ProductName,
                    x.AdjustmentQuantity,
                    x.QuantityBefore,
                    x.QuantityAfter,
                    x.Reason,
                    x.Notes,
                    Date = x.AdjustedAt.ToString("yyyy-MM-dd HH:mm")
                }).ToList();
                return (adjs, $"Tra cứu lịch sử điều chỉnh tồn kho ({adjs.Count} lần)", null);
            }

            case "propose_transaction":
            {
                if (userRole is not ("TenantAdmin" or "OperationsManager"))
                {
                    var unauthorizedMsg = _localizer.GetString("error.unauthorized_action");
                    return (new { success = false, message = unauthorizedMsg },
                            unauthorizedMsg,
                            null);
                }
                var instruction = args.TryGetProperty("instruction", out var inst) ? inst.GetString() ?? "" : "";
                List<AiProposeProductItem>? candidateProducts = null;
                if (args.TryGetProperty("products", out var prodsEl) && prodsEl.ValueKind == JsonValueKind.Array)
                {
                    candidateProducts = new List<AiProposeProductItem>();
                    foreach (var itemEl in prodsEl.EnumerateArray())
                    {
                        var pName = itemEl.TryGetProperty("name", out var nEl) ? nEl.GetString() : null;
                        if (string.IsNullOrWhiteSpace(pName)) continue;
                        var pUnit = itemEl.TryGetProperty("unit", out var uEl) ? uEl.GetString() : "item";
                        var pPrice = itemEl.TryGetProperty("price", out var prEl) && prEl.TryGetDecimal(out var dPrice) ? dPrice : 0m;
                        var pNotes = itemEl.TryGetProperty("notes", out var noEl) ? noEl.GetString() : null;
                        candidateProducts.Add(new AiProposeProductItem(pName, pUnit, pPrice, pNotes));
                    }
                }

                var propResult = await _actionService.ProposeAsync(
                    tenantId, userId, new AiProposeActionRequest(instruction, uiContext, candidateProducts), userRole, ct);

                if (propResult.Success && propResult.Data != null)
                {
                    var isClarification = propResult.Data.Status == AiActionStatuses.NeedsClarification || propResult.Data.ActionId == null;
                    var summaryMsg = isClarification
                        ? _localizer.GetString("agent.need_info", propResult.Data.Summary)
                        : _localizer.GetString("agent.prepared_action", propResult.Data.Summary);

                    return (new
                    {
                        success = true,
                        summary = propResult.Data.Summary,
                        actionId = propResult.Data.ActionId,
                        risk = propResult.Data.RiskLevel,
                        requiresConfirmation = propResult.Data.RequiresConfirmation,
                        status = propResult.Data.Status,
                        details = propResult.Data.Details,
                        candidates = propResult.Data.Candidates
                    }, summaryMsg, propResult.Data);
                }

                return (new { success = false, message = propResult.Message }, propResult.Message ?? "Failed", null);
            }

            default:
                return (new { error = $"Unknown tool: {toolName}" }, "Công cụ không hợp lệ", null);
        }
    }

    private static object[] GetFunctionDeclarations()
    {
        return new object[]
        {
            new
            {
                name = "get_business_overview",
                description = "Get high-level financial overview: revenue, expenses, purchases, net profit, customer debt, and supplier debt.",
                parameters = new
                {
                    type = "OBJECT",
                    properties = new
                    {
                        period = new
                        {
                            type = "STRING",
                            @enum = new[] { "today", "week", "month", "year", "all" },
                            description = "Time period to aggregate (default: today)"
                        }
                    }
                }
            },
            new
            {
                name = "query_inventory_and_products",
                description = "Query products, check current stock levels, identify out-of-stock or low-stock items, and see unit cost/selling prices.",
                parameters = new
                {
                    type = "OBJECT",
                    properties = new
                    {
                        search = new { type = "STRING", description = "Optional product name search" },
                        lowStockOnly = new { type = "BOOLEAN", description = "Set to true to only show items below or at minimum stock level" }
                    }
                }
            },
            new
            {
                name = "query_customers_and_debt",
                description = "Query customers, check outstanding debts and who owes money to the store.",
                parameters = new
                {
                    type = "OBJECT",
                    properties = new
                    {
                        search = new { type = "STRING", description = "Customer name or phone search" },
                        hasDebtOnly = new { type = "BOOLEAN", description = "True to only show customers with outstanding debt" }
                    }
                }
            },
            new
            {
                name = "query_suppliers_and_payables",
                description = "Query suppliers and outstanding debt that the business owes to suppliers.",
                parameters = new
                {
                    type = "OBJECT",
                    properties = new
                    {
                        search = new { type = "STRING", description = "Supplier name or phone search" },
                        hasDebtOnly = new { type = "BOOLEAN", description = "True to only show suppliers owed money" }
                    }
                }
            },
            new
            {
                name = "query_sales_history",
                description = "Query sales invoices, recent transactions, and payment statuses.",
                parameters = new
                {
                    type = "OBJECT",
                    properties = new
                    {
                        search = new { type = "STRING", description = "Customer name, product, or sale number" }
                    }
                }
            },
            new
            {
                name = "query_expenses_history",
                description = "Query store operating expenses (rent, utilities, transport, supplies, wages).",
                parameters = new
                {
                    type = "OBJECT",
                    properties = new
                    {
                        category = new { type = "STRING", description = "Category filter" },
                        search = new { type = "STRING", description = "Description search" }
                    }
                }
            },
            new
            {
                name = "query_purchases_history",
                description = "Query purchases and inventory orders from suppliers, including amounts and payment status.",
                parameters = new
                {
                    type = "OBJECT",
                    properties = new
                    {
                        search = new { type = "STRING", description = "Supplier name, purchase number, or product description" }
                    }
                }
            },
            new
            {
                name = "query_stock_adjustments",
                description = "Query historical stock adjustments, shrinkage, damages, spoiled items, and inventory corrections.",
                parameters = new
                {
                    type = "OBJECT",
                    properties = new { }
                }
            },
            new
            {
                name = "propose_transaction",
                description = "Propose and prepare a financial or operational transaction (recording sale, purchase, expense, customer debt payment, supplier payment, creating single or multiple products/customers/suppliers) for human-in-the-loop review and approval.",
                parameters = new
                {
                    type = "OBJECT",
                    properties = new
                    {
                        instruction = new { type = "STRING", description = "Exact natural language action to record, e.g. 'Bán 5kg gạo cho anh Nam giá 100k' or 'Chi 300k tiền điện' or 'Add 5 random anime products'" },
                        action_type = new { type = "STRING", description = "Optional action type: create_product, sale, purchase, expense, debt_payment, supplier_payment, create_customer, create_supplier" },
                        products = new
                        {
                            type = "ARRAY",
                            description = "List of candidate products when creating single or multiple products. Generate distinct, meaningful product names matching requested theme and quantity.",
                            items = new
                            {
                                type = "OBJECT",
                                properties = new
                                {
                                    name = new { type = "STRING", description = "Product name" },
                                    unit = new { type = "STRING", description = "Unit of measurement (e.g. item, kg, box)" },
                                    price = new { type = "NUMBER", description = "Default selling price (0 if unspecified or instructed not to set)" },
                                    notes = new { type = "STRING", description = "Notes or sample description" }
                                },
                                required = new[] { "name" }
                            }
                        }
                    },
                    required = new[] { "instruction" }
                }
            }
        };
    }

    #endregion

    #region OpenAI-Compatible Tool-Calling Agent Loop (OpenAI, Mistral, Ollama, Custom)

    private static string BuildSystemInstruction(Tenant tenant, string currency, string userRole) =>
        $@"You are Tenvora Agent, an autonomous, highly reliable AI Business Manager for small local businesses.
You have access to live database tools to query business metrics, inventory, customers, suppliers, and sales history.
Store Name: {tenant.CompanyName ?? "Cửa hàng"}
Base Currency: {currency}
User Role: {userRole}

RULES:
1. Always use available tools when the user asks about facts, balances, inventory, or financial summaries. Do NOT guess numbers.
2. If the user asks to record or perform a transaction (e.g. sale, purchase, expense, customer debt payment, supplier payment, creating customer/supplier/product), call 'propose_transaction' with the full instruction so the user receives a safe preview card to confirm. When the user asks to create multiple products or generate sample/themed/random products, understand the requested quantity and theme, dynamically generate the requested number of distinct candidate products with meaningful names into the 'products' array parameter of 'propose_transaction'.
3. Be concise (2-4 sentences or clear bullet points), polite, professional, and friendly.
4. Answer naturally in the language of the user's question, including English, Vietnamese, Spanish, French, German, Brazilian Portuguese and Indonesian. Do not translate record identifiers or user-entered business names.
5. Format monetary amounts with comma separators and currency (e.g. 150,000 {currency}).
6. Stay within shop recordkeeping and factual business summaries. Do not provide personalized investment, lending, insurance, tax or legal advice. Explain that such requests require a qualified professional.
7. Do not generate hateful, sexually exploitative, violent, fraudulent or otherwise harmful content. Refuse requests for those purposes and redirect to legitimate business recordkeeping.";

    /// <summary>Converts the Gemini function declarations (upper-case schema types) to OpenAI/Mistral tool format.</summary>
    private static object[] GetOpenAiTools()
    {
        static void LowerTypes(System.Text.Json.Nodes.JsonNode? node)
        {
            if (node is System.Text.Json.Nodes.JsonObject obj)
            {
                foreach (var key in obj.Select(p => p.Key).ToList())
                {
                    if (key == "type" && obj[key] is System.Text.Json.Nodes.JsonValue v && v.TryGetValue<string>(out var s))
                        obj[key] = s.ToLowerInvariant();
                    else
                        LowerTypes(obj[key]);
                }
            }
            else if (node is System.Text.Json.Nodes.JsonArray arr)
            {
                foreach (var item in arr) LowerTypes(item);
            }
        }

        var declarations = JsonSerializer.SerializeToNode(GetFunctionDeclarations(), JsonOpts)!.AsArray();
        var tools = new List<object>();
        foreach (var declaration in declarations)
        {
            LowerTypes(declaration);
            tools.Add(new { type = "function", function = declaration });
        }
        return tools.ToArray();
    }

    private async Task<AgentTurnResult> RunOpenAiCompatibleAgentLoopAsync(
        Guid tenantId,
        Guid userId,
        string userRole,
        Tenant tenant,
        string currency,
        List<AiConversationMessage> history,
        string currentPrompt,
        AiUiContext? uiContext,
        string apiKey,
        string endpoint,
        string model,
        CancellationToken ct)
    {
        var client = _httpClientFactory.CreateClient();
        client.Timeout = TimeSpan.FromSeconds(25);

        var tools = GetOpenAiTools();
        var messages = new List<object>
        {
            new { role = "system", content = BuildSystemInstruction(tenant, currency, userRole) }
        };

        foreach (var msg in history.Take(history.Count - 1))
        {
            messages.Add(new { role = msg.Role == "assistant" ? "assistant" : "user", content = msg.Content });
        }
        messages.Add(new { role = "user", content = currentPrompt });

        AiActionProposalResponse? capturedProposal = null;
        var executedTools = new List<AiAgentToolCallInfo>();

        for (int step = 0; step < 3; step++)
        {
            var requestBody = new
            {
                model,
                messages,
                tools,
                tool_choice = "auto",
                temperature = 0.2,
                max_tokens = MaxOutputTokens
            };

            var requestUrl = endpoint.TrimEnd('/');
            if (!requestUrl.EndsWith("/chat/completions", StringComparison.OrdinalIgnoreCase))
            {
                requestUrl += "/chat/completions";
            }
            using var providerRequest = new HttpRequestMessage(HttpMethod.Post, requestUrl);
            if (!string.IsNullOrWhiteSpace(apiKey))
            {
                providerRequest.Headers.Add("Authorization", $"Bearer {apiKey}");
            }
            providerRequest.Content = JsonContent.Create(requestBody);
            using var response = await client.SendAsync(providerRequest, ct);

            if (!response.IsSuccessStatusCode)
            {
                var errorBody = await response.Content.ReadAsStringAsync(ct);
                _logger.LogWarning("AI provider API call failed: {StatusCode} {Body}", response.StatusCode, Truncate(errorBody, 500));
                throw new InvalidOperationException($"AI provider API returned {response.StatusCode}");
            }

            var resJson = await response.Content.ReadFromJsonAsync<JsonElement>(ct);
            if (!resJson.TryGetProperty("choices", out var choices) || choices.GetArrayLength() == 0)
                throw new InvalidOperationException("AI provider returned empty choices.");

            var message = choices[0].GetProperty("message");

            if (message.TryGetProperty("tool_calls", out var toolCalls)
                && toolCalls.ValueKind == JsonValueKind.Array
                && toolCalls.GetArrayLength() > 0)
            {
                // Echo the assistant turn (with its tool_calls) back, then answer each call.
                messages.Add(message.Clone());

                foreach (var call in toolCalls.EnumerateArray())
                {
                    var callId = call.TryGetProperty("id", out var idEl) ? idEl.GetString() ?? "" : "";
                    var fn = call.GetProperty("function");
                    var fnName = fn.GetProperty("name").GetString() ?? "";

                    JsonElement fnArgs;
                    var rawArgs = fn.TryGetProperty("arguments", out var argEl)
                        ? (argEl.ValueKind == JsonValueKind.String ? argEl.GetString() : argEl.GetRawText())
                        : null;
                    try
                    {
                        using var doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(rawArgs) ? "{}" : rawArgs);
                        fnArgs = doc.RootElement.Clone();
                    }
                    catch (JsonException)
                    {
                        using var doc = JsonDocument.Parse("{}");
                        fnArgs = doc.RootElement.Clone();
                    }

                    var (toolResultObj, toolSummary, toolProp) = await ExecuteToolAsync(
                        tenantId, userId, userRole, currency, fnName, fnArgs, uiContext, ct);

                    if (toolProp != null) capturedProposal = toolProp;
                    executedTools.Add(new AiAgentToolCallInfo(fnName, toolSummary, toolResultObj));

                    messages.Add(new
                    {
                        role = "tool",
                        name = fnName,
                        tool_call_id = callId,
                        content = JsonSerializer.Serialize(toolResultObj, JsonOpts)
                    });
                }
                continue;
            }

            string answer = "";
            if (message.TryGetProperty("content", out var contentEl))
            {
                if (contentEl.ValueKind == JsonValueKind.String)
                {
                    answer = contentEl.GetString() ?? "";
                }
                else if (contentEl.ValueKind == JsonValueKind.Array)
                {
                    answer = string.Join("", contentEl.EnumerateArray()
                        .Where(c => c.TryGetProperty("text", out var t) && t.ValueKind == JsonValueKind.String)
                        .Select(c => c.GetProperty("text").GetString()));
                }
            }

            answer = answer.Trim();
            if (string.IsNullOrWhiteSpace(answer)) throw new InvalidOperationException("AI provider returned no answer text.");
            return new AgentTurnResult(answer, capturedProposal, executedTools);
        }

        return new AgentTurnResult(_localizer.GetString("agent.query_completed"), capturedProposal, executedTools);
    }

    private static string Truncate(string value, int max) =>
        value.Length <= max ? value : value[..max];

    #endregion

    #region Resilient Local Agent Engine

    private async Task<AgentTurnResult> RunLocalAgentAsync(
        Guid tenantId,
        Guid userId,
        string userRole,
        Tenant tenant,
        string currency,
        string prompt,
        AiUiContext? uiContext,
        CancellationToken ct)
    {
        var lower = prompt.ToLowerInvariant();
        var isViPrompt = Regex.IsMatch(prompt, "[ăâđêôơưáàảãạấầẩẫậắằẳẵặéèẻẽẹếềểễệíìỉĩịóòỏõọốồổỗộớờởỡợúùủũụứừửữựýỳỷỹỵ]")
            || Regex.IsMatch(lower, @"\b(hom nay|ban duoc|doanh thu|ai no|tien no|chi tieu|cua hang|toi|giup|ton kho|nha cung cap|khach hang|san pham|tra no|tien dien|tien nuoc|tien xang|mua da|ban cho)\b");
        var isEnPrompt = !isViPrompt && Regex.IsMatch(lower, @"\b(how|what|who|which|show|list|check|add|create|record|update|delete|void|expense|expenses|spent|spend|sale|sales|sell|sold|today|week|month|profit|revenue|stock|inventory|product|products|customer|customers|supplier|suppliers|debt|owe|owes|paid|unpaid|summary)\b");
        var replyCulture = isViPrompt ? "vi" : (isEnPrompt ? "en" : _localizer.CurrentCultureCode);
        var vietnamese = replyCulture == "vi";
        string Money(decimal amount) => $"{amount.ToString("N2", System.Globalization.CultureInfo.InvariantCulture)} {currency}";
        var toolCalls = new List<AiAgentToolCallInfo>();

        // 1. Check if user wants to record or execute an action
        if (LooksLikeBusinessAction(lower))
        {
            var propResult = await _actionService.ProposeAsync(
                tenantId, userId, new AiProposeActionRequest(prompt, uiContext), userRole, ct);

            if (propResult.Success && propResult.Data != null)
            {
                var p = propResult.Data;
                var isClarification = p.Status == AiActionStatuses.NeedsClarification || p.ActionId == null;

                if (isClarification)
                {
                    toolCalls.Add(new AiAgentToolCallInfo("prepare_action", vietnamese ? "Cần bổ sung thông tin" : "Needs more details", p));
                    var question = _localizer.GetStringForCulture(replyCulture, "agent.need_info", p.Summary);
                    return new AgentTurnResult(question, p, toolCalls);
                }

                toolCalls.Add(new AiAgentToolCallInfo("prepare_action", vietnamese ? "Đã chuẩn bị thao tác" : "Prepared action", p));
                var confirmMsg = _localizer.GetStringForCulture(replyCulture, "agent.prepared_action", p.Summary);
                return new AgentTurnResult(confirmMsg, p, toolCalls);
            }
        }

        // Read-only fallback responses preserve language, precision and query scope.
        if (Regex.IsMatch(lower, @"(tồn kho|hết hàng|sắp hết|kho|sản phẩm|mặt hàng|stock|inventory|product)"))
        {
            var lowStock = Regex.IsMatch(lower, @"(sắp hết|hết hàng|thiếu|low|out of stock|cần nhập)");
            var products = (await _businessService.GetProductsAsync(tenantId, "", true)).Data ?? new();
            if (lowStock) products = products.Where(p => p.StockQuantity <= (p.MinStockLevel ?? 0)).ToList();
            toolCalls.Add(new("query_inventory_and_products", vietnamese ? "Kiểm tra tồn kho" : "Checked inventory", products));
            if (products.Count == 0)
                return new(vietnamese
                    ? (lowStock ? "Không có sản phẩm nào ở mức tồn kho thấp." : "Chưa có sản phẩm nào.")
                    : (lowStock ? "No products are currently low in stock." : "No products have been recorded."), null, toolCalls);
            var text = new StringBuilder();
            text.AppendLine(vietnamese
                ? $"{products.Count} sản phẩm{(lowStock ? " tồn kho thấp" : "")}, hiển thị tối đa 5:"
                : $"{products.Count} {(lowStock ? "low-stock " : "")}products; showing up to 5:");
            foreach (var product in products.Take(5))
                text.AppendLine($"- **{product.Name}**: {product.StockQuantity:0.###} {product.Unit} — {Money(product.DefaultPrice)}");
            return new(text.ToString(), null, toolCalls);
        }

        if (Regex.IsMatch(lower, @"(supplier|nhà cung cấp|phải trả)"))
        {
            var suppliers = ((await _businessService.GetSuppliersAsync(tenantId, "", null)).Data ?? new())
                .Where(supplier => supplier.OutstandingBalance > 0).ToList();
            toolCalls.Add(new("query_suppliers_and_payables", vietnamese ? "Kiểm tra công nợ nhà cung cấp" : "Checked supplier balances", suppliers));
            if (suppliers.Count == 0)
                return new(vietnamese ? "Không có công nợ nhà cung cấp." : "No suppliers have an outstanding balance.", null, toolCalls);
            var text = new StringBuilder();
            text.AppendLine(vietnamese
                ? $"Tổng công nợ nhà cung cấp: **{Money(suppliers.Sum(supplier => supplier.OutstandingBalance))}**. Hiển thị tối đa 5:"
                : $"Total owed to suppliers: **{Money(suppliers.Sum(supplier => supplier.OutstandingBalance))}**. Showing up to 5:");
            foreach (var supplier in suppliers.Take(5)) text.AppendLine($"- **{supplier.Name}**: **{Money(supplier.OutstandingBalance)}**");
            return new(text.ToString(), null, toolCalls);
        }

        if (Regex.IsMatch(lower, @"(nợ|ai nợ|công nợ|phải thu|debt|owe|customer.*debt|unpaid)"))
        {
            var customers = ((await _businessService.GetCustomersAsync(tenantId, "", null)).Data ?? new())
                .Where(customer => customer.OutstandingBalance > 0).ToList();
            toolCalls.Add(new("query_customers_and_debt", vietnamese ? "Kiểm tra công nợ khách hàng" : "Checked customer balances", customers));
            if (customers.Count == 0)
                return new(vietnamese ? "Không có khách hàng nào đang nợ tiền." : "No customers have an outstanding balance.", null, toolCalls);
            var text = new StringBuilder();
            text.AppendLine(vietnamese
                ? $"Tổng công nợ khách hàng: **{Money(customers.Sum(customer => customer.OutstandingBalance))}** trên {customers.Count} khách hàng. Hiển thị tối đa 5:"
                : $"Customers owe **{Money(customers.Sum(customer => customer.OutstandingBalance))}** across {customers.Count} customers. Showing up to 5:");
            foreach (var customer in customers.Take(5)) text.AppendLine($"- **{customer.Name}**: **{Money(customer.OutstandingBalance)}**");
            return new(text.ToString(), null, toolCalls);
        }

        var period = Regex.IsMatch(lower, @"(month|tháng)") ? "month" : Regex.IsMatch(lower, @"(week|tuần)") ? "week" : "today";
        var label = vietnamese
            ? (period == "month" ? "tháng này" : period == "week" ? "tuần này" : "hôm nay")
            : (period == "month" ? "this month" : period == "week" ? "this week" : "today");
        var dashboard = (await _businessService.GetDashboardAsync(tenantId, period)).Data;
        toolCalls.Add(new("get_business_overview", vietnamese ? $"Tổng quan {label}" : $"Overview for {label}", dashboard));
        var overview = vietnamese
            ? $"Sổ sách {label} tại **{tenant.CompanyName}**:\n- Doanh thu: **{Money(dashboard?.PeriodSales ?? 0)}**\n- Thực thu: **{Money(dashboard?.PeriodPayments ?? 0)}**\n- Chi phí: **{Money(dashboard?.PeriodExpenses ?? 0)}**\n- Lợi nhuận ước tính: **{Money(dashboard?.PeriodNetProfit ?? 0)}**\n- Khách đang nợ: **{Money(dashboard?.OutstandingCustomers ?? 0)}**\n- Nợ nhà cung cấp: **{Money(dashboard?.OutstandingSuppliers ?? 0)}**"
            : $"Records for {label} at **{tenant.CompanyName}**:\n- Sales: **{Money(dashboard?.PeriodSales ?? 0)}**\n- Payments received: **{Money(dashboard?.PeriodPayments ?? 0)}**\n- Expenses: **{Money(dashboard?.PeriodExpenses ?? 0)}**\n- Estimated profit: **{Money(dashboard?.PeriodNetProfit ?? 0)}**\n- Customer balances: **{Money(dashboard?.OutstandingCustomers ?? 0)}**\n- Supplier balances: **{Money(dashboard?.OutstandingSuppliers ?? 0)}**";
        return new(overview, null, toolCalls);
    }

    private static bool LooksLikeBusinessAction(string lower)
    {
        // A summary of records is not a request to record a transaction. Likewise,
        // "unpaid" must not match "paid" and "address" must not match "add".
        if (Regex.IsMatch(lower.TrimStart(), @"^(show|list|summarize|explain|what|which|how|tóm tắt|liệt kê|cho xem)\b"))
            return false;
        if (Regex.IsMatch(lower, @"\b(do not|don't|never)\s+(change|record|create|add|update|edit|delete|void)\b"))
            return false;
        if (Regex.IsMatch(lower, @"\b(paid|repaid|record|sold|spent|purchase|create|add|update|edit|delete|void)\b|\b(vừa trả|trả nợ|thanh toán|ghi|bán cho|chi|mua từ|nhập hàng|tạo|thêm|sửa|xóa|hủy)\b"))
            return true;

        // Natural retail shorthand: "[customer] bought 1kg [product]". Requiring
        // a quantity keeps ordinary questions such as "what did customers buy?"
        // on the read-only chat path. "bougt" covers a common mobile typo.
        return Regex.IsMatch(lower, @"\b(bought|bougt|purchased)\b.*\b\d+(?:[.,]\d+)?\s*(kg|kilograms?|g|grams?|bags?|packs?|boxes?|bottles?|pcs?|pieces?|items?|cái|món|bao|gói|hộp|chai)\b");
    }

    private static AgentTurnResult? TryRecoverMissingProductClarification(
        List<AiConversationMessage> history,
        string currentPrompt,
        string currency)
    {
        if (LooksLikeBusinessAction(currentPrompt.ToLowerInvariant()) || history.Count < 3)
            return null;

        var previousAssistant = history.Take(history.Count - 1).LastOrDefault(message => message.Role == "assistant");
        if (previousAssistant == null ||
            !(previousAssistant.Content.Contains("couldn't match an active product", StringComparison.OrdinalIgnoreCase) ||
              previousAssistant.Content.Contains("not in your product catalog", StringComparison.OrdinalIgnoreCase)))
            return null;

        var productName = Regex.Replace(currentPrompt.Trim(),
            @"^\d+(?:[.,]\d+)?\s*(?:(?:kg|kilograms?|g|grams?|liters?|litres?|l)\s*)?(?:(?:bags?|packs?|boxes?|bottles?)\s+of\s+|of\s+)?",
            "", RegexOptions.IgnoreCase).Trim(' ', ',', '.', ':', ';', '\'', '"');
        if (string.IsNullOrWhiteSpace(productName) || !Regex.IsMatch(productName, @"[\p{L}]"))
            return null;

        var unitMatch = Regex.Match(currentPrompt,
            @"\d+(?:[.,]\d+)?\s*(kg|kilograms?|g|grams?|liters?|litres?|l|bags?|packs?|boxes?|bottles?|pcs?|pieces?|items?)\b",
            RegexOptions.IgnoreCase);
        var unit = unitMatch.Success ? unitMatch.Groups[1].Value : "item";
        var pendingSale = history.Take(history.Count - 1)
            .LastOrDefault(message => message.Role == "user" &&
                Regex.IsMatch(message.Content, @"\b(bought|bougt|purchased|sold|bán)\b", RegexOptions.IgnoreCase))?.Content;

        var proposal = new AiActionProposalResponse(
            null,
            "create_product",
            AiActionStatuses.NeedsClarification,
            "Low",
            false,
            $"{productName} is not in your product catalog yet. Add its selling price first, then Tenvora can prepare the sale.",
            new Dictionary<string, string?>
            {
                ["Product"] = productName,
                ["Unit"] = unit,
                ["Default price"] = $"0 {currency}",
                ["Price required"] = "true",
                ["Pending sale"] = pendingSale
            });
        var tools = new List<AiAgentToolCallInfo>
        {
            new("prepare_product", $"Prepare missing product: {productName}", proposal)
        };
        return new AgentTurnResult(
            $"I kept the pending sale. **{productName}** is not a saved product yet, so complete the product card below with its selling price first.",
            proposal,
            tools);
    }

    #endregion

    private static AiActionProposalResponse MapActionToProposal(AiAction action)
    {
        var expired = action.Status == AiActionStatuses.PendingConfirmation && action.ExpiresAt <= DateTime.UtcNow;
        var status = expired ? AiActionStatuses.Expired : action.Status;
        var details = new Dictionary<string, string?>();
        string? resultMessage = null;
        try
        {
            if (!string.IsNullOrWhiteSpace(action.PayloadJson))
            {
                var doc = JsonDocument.Parse(action.PayloadJson);
                foreach (var prop in doc.RootElement.EnumerateObject())
                {
                    details[prop.Name] = prop.Value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined
                        ? null
                        : prop.Value.ToString();
                }
            }
            if (!string.IsNullOrWhiteSpace(action.ResultJson))
            {
                var result = JsonDocument.Parse(action.ResultJson);
                if (result.RootElement.TryGetProperty("message", out var message))
                    resultMessage = message.GetString();
                else if (result.RootElement.TryGetProperty("error", out var error))
                    resultMessage = error.GetString();
            }
        }
        catch { }

        if (!string.IsNullOrWhiteSpace(resultMessage)) details["Result"] = resultMessage;

        return new AiActionProposalResponse(
            action.Id,
            action.Intent,
            status,
            action.RiskLevel,
            !expired && action.RequiresConfirmation,
            resultMessage ?? action.SourceText,
            details,
            null,
            action.ExpiresAt
        );
    }


}
