import type { Dispatch, MutableRefObject, SetStateAction } from "react";
import type { QueryClient } from "@tanstack/react-query";
import { toast } from "sonner";
import type { Language } from "@/contexts/LanguageContext";
import { getApiErrorInfo } from "@/lib/apiErrors";
import { queryKeys } from "@/lib/queryKeys";
import {
  aiAssistantService,
  applyActionExecutionToProposal,
  type AiActionProposalResponse,
  type AiAgentToolCallInfo,
  type AiConversationMessage,
} from "@/services/aiService";
import { publishAiConversationSync } from "./assistantSync";

const AI_LEDGER_QUERY_KEYS = [
  queryKeys.sales,
  queryKeys.salesPaged,
  queryKeys.products,
  queryKeys.productsPaged,
  queryKeys.productsSummary,
  ["customers"],
  queryKeys.customers,
  queryKeys.customersPaged,
  queryKeys.suppliers,
  queryKeys.suppliersPaged,
  queryKeys.purchases,
  queryKeys.purchasesPaged,
  ["business-expenses"],
  queryKeys.expenses,
  queryKeys.expensesPaged,
  queryKeys.dashboard(),
  ["review-queue"],
] as const;

export function invalidateAiLedgerQueries(queryClient: QueryClient) {
  return Promise.all(
    AI_LEDGER_QUERY_KEYS.map((queryKey) => queryClient.invalidateQueries({ queryKey: [...queryKey] })),
  );
}

export function getVisibleToolCalls(
  toolCalls: AiAgentToolCallInfo[] | undefined,
  messageContent: string,
): Array<AiAgentToolCallInfo & { displaySummary: string }> {
  const trimmedContent = messageContent.trim();
  return (toolCalls ?? [])
    .filter((tc) => Boolean(tc.summary) && tc.summary.trim() !== trimmedContent)
    .map((tc) => ({
      ...tc,
      displaySummary: tc.summary.replace(/\*\*/g, ""),
    }));
}

interface ExecuteAiUndoParams {
  messageId: string;
  proposal: AiActionProposalResponse;
  activeConversationId: string | null;
  syncSource: string;
  isBusy: boolean;
  decisionInFlight: MutableRefObject<boolean>;
  setIsBusy: Dispatch<SetStateAction<boolean>>;
  setMessages: Dispatch<SetStateAction<AiConversationMessage[]>>;
  queryClient: QueryClient;
  language: Language;
  t: (key: string, paramsOrFallback?: Record<string, string | number> | string, fallback?: string) => string;
}

export async function executeAiActionUndo({
  messageId,
  proposal,
  activeConversationId,
  syncSource,
  isBusy,
  decisionInFlight,
  setIsBusy,
  setMessages,
  queryClient,
  language,
  t,
}: ExecuteAiUndoParams): Promise<boolean> {
  if (!proposal.actionId || isBusy || decisionInFlight.current) return false;
  decisionInFlight.current = true;
  setIsBusy(true);
  try {
    const response = await aiAssistantService.undoAction(proposal.actionId);
    const execution = response.data;
    if (response.success && execution) {
      setMessages((prev) =>
        prev.map((m) =>
          m.id === messageId
            ? {
                ...m,
                proposal: applyActionExecutionToProposal(proposal, execution),
              }
            : m,
        ),
      );
      publishAiConversationSync({ activeConversationId, reason: "changed", source: syncSource });
      await invalidateAiLedgerQueries(queryClient);
      toast.success(execution.message || t("ai.actionUndone", "Action undone."));
      return true;
    }
    toast.error(response.message || t("ai.undoFailed", "Could not undo this action."));
    return false;
  } catch (error) {
    const fallback = t("ai.undoFailedRetry", "Could not undo this action. Please try again.");
    toast.error(getApiErrorInfo(error, fallback, language).message);
    return false;
  } finally {
    decisionInFlight.current = false;
    setIsBusy(false);
  }
}
