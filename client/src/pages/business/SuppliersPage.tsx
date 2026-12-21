import { FormEvent, useState } from "react";
import { Link, useNavigate, useSearchParams } from "react-router-dom";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Download, FileUp, Pencil, Plus, Search, Trash2, Truck, WalletCards } from "lucide-react";
import { toast } from "sonner";
import { QueryErrorState } from "@/components/business/QueryErrorState";
import { DashboardLayout } from "@/components/DashboardLayout";
import { EmptyState, LoadingState, PageHeader } from "@/components/business/BusinessUI";
import { PaginationBar } from "@/components/business/PaginationBar";
import { SafeDeleteDialog } from "@/components/business/SafeDeleteDialog";
import { SupplierPaymentModal } from "@/components/business/SupplierPaymentModal";
import { Button } from "@/components/ui/button";
import { exportToCsv } from "@/lib/csvExport";
import { useDebouncedValue } from "@/hooks/useDebouncedValue";
import { queryKeys } from "@/lib/queryKeys";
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
import { useLanguage } from "@/contexts/LanguageContext";
import { useBusinessPermissions } from "@/hooks/useBusinessPermissions";
import {
  apiError,
  businessMoney,
  businessService,
  Supplier,
} from "@/services/businessService";

const empty = {
  name: "",
  phone: "",
  email: "",
  address: "",
  notes: "",
  status: "Active",
  paymentTermsDays: undefined as number | undefined,
};

export default function SuppliersPage() {
  const { t } = useLanguage();
  const { canManageRecords } = useBusinessPermissions();
  const queryClient = useQueryClient();
  const navigate = useNavigate();
  const [params] = useSearchParams();
  const returnTo = params.get("returnTo");
  const [search, setSearch] = useState("");
  const debouncedSearch = useDebouncedValue(search, 300);
  const [exportingCsv, setExportingCsv] = useState(false);
  const [page, setPage] = useState(1);
  const pageSize = 20;
  const [statusFilter, setStatusFilter] = useState<"Active" | "Archived" | "all">("Active");
  const [onlyWithBalance, setOnlyWithBalance] = useState(params.get("debt") === "has_debt");

  const [open, setOpen] = useState(params.get("create") === "1");
  const [editing, setEditing] = useState<Supplier | null>(null);
  const [deletingSupplier, setDeletingSupplier] = useState<Supplier | null>(null);
  const [payingSupplier, setPayingSupplier] = useState<Supplier | null>(null);
  const [form, setForm] = useState(empty);
  const [formError, setFormError] = useState<string | null>(null);

  const { data: pagedData, isLoading, isError, error, refetch, isFetching } = useQuery({
    queryKey: ["suppliers-paged", debouncedSearch, statusFilter, onlyWithBalance, page],
    queryFn: () =>
      onlyWithBalance
        ? businessService.getSuppliersPaged(
            debouncedSearch,
            statusFilter === "all" ? "" : statusFilter,
            page,
            pageSize,
            true,
            "balance_desc",
          )
        : businessService.getSuppliersPaged(
            debouncedSearch,
            statusFilter === "all" ? "" : statusFilter,
            page,
            pageSize,
          ),
  });
  const suppliers = pagedData?.items ?? [];
  const totalCount = pagedData?.totalCount ?? 0;
  const totalOutstanding = pagedData?.totalOutstanding;
  const displayCurrency = suppliers[0]?.currency ?? "VND";

  const sanitizeOptional = (value?: string | null) => {
    const trimmed = value?.trim();
    return trimmed ? trimmed : undefined;
  };

  const buildSupplierPayload = () => ({
    name: form.name.trim(),
    phone: sanitizeOptional(form.phone),
    email: sanitizeOptional(form.email),
    address: sanitizeOptional(form.address),
    notes: sanitizeOptional(form.notes),
    status: form.status,
    paymentTermsDays: form.paymentTermsDays,
  });

  const save = useMutation({
    mutationFn: () => {
      const payload = buildSupplierPayload();
      return editing
        ? businessService.updateSupplier(editing.id, { ...payload, expectedUpdatedAtUtc: editing.updatedAt })
        : businessService.createSupplier(payload);
    },
    onSuccess: () => {
      setFormError(null);
      queryClient.invalidateQueries({ queryKey: queryKeys.suppliers });
      queryClient.invalidateQueries({ queryKey: queryKeys.suppliersPaged });
      queryClient.invalidateQueries({ queryKey: queryKeys.dashboard() });
      setOpen(false);
      toast.success(editing ? t("suppliers.toastUpdated") : t("suppliers.toastAdded"));
      if (!editing && returnTo?.startsWith("/") && !returnTo.startsWith("//")) navigate(returnTo);
    },
    onError: (e) => {
      const info = (e as { response?: { status?: number; data?: { code?: string } } });
      if (info?.response?.status === 409 || info?.response?.data?.code === "concurrency_conflict") {
        queryClient.invalidateQueries({ queryKey: queryKeys.suppliers });
        queryClient.invalidateQueries({ queryKey: queryKeys.suppliersPaged });
      }
      const msg = apiError(e, t("suppliers.toastSaveError"));
      setFormError(msg);
      toast.error(msg);
    },
  });

  const remove = useMutation({
    mutationFn: (supplier: Supplier) => businessService.deleteSupplier(supplier.id),
    onSuccess: (result) => {
      queryClient.invalidateQueries({ queryKey: queryKeys.suppliers });
      queryClient.invalidateQueries({ queryKey: queryKeys.suppliersPaged });
      queryClient.invalidateQueries({ queryKey: queryKeys.dashboard() });
      setDeletingSupplier(null);
      toast.success(result.deletedPermanently ? t("suppliers.toastDeleted") : t("suppliers.toastArchived"));
    },
    onError: (error) => toast.error(apiError(error, t("suppliers.toastDeleteError"))),
  });
  const edit = (s: Supplier) => {
    setEditing(s);
    setForm({
      name: s.name,
      phone: s.phone ?? "",
      email: s.email ?? "",
      address: s.address ?? "",
      notes: s.notes ?? "",
      status: s.status,
      paymentTermsDays: s.paymentTermsDays,
    });
    setFormError(null);
    setOpen(true);
  };
  const create = () => {
    setEditing(null);
    setForm(empty);
    setFormError(null);
    setOpen(true);
  };

  const handleExportCsv = async () => {
    if (exportingCsv || suppliers.length === 0) return;
    setExportingCsv(true);
    try {
      const status = statusFilter === "all" ? "" : statusFilter;
      const allSuppliers = (
        onlyWithBalance
          ? await businessService.getSuppliersPaged(debouncedSearch, status, 1, 5000, true, "balance_desc")
          : await businessService.getSuppliersPaged(debouncedSearch, status, 1, 5000)
      ).items;
      if (allSuppliers.length === 0) return;
      exportToCsv(
        `suppliers-${new Date().toISOString().split("T")[0]}`,
        [
          { header: t("suppliers.name"), accessor: (s) => s.name },
          { header: t("reportGen.colPhone"), accessor: (s) => s.phone ?? "" },
          { header: "Email", accessor: (s) => s.email ?? "" },
          { header: t("common.address"), accessor: (s) => s.address ?? "" },
          { header: t("customers.csvTotalSales"), accessor: (s) => s.totalPurchases },
          { header: t("customers.csvTotalPaid"), accessor: (s) => s.totalPaid },
          { header: t("reportGen.colOutstandingBalance"), accessor: (s) => s.outstandingBalance },
        ],
        allSuppliers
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
          eyebrow={t("suppliers.eyebrow")}
          title={t("nav.suppliers")}
          description={t("suppliers.pageDesc")}
          actions={
            <div className="flex flex-wrap gap-2">
              {canManageRecords && <Button asChild variant="outline" className="gap-2"><Link to="/imports?type=suppliers"><FileUp className="h-4 w-4" />{t("biz.importList")}</Link></Button>}
              {suppliers.length > 0 && (
                <Button variant="outline" onClick={handleExportCsv} disabled={exportingCsv} className="gap-2">
                  <Download className="h-4 w-4" />
                  {exportingCsv ? t("biz.exporting") : t("biz.exportCsv")}
                </Button>
              )}
              {canManageRecords && <Button onClick={create} className="gap-2">
                <Plus className="h-4 w-4" />
                {t("suppliers.addBtn")}
              </Button>}
            </div>
          }
        />
        <div className="flex flex-col gap-3 sm:flex-row sm:items-center">
          <div className="relative max-w-xl flex-1">
            <Search className="absolute left-3 top-1/2 h-4 w-4 -translate-y-1/2 text-muted-foreground" />
            <Input
              className="pl-9"
              value={search}
              onChange={(e) => {
                setSearch(e.target.value);
                setPage(1);
              }}
              placeholder={t("biz.searchContactShort")}
            />
          </div>

          <div className="flex flex-wrap items-center gap-2">
            <button
              type="button"
              onClick={() => {
                setOnlyWithBalance((prev) => !prev);
                setPage(1);
              }}
              aria-pressed={onlyWithBalance}
              className={`rounded-lg border px-3 py-1.5 text-xs font-semibold transition-colors ${
                onlyWithBalance
                  ? "border-amber-500/40 bg-amber-500/15 text-amber-800 dark:text-amber-200"
                  : "bg-muted/30 text-muted-foreground hover:text-foreground"
              }`}
            >
              {t("supplier.withBalanceFilter")}
            </button>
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
          </div>
        </div>
        {typeof totalOutstanding === "number" && (
          <div className="paper-card flex flex-wrap items-center justify-between gap-3 px-4 py-3">
            <span className="text-xs font-semibold uppercase tracking-[0.14em] text-muted-foreground">
              {t("supplier.totalPayables")}
            </span>
            <strong
              className={`text-lg font-bold tabular-nums ${
                totalOutstanding > 0 ? "text-amber-700 dark:text-amber-300" : "text-foreground"
              }`}
            >
              {businessMoney(totalOutstanding, displayCurrency)}
            </strong>
          </div>
        )}
        {isLoading ? (
          <LoadingState label={t("suppliers.loading")} />
        ) : isError ? (
          <QueryErrorState error={error} onRetry={() => { void refetch(); }} retrying={isFetching} />
        ) : suppliers.length === 0 ? (
          <EmptyState icon={Truck} title={search ? t("suppliers.emptySearchTitle") : t("suppliers.emptyTitleNew")} description={search ? t("suppliers.emptySearchDesc") : t("suppliers.emptyDescNew")} action={!search && canManageRecords && <Button onClick={create}>{t("suppliers.addFirst")}</Button>} />
        ) : (
          <div className="space-y-4">
            <div className="grid gap-4 md:grid-cols-2 xl:grid-cols-3">
                {suppliers.map((s) => (
                  <article
                    key={s.id}
                    className={`paper-card group relative flex min-h-52 flex-col overflow-hidden p-5 transition-all hover:-translate-y-0.5 hover:border-primary/25 hover:shadow-md ${s.status === "Archived" ? "opacity-60" : ""}`}
                  >
                    <div className="absolute inset-x-0 top-0 h-1 bg-linear-to-r from-sky-500/70 via-primary/50 to-transparent" />
                    <div className="flex items-start justify-between gap-3">
                      <div className="min-w-0">
                        <p className="text-[10px] font-bold uppercase tracking-[0.16em] text-muted-foreground">{t("suppliers.supplyPartner")}</p>
                        <Link
                          to={`/suppliers/${s.id}`}
                          className="mt-2 block truncate text-lg font-bold hover:text-primary hover:underline focus-visible:outline-none focus-visible:underline"
                        >
                          {s.name}
                        </Link>
                      </div>
                      <span className="flex h-10 w-10 shrink-0 items-center justify-center rounded-xl bg-sky-500/10 text-sky-700 dark:text-sky-300"><Truck size={18} /></span>
                    </div>
                    <div className="mt-4 flex flex-wrap items-center gap-2">
                        {s.status === "Archived" && <span className="rounded-full bg-amber-500/15 px-2 py-0.5 text-[10px] font-bold text-amber-700 dark:text-amber-400">{t("common.archived")}</span>}
                      <p className="text-sm text-muted-foreground">
                        {[s.phone, s.email].filter(Boolean).join(" · ") ||
                          t("biz.noContactDetails")}
                      </p>
                    </div>
                    <div className="mt-auto flex items-end justify-between gap-4 border-t pt-4">
                      <div>
                        <p className="text-[10px] font-bold uppercase tracking-[0.14em] text-muted-foreground">{t("supplier.weOwe")}</p>
                      <p
                          className={`mt-1 text-xl font-bold tabular-nums ${
                          s.outstandingBalance > 0
                              ? "text-amber-700 dark:text-amber-300"
                              : "text-foreground"
                          }`}
                      >
                        {businessMoney(s.outstandingBalance, s.currency)}
                      </p>
                      <p className="mt-1 text-xs text-muted-foreground">
                          {t("suppliers.purchaseCount", { count: s.purchaseCount })}
                      </p>
                      </div>
                      <div className="flex flex-wrap items-center justify-end gap-1.5">
                        {canManageRecords && s.outstandingBalance > 0 && s.status !== "Archived" && (
                          <Button
                            size="sm"
                            onClick={() => setPayingSupplier(s)}
                            className="h-8 gap-1 text-xs font-semibold"
                          >
                            <WalletCards className="h-3.5 w-3.5" />
                            {t("supplier.paySupplier")}
                          </Button>
                        )}
                        {canManageRecords && (
                          <Button
                            variant="outline"
                            size="sm"
                            asChild
                            className="h-8 gap-1 text-xs font-semibold"
                            title={t("suppliers.createOrderTitle")}
                          >
                            <Link to={`/purchases?create=1&supplier=${s.id}`}>
                              <Plus className="h-3.5 w-3.5" />
                              {t("suppliers.purchaseBtn")}
                            </Link>
                          </Button>
                        )}
                        {canManageRecords && <Button variant="ghost" size="icon" aria-label={`${t("common.edit")} ${s.name}`} onClick={() => edit(s)}><Pencil size={16} /></Button>}
                        {canManageRecords && <Button variant="ghost" size="icon" className="text-muted-foreground hover:bg-destructive/10 hover:text-destructive" aria-label={`${t("common.delete")} ${s.name}`} onClick={() => setDeletingSupplier(s)}><Trash2 size={16} /></Button>}
                      </div>
                    </div>
                  </article>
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
      <Dialog open={open} onOpenChange={setOpen}>
        <DialogContent className="sm:max-w-lg">
          <DialogHeader>
            <DialogTitle>
              {editing ? t("suppliers.editTitle") : t("suppliers.addBtn")}
            </DialogTitle>
            <DialogDescription>{t("suppliers.dialogDesc")}</DialogDescription>
          </DialogHeader>
          <form
            className="space-y-4"
            onSubmit={(e: FormEvent) => {
              e.preventDefault();
              setFormError(null);
              save.mutate();
            }}
          >
            <div className="space-y-2">
              <Label htmlFor="supplier-name">{t("Name")} *</Label>
              <Input
                id="supplier-name"
                required
                autoFocus
                value={form.name}
                onChange={(e) => setForm({ ...form, name: e.target.value })}
              />
            </div>
            {editing && (
              <label className="flex cursor-pointer items-center gap-3 rounded-xl border p-3 text-sm hover:bg-muted/40">
                <input type="checkbox" checked={form.status === "Active"} onChange={(e) => setForm({ ...form, status: e.target.checked ? "Active" : "Archived" })} />
                {t("suppliers.activeForPurchases")}
              </label>
            )}
            <div className="grid gap-4 sm:grid-cols-2">
              <div className="space-y-2">
                <Label htmlFor="supplier-phone">{t("common.phone")}</Label>
                <Input
                  id="supplier-phone"
                  value={form.phone}
                  onChange={(e) => setForm({ ...form, phone: e.target.value })}
                />
              </div>
              <div className="space-y-2">
                <Label htmlFor="supplier-email">Email</Label>
                <Input
                  id="supplier-email"
                  type="email"
                  value={form.email}
                  onChange={(e) => setForm({ ...form, email: e.target.value })}
                />
              </div>
            </div>
            <div className="space-y-2">
              <Label htmlFor="supplier-address">{t("common.address")}</Label>
              <Input
                id="supplier-address"
                value={form.address}
                onChange={(e) => setForm({ ...form, address: e.target.value })}
              />
            </div>
            <div className="space-y-2">
              <Label htmlFor="supplier-notes">{t("common.notes")}</Label>
              <Textarea
                id="supplier-notes"
                value={form.notes}
                onChange={(e) => setForm({ ...form, notes: e.target.value })}
              />
            </div>
            {formError && (
              <div role="alert" className="rounded-xl border border-destructive/30 bg-destructive/10 px-3.5 py-2.5 text-sm font-medium text-destructive">
                {formError}
              </div>
            )}
            <DialogFooter>
              <Button
                type="button"
                variant="outline"
                onClick={() => setOpen(false)}
              >
                {t("common.cancel")}
              </Button>
              <Button disabled={save.isPending}>
                {save.isPending ? t("common.saving") : t("suppliers.saveBtn")}
              </Button>
            </DialogFooter>
          </form>
        </DialogContent>
      </Dialog>
      <SupplierPaymentModal
        open={!!payingSupplier}
        onOpenChange={(nextOpen) => !nextOpen && setPayingSupplier(null)}
        supplierId={payingSupplier?.id}
        supplierName={payingSupplier?.name}
        initialAmount={payingSupplier?.outstandingBalance ?? 0}
        maxAmount={payingSupplier?.outstandingBalance}
        currency={payingSupplier?.currency ?? "VND"}
      />
      <SafeDeleteDialog
        open={!!deletingSupplier}
        onOpenChange={(open) => !open && setDeletingSupplier(null)}
        recordType={t("suppliers.recordType")}
        recordName={deletingSupplier?.name ?? ""}
        historyAware
        isPending={remove.isPending}
        onConfirm={() => deletingSupplier && remove.mutate(deletingSupplier)}
      />
    </DashboardLayout>
  );
}
