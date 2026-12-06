import { describe, expect, it, vi, beforeEach } from "vitest";
import type { QueryClient } from "@tanstack/react-query";
import { executeAiActionUndo, getVisibleToolCalls } from "@/components/assistant/assistantActions";
import { aiAssistantService, type AiActionProposalResponse, type AiConversationMessage } from "@/services/aiService";
import { toast } from "sonner";

vi.mock("sonner", () => ({
  toast: {
    success: vi.fn(),
    error: vi.fn(),
  },
}));

describe("assistantActions", () => {
  beforeEach(() => {
    vi.restoreAllMocks();
  });

  it("filters duplicate/empty tool calls and strips markdown emphasis", () => {
    const visible = getVisibleToolCalls(
      [
        { toolName: "a", summary: "  Checked **stock**  " },
        { toolName: "b", summary: "Same as reply" },
        { toolName: "c", summary: "" },
      ],
      "Same as reply",
    );

    expect(visible).toHaveLength(1);
    expect(visible[0].displaySummary).toBe("  Checked stock  ");
  });

  it("invalidates all 11 ledger query keys on undo and surfaces API errors via getApiErrorInfo", async () => {
    const proposal: AiActionProposalResponse = {
      actionId: "action-1",
      intent: "sale",
      summary: "Recorded sale",
      status: "Executed",
      riskLevel: "Financial",
      requiresConfirmation: true,
      details: {},
    };

    const invalidatedKeys: string[] = [];
    const queryClient = {
      invalidateQueries: vi.fn(async ({ queryKey }: { queryKey: string[] }) => {
        invalidatedKeys.push(queryKey[0]);
      }),
    } as unknown as QueryClient;

    let messages: AiConversationMessage[] = [
      { id: "m1", role: "assistant", content: "Done", createdAt: new Date().toISOString(), proposal },
    ];
    const setMessages = vi.fn((updater: (prev: AiConversationMessage[]) => AiConversationMessage[]) => {
      messages = updater(messages);
    });
    const setIsBusy = vi.fn();
    const decisionInFlight = { current: false };
    const t = (_key: string, fallback?: string) => (typeof fallback === "string" ? fallback : _key);

    vi.spyOn(aiAssistantService, "undoAction").mockResolvedValueOnce({
      success: true,
      data: { actionId: "action-1", status: "Undone", message: "Sale voided." },
    });

    const ok = await executeAiActionUndo({
      messageId: "m1",
      proposal,
      activeConversationId: "conv-1",
      syncSource: "test-source",
      isBusy: false,
      decisionInFlight,
      setIsBusy,
      setMessages,
      queryClient,
      language: "en",
      t,
    });

    expect(ok).toBe(true);
    expect(messages[0].proposal?.status).toBe("Undone");
    expect(invalidatedKeys).toEqual(
      expect.arrayContaining([
        "sales",
        "sales-paged",
        "products",
        "products-paged",
        "customers",
        "business-customers",
        "suppliers",
        "purchases",
        "business-expenses",
        "business-dashboard",
        "review-queue",
      ]),
    );
    expect(toast.success).toHaveBeenCalledWith("Sale voided.");

    vi.spyOn(aiAssistantService, "undoAction").mockRejectedValueOnce({
      response: { status: 409, data: { message: "Already reversed on server." } },
    });

    const failed = await executeAiActionUndo({
      messageId: "m1",
      proposal,
      activeConversationId: "conv-1",
      syncSource: "test-source",
      isBusy: false,
      decisionInFlight,
      setIsBusy,
      setMessages,
      queryClient,
      language: "en",
      t,
    });

    expect(failed).toBe(false);
    expect(toast.error).toHaveBeenCalledWith("Already reversed on server.");
  });
});
