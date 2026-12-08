import { FormEvent, useEffect, useMemo, useState } from "react";
import { Link, useNavigate, useSearchParams } from "react-router-dom";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Archive, ArrowRight, CheckSquare, Download, FileUp, Filter, Pencil, Plus, Search, Square, Trash2, Users, WalletCards } from "lucide-react";
import { toast } from "sonner";
import { QueryErrorState } from "@/components/business/QueryErrorState";
import { DashboardLayout } from "@/components/DashboardLayout";
import { EmptyState, LoadingState, PageHeader } from "@/components/business/BusinessUI";
import { PaginationBar } from "@/components/business/PaginationBar";
import { SafeDeleteDialog } from "@/components/business/SafeDeleteDialog";
import { FloatingActionBar } from "@/components/business/FloatingActionBar";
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
  const { isVietnamese, t } = useLanguage();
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
    queryKey: ["business-customers-paged", search, statusFilter, debtFilter, page],
    queryFn: async () => {
      const status = statusFilter === "all" ? "" : statusFilter;
      const hasBalance = debtFilter === "has_debt" ? true : debtFilter === "zero_balance" ? false : undefined;
      const sort = debtFilter === "has_debt" ? "balance_desc" : undefined;
      if (hasBalance === undefined && sort === undefined) {
        return businessService.getCustomersPaged(search, status, page, pageSize);
      }
      return businessService.getCustomersPaged(search, status, page, pageSize, hasBalance, sort);
    },
  });

  const rawCustomers = useMemo(() => pagedData?.items ?? [], [pagedData?.items]);
  const totalCount = pagedData?.totalCount ?? 0;

  const filteredCustomers = rawCustomers;

  const [selectedIds, setSelectedIds] = useState<string[]>([]);
  const [bulkArchiving, setBulkArchiving] = useState(false);

  const allPageIds = useMemo(() => filteredCustomers.map((c) => c.id), [filteredCustomers]);
  const isAllSelected = allPageIds.length > 0 && allPageIds.every((id) => selectedIds.includes(id));

  const toggleSelectAll = () => {
    if (isAllSelected) {
      setSelectedIds((prev) => prev.filter((id) => !allPageIds.includes(id)));
    } else {
      setSelectedIds((prev) => Array.from(new Set([...prev, ...allPageIds])));
    }
  };

  const toggleSelectOne = (id: string) => {
    setSelectedIds((prev) =>
      prev.includes(id) ? prev.filter((x) => x !== id) : [...prev, id]
    );
  };

  const bulkArchiveMutation = useMutation({
    mutationFn: async () => {
      for (const id of selectedIds) {
        const cust = filteredCustomers.find((c) => c.id === id);
        if (cust) {
          await businessService.updateCustomer(id, {
            name: cust.name,
            phone: cust.phone,
            email: cust.email,
            address: cust.address,
            notes: cust.notes,
            status: "Archived",
          });
        }
      }
    },
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: ["business-customers"] });
      queryClient.invalidateQueries({ queryKey: ["business-customers-paged"] });
      toast.success(
        isVietnamese
          ? `Đã lưu trữ ${selectedIds.length} khách hàng.`
          : `Archived ${selectedIds.length} customers.`
      );
      setSelectedIds([]);
      setBulkArchiving(false);
    },
    onError: (e) => toast.error(apiError(e, t("Could not archive selected customers."))),
  });

  const handleBulkExport = () => {
    const selectedCustomers = filteredCustomers.filter((c) => selectedIds.includes(c.id));
    if (selectedCustomers.length === 0) return;
    exportToCsv(
      `customers-selected-${new Date().toISOString().split("T")[0]}`,
      [
        { header: t("Customer Name"), accessor: (c) => c.name },
        { header: t("Phone"), accessor: (c) => c.phone ?? "" },
        { header: "Email", accessor: (c) => c.email ?? "" },
        { header: t("Address"), accessor: (c) => c.address ?? "" },
        { header: t("Total Sales"), accessor: (c) => c.totalSales },
        { header: t("Total Paid"), accessor: (c) => c.totalPaid },
        { header: t("Outstanding Balance"), accessor: (c) => c.outstandingBalance },
        { header: t("Sales Count"), accessor: (c) => c.salesCount },
        { header: t("Notes"), accessor: (c) => c.notes ?? "" },
      ],
      selectedCustomers,
    );
  };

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
      return editing ? businessService.updateCustomer(editing.id, payload) : businessService.createCustomer(payload);
    },
    onSuccess: () => {
      setFormError(null);
      queryClient.invalidateQueries({ queryKey: ["business-customers"] });
      queryClient.invalidateQueries({ queryKey: ["business-customers-paged"] });
      setDialogOpen(false);
      toast.success(
        editing
          ? isVietnamese
            ? "Đã cập nhật khách hàng"
            : "Customer updated"
          : isVietnamese
          ? "Đã thêm khách hàng"
          : "Customer added"
      );
      if (!editing && returnTo?.startsWith("/") && !returnTo.startsWith("//")) {
        navigate(returnTo);
      }
    },
    onError: (error) => {
      const msg = apiError(error, isVietnamese ? "Không thể lưu khách hàng." : "Could not save the customer.");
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
      toast.success(result.deletedPermanently
        ? isVietnamese ? "Đã xoá khách hàng" : "Customer deleted"
        : isVietnamese ? "Đã lưu trữ khách hàng để bảo toàn lịch sử giao dịch" : "Customer archived to preserve transaction history");
    },
    onError: (error) => toast.error(apiError(error, isVietnamese ? "Không thể xoá khách hàng." : "Could not delete the customer.")),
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
        isVietnamese ? `Đã thu ${businessMoney(repayAmount, curr)} từ ${name}` : `Collected ${businessMoney(repayAmount, curr)} from ${name}`,
        {
          description: isVietnamese
            ? `Đã phân bổ thanh toán qua ${result?.affectedSales.length ?? 0} đơn bán cũ nhất. Số dư còn lại: ${businessMoney(result?.remainingBalance ?? 0, curr)}.`
            : `Allocated across ${result?.affectedSales.length ?? 0} oldest sales. Remaining debt: ${businessMoney(result?.remainingBalance ?? 0, curr)}.`,
        }
      );
    },
    onError: (err) => {
      toast.error(apiError(err, isVietnamese ? "Không thể ghi nhận thanh toán công nợ." : "Could not record debt payment."));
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

  const handleExportCsv = () => {
    if (filteredCustomers.length === 0) return;
    exportToCsv(
      `customers-${new Date().toISOString().split("T")[0]}`,
      [
        { header: isVietnamese ? "Tên khách hàng" : "Customer Name", accessor: (c) => c.name },
        { header: isVietnamese ? "Số điện thoại" : "Phone", accessor: (c) => c.phone ?? "" },
        { header: "Email", accessor: (c) => c.email ?? "" },
        { header: isVietnamese ? "Địa chỉ" : "Address", accessor: (c) => c.address ?? "" },
        { header: isVietnamese ? "Tổng tiền mua" : "Total Sales", accessor: (c) => c.totalSales },
        { header: isVietnamese ? "Đã thanh toán" : "Total Paid", accessor: (c) => c.totalPaid },
        { header: isVietnamese ? "Còn nợ" : "Outstanding Balance", accessor: (c) => c.outstandingBalance },
        { header: isVietnamese ? "Số đơn" : "Sales Count", accessor: (c) => c.salesCount },
        { header: isVietnamese ? "Ghi chú" : "Notes", accessor: (c) => c.notes ?? "" },
      ],
      filteredCustomers
    );
  };

  return (
    <DashboardLayout>
      <div className="space-y-6">
        <PageHeader
          eyebrow={isVietnamese ? "Người mua hàng của bạn" : "People you sell to"}
          title={t("nav.customers")}
          description={
            isVietnamese
              ? "Lưu thông tin liên hệ, đơn bán, khoản thanh toán và công nợ của từng khách hàng."
              : "Keep names, contact details, sales, payments, and current balances together."
          }
          actions={
            <div className="flex flex-wrap items-center gap-2">
              {canManageRecords && <Button onClick={openCreate} className="gap-2 sm:order-last">
                <Plus className="h-4 w-4" />
                {isVietnamese ? "Thêm khách hàng" : "Add customer"}
              </Button>}
              {canManageRecords && <Button asChild variant="outline" size="sm" className="h-9 sm:h-10 gap-1.5 text-xs sm:text-sm text-muted-foreground sm:text-foreground"><Link to="/imports?type=customers"><FileUp className="h-4 w-4" />{isVietnamese ? "Nhập danh sách" : "Import list"}</Link></Button>}
              {rawCustomers.length > 0 && (
                <Button variant="outline" size="sm" onClick={handleExportCsv} className="h-9 sm:h-10 gap-1.5 text-xs sm:text-sm text-muted-foreground sm:text-foreground">
                  <Download className="h-4 w-4" />
                  {isVietnamese ? "Xuất CSV" : "Export CSV"}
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
                placeholder={isVietnamese ? "Tìm theo tên, điện thoại hoặc email" : "Search by name, phone, or email"}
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

            <Select value={debtFilter} onValueChange={(val: "all" | "has_debt" | "zero_balance") => { setDebtFilter(val); setPage(1); }}>
              <SelectTrigger className="w-44">
                <SelectValue />
              </SelectTrigger>
              <SelectContent>
                <SelectItem value="all">{isVietnamese ? "Tất cả công nợ" : "All debt status"}</SelectItem>
                <SelectItem value="has_debt">
                  {isVietnamese ? "Đang có nợ phải thu" : "Customers with debt"}
                </SelectItem>
                <SelectItem value="zero_balance">
                  {isVietnamese ? "Đã thanh toán đủ" : "Settled / No debt"}
                </SelectItem>
              </SelectContent>
            </Select>
          </div>

          {totalOutstanding > 0 && (
            <div className="flex items-center gap-2 text-sm text-muted-foreground">
              <span>{isVietnamese ? "Công nợ trên trang này:" : "Receivables on this page:"}</span>
              <span className="font-bold text-amber-600 dark:text-amber-400">
                {businessMoney(totalOutstanding, currency)}
              </span>
            </div>
          )}
        </div>

        {isLoading ? (
          <LoadingState label={isVietnamese ? "Đang mở danh sách khách hàng…" : "Opening your customer list…"} />
        ) : isError ? (
          <QueryErrorState error={error} onRetry={() => { void refetch(); }} retrying={isFetching} />
        ) : filteredCustomers.length === 0 ? (
          <EmptyState
            icon={Users}
            title={
              search || debtFilter !== "all"
                ? isVietnamese
                  ? "Không tìm thấy khách hàng phù hợp"
                  : "No customers match that search"
                : isVietnamese
                ? "Chưa có khách hàng"
                : "No customers yet"
            }
            description={
              search || debtFilter !== "all"
                ? isVietnamese
                  ? "Hãy thử tên, số điện thoại hoặc xoá bộ lọc nợ."
                  : "Try a name, phone number, or clearing the debt filter."
                : isVietnamese
                ? "Thêm người hoặc doanh nghiệp đầu tiên bạn bán hàng. Số dư sẽ tự cập nhật sau mỗi đơn bán và khoản thanh toán."
                : "Add the first person or business you sell to. Their balance will update automatically with every sale and payment."
            }
            action={
              !search && debtFilter === "all" && (
                canManageRecords && <Button onClick={openCreate}>{isVietnamese ? "Thêm khách hàng đầu tiên" : "Add first customer"}</Button>
              )
            }
          />
        ) : (
          <div className="paper-card overflow-hidden">
            <div className="divide-y">
              {filteredCustomers.map((customer) => (
                <div key={customer.id} className={`grid gap-4 p-5 sm:grid-cols-[auto_1fr_auto_auto] sm:items-center hover:bg-muted/20 transition-colors ${customer.status === "Archived" ? "opacity-60" : ""}`}>
                  <button
                    type="button"
                    onClick={() => toggleSelectOne(customer.id)}
                    className={`flex h-5 w-5 items-center justify-center rounded border transition-all ${
                      selectedIds.includes(customer.id)
                        ? "bg-primary border-primary text-primary-foreground"
                        : "border-muted-foreground/40 hover:border-primary text-transparent"
                    }`}
                    aria-label={`${t("Select")} ${customer.name}`}
                  >
                    <CheckSquare className={`h-3.5 w-3.5 ${selectedIds.includes(customer.id) ? "opacity-100" : "opacity-0"}`} />
                  </button>
                  <div className="min-w-0">
                    <div className="flex items-center gap-2">
                      <Link to={`/customers/${customer.id}`} className="font-semibold text-foreground hover:text-primary">{customer.name}</Link>
                      {customer.status === "Archived" && <span className="rounded-full bg-amber-500/15 px-2 py-0.5 text-[10px] font-bold text-amber-700 dark:text-amber-400">{isVietnamese ? "Đã lưu trữ" : "Archived"}</span>}
                    </div>
                    <p className="mt-1 truncate text-sm text-muted-foreground">
                      {[customer.phone, customer.email].filter(Boolean).join(" · ") ||
                        (isVietnamese ? "Chưa có thông tin liên hệ" : "No contact details")}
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
                        ? isVietnamese
                          ? `còn nợ · ${customer.salesCount} đơn bán`
                          : `outstanding · ${customer.salesCount} sales`
                        : isVietnamese
                        ? `hết nợ · ${customer.salesCount} đơn bán`
                        : `settled · ${customer.salesCount} sales`}
                    </p>
                  </div>
                  <div className="flex items-center gap-1 sm:justify-end">
                    {customer.outstandingBalance > 0 && canManageRecords && (
                      <Button
                        variant="outline"
                        size="sm"
                        className="h-8 gap-1 border-emerald-300/80 bg-emerald-50 px-2.5 text-xs font-medium text-emerald-800 hover:bg-emerald-100 hover:text-emerald-900 dark:border-emerald-800 dark:bg-emerald-950/40 dark:text-emerald-300 dark:hover:bg-emerald-900/60"
                        onClick={() => openQuickRepay(customer)}
                        aria-label={`${isVietnamese ? "Thu nợ" : "Collect"} ${customer.name}`}
                      >
                        <WalletCards size={14} className="text-emerald-600 dark:text-emerald-400" />
                        <span>{isVietnamese ? "Thu nợ" : "Collect"}</span>
                      </Button>
                    )}
                    {canManageRecords && <Button variant="ghost" size="icon" aria-label={`${isVietnamese ? "Sửa" : "Edit"} ${customer.name}`} onClick={() => openEdit(customer)}><Pencil size={16} /></Button>}
                    {canManageRecords && <Button variant="ghost" size="icon" className="text-muted-foreground hover:bg-destructive/10 hover:text-destructive" aria-label={`${isVietnamese ? "Xoá" : "Delete"} ${customer.name}`} onClick={() => setDeletingCustomer(customer)}><Trash2 size={16} /></Button>}
                    <Button variant="ghost" size="icon" asChild>
                      <Link
                        aria-label={`${isVietnamese ? "Xem" : "View"} ${customer.name}`}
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
            <span className="notebook-label w-fit">{isVietnamese ? "Thông tin khách hàng" : "Customer card"}</span>
            <DialogTitle className="mt-2">
              {editing
                ? isVietnamese
                  ? "Sửa khách hàng"
                  : "Edit customer"
                : isVietnamese
                ? "Thêm khách hàng"
                : "Add customer"}
            </DialogTitle>
            <DialogDescription>
              {isVietnamese
                ? "Lưu thông tin giúp bạn nhận biết và liên hệ khách hàng này."
                : "Save the details you use to recognize and contact this customer."}
            </DialogDescription>
          </DialogHeader>

          <form onSubmit={submit} className="space-y-4">
            <div className="space-y-2">
              <Label htmlFor="customer-name">{isVietnamese ? "Tên khách hàng" : "Name"} *</Label>
              <Input
                id="customer-name"
                autoFocus
                required
                value={form.name}
                onChange={(e) => setForm({ ...form, name: e.target.value })}
                placeholder={isVietnamese ? "Tên khách hàng hoặc tên công ty" : "Customer or company name"}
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
                {isVietnamese ? "Đang giao dịch (có sẵn cho đơn bán mới)" : "Active and available for new sales"}
              </label>
            )}
            <div className="grid gap-4 sm:grid-cols-2">
              <div className="space-y-2">
                <Label htmlFor="customer-phone">{isVietnamese ? "Điện thoại" : "Phone"}</Label>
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
              <Label htmlFor="customer-address">{isVietnamese ? "Địa chỉ" : "Address"}</Label>
              <Input
                id="customer-address"
                value={form.address}
                onChange={(e) => setForm({ ...form, address: e.target.value })}
                placeholder={isVietnamese ? "Số nhà, tên đường, phường/xã…" : "Street address, ward, city…"}
              />
            </div>
            <div className="space-y-2">
              <Label htmlFor="customer-notes">{isVietnamese ? "Ghi chú" : "Notes"}</Label>
              <Textarea
                id="customer-notes"
                value={form.notes}
                onChange={(e) => setForm({ ...form, notes: e.target.value })}
                placeholder={isVietnamese ? "Thông tin hữu ích cần nhớ, hạn mức nợ…" : "Payment terms, special notes…"}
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
                {save.isPending
                  ? t("common.saving")
                  : isVietnamese
                  ? "Lưu khách hàng"
                  : "Save customer"}
              </Button>
            </DialogFooter>
          </form>
        </DialogContent>
      </Dialog>
      <SafeDeleteDialog
        open={!!deletingCustomer}
        onOpenChange={(open) => !open && setDeletingCustomer(null)}
        recordType={isVietnamese ? "khách hàng" : "customer"}
        recordName={deletingCustomer?.name ?? ""}
        historyAware
        isPending={remove.isPending}
        onConfirm={() => deletingCustomer && remove.mutate(deletingCustomer)}
      />
      {/* Quick Debt Repay Dialog */}
      <Dialog open={!!quickRepayCustomer} onOpenChange={(open) => !open && setQuickRepayCustomer(null)}>
        <DialogContent className="sm:max-w-md">
          <DialogHeader>
            <span className="notebook-label w-fit">{isVietnamese ? "Thu tiền nợ" : "Quick Debt Repay"}</span>
            <DialogTitle className="mt-1">
              {isVietnamese ? `Thu nợ từ ${quickRepayCustomer?.name}` : `Collect debt from ${quickRepayCustomer?.name}`}
            </DialogTitle>
            <DialogDescription>
              {isVietnamese
                ? "Khoản thu này sẽ tự động trừ vào các đơn nợ cũ nhất trước."
                : "Payment automatically settles the oldest outstanding sales first."}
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
                  {isVietnamese ? "Tổng nợ hiện tại" : "Current outstanding debt"}
                </p>
                <p className="mt-1 text-2xl font-bold tracking-tight text-amber-800 dark:text-amber-200">
                  {businessMoney(quickRepayCustomer.outstandingBalance, quickRepayCustomer.currency)}
                </p>
              </div>

              <div className="space-y-2">
                <div className="flex items-center justify-between">
                  <Label htmlFor="quick-repay-amount">{isVietnamese ? "Số tiền khách trả" : "Payment amount"} *</Label>
                  <Button
                    type="button"
                    variant="ghost"
                    size="sm"
                    className="h-6 px-2 text-xs text-primary"
                    onClick={() => setRepayAmount(quickRepayCustomer.outstandingBalance)}
                  >
                    {isVietnamese ? "Trả hết" : "Pay full"}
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
                    {isVietnamese
                      ? `Số tiền nhập không được vượt quá công nợ hiện tại (${businessMoney(quickRepayCustomer.outstandingBalance, quickRepayCustomer.currency)}).`
                      : `Amount cannot exceed the current outstanding debt (${businessMoney(quickRepayCustomer.outstandingBalance, quickRepayCustomer.currency)}).`}
                  </p>
                )}
              </div>

              <div className="space-y-2">
                <Label htmlFor="quick-repay-method">{isVietnamese ? "Hình thức nhận" : "Payment method"}</Label>
                <Select value={repayMethod} onValueChange={setRepayMethod}>
                  <SelectTrigger id="quick-repay-method">
                    <SelectValue />
                  </SelectTrigger>
                  <SelectContent>
                    <SelectItem value="Cash">{isVietnamese ? "Tiền mặt" : "Cash"}</SelectItem>
                    <SelectItem value="Bank transfer">{isVietnamese ? "Chuyển khoản" : "Bank transfer"}</SelectItem>
                    <SelectItem value="Card">{isVietnamese ? "Thẻ" : "Card"}</SelectItem>
                    <SelectItem value="Other">{isVietnamese ? "Khác" : "Other"}</SelectItem>
                  </SelectContent>
                </Select>
              </div>

              <div className="space-y-2">
                <Label htmlFor="quick-repay-notes">{isVietnamese ? "Ghi chú (tuỳ chọn)" : "Note / memo (optional)"}</Label>
                <Input
                  id="quick-repay-notes"
                  value={repayNotes}
                  onChange={(e) => setRepayNotes(e.target.value)}
                  placeholder={isVietnamese ? "Khách trả tiền mặt tại quầy..." : "Paid in cash at shop counter..."}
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
                    ? (isVietnamese ? "Đang xử lý..." : "Recording...")
                    : (isVietnamese ? "Xác nhận thu nợ" : "Confirm payment")}
                </Button>
              </DialogFooter>
            </form>
          )}
        </DialogContent>
      </Dialog>
    </DashboardLayout>
  );
}
