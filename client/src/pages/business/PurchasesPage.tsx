import { FormEvent, useEffect, useMemo, useState } from "react";
import { Link, useSearchParams } from "react-router-dom";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import {
  AlertTriangle,
  Ban,
  Download,
  FileUp,
  Minus,
  PackageOpen,
  PackagePlus,
  Pencil,
  Plus,
  Search,
  Truck,
  Undo2,
  WalletCards,
} from "lucide-react";
import { toast } from "sonner";
import { QueryErrorState } from "@/components/business/QueryErrorState";
import { DashboardLayout } from "@/components/DashboardLayout";
import { EmptyState, LoadingState, PageHeader, PrerequisiteNotice, StatusPill } from "@/components/business/BusinessUI";
import { PaginationBar } from "@/components/business/PaginationBar";
import { PaymentReversalModal } from "@/components/business/PaymentReversalModal";
import { RecordImageField } from "@/components/business/RecordImageField";
import { VoidDocumentModal } from "@/components/business/VoidDocumentModal";
import { exportToCsv } from "@/lib/csvExport";
import { resolveRecordMediaUrl } from "@/lib/imageUpload";
import { Button } from "@/components/ui/button";
import { CurrencyInput } from "@/components/ui/currency-input";
import { formatAppDate, formatAppDateTime } from "@/lib/formatting";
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
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "@/components/ui/select";
import { Textarea } from "@/components/ui/textarea";
import {
  apiError,
  businessMoney,
  businessService,
  Purchase,
} from "@/services/businessService";
import { useLanguage } from "@/contexts/LanguageContext";
import { useDebouncedValue } from "@/hooks/useDebouncedValue";
import { queryKeys } from "@/lib/queryKeys";
import { useBusinessPermissions } from "@/hooks/useBusinessPermissions";

type Line = {
  description: string;
  unit: string;
  quantity: number;
  unitCost: number;
  productId?: string;
};
const line = (): Line => ({
  description: "",
  unit: "item",
  quantity: 1,
  unitCost: 0,
});
export default function PurchasesPage() {
  const { t } = useLanguage();
  const { canManageRecords } = useBusinessPermissions();
  const methodLabel = (value: string) => ({ Cash: t("biz.methodCash"), "Bank transfer": t("biz.methodTransfer"), Card: t("biz.methodCard"), Other: t("biz.methodOther") }[value] ?? value);
  const qc = useQueryClient();
  const [params] = useSearchParams();
  const [search, setSearch] = useState(params.get("search") ?? "");
  const debouncedSearch = useDebouncedValue(search, 300);
  const [exportingCsv, setExportingCsv] = useState(false);
  const [page, setPage] = useState(1);
  const pageSize = 20;

  useEffect(() => {
    const qSearch = params.get("search");
    if (qSearch !== null) {
      setSearch(qSearch);
      setPage(1);
    }
  }, [params]);

  const [open, setOpen] = useState(
    canManageRecords && (params.get("create") === "1" || !!params.get("supplier")),
  );
  const [editingPurchase, setEditingPurchase] = useState<Purchase | null>(null);
  const [scanInvoiceOpen, setScanInvoiceOpen] = useState(false);
  const [supplierId, setSupplierId] = useState(params.get("supplier") ?? "");
  const [items, setItems] = useState<Line[]>([line()]);
  const [paymentAmount, setPaymentAmount] = useState(0);
  const [purchasePaymentMode, setPurchasePaymentMode] = useState<"paid" | "partial" | "unpaid">("unpaid");
  const [method, setMethod] = useState("Cash");
  const [dueDate, setDueDate] = useState("");
  const [notes, setNotes] = useState("");
  const [invoiceImageDataUrl, setInvoiceImageDataUrl] = useState<string | undefined>();
  const [paying, setPaying] = useState<Purchase | null>(null);
  const [payAmount, setPayAmount] = useState(0);
  const [payMethod, setPayMethod] = useState("Bank transfer");

  // Reversal & Void state
  const [reversingPayment, setReversingPayment] = useState<{
    purchaseId: string;
    paymentId: string;
    amount: number;
    currency: string;
    method: string;
    purchaseNumber: string;
  } | null>(null);
  const [voidingPurchase, setVoidingPurchase] = useState<Purchase | null>(null);

  const suppliers = useQuery({
    queryKey: ["suppliers", "active"],
    queryFn: () => businessService.getSuppliers(),
  });
  const selectedSupplier = useMemo(
    () => suppliers.data?.find((s) => s.id === supplierId),
    [suppliers.data, supplierId],
  );
  const products = useQuery({
    queryKey: ["products", "active"],
    queryFn: () => businessService.getProducts("", true),
  });
  const purchases = useQuery({
    queryKey: ["purchases-paged", debouncedSearch, page],
    queryFn: () => businessService.getPurchasesPaged(debouncedSearch, undefined, undefined, undefined, page, pageSize),
  });
  const purchaseItems = purchases.data?.items ?? [];
  const totalCount = purchases.data?.totalCount ?? 0;

  const total = useMemo(
    () => items.reduce((s, i) => s + i.quantity * i.unitCost, 0),
    [items],
  );
  useEffect(() => {
    if (purchasePaymentMode === "paid") {
      setPaymentAmount(total);
    } else if (purchasePaymentMode === "unpaid") {
      setPaymentAmount(0);
    }
  }, [purchasePaymentMode, total]);
  const currency = suppliers.data?.[0]?.currency ?? "USD";
  const refresh = () =>
    Promise.all([
      qc.invalidateQueries({ queryKey: queryKeys.purchasesPaged }),
      qc.invalidateQueries({ queryKey: queryKeys.purchases }),
      qc.invalidateQueries({ queryKey: queryKeys.suppliers }),
      qc.invalidateQueries({ queryKey: queryKeys.suppliersPaged }),
      qc.invalidateQueries({ queryKey: queryKeys.products }),
      qc.invalidateQueries({ queryKey: queryKeys.productsPaged }),
      qc.invalidateQueries({ queryKey: queryKeys.dashboard() }),
    ]);
  const create = useMutation({
    mutationFn: () => {
      const payload = {
        supplierId,
        items,
        paymentAmount,
        paymentMethod: method,
        dueDate: dueDate ? new Date(dueDate).toISOString() : undefined,
        notes: notes || undefined,
        invoiceImageDataUrl,
      };
      return editingPurchase
        ? businessService.correctPurchase(editingPurchase.id, payload)
        : businessService.createPurchase(payload);
    },
    onSuccess: async (p) => {
      const wasCorrection = Boolean(editingPurchase);
      await refresh();
      setOpen(false);
      setEditingPurchase(null);
      setSupplierId("");
      setItems([line()]);
      setPaymentAmount(0);
      setPurchasePaymentMode("unpaid");
      setDueDate("");
      setNotes("");
      setInvoiceImageDataUrl(undefined);
      toast.success(
        wasCorrection
          ? t("correction.purchaseUpdated")
          : t("purchases.toastRecorded", { number: p.purchaseNumber }),
      );
    },
    onError: (e) => toast.error(apiError(e, t("purchases.toastError"))),
  });

  const openCorrectPurchase = (target: Purchase) => {
    setEditingPurchase(target);
    setSupplierId(target.supplierId);
    setItems(
      target.items.map((item) => ({
        productId: item.productId,
        description: item.description,
        unit: item.unit,
        quantity: item.quantity,
        unitCost: item.unitCost,
      })),
    );
    setPaymentAmount(target.paidAmount);
    const firstActivePayment = target.payments?.find((x) => !x.isReversed);
    setMethod(firstActivePayment?.method || "Cash");
    setDueDate(target.dueDate ? target.dueDate.slice(0, 10) : "");
    setNotes(target.notes ?? "");
    setInvoiceImageDataUrl(target.invoiceImageDataUrl);
    setOpen(true);
  };
  const pay = useMutation({
    mutationFn: () =>
      businessService.recordPurchasePayment(paying!.id, {
        amount: payAmount,
        method: payMethod,
      }),
    onSuccess: async () => {
      await refresh();
      setPaying(null);
      toast.success(t("Supplier payment recorded"));
    },
    onError: (e) => toast.error(apiError(e, t("sales.payError"))),
  });
  const patchLine = (i: number, p: Partial<Line>) =>
    setItems(items.map((v, x) => (x === i ? { ...v, ...p } : v)));

  const handleExportCsv = async () => {
    if (exportingCsv || purchaseItems.length === 0) return;
    setExportingCsv(true);
    try {
      const allPurchases = (await businessService.getPurchasesPaged(debouncedSearch, undefined, undefined, undefined, 1, 5000)).items;
      if (allPurchases.length === 0) return;
      exportToCsv(
        `purchases-${new Date().toISOString().split("T")[0]}`,
        [
          { header: t("purchases.csvNumber"), accessor: (p) => p.purchaseNumber },
          { header: t("reportGen.colSupplier"), accessor: (p) => p.supplierName },
          { header: t("purchases.csvDate"), accessor: (p) => formatAppDateTime(p.purchasedAt) },
          { header: t("sales.csvItems"), accessor: (p) => p.items.map((i) => `${i.description} (${i.quantity} ${i.unit})`).join("; ") },
          { header: t("sales.csvTotal"), accessor: (p) => p.totalAmount },
          { header: t("reportGen.colPaid"), accessor: (p) => p.paidAmount },
          { header: t("reportGen.colOutstandingBalance"), accessor: (p) => p.outstandingBalance },
          { header: t("sales.csvPaymentStatus"), accessor: (p) => p.paymentStatus },
        ],
        allPurchases
      );
    } catch (err) {
      toast.error(apiError(err, t("biz.exportError")));
    } finally {
      setExportingCsv(false);
    }
  };

  const handleReversePayment = async (reason: string) => {
    if (!reversingPayment) return;
    await businessService.reversePurchasePayment(reversingPayment.purchaseId, reversingPayment.paymentId, reason);
    await refresh();
  };

  const handleVoidPurchase = async (options: { reversePayments: boolean; reason?: string }) => {
    if (!voidingPurchase) return;
    await businessService.voidPurchase(voidingPurchase.id, options);
    await refresh();
  };

  return (
    <DashboardLayout>
      <div className="space-y-6">
        <PageHeader
          eyebrow={t("purchases.eyebrow")}
          title={t("nav.purchases")}
          description={t("purchases.pageDesc")}
          actions={
            <div className="flex flex-wrap gap-2">
              {canManageRecords && <Button asChild variant="outline" className="gap-2"><Link to="/imports?type=purchases"><FileUp className="h-4 w-4" />{t("biz.importBills")}</Link></Button>}
              {purchaseItems.length > 0 && (
                <Button variant="outline" onClick={handleExportCsv} disabled={exportingCsv} className="gap-2">
                  <Download className="h-4 w-4" />
                  {exportingCsv ? t("biz.exporting") : t("biz.exportCsv")}
                </Button>
              )}
              {canManageRecords && (
                <Button onClick={() => setOpen(true)} className="gap-2">
                  <Plus className="h-4 w-4" />
                  {t("purchases.newBtn")}
                </Button>
              )}
            </div>
          }
        />
        <div className="relative max-w-xl">
          <Search className="absolute left-3 top-1/2 h-4 w-4 -translate-y-1/2 text-muted-foreground" />
          <Input
            className="pl-9"
            value={search}
            onChange={(e) => {
              setSearch(e.target.value);
              setPage(1);
            }}
            placeholder={t("purchases.searchPlaceholder")}
          />
        </div>
        {purchases.isLoading ? (
          <LoadingState label={t("purchases.loading")} />
        ) : purchases.isError ? (
          <QueryErrorState error={purchases.error} onRetry={() => { void purchases.refetch(); }} retrying={purchases.isFetching} />
        ) : purchaseItems.length === 0 ? (
          <EmptyState icon={PackageOpen} title={search ? t("purchases.emptySearchTitle") : t("purchases.emptyTitleNew")} description={search ? t("purchases.emptySearchDesc") : t("purchases.emptyDescNew")} action={!search && canManageRecords ? <Button onClick={() => setOpen(true)}>{t("purchases.recordFirst")}</Button> : undefined} />
        ) : (
          <div className="space-y-4">
            <div className="paper-card divide-y overflow-hidden">
              {purchaseItems.map((p) => {
                const isVoided = p.status === "Voided";
                const invoiceUrl = resolveRecordMediaUrl(p.invoiceImageDataUrl);

                return (
                  <article
                    key={p.id}
                    className={`relative p-5 transition-colors before:absolute before:inset-y-0 before:left-0 before:w-1 sm:p-6 sm:pl-8 ${
                      isVoided ? "opacity-60 bg-muted/20 before:bg-muted-foreground/30" : "hover:bg-muted/15 before:bg-sky-500/60"
                    }`}
                  >
                    <div className="flex flex-col justify-between gap-4 sm:flex-row">
                      <div className="flex min-w-0 gap-4">
                        {invoiceUrl && (
                          <a href={invoiceUrl} target="_blank" rel="noreferrer" className="friendly-focus block h-20 w-16 shrink-0 overflow-hidden rounded-lg border bg-card" aria-label={t("purchases.openInvoiceImage")}>
                            <img src={invoiceUrl} alt="" className="h-full w-full object-cover" />
                          </a>
                        )}
                        <div className="min-w-0">
                        <div className="flex flex-wrap items-center gap-2">
                          <p className="text-xs font-semibold text-muted-foreground">{p.purchaseNumber}</p>
                          <StatusPill status={p.paymentStatus} />
                          {p.replacedByPurchaseId && (
                            <span className="inline-flex items-center rounded-full bg-amber-500/15 px-2 py-0.5 text-[11px] font-semibold text-amber-800 dark:text-amber-300">
                              {t("correction.replacedBadge")}
                            </span>
                          )}
                          {p.replacesPurchaseId && (
                            <span className="inline-flex items-center rounded-full bg-primary/10 px-2 py-0.5 text-[11px] font-semibold text-primary">
                              {t("correction.correctedBadge")}
                            </span>
                          )}
                        </div>
                        <h2 className="mt-2 text-lg font-semibold">
                          {p.supplierName}
                        </h2>
                        <p className="mt-1 text-sm text-muted-foreground">
                          {p.items
                            .map((i) => `${i.quantity} ${i.unit} ${i.description}`)
                            .join(" · ")}
                        </p>
                        <p className="mt-2 text-xs text-muted-foreground">
                          {formatAppDateTime(p.purchasedAt)}
                        </p>
                        </div>
                      </div>
                      <div className="sm:text-right">
                        <p className={`text-xl font-semibold ${isVoided ? "line-through text-muted-foreground" : ""}`}>
                          {businessMoney(p.totalAmount, p.currency)}
                        </p>
                        <p className="mt-1 text-sm text-muted-foreground">
                          {t("biz.paidOut")} {businessMoney(p.paidAmount, p.currency)}
                        </p>
                        {p.outstandingBalance > 0 && !isVoided && (
                          <p className="mt-1 font-semibold text-amber-600">
                            {t("biz.owed")} {businessMoney(p.outstandingBalance, p.currency)}
                          </p>
                        )}
                        <div className="mt-3 flex flex-wrap gap-2 justify-end">
                          {canManageRecords && p.outstandingBalance > 0 && !isVoided && (
                            <Button
                              size="sm"
                              variant="outline"
                              onClick={() => {
                                setPaying(p);
                                setPayAmount(p.outstandingBalance);
                                setPayMethod("Bank transfer");
                              }}
                            >
                              <WalletCards className="mr-2 h-4 w-4" />
                              {t("purchases.paySupplier")}
                            </Button>
                          )}
                          {canManageRecords && !isVoided && (
                            <>
                              <Button
                                size="sm"
                                variant="outline"
                                onClick={() => openCorrectPurchase(p)}
                                className="gap-1.5"
                              >
                                <Pencil className="h-3.5 w-3.5" />
                                {t("correction.editOrder")}
                              </Button>
                              <Button
                                size="sm"
                                variant="ghost"
                                onClick={() => setVoidingPurchase(p)}
                                className="gap-1.5 text-muted-foreground hover:text-destructive hover:bg-destructive/10"
                              >
                                <Ban className="h-4 w-4" />
                                {t("biz.void")}
                              </Button>
                            </>
                          )}
                        </div>
                      </div>
                    </div>
                    {p.payments && p.payments.length > 0 && (
                      <div className="mt-4 border-t pt-4">
                        <p className="text-xs font-semibold uppercase tracking-wide text-muted-foreground">
                          {t("biz.paymentHistory")}
                        </p>
                        <div className="mt-2 flex flex-wrap gap-2">
                          {p.payments.map((payment) => (
                            <span
                              key={payment.id}
                              className={`inline-flex items-center gap-1.5 rounded-lg px-3 py-2 text-xs ${
                                payment.isReversed
                                  ? "bg-destructive/10 text-muted-foreground line-through"
                                  : "bg-secondary"
                              }`}
                            >
                              <span>
                                {businessMoney(payment.amount, payment.currency)} ·{" "}
                                {methodLabel(payment.method)} ·{" "}
                                {formatAppDate(payment.paidAt)}
                              </span>
                              {payment.isReversed ? (
                                <span className="no-underline rounded bg-destructive/20 px-1 py-0.5 text-[10px] font-semibold text-destructive">
                                  {t("biz.reversed")}
                                </span>
                              ) : canManageRecords && !isVoided ? (
                                <button
                                  type="button"
                                  onClick={() =>
                                    setReversingPayment({
                                      purchaseId: p.id,
                                      paymentId: payment.id,
                                      amount: payment.amount,
                                      currency: payment.currency,
                                      method: payment.method,
                                      purchaseNumber: p.purchaseNumber,
                                    })
                                  }
                                  title={t("biz.reversePaymentTooltip")}
                                  className="ml-1 text-muted-foreground hover:text-destructive transition-colors"
                                >
                                  <Undo2 className="h-3.5 w-3.5" />
                                </button>
                              ) : null}
                            </span>
                          ))}
                        </div>
                      </div>
                    )}
                  </article>
                );
              })}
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
      <Dialog
        open={open}
        onOpenChange={(nextOpen) => {
          setOpen(nextOpen);
          if (!nextOpen) {
            setEditingPurchase(null);
          }
        }}
      >
        <DialogContent className="max-h-[90vh] overflow-y-auto sm:max-w-2xl">
          <DialogHeader>
            <DialogTitle>
              {editingPurchase
                ? `${t("correction.editOrder")} · ${editingPurchase.purchaseNumber}`
                : t("purchases.newBtn")}
            </DialogTitle>
            <DialogDescription>{t("purchases.dialogDesc")}</DialogDescription>
          </DialogHeader>
          {editingPurchase && (
            <div className="rounded-xl border border-amber-500/30 bg-amber-500/10 p-3 text-xs text-amber-900 dark:text-amber-200">
              {t("correction.auditNotice")}
            </div>
          )}
          {suppliers.isError || products.isError ? (
            <QueryErrorState error={suppliers.error ?? products.error} retrying={suppliers.isFetching || products.isFetching} onRetry={() => { void suppliers.refetch(); void products.refetch(); }} />
          ) : suppliers.isPending || products.isPending ? <LoadingState /> : (
          <form
            className="space-y-5"
            onSubmit={(e: FormEvent) => {
              e.preventDefault();
              if (!supplierId || items.some((i) => !i.description || !i.unit)) {
                toast.error(t("purchases.validationMissing"));
                return;
              }
              create.mutate();
            }}
          >
            <div className="space-y-2">
              <Label>{t("common.supplier")} *</Label>
              {(suppliers.data?.length ?? 0) === 0 ? (
                <PrerequisiteNotice
                  icon={Truck}
                  title={t("purchases.noSuppliersTitle")}
                  description={t("purchases.noSuppliersDesc")}
                  action={<Button type="button" asChild><Link to="/suppliers?create=1&returnTo=%2Fpurchases%3Fcreate%3D1"><Plus />{t("purchases.createSupplier")}</Link></Button>}
                />
              ) : (
                <div className="flex flex-col gap-2 sm:flex-row">
                  <Select value={supplierId} onValueChange={setSupplierId}>
                    <SelectTrigger className="flex-1"><SelectValue placeholder={t("purchases.chooseSupplier")} /></SelectTrigger>
                    <SelectContent>
                      {suppliers.data?.map((s) => (
                        <SelectItem key={s.id} value={s.id}>
                          {s.name}
                          {s.outstandingBalance > 0
                            ? ` (${t("supplier.weOwe")}: ${businessMoney(s.outstandingBalance, s.currency)})`
                            : ""}
                        </SelectItem>
                      ))}
                    </SelectContent>
                  </Select>
                  <Button type="button" variant="outline" asChild><Link to="/suppliers?create=1&returnTo=%2Fpurchases%3Fcreate%3D1"><Plus />{t("purchases.newSupplierShort")}</Link></Button>
                </div>
              )}
              {selectedSupplier && selectedSupplier.outstandingBalance > 0 && (
                <div className="flex items-center justify-between rounded-xl border border-amber-500/30 bg-amber-500/10 p-3 text-xs text-amber-800 dark:text-amber-300">
                  <span className="flex items-center gap-1.5 font-medium">
                    <AlertTriangle className="h-4 w-4 shrink-0 text-amber-600 dark:text-amber-400" />
                    {t("purchases.existingPayableAlert", { amount: businessMoney(selectedSupplier.outstandingBalance, selectedSupplier.currency) })}
                  </span>
                  <Link
                    to="/suppliers"
                    className="font-bold underline hover:text-primary shrink-0 ml-2"
                  >
                    {t("purchases.viewBalancesLink")}
                  </Link>
                </div>
              )}
            </div>
            <div className="space-y-3">
              <div className="flex items-center justify-between">
                <Label>{t("sales.csvItems")} *</Label>
                <div className="flex gap-2">
                  <Button type="button" size="sm" variant="ghost" asChild><Link to="/products?create=1&returnTo=%2Fpurchases%3Fcreate%3D1"><Plus className="mr-1 h-3 w-3" />{t("biz.newProductShort")}</Link></Button>
                  <Button type="button" size="sm" variant="outline" onClick={() => setItems([...items, line()])}><Plus className="mr-1 h-3 w-3" />{t("biz.addLine")}</Button>
                </div>
              </div>
              {(products.data?.length ?? 0) === 0 && <PrerequisiteNotice
                icon={PackagePlus}
                title={t("purchases.noProductsToLink")}
                description={t("purchases.noProductsToLinkDesc")}
                action={<Button type="button" variant="outline" asChild><Link to="/products?create=1&returnTo=%2Fpurchases%3Fcreate%3D1"><Plus />{t("biz.createProduct")}</Link></Button>}
              />}
              {items.map((it, i) => (
                <div
                  key={i}
                  className="grid gap-3 rounded-xl border p-3 sm:grid-cols-[1fr_90px_100px_130px_auto]"
                >
                  <Input
                    aria-label={t("purchases.itemDescLabel")}
                    placeholder={t("common.item")}
                    value={it.description}
                    onChange={(e) =>
                      patchLine(i, { description: e.target.value })
                    }
                  />
                  <Input
                    aria-label={t("common.unit")}
                    placeholder={t("common.unit")}
                    value={it.unit}
                    onChange={(e) => patchLine(i, { unit: e.target.value })}
                  />
                  <Input
                    aria-label={t("common.quantity")}
                    type="number"
                    min=".0001"
                    step="any"
                    value={it.quantity === 0 ? "" : it.quantity}
                    onChange={(e) =>
                      patchLine(i, { quantity: e.target.value === "" ? 0 : Number(e.target.value) })
                    }
                  />
                  <Input
                    aria-label={t("sales.unitPrice")}
                    type="number"
                    min="0"
                    step="any"
                    value={it.unitCost === 0 ? "" : it.unitCost}
                    onChange={(e) =>
                      patchLine(i, { unitCost: e.target.value === "" ? 0 : Number(e.target.value) })
                    }
                  />
                  <Button
                    type="button"
                    size="icon"
                    variant="ghost"
                    disabled={items.length === 1}
                    onClick={() => setItems(items.filter((_, x) => x !== i))}
                  >
                    <Minus size={16} />
                  </Button>
                  {(products.data?.length ?? 0) > 0 && <div className="sm:col-span-5">
                    <Select
                      value={it.productId ?? "none"}
                      onValueChange={(v) => {
                        const p = products.data?.find((x) => x.id === v);
                        patchLine(
                          i,
                          v === "none"
                            ? { productId: undefined }
                            : {
                                productId: v,
                                description: p?.name ?? it.description,
                                unit: p?.unit ?? it.unit,
                                unitCost: (it.unitCost === 0 && p?.costPrice) ? p.costPrice : it.unitCost,
                              },
                        );
                      }}
                    >
                      <SelectTrigger>
                        <SelectValue placeholder={t("purchases.linkProductOptional")} />
                      </SelectTrigger>
                      <SelectContent>
                        <SelectItem value="none">{t("purchases.noLinkedProduct")}</SelectItem>
                        {products.data?.map((p) => (
                          <SelectItem key={p.id} value={p.id}>
                            {p.name} · {p.trackInventory ? `${t("purchases.stockShort")}: ${p.stockQuantity} ${p.unit}` : ""} · {t("purchases.priorCostLabel")} {businessMoney(p.costPrice, p.currency)}
                          </SelectItem>
                        ))}
                      </SelectContent>
                    </Select>
                  </div>}
                </div>
              ))}
            </div>
            <div className="rounded-xl bg-secondary/60 p-4 flex justify-between">
              <span>{t("purchases.totalLabel")}</span>
              <strong>{businessMoney(total, currency)}</strong>
            </div>
            <div className="space-y-3">
              <div className="grid grid-cols-3 gap-2" role="group" aria-label={t("purchases.paymentModeLabel")}>
                {(
                  [
                    { key: "paid", label: t("purchase.payFull") },
                    { key: "partial", label: t("purchase.payPartial") },
                    { key: "unpaid", label: t("purchase.payLater") },
                  ] as const
                ).map((option) => (
                  <button
                    key={option.key}
                    type="button"
                    aria-pressed={purchasePaymentMode === option.key}
                    onClick={() => {
                      setPurchasePaymentMode(option.key);
                      if (option.key === "paid") setPaymentAmount(total);
                      if (option.key === "unpaid") setPaymentAmount(0);
                    }}
                    className={`rounded-xl border px-3 py-2 text-xs font-semibold transition-colors ${
                      purchasePaymentMode === option.key
                        ? "border-primary bg-primary text-primary-foreground shadow-sm"
                        : "bg-secondary/40 text-foreground hover:bg-secondary"
                    }`}
                  >
                    {option.label}
                  </button>
                ))}
              </div>
              <div className="grid gap-4 sm:grid-cols-2">
                <div className="space-y-2">
                  <Label htmlFor="purchase-paid">{t("purchases.paidNow")}</Label>
                  <CurrencyInput
                    id="purchase-paid"
                    currency={currency}
                    min="0"
                    max={total}
                    step="any"
                    value={paymentAmount}
                    onValueChange={(val) => {
                      setPaymentAmount(val);
                      if (val <= 0) setPurchasePaymentMode("unpaid");
                      else if (total > 0 && val >= total) setPurchasePaymentMode("paid");
                      else setPurchasePaymentMode("partial");
                    }}
                  />
                </div>
                <div className="space-y-2">
                  <Label>{t("biz.methodShort")}</Label>
                  <Select value={method} onValueChange={setMethod}>
                    <SelectTrigger>
                      <SelectValue />
                    </SelectTrigger>
                    <SelectContent>
                      {["Cash", "Bank transfer", "Card", "Other"].map((x) => (
                        <SelectItem key={x} value={x}>
                          {methodLabel(x)}
                        </SelectItem>
                      ))}
                    </SelectContent>
                  </Select>
                </div>
              </div>
            </div>
            <div className="space-y-2">
              <Label htmlFor="purchase-notes">{t("common.notes")}</Label>
              <Textarea
                id="purchase-notes"
                value={notes}
                onChange={(e) => setNotes(e.target.value)}
              />
            </div>
            <RecordImageField
              label={t("purchases.invoiceImageLabel")}
              helpText={t("purchases.invoiceImageHelp")}
              value={invoiceImageDataUrl}
              onChange={(value) => setInvoiceImageDataUrl(value)}
            />
            <DialogFooter>
              <Button
                type="button"
                variant="outline"
                onClick={() => setOpen(false)}
              >
                {t("common.cancel")}
              </Button>
              <Button disabled={create.isPending || !suppliers.data?.length}>
                {create.isPending ? t("biz.recording") : t("purchases.recordPurchaseBtn")}
              </Button>
            </DialogFooter>
          </form>
          )}
        </DialogContent>
      </Dialog>
      <Dialog open={!!paying} onOpenChange={(v) => !v && setPaying(null)}>
        <DialogContent className="sm:max-w-md">
          <DialogHeader>
            <DialogTitle>{t("purchases.paySupplier")}</DialogTitle>
            <DialogDescription>{t("purchases.paySupplierDesc")}</DialogDescription>
          </DialogHeader>
          {paying && (
            <form
              className="space-y-4"
              onSubmit={(e: FormEvent) => {
                e.preventDefault();
                pay.mutate();
              }}
            >
              <div className="rounded-xl bg-secondary/60 p-4">
                <p className="font-semibold">{paying.supplierName}</p>
                <p className="text-sm text-muted-foreground">
                  {t("biz.outstanding")}{" "}
                  {businessMoney(paying.outstandingBalance, paying.currency)}
                </p>
              </div>
              <div className="space-y-2">
                <Label htmlFor="supplier-payment">{t("common.amount")} *</Label>
                <CurrencyInput
                  id="supplier-payment"
                  currency={paying.currency}
                  required
                  min=".0001"
                  max={paying.outstandingBalance}
                  step="any"
                  value={payAmount}
                  onValueChange={setPayAmount}
                />
              </div>
              <div className="space-y-2">
                <Label htmlFor="supplier-payment-method">{t("biz.paymentMethod")}</Label>
                <Select value={payMethod} onValueChange={setPayMethod}>
                  <SelectTrigger id="supplier-payment-method">
                    <SelectValue />
                  </SelectTrigger>
                  <SelectContent>
                    {["Cash", "Bank transfer", "Card", "Other"].map((x) => (
                      <SelectItem key={x} value={x}>
                        {methodLabel(x)}
                      </SelectItem>
                    ))}
                  </SelectContent>
                </Select>
              </div>
              <DialogFooter>
                <Button
                  type="button"
                  variant="outline"
                  onClick={() => setPaying(null)}
                >
                  {t("common.cancel")}
                </Button>
                <Button disabled={pay.isPending}>{t("biz.recordPayment")}</Button>
              </DialogFooter>
            </form>
          )}
        </DialogContent>
      </Dialog>
      {reversingPayment && (
        <PaymentReversalModal
          open={!!reversingPayment}
          onOpenChange={(open) => !open && setReversingPayment(null)}
          paymentId={reversingPayment.paymentId}
          paymentAmount={reversingPayment.amount}
          paymentCurrency={reversingPayment.currency}
          paymentMethod={reversingPayment.method}
          referenceDocNumber={reversingPayment.purchaseNumber}
          onConfirm={handleReversePayment}
        />
      )}
      {voidingPurchase && (
        <VoidDocumentModal
          open={!!voidingPurchase}
          onOpenChange={(open) => !open && setVoidingPurchase(null)}
          documentType="purchase"
          documentNumber={voidingPurchase.purchaseNumber}
          totalAmountFormatted={businessMoney(voidingPurchase.totalAmount, voidingPurchase.currency)}
          hasPayments={!!voidingPurchase.payments?.some((p) => !p.isReversed)}
          onConfirm={handleVoidPurchase}
        />
      )}
    </DashboardLayout>
  );
}
