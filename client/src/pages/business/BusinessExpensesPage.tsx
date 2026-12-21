import { FormEvent, useState } from "react";
import { Link, useSearchParams } from "react-router-dom";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Download, FileUp, Pencil, Plus, Receipt, Search, Trash2 } from "lucide-react";
import { toast } from "sonner";
import { QueryErrorState } from "@/components/business/QueryErrorState";
import { DashboardLayout } from "@/components/DashboardLayout";
import { EmptyState, LoadingState, PageHeader } from "@/components/business/BusinessUI";
import { SafeDeleteDialog } from "@/components/business/SafeDeleteDialog";
import { RecordImageField } from "@/components/business/RecordImageField";
import { useDebouncedValue } from "@/hooks/useDebouncedValue";
import { resolveRecordMediaUrl } from "@/lib/imageUpload";
import { Button } from "@/components/ui/button";
import { CurrencyInput } from "@/components/ui/currency-input";
import { formatAppDate } from "@/lib/formatting";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from "@/components/ui/dialog";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { Textarea } from "@/components/ui/textarea";
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "@/components/ui/select";
import {
  apiError,
  businessMoney,
  businessService,
  BusinessExpense,
} from "@/services/businessService";
import { useLanguage } from "@/contexts/LanguageContext";
import { useBusinessPermissions } from "@/hooks/useBusinessPermissions";
import { exportToCsv } from "@/lib/csvExport";
import { CaptureSheet } from "@/components/business/CaptureSheet";
import { Sparkles } from "lucide-react";

const categories = [
  "Transportation",
  "Utilities",
  "Supplies",
  "Rent",
  "Wages",
  "Marketing",
  "Maintenance",
  "Miscellaneous",
];

export default function BusinessExpensesPage() {
  const { t } = useLanguage();
  const { canManageRecords } = useBusinessPermissions();
  const categoryLabel = (value: string) =>
    categories.includes(value) ? t(`expenses.cat.${value}`) : value;

  const [params] = useSearchParams();
  const qc = useQueryClient();
  const [search, setSearch] = useState("");
  const debouncedSearch = useDebouncedValue(search, 300);
  const [category, setCategory] = useState("all");
  const [open, setOpen] = useState(params.get("create") === "1");
  const [scanReceiptOpen, setScanReceiptOpen] = useState(false);
  const [editing, setEditing] = useState<BusinessExpense | null>(null);
  const [deletingExpense, setDeletingExpense] = useState<BusinessExpense | null>(null);

  const [form, setForm] = useState({
    category: "Transportation",
    amount: 0,
    expenseDate: new Date().toISOString().slice(0, 10),
    description: "",
    receiptImageDataUrl: undefined as string | undefined,
    removeReceiptImage: false,
  });

  const query = useQuery({
    queryKey: ["business-expenses", debouncedSearch, category],
    queryFn: () =>
      businessService.getBusinessExpenses(debouncedSearch, category === "all" ? "" : category),
  });

  const saveMutation = useMutation({
    mutationFn: () =>
      editing
        ? businessService.updateBusinessExpense(editing.id, form)
        : businessService.createBusinessExpense(form),
    onSuccess: () => {
      qc.invalidateQueries({ queryKey: ["business-expenses"] });
      qc.invalidateQueries({ queryKey: ["business-dashboard"] });
      setDeletingExpense(null);
      setOpen(false);
      setEditing(null);
      setForm({
        category: "Transportation",
        amount: 0,
        expenseDate: new Date().toISOString().slice(0, 10),
        description: "",
        receiptImageDataUrl: undefined,
        removeReceiptImage: false,
      });
      toast.success(editing ? t("expenses.toastUpdated") : t("expenses.toastRecorded"));
    },
    onError: (e) =>
      toast.error(apiError(e, t("expenses.toastSaveError"))),
  });

  const deleteMutation = useMutation({
    mutationFn: (id: string) => businessService.deleteBusinessExpense(id),
    onSuccess: () => {
      qc.invalidateQueries({ queryKey: ["business-expenses"] });
      qc.invalidateQueries({ queryKey: ["business-dashboard"] });
      toast.success(t("expenses.toastDeleted"));
    },
    onError: (e) =>
      toast.error(apiError(e, t("expenses.toastDeleteError"))),
  });

  const openCreate = () => {
    setEditing(null);
    setForm({
      category: "Transportation",
      amount: 0,
      expenseDate: new Date().toISOString().slice(0, 10),
      description: "",
      receiptImageDataUrl: undefined,
      removeReceiptImage: false,
    });
    setOpen(true);
  };

  const openEdit = (expense: BusinessExpense) => {
    setEditing(expense);
    setForm({
      category: expense.category,
      amount: expense.amount,
      expenseDate: expense.expenseDate.slice(0, 10),
      description: expense.description ?? "",
      receiptImageDataUrl: expense.receiptImageDataUrl,
      removeReceiptImage: false,
    });
    setOpen(true);
  };

  const openDuplicate = (expense: BusinessExpense) => {
    setEditing(null);
    setForm({
      category: expense.category,
      amount: expense.amount,
      expenseDate: new Date().toISOString().slice(0, 10),
      description: expense.description ?? "",
      receiptImageDataUrl: undefined,
      removeReceiptImage: false,
    });
    setOpen(true);
    toast.info(t("Pre-filled from existing expense"));
  };


  const handleExportCsv = () => {
    const expenses = query.data ?? [];
    if (expenses.length === 0) return;
    exportToCsv(
      `expenses-${new Date().toISOString().split("T")[0]}`,
      [
        { header: t("reportGen.colCategory"), accessor: (e) => e.category },
        { header: t("reportGen.colAmount"), accessor: (e) => e.amount },
        { header: t("reportGen.currency"), accessor: (e) => e.currency },
        { header: t("Expense date"), accessor: (e) => e.expenseDate.slice(0, 10) },
        { header: t("reportGen.colDescription"), accessor: (e) => e.description ?? "" },
      ],
      expenses
    );
  };

  const totalExpenseSum = (query.data ?? []).reduce((acc, curr) => acc + curr.amount, 0);
  const currency = query.data?.[0]?.currency ?? "USD";

  return (
    <DashboardLayout>
      <div className="space-y-6">
        <PageHeader
          eyebrow={t("expenses.eyebrow")}
          title={t("nav.expenses")}
          description={t("expenses.pageDesc")}
          actions={
            <div className="flex flex-wrap gap-2">
              {canManageRecords && <Button asChild variant="outline" className="gap-2"><Link to="/imports?type=expenses"><FileUp className="h-4 w-4" />{t("expenses.importBtn")}</Link></Button>}
              {(query.data ?? []).length > 0 && (
                <Button variant="outline" onClick={handleExportCsv} className="gap-2">
                  <Download className="h-4 w-4" />
                  {t("biz.exportCsv")}
                </Button>
              )}
              {canManageRecords && (
                <Button
                  variant="outline"
                  onClick={() => setScanReceiptOpen(true)}
                  className="gap-2 border-primary/30 text-primary hover:bg-primary/10 font-semibold"
                >
                  <Sparkles className="h-4 w-4" />
                  {t("capture.scan_receipt", undefined, "Scan receipt")}
                </Button>
              )}
              {canManageRecords && <Button onClick={openCreate} className="gap-2">
                <Plus className="h-4 w-4" />
                {t("expenses.addBtn")}
              </Button>}
            </div>
          }
        />

        <div className="flex flex-col gap-3 sm:flex-row sm:items-center sm:justify-between">
          <div className="flex max-w-2xl flex-1 flex-col gap-3 sm:flex-row">
            <div className="relative flex-1">
              <Search className="absolute left-3 top-1/2 h-4 w-4 -translate-y-1/2 text-muted-foreground" />
              <Input
                className="pl-9"
                value={search}
                onChange={(e) => setSearch(e.target.value)}
                placeholder={t("expenses.searchPlaceholder")}
              />
            </div>
            <Select value={category} onValueChange={setCategory}>
              <SelectTrigger className="sm:w-48">
                <SelectValue />
              </SelectTrigger>
              <SelectContent>
                <SelectItem value="all">{t("products.categoryFilterAll")}</SelectItem>
                {categories.map((x) => (
                  <SelectItem key={x} value={x}>
                    {categoryLabel(x)}
                  </SelectItem>
                ))}
              </SelectContent>
            </Select>
          </div>

          {(query.data ?? []).length > 0 && (
            <div className="text-sm font-medium text-muted-foreground">
              {t("expenses.totalColon")}{" "}
              <span className="font-bold text-foreground">{businessMoney(totalExpenseSum, currency)}</span>
            </div>
          )}
        </div>

        {query.isLoading ? (
          <LoadingState label={t("expenses.loading")} />
        ) : query.isError ? (
          <QueryErrorState error={query.error} onRetry={() => { void query.refetch(); }} retrying={query.isFetching} />
        ) : (query.data ?? []).length === 0 ? (
          <EmptyState
            icon={Receipt}
            title={
              search || category !== "all"
                ? t("expenses.emptySearchTitle")
                : t("expenses.emptyTitleNew")
            }
            description={
              search || category !== "all"
                ? t("expenses.emptySearchDesc")
                : t("expenses.emptyDescNew")
            }
            action={!search && category === "all" && <Button onClick={openCreate}>{t("expenses.addFirst")}</Button>}
          />
        ) : (
          <div className="overflow-hidden rounded-[28px] border bg-card p-2 shadow-sm">
            <div className="divide-y">
              {query.data!.map((e) => {
                const receiptUrl = resolveRecordMediaUrl(e.receiptImageDataUrl);
                return (
                <div key={e.id} className="grid gap-3 rounded-2xl p-4 transition-colors hover:bg-muted/25 sm:grid-cols-[92px_minmax(0,1fr)_auto] sm:items-center">
                  <div className="text-xs font-bold uppercase tracking-widest text-muted-foreground">
                    {formatAppDate(e.expenseDate, { day: "2-digit", month: "short" })}
                    <span className="mt-1 block text-[10px] font-medium tracking-normal opacity-70">{new Date(e.expenseDate).getFullYear()}</span>
                  </div>
                  <div className="min-w-0 border-l-2 border-rose-500/25 pl-4">
                    <div className="flex items-center gap-3">
                      {receiptUrl && (
                        <a href={receiptUrl} target="_blank" rel="noreferrer" className="friendly-focus block h-11 w-11 shrink-0 overflow-hidden rounded-lg border" aria-label={t("expenses.openReceiptImage")}>
                          <img src={receiptUrl} alt="" className="h-full w-full object-cover" />
                        </a>
                      )}
                      <div className="min-w-0">
                        <p className="text-xs font-bold uppercase tracking-[0.12em] text-rose-700 dark:text-rose-300">{categoryLabel(e.category)}</p>
                        <p className="mt-1 truncate text-sm text-muted-foreground">
                          {e.description || t("expenses.noDescription")}
                        </p>
                      </div>
                    </div>
                  </div>
                  <div className="flex items-center gap-3">
                    <p className="tabular-nums font-bold text-base text-foreground">
                      {businessMoney(e.amount, e.currency)}
                    </p>
                    <div className="flex items-center gap-1">
                      {canManageRecords && <Button
                        variant="ghost"
                        size="icon"
                        onClick={() => openEdit(e)}
                        aria-label={t("common.edit")}
                      >
                        <Pencil className="h-4 w-4" />
                      </Button>}
                      {canManageRecords && <Button
                        variant="ghost"
                        size="icon"
                        onClick={() => setDeletingExpense(e)}
                        className="text-destructive hover:text-destructive"
                        aria-label={t("common.delete")}
                      >
                        <Trash2 className="h-4 w-4" />
                      </Button>}
                    </div>
                  </div>
                </div>
                );
              })}
            </div>
          </div>
        )}
      </div>

      {/* Create / Edit Dialog */}
      <Dialog open={open} onOpenChange={setOpen}>
        <DialogContent className="sm:max-w-md">
          <DialogHeader>
            <DialogTitle>
              {editing ? t("expenses.editTitle") : t("expenses.addBtn")}
            </DialogTitle>
            <DialogDescription>
              {t("expenses.dialogDesc")}
            </DialogDescription>
          </DialogHeader>

          <form
            className="space-y-4"
            onSubmit={(e: FormEvent) => {
              e.preventDefault();
              saveMutation.mutate();
            }}
          >
            <div className="space-y-2">
              <Label>{t("reportGen.colCategory")} *</Label>
              <Select
                value={form.category}
                onValueChange={(v) => setForm({ ...form, category: v })}
              >
                <SelectTrigger>
                  <SelectValue />
                </SelectTrigger>
                <SelectContent>
                  {categories.map((x) => (
                    <SelectItem key={x} value={x}>
                      {categoryLabel(x)}
                    </SelectItem>
                  ))}
                </SelectContent>
              </Select>
            </div>

            <RecordImageField
              label={t("expenses.receiptImageLabel")}
              helpText={t("expenses.receiptImageHelp")}
              value={form.receiptImageDataUrl}
              onChange={(value, removed) => setForm({ ...form, receiptImageDataUrl: value, removeReceiptImage: removed })}
            />

            <div className="grid gap-4 sm:grid-cols-2">
              <div className="space-y-2">
                <Label htmlFor="expense-amount">{t("common.amount")} *</Label>
                <CurrencyInput
                  id="expense-amount"
                  currency={editing?.currency ?? currency}
                  required
                  min="0.0001"
                  step="any"
                  value={form.amount}
                  onValueChange={(amount) => setForm({ ...form, amount })}
                />
              </div>
              <div className="space-y-2">
                <Label htmlFor="expense-date">{t("reportGen.colDate")} *</Label>
                <Input
                  id="expense-date"
                  type="date"
                  required
                  max={new Date().toISOString().slice(0, 10)}
                  value={form.expenseDate}
                  onChange={(e) =>
                    setForm({ ...form, expenseDate: e.target.value })
                  }
                />
              </div>
            </div>

            <div className="space-y-2">
              <Label htmlFor="expense-description">{t("expenses.descLabel")}</Label>
              <Textarea
                id="expense-description"
                value={form.description}
                onChange={(e) =>
                  setForm({ ...form, description: e.target.value })
                }
                placeholder={t("expenses.descPlaceholder")}
              />
            </div>

            <DialogFooter>
              <Button
                type="button"
                variant="outline"
                onClick={() => setOpen(false)}
              >
                {t("common.cancel")}
              </Button>
              <Button disabled={saveMutation.isPending}>
                {saveMutation.isPending
                  ? t("common.saving")
                  : editing
                  ? t("common.save")
                  : t("expenses.recordBtn")}
              </Button>
            </DialogFooter>
          </form>
        </DialogContent>
      </Dialog>
      <CaptureSheet open={scanReceiptOpen} onOpenChange={setScanReceiptOpen} documentTypeHint="expense" />
      <SafeDeleteDialog
        open={!!deletingExpense}
        onOpenChange={(open) => !open && setDeletingExpense(null)}
        recordType={t("expenses.recordType")}
        recordName={deletingExpense ? `${businessMoney(deletingExpense.amount, deletingExpense.currency)} · ${categoryLabel(deletingExpense.category)}` : ""}
        isPending={deleteMutation.isPending}
        onConfirm={() => deletingExpense && deleteMutation.mutate(deletingExpense.id)}
      />
    </DashboardLayout>
  );
}
