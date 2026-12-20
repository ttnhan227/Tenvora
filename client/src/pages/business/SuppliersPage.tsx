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
  const { isVietnamese, t } = useLanguage();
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
      toast.success(editing ? (isVietnamese ? "Đã cập nhật nhà cung cấp" : "Supplier updated") : (isVietnamese ? "Đã thêm nhà cung cấp" : "Supplier added"));
      if (!editing && returnTo?.startsWith("/") && !returnTo.startsWith("//")) navigate(returnTo);
    },
    onError: (e) => {
      const info = (e as { response?: { status?: number; data?: { code?: string } } });
      if (info?.response?.status === 409 || info?.response?.data?.code === "concurrency_conflict") {
        queryClient.invalidateQueries({ queryKey: queryKeys.suppliers });
        queryClient.invalidateQueries({ queryKey: queryKeys.suppliersPaged });
      }
      const msg = apiError(e, isVietnamese ? "Không thể lưu nhà cung cấp." : "Could not save the supplier.");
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
      toast.success(result.deletedPermanently
        ? isVietnamese ? "Đã xoá nhà cung cấp" : "Supplier deleted"
        : isVietnamese ? "Đã lưu trữ nhà cung cấp để bảo toàn lịch sử giao dịch" : "Supplier archived to preserve transaction history");
    },
    onError: (error) => toast.error(apiError(error, isVietnamese ? "Không thể xoá nhà cung cấp." : "Could not delete the supplier.")),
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
          { header: isVietnamese ? "Tên nhà cung cấp" : "Supplier Name", accessor: (s) => s.name },
          { header: isVietnamese ? "Số điện thoại" : "Phone", accessor: (s) => s.phone ?? "" },
          { header: "Email", accessor: (s) => s.email ?? "" },
          { header: isVietnamese ? "Địa chỉ" : "Address", accessor: (s) => s.address ?? "" },
          { header: isVietnamese ? "Tổng tiền mua" : "Total Purchases", accessor: (s) => s.totalPurchases },
          { header: isVietnamese ? "Đã thanh toán" : "Total Paid", accessor: (s) => s.totalPaid },
          { header: isVietnamese ? "Còn nợ" : "Outstanding Balance", accessor: (s) => s.outstandingBalance },
        ],
        allSuppliers
      );
    } catch (err) {
      toast.error(apiError(err, isVietnamese ? "Không thể xuất CSV." : "Could not export CSV."));
    } finally {
      setExportingCsv(false);
    }
  };

  return (
    <DashboardLayout>
      <div className="space-y-6">
        <PageHeader
          eyebrow={isVietnamese ? "Người bạn nhập hàng" : "People you buy from"}
          title={t("nav.suppliers")}
          description={
            isVietnamese
              ? "Quản lý thông tin liên hệ, lần nhập hàng, thanh toán và số tiền còn nợ."
              : "Keep contact details, purchases, payments, and what you still owe in one place."
          }
          actions={
            <div className="flex flex-wrap gap-2">
              {canManageRecords && <Button asChild variant="outline" className="gap-2"><Link to="/imports?type=suppliers"><FileUp className="h-4 w-4" />{isVietnamese ? "Nhập danh sách" : "Import list"}</Link></Button>}
              {suppliers.length > 0 && (
                <Button variant="outline" onClick={handleExportCsv} disabled={exportingCsv} className="gap-2">
                  <Download className="h-4 w-4" />
                  {exportingCsv ? (isVietnamese ? "Đang xuất..." : "Exporting...") : (isVietnamese ? "Xuất CSV" : "Export CSV")}
                </Button>
              )}
              {canManageRecords && <Button onClick={create} className="gap-2">
                <Plus className="h-4 w-4" />
                {isVietnamese ? "Thêm nhà cung cấp" : "Add supplier"}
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
              placeholder={isVietnamese ? "Tìm tên, điện thoại hoặc email" : "Search name, phone, or email"}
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
              {isVietnamese ? "Đang giao dịch" : "Active"}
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
              {isVietnamese ? "Đã lưu trữ" : "Archived"}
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
              {isVietnamese ? "Tất cả" : "All"}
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
          <LoadingState label={isVietnamese ? "Đang mở danh sách nhà cung cấp…" : "Opening your supplier list…"} />
        ) : isError ? (
          <QueryErrorState error={error} onRetry={() => { void refetch(); }} retrying={isFetching} />
        ) : suppliers.length === 0 ? (
          <EmptyState icon={Truck} title={search ? (isVietnamese ? "Không tìm thấy nhà cung cấp phù hợp" : "No suppliers match that search") : (isVietnamese ? "Chưa có nhà cung cấp" : "No suppliers yet")} description={search ? (isVietnamese ? "Hãy thử tên, số điện thoại hoặc email khác." : "Try a name, phone number, or email address.") : (isVietnamese ? "Thêm người hoặc doanh nghiệp bạn nhập hàng. Số dư sẽ tự cập nhật theo các lần nhập hàng và thanh toán." : "Add the people and businesses you buy from. Their balance will update automatically when you record purchases and payments.")} action={!search && canManageRecords && <Button onClick={create}>{isVietnamese ? "Thêm nhà cung cấp đầu tiên" : "Add first supplier"}</Button>} />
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
                        <p className="text-[10px] font-bold uppercase tracking-[0.16em] text-muted-foreground">{isVietnamese ? "Đối tác cung ứng" : "Supply partner"}</p>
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
                        {s.status === "Archived" && <span className="rounded-full bg-amber-500/15 px-2 py-0.5 text-[10px] font-bold text-amber-700 dark:text-amber-400">{isVietnamese ? "Đã lưu trữ" : "Archived"}</span>}
                      <p className="text-sm text-muted-foreground">
                        {[s.phone, s.email].filter(Boolean).join(" · ") ||
                          (isVietnamese ? "Chưa có thông tin liên hệ" : "No contact details")}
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
                          {isVietnamese ? `${s.purchaseCount} lần nhập hàng` : `${s.purchaseCount} purchases`}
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
                            title={isVietnamese ? "Nhập hàng từ NCC này" : "Create purchase order"}
                          >
                            <Link to={`/purchases?create=1&supplier=${s.id}`}>
                              <Plus className="h-3.5 w-3.5" />
                              {isVietnamese ? "Nhập hàng" : "Purchase"}
                            </Link>
                          </Button>
                        )}
                        {canManageRecords && <Button variant="ghost" size="icon" aria-label={`${isVietnamese ? "Sửa" : "Edit"} ${s.name}`} onClick={() => edit(s)}><Pencil size={16} /></Button>}
                        {canManageRecords && <Button variant="ghost" size="icon" className="text-muted-foreground hover:bg-destructive/10 hover:text-destructive" aria-label={`${isVietnamese ? "Xoá" : "Delete"} ${s.name}`} onClick={() => setDeletingSupplier(s)}><Trash2 size={16} /></Button>}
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
              {editing ? (isVietnamese ? "Sửa nhà cung cấp" : "Edit supplier") : (isVietnamese ? "Thêm nhà cung cấp" : "Add supplier")}
            </DialogTitle>
            <DialogDescription>{isVietnamese ? "Lưu thông tin liên hệ và số dư nhập hàng của nhà cung cấp." : "Keep supplier contact details and purchase balances together."}</DialogDescription>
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
              <Label htmlFor="supplier-name">{isVietnamese ? "Tên" : "Name"} *</Label>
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
                {isVietnamese ? "Đang giao dịch (có sẵn cho lần nhập hàng mới)" : "Active and available for new purchases"}
              </label>
            )}
            <div className="grid gap-4 sm:grid-cols-2">
              <div className="space-y-2">
                <Label htmlFor="supplier-phone">{isVietnamese ? "Điện thoại" : "Phone"}</Label>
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
              <Label htmlFor="supplier-address">{isVietnamese ? "Địa chỉ" : "Address"}</Label>
              <Input
                id="supplier-address"
                value={form.address}
                onChange={(e) => setForm({ ...form, address: e.target.value })}
              />
            </div>
            <div className="space-y-2">
              <Label htmlFor="supplier-notes">{isVietnamese ? "Ghi chú" : "Notes"}</Label>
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
                {save.isPending ? t("common.saving") : (isVietnamese ? "Lưu nhà cung cấp" : "Save supplier")}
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
        recordType={isVietnamese ? "nhà cung cấp" : "supplier"}
        recordName={deletingSupplier?.name ?? ""}
        historyAware
        isPending={remove.isPending}
        onConfirm={() => deletingSupplier && remove.mutate(deletingSupplier)}
      />
    </DashboardLayout>
  );
}
