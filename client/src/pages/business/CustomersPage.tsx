import { FormEvent, useEffect, useMemo, useState } from "react";
import { Link, useNavigate, useSearchParams } from "react-router-dom";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { ArrowRight, Download, FileUp, Pencil, Plus, Search, Trash2, Users, WalletCards } from "lucide-react";
import { toast } from "sonner";
import { QueryErrorState } from "@/components/business/QueryErrorState";
import { DashboardLayout } from "@/components/DashboardLayout";
import { EmptyState, LoadingState, PageHeader } from "@/components/business/BusinessUI";
import { PaginationBar } from "@/components/business/PaginationBar";
import { SafeDeleteDialog } from "@/components/business/SafeDeleteDialog";
import { useDebouncedValue } from "@/hooks/useDebouncedValue";
import { queryKeys } from "@/lib/queryKeys";
import { Button } from "@/components/ui/button";
import { CurrencyInput } from "@/components/ui/currency-input";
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
import { useLanguage } from "@/contexts/LanguageContext";
import { useBusinessPermissions } from "@/hooks/useBusinessPermissions";
import { exportToCsv } from "@/lib/csvExport";
import {
  apiError,
  businessMoney,
  businessService,
  BusinessCustomer,
  CustomerInput,
} from "@/services/businessService";

const emptyCustomer: CustomerInput = {
  name: "",
  phone: "",
  email: "",
  address: "",
  notes: "",
  status: "Active",
};

export default function CustomersPage() {
  const { t } = useLanguage();
  const { canManageRecords } = useBusinessPermissions();
  const queryClient = useQueryClient();
  const navigate = useNavigate();
  const [params] = useSearchParams();
  const returnTo = params.get("returnTo");
  const initialSearch = params.get("search") ?? "";
  const initialDebtParam = params.get("debt");
  const initialDebtFilter: "all" | "has_debt" | "zero_balance" =
    initialDebtParam === "has_debt" || initialDebtParam === "zero_balance"
      ? initialDebtParam
      : "all";
  const [search, setSearch] = useState(initialSearch);
  const debouncedSearch = useDebouncedValue(search, 300);
  const [exportingCsv, setExportingCsv] = useState(false);
  const [page, setPage] = useState(1);
  const pageSize = 20;
  const [statusFilter, setStatusFilter] = useState<"Active" | "Archived" | "all">("Active");
  const [debtFilter, setDebtFilter] = useState<"all" | "has_debt" | "zero_balance">(initialDebtFilter);

  useEffect(() => {
    const qSearch = params.get("search");
    if (qSearch !== null) {
      setSearch(qSearch);
      setPage(1);
    }
    const qDebt = params.get("debt");
    if (qDebt === "has_debt" || qDebt === "zero_balance" || qDebt === "all") {
      setDebtFilter(qDebt);
      setPage(1);
    }
  }, [params]);
  const [dialogOpen, setDialogOpen] = useState(params.get("create") === "1");
  const [editing, setEditing] = useState<BusinessCustomer | null>(null);
  const [deletingCustomer, setDeletingCustomer] = useState<BusinessCustomer | null>(null);
  const [formError, setFormError] = useState<string | null>(null);
  const [form, setForm] = useState<CustomerInput>(emptyCustomer);
  const [quickRepayCustomer, setQuickRepayCustomer] = useState<BusinessCustomer | null>(null);
  const [repayAmount, setRepayAmount] = useState(0);
  const [repayMethod, setRepayMethod] = useState("Cash");
  const [repayNotes, setRepayNotes] = useState("");

  const { data: pagedData, isLoading, isError, error, refetch, isFetching } = useQuery({
    queryKey: ["business-customers-paged", debouncedSearch, statusFilter, debtFilter, page],
    queryFn: async () => {
      const status = statusFilter === "all" ? "" : statusFilter;
      const hasBalance = debtFilter === "has_debt" ? true : debtFilter === "zero_balance" ? false : undefined;
      const sort = debtFilter === "has_debt" ? "balance_desc" : undefined;
      if (hasBalance === undefined && sort === undefined) {
        return businessService.getCustomersPaged(debouncedSearch, status, page, pageSize);
      }
      return businessService.getCustomersPaged(debouncedSearch, status, page, pageSize, hasBalance, sort);
    },
  });

  const rawCustomers = useMemo(() => pagedData?.items ?? [], [pagedData?.items]);
  const totalCount = pagedData?.totalCount ?? 0;

  const filteredCustomers = rawCustomers;

  const totalOutstanding =
    pagedData?.totalOutstanding ?? rawCustomers.reduce((acc, curr) => acc + curr.outstandingBalance, 0);
  const currency = rawCustomers[0]?.currency ?? "VND";

  const sanitizeOptional = (value?: string | null) => {
    const trimmed = value?.trim();
    return trimmed ? trimmed : undefined;
  };

  const buildCustomerPayload = (input: CustomerInput): CustomerInput => ({
    name: input.name.trim(),
    phone: sanitizeOptional(input.phone),
    email: sanitizeOptional(input.email),
    address: sanitizeOptional(input.address),
    notes: sanitizeOptional(input.notes),
    status: input.status,
  });

  const save = useMutation({
    mutationFn: () => {
      const payload = buildCustomerPayload(form);
      return editing
        ? businessService.updateCustomer(editing.id, { ...payload, expectedUpdatedAtUtc: editing.updatedAt })
        : businessService.createCustomer(payload);
    },
    onSuccess: () => {
      setFormError(null);
      queryClient.invalidateQueries({ queryKey: queryKeys.customers });
      queryClient.invalidateQueries({ queryKey: queryKeys.customersPaged });
      setDialogOpen(false);
      toast.success(editing ? t("customers.toastUpdated") : t("customers.toastAdded"));
      if (!editing && returnTo?.startsWith("/") && !returnTo.startsWith("//")) {
        navigate(returnTo);
      }
    },
    onError: (error) => {
      const info = (error as { response?: { status?: number; data?: { code?: string } } });
      if (info?.response?.status === 409 || info?.response?.data?.code === "concurrency_conflict") {
        queryClient.invalidateQueries({ queryKey: queryKeys.customers });
        queryClient.invalidateQueries({ queryKey: queryKeys.customersPaged });
      }
      const msg = apiError(error, t("customers.toastSaveError"));
      setFormError(msg);
      toast.error(msg);
    },
  });

  const remove = useMutation({
    mutationFn: (customer: BusinessCustomer) => businessService.deleteCustomer(customer.id),
    onSuccess: (result) => {
      queryClient.invalidateQueries({ queryKey: ["business-customers"] });
      queryClient.invalidateQueries({ queryKey: ["business-customers-paged"] });
      queryClient.invalidateQueries({ queryKey: ["business-dashboard"] });
      setDeletingCustomer(null);
      toast.success(result.deletedPermanently ? t("customers.toastDeleted") : t("customers.toastArchived"));
    },
    onError: (error) => toast.error(apiError(error, t("customers.toastDeleteError"))),
  });

  const quickRepayMutation = useMutation({
    mutationFn: async () => {
      if (!quickRepayCustomer) return;
      return businessService.recordCustomerAccountPayment(quickRepayCustomer.id, {
        amount: repayAmount,
        method: repayMethod,
        notes: repayNotes.trim() || undefined,
      });
    },
    onSuccess: (result) => {
      queryClient.invalidateQueries({ queryKey: ["business-customers"] });
      queryClient.invalidateQueries({ queryKey: ["business-customers-paged"] });
      queryClient.invalidateQueries({ queryKey: ["business-dashboard"] });
      const name = quickRepayCustomer?.name ?? "";
      const curr = quickRepayCustomer?.currency ?? "USD";
      setQuickRepayCustomer(null);
      toast.success(
        t("customers.repaySuccessTitle", { amount: businessMoney(repayAmount, curr), name }),
        {
          description: t("customers.repaySuccessDesc", {
            count: result?.affectedSales.length ?? 0,
            remaining: businessMoney(result?.remainingBalance ?? 0, curr),
          }),
        }
      );
    },
    onError: (err) => {
      toast.error(apiError(err, t("customers.repayError")));
    },
  });

  const openQuickRepay = (customer: BusinessCustomer) => {
    setQuickRepayCustomer(customer);
    setRepayAmount(customer.outstandingBalance);
    setRepayMethod("Cash");
    setRepayNotes("");
  };

  const openCreate = () => {
    setEditing(null);
    setForm(emptyCustomer);
    setFormError(null);
    setDialogOpen(true);
  };

  const openEdit = (customer: BusinessCustomer) => {
    setEditing(customer);
    setForm({
      name: customer.name,
      phone: customer.phone ?? "",
      email: customer.email ?? "",
      address: customer.address ?? "",
      notes: customer.notes ?? "",
      status: customer.status,
    });
    setFormError(null);
    setDialogOpen(true);
  };

  const submit = (event: FormEvent) => {
    event.preventDefault();
    setFormError(null);
    save.mutate();
  };

  const handleExportCsv = async () => {
    if (exportingCsv || filteredCustomers.length === 0) return;
    setExportingCsv(true);
    try {
      const status = statusFilter === "all" ? "" : statusFilter;
      const hasBalance = debtFilter === "has_debt" ? true : debtFilter === "zero_balance" ? false : undefined;
      const sort = debtFilter === "has_debt" ? "balance_desc" : undefined;
      const allCustomers = (
        hasBalance === undefined && sort === undefined
          ? await businessService.getCustomersPaged(debouncedSearch, status, 1, 5000)
          : await businessService.getCustomersPaged(debouncedSearch, status, 1, 5000, hasBalance, sort)
      ).items;
      if (allCustomers.length === 0) return;
      exportToCsv(
        `customers-${new Date().toISOString().split("T")[0]}`,
        [
          { header: t("reportGen.colCustomerName"), accessor: (c) => c.name },
          { header: t("reportGen.colPhone"), accessor: (c) => c.phone ?? "" },
          { header: "Email", accessor: (c) => c.email ?? "" },
          { header: t("common.address"), accessor: (c) => c.address ?? "" },
          { header: t("customers.csvTotalSales"), accessor: (c) => c.totalSales },
          { header: t("customers.csvTotalPaid"), accessor: (c) => c.totalPaid },
          { header: t("reportGen.colOutstandingBalance"), accessor: (c) => c.outstandingBalance },
          { header: t("reportGen.colSalesCount"), accessor: (c) => c.salesCount },
          { header: t("common.notes"), accessor: (c) => c.notes ?? "" },
        ],
        allCustomers
      );
    } catch (err) {
      toast.error(apiError(err, t("biz.exportError")));
    } finally {
      setExportingCsv(false);
    }
  };

  return (
    <DashboardLayout>
      <div className="space-y-6">
        <PageHeader
          eyebrow={t("customers.eyebrow")}
          title={t("nav.customers")}
          description={t("customers.pageDesc")}
          actions={
            <div className="flex flex-wrap items-center gap-2">
              {canManageRecords && <Button onClick={openCreate} className="gap-2 sm:order-last">
                <Plus className="h-4 w-4" />
                {t("customers.addBtn")}
              </Button>}
              {canManageRecords && <Button asChild variant="outline" size="sm" className="h-9 sm:h-10 gap-1.5 text-xs sm:text-sm text-muted-foreground sm:text-foreground"><Link to="/imports?type=customers"><FileUp className="h-4 w-4" />{t("biz.importList")}</Link></Button>}
              {rawCustomers.length > 0 && (
                <Button variant="outline" size="sm" onClick={handleExportCsv} disabled={exportingCsv} className="h-9 sm:h-10 gap-1.5 text-xs sm:text-sm text-muted-foreground sm:text-foreground">
                  <Download className="h-4 w-4" />
                  {exportingCsv ? t("biz.exporting") : t("biz.exportCsv")}
                </Button>
              )}
            </div>
          }
        />

        <div className="flex flex-col gap-3 sm:flex-row sm:items-center sm:justify-between">
          <div className="flex max-w-3xl flex-1 flex-wrap gap-3 sm:items-center">
            <div className="relative min-w-[200px] flex-1">
              <Search className="absolute left-3 top-1/2 h-4 w-4 -translate-y-1/2 text-muted-foreground" />
              <Input
                value={search}
                onChange={(event) => {
                  setSearch(event.target.value);
                  setPage(1);
                }}
                placeholder={t("biz.searchContactPlaceholder")}
                className="pl-9"
              />
            </div>

            <div className="flex rounded-lg border bg-muted/30 p-1">
              <button
                type="button"
                onClick={() => {
                  setStatusFilter("Active");
                  setPage(1);
                }}
                className={`rounded-md px-3 py-1.5 text-xs font-semibold transition-colors ${
                  statusFilter === "Active"
                    ? "bg-background text-foreground shadow-sm"
                    : "text-muted-foreground hover:text-foreground"
                }`}
              >
                {t("biz.activeTrading")}
              </button>
              <button
                type="button"
                onClick={() => {
                  setStatusFilter("Archived");
                  setPage(1);
                }}
                className={`rounded-md px-3 py-1.5 text-xs font-semibold transition-colors ${
                  statusFilter === "Archived"
                    ? "bg-background text-foreground shadow-sm"
                    : "text-muted-foreground hover:text-foreground"
                }`}
              >
                {t("common.archived")}
              </button>
              <button
                type="button"
                onClick={() => {
                  setStatusFilter("all");
                  setPage(1);
                }}
                className={`rounded-md px-3 py-1.5 text-xs font-semibold transition-colors ${
                  statusFilter === "all"
                    ? "bg-background text-foreground shadow-sm"
                    : "text-muted-foreground hover:text-foreground"
                }`}
              >
                {t("common.all")}
              </button>
            </div>

            <Select value={debtFilter} onValueChange={(val: "all" | "has_debt" | "zero_balance") => { setDebtFilter(val); setPage(1); }}>
              <SelectTrigger className="w-44">
                <SelectValue />
              </SelectTrigger>
              <SelectContent>
                <SelectItem value="all">{t("customers.debtAll")}</SelectItem>
                <SelectItem value="has_debt">
                  {t("customers.debtHasDebt")}
                </SelectItem>
                <SelectItem value="zero_balance">
                  {t("customers.debtZero")}
                </SelectItem>
              </SelectContent>
            </Select>
          </div>

          {totalOutstanding > 0 && (
            <div className="flex items-center gap-2 text-sm text-muted-foreground">
              <span>{t("customers.receivablesOnPage")}</span>
              <span className="font-bold text-amber-600 dark:text-amber-400">
                {businessMoney(totalOutstanding, currency)}
              </span>
            </div>
          )}
        </div>

        {isLoading ? (
          <LoadingState label={t("customers.loading")} />
        ) : isError ? (
          <QueryErrorState error={error} onRetry={() => { void refetch(); }} retrying={isFetching} />
        ) : filteredCustomers.length === 0 ? (
          <EmptyState
            icon={Users}
            title={
              search || debtFilter !== "all"
                ? t("customers.emptySearchTitle")
                : t("customers.emptyTitleNew")
            }
            description={
              search || debtFilter !== "all"
                ? t("customers.emptySearchDesc")
                : t("customers.emptyDescNew")
            }
            action={
              !search && debtFilter === "all" && (
                canManageRecords && <Button onClick={openCreate}>{t("customers.addFirst")}</Button>
              )
            }
          />
        ) : (
          <div className="paper-card overflow-hidden">
            <div className="divide-y">
              {filteredCustomers.map((customer) => (
                <div key={customer.id} className={`grid gap-4 p-5 sm:grid-cols-[1fr_auto_auto] sm:items-center hover:bg-muted/20 transition-colors ${customer.status === "Archived" ? "opacity-60" : ""}`}>
                  <div className="min-w-0">
                    <div className="flex items-center gap-2">
                      <Link to={`/customers/${customer.id}`} className="font-semibold text-foreground hover:text-primary">{customer.name}</Link>
                      {customer.status === "Archived" && <span className="rounded-full bg-amber-500/15 px-2 py-0.5 text-[10px] font-bold text-amber-700 dark:text-amber-400">{t("common.archived")}</span>}
                    </div>
                    <p className="mt-1 truncate text-sm text-muted-foreground">
                      {[customer.phone, customer.email].filter(Boolean).join(" · ") ||
                        t("biz.noContactDetails")}
                    </p>
                  </div>
                  <div className="sm:text-right">
                    <p
                      className={
                        customer.outstandingBalance > 0
                          ? "font-bold text-amber-600 dark:text-amber-400"
                          : "font-semibold text-foreground"
                      }
                    >
                      {businessMoney(customer.outstandingBalance, customer.currency)}
                    </p>
                    <p className="mt-1 text-xs text-muted-foreground">
                      {customer.outstandingBalance > 0
                        ? t("customers.outstandingSales", { count: customer.salesCount })
                        : t("customers.settledSales", { count: customer.salesCount })}
                    </p>
                  </div>
                  <div className="flex items-center gap-1 sm:justify-end">
                    {customer.outstandingBalance > 0 && canManageRecords && (
                      <Button
                        variant="outline"
                        size="sm"
                        className="h-8 gap-1 border-emerald-300/80 bg-emerald-50 px-2.5 text-xs font-medium text-emerald-800 hover:bg-emerald-100 hover:text-emerald-900 dark:border-emerald-800 dark:bg-emerald-950/40 dark:text-emerald-300 dark:hover:bg-emerald-900/60"
                        onClick={() => openQuickRepay(customer)}
                        aria-label={`${t("customers.collectBtn")} ${customer.name}`}
                      >
                        <WalletCards size={14} className="text-emerald-600 dark:text-emerald-400" />
                        <span>{t("customers.collectBtn")}</span>
                      </Button>
                    )}
                    {canManageRecords && <Button variant="ghost" size="icon" aria-label={`${t("common.edit")} ${customer.name}`} onClick={() => openEdit(customer)}><Pencil size={16} /></Button>}
                    {canManageRecords && <Button variant="ghost" size="icon" className="text-muted-foreground hover:bg-destructive/10 hover:text-destructive" aria-label={`${t("common.delete")} ${customer.name}`} onClick={() => setDeletingCustomer(customer)}><Trash2 size={16} /></Button>}
                    <Button variant="ghost" size="icon" asChild>
                      <Link
                        aria-label={`${t("common.view")} ${customer.name}`}
                        to={`/customers/${customer.id}`}
                      >
                        <ArrowRight size={16} />
                      </Link>
                    </Button>
                  </div>
                </div>
              ))}
            </div>
            <PaginationBar
              currentPage={page}
              totalItems={totalCount}
              pageSize={pageSize}
              onPageChange={setPage}
            />
          </div>
        )}
      </div>

      <Dialog open={dialogOpen} onOpenChange={setDialogOpen}>
        <DialogContent className="sm:max-w-lg">
          <DialogHeader>
            <span className="notebook-label w-fit">{t("customers.cardLabel")}</span>
            <DialogTitle className="mt-2">
              {editing ? t("customers.editCustomer") : t("customers.addBtn")}
            </DialogTitle>
            <DialogDescription>
              {t("customers.dialogDesc")}
            </DialogDescription>
          </DialogHeader>

          <form onSubmit={submit} className="space-y-4">
            <div className="space-y-2">
              <Label htmlFor="customer-name">{t("customers.name")} *</Label>
              <Input
                id="customer-name"
                autoFocus
                required
                value={form.name}
                onChange={(e) => setForm({ ...form, name: e.target.value })}
                placeholder={t("customers.namePlaceholder")}
              />
            </div>

            {editing && (
              <label className="flex cursor-pointer items-center gap-3 rounded-xl border p-3 text-sm hover:bg-muted/40">
                <input
                  type="checkbox"
                  checked={form.status === "Active"}
                  onChange={(e) => setForm({ ...form, status: e.target.checked ? "Active" : "Archived" })}
                  className="h-4 w-4 rounded border-input text-primary accent-primary cursor-pointer focus:ring-2 focus:ring-ring focus:ring-offset-2"
                />
                {t("customers.activeForSales")}
              </label>
            )}
            <div className="grid gap-4 sm:grid-cols-2">
              <div className="space-y-2">
                <Label htmlFor="customer-phone">{t("common.phone")}</Label>
                <Input
                  id="customer-phone"
                  value={form.phone}
                  onChange={(e) => setForm({ ...form, phone: e.target.value })}
                  placeholder="0901234567"
                />
              </div>
              <div className="space-y-2">
                <Label htmlFor="customer-email">Email</Label>
                <Input
                  id="customer-email"
                  type="email"
                  value={form.email}
                  onChange={(e) => setForm({ ...form, email: e.target.value })}
                  placeholder="customer@example.com"
                />
              </div>
            </div>
            <div className="space-y-2">
              <Label htmlFor="customer-address">{t("common.address")}</Label>
              <Input
                id="customer-address"
                value={form.address}
                onChange={(e) => setForm({ ...form, address: e.target.value })}
                placeholder={t("customers.addressPlaceholder")}
              />
            </div>
            <div className="space-y-2">
              <Label htmlFor="customer-notes">{t("common.notes")}</Label>
              <Textarea
                id="customer-notes"
                value={form.notes}
                onChange={(e) => setForm({ ...form, notes: e.target.value })}
                placeholder={t("customers.notesPlaceholder")}
              />
            </div>

            {formError && (
              <div role="alert" className="rounded-xl border border-destructive/30 bg-destructive/10 px-3.5 py-2.5 text-sm font-medium text-destructive">
                {formError}
              </div>
            )}

            <DialogFooter>
              <Button type="button" variant="outline" onClick={() => setDialogOpen(false)}>
                {t("common.cancel")}
              </Button>
              <Button disabled={save.isPending}>
                {save.isPending ? t("common.saving") : t("customers.saveBtn")}
              </Button>
            </DialogFooter>
          </form>
        </DialogContent>
      </Dialog>
      <SafeDeleteDialog
        open={!!deletingCustomer}
        onOpenChange={(open) => !open && setDeletingCustomer(null)}
        recordType={t("customers.recordType")}
        recordName={deletingCustomer?.name ?? ""}
        historyAware
        isPending={remove.isPending}
        onConfirm={() => deletingCustomer && remove.mutate(deletingCustomer)}
      />
      {/* Quick Debt Repay Dialog */}
      <Dialog open={!!quickRepayCustomer} onOpenChange={(open) => !open && setQuickRepayCustomer(null)}>
        <DialogContent className="sm:max-w-md">
          <DialogHeader>
            <span className="notebook-label w-fit">{t("customers.quickRepayLabel")}</span>
            <DialogTitle className="mt-1">
              {t("customers.quickRepayTitle", { name: quickRepayCustomer?.name ?? "" })}
            </DialogTitle>
            <DialogDescription>
              {t("customers.quickRepayDesc")}
            </DialogDescription>
          </DialogHeader>

          {quickRepayCustomer && (
            <form
              onSubmit={(e) => {
                e.preventDefault();
                quickRepayMutation.mutate();
              }}
              className="space-y-4"
            >
              <div className="rounded-lg border border-amber-200/80 bg-amber-50/60 p-3.5 dark:border-amber-900/40 dark:bg-amber-950/20">
                <p className="text-xs font-medium uppercase tracking-wide text-amber-700 dark:text-amber-300">
                  {t("customers.currentOutstanding")}
                </p>
                <p className="mt-1 text-2xl font-bold tracking-tight text-amber-800 dark:text-amber-200">
                  {businessMoney(quickRepayCustomer.outstandingBalance, quickRepayCustomer.currency)}
                </p>
              </div>

              <div className="space-y-2">
                <div className="flex items-center justify-between">
                  <Label htmlFor="quick-repay-amount">{t("customers.paymentAmountLabel")} *</Label>
                  <Button
                    type="button"
                    variant="ghost"
                    size="sm"
                    className="h-6 px-2 text-xs text-primary"
                    onClick={() => setRepayAmount(quickRepayCustomer.outstandingBalance)}
                  >
                    {t("customers.payFullBtn")}
                  </Button>
                </div>
                <CurrencyInput
                  id="quick-repay-amount"
                  currency={quickRepayCustomer.currency}
                  min={1}
                  max={quickRepayCustomer.outstandingBalance}
                  value={repayAmount}
                  onValueChange={setRepayAmount}
                  required
                  autoFocus
                />
                {repayAmount > quickRepayCustomer.outstandingBalance && (
                  <p role="alert" className="text-xs font-medium text-destructive">
                    {t("supplierPay.exceedError", { max: businessMoney(quickRepayCustomer.outstandingBalance, quickRepayCustomer.currency) })}
                  </p>
                )}
              </div>

              <div className="space-y-2">
                <Label htmlFor="quick-repay-method">{t("customers.repayMethodLabel")}</Label>
                <Select value={repayMethod} onValueChange={setRepayMethod}>
                  <SelectTrigger id="quick-repay-method">
                    <SelectValue />
                  </SelectTrigger>
                  <SelectContent>
                    <SelectItem value="Cash">{t("biz.methodCash")}</SelectItem>
                    <SelectItem value="Bank transfer">{t("biz.methodTransfer")}</SelectItem>
                    <SelectItem value="Card">{t("biz.methodCard")}</SelectItem>
                    <SelectItem value="Other">{t("biz.methodOther")}</SelectItem>
                  </SelectContent>
                </Select>
              </div>

              <div className="space-y-2">
                <Label htmlFor="quick-repay-notes">{t("customers.repayNoteLabel")}</Label>
                <Input
                  id="quick-repay-notes"
                  value={repayNotes}
                  onChange={(e) => setRepayNotes(e.target.value)}
                  placeholder={t("customers.repayNotePlaceholder")}
                />
              </div>

              <DialogFooter className="pt-2">
                <Button type="button" variant="outline" onClick={() => setQuickRepayCustomer(null)}>
                  {t("common.cancel")}
                </Button>
                <Button
                  disabled={quickRepayMutation.isPending || repayAmount <= 0 || repayAmount > quickRepayCustomer.outstandingBalance}
                  className="bg-emerald-600 text-white hover:bg-emerald-700 dark:bg-emerald-700 dark:hover:bg-emerald-600"
                >
                  {quickRepayMutation.isPending
                    ? t("biz.recording")
                    : t("customers.confirmCollectBtn")}
                </Button>
              </DialogFooter>
            </form>
          )}
        </DialogContent>
      </Dialog>
    </DashboardLayout>
  );
}
