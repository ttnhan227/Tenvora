import { FormEvent, useEffect, useMemo, useRef, useState } from "react";
import { Link, useSearchParams } from "react-router-dom";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import {
  ArrowRight,
  Barcode,
  Check,
  Clock,
  Download,
  FileUp,
  Minus,
  PackagePlus,
  PauseCircle,
  Pencil,
  PlayCircle,
  Plus,
  Printer,
  ReceiptText,
  RotateCcw,
  ScanBarcode,
  Search,
  Trash2,
  Undo2,
  UserPlus,
  WalletCards,
  X,
  Zap,
  Ban,
  AlertTriangle,
} from "lucide-react";
import { toast } from "sonner";
import { QueryErrorState } from "@/components/business/QueryErrorState";
import { DashboardLayout } from "@/components/DashboardLayout";
import { EmptyState, LoadingState, PageHeader, PrerequisiteNotice, StatusPill } from "@/components/business/BusinessUI";
import { PaginationBar } from "@/components/business/PaginationBar";
import { PaymentReversalModal } from "@/components/business/PaymentReversalModal";
import { ReceiptModal } from "@/components/business/ReceiptModal";
import { SaleReturnModal } from "@/components/business/SaleReturnModal";
import { VoidDocumentModal } from "@/components/business/VoidDocumentModal";
import { CreatableCombobox, ComboboxOption } from "@/components/business/CreatableCombobox";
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
  Product,
  Sale,
} from "@/services/businessService";
import { useLanguage } from "@/contexts/LanguageContext";
import { useDebouncedValue } from "@/hooks/useDebouncedValue";
import { queryKeys } from "@/lib/queryKeys";
import { useOptionalAuth } from "@/contexts/AuthContext";
import { useBusinessPermissions } from "@/hooks/useBusinessPermissions";
import { exportToCsv } from "@/lib/csvExport";

type DraftItem = { productId: string; quantity: number; unitPrice: number };
const newItem = (): DraftItem => ({ productId: "", quantity: 1, unitPrice: 0 });

interface HeldOrder {
  id: string;
  label: string;
  customerId: string;
  customerName: string;
  items: DraftItem[];
  total: number;
  notes: string;
  heldAt: string;
}

function playCashierSound(type: "scan" | "success" | "park" = "scan") {
  try {
    const AudioCtx = window.AudioContext || (window as unknown as { webkitAudioContext: typeof AudioContext }).webkitAudioContext;
    if (!AudioCtx) return;
    const ctx = new AudioCtx();
    const osc = ctx.createOscillator();
    const gain = ctx.createGain();
    osc.connect(gain);
    gain.connect(ctx.destination);

    if (type === "scan") {
      osc.type = "sine";
      osc.frequency.setValueAtTime(880, ctx.currentTime);
      gain.gain.setValueAtTime(0.06, ctx.currentTime);
      gain.gain.exponentialRampToValueAtTime(0.0001, ctx.currentTime + 0.08);
      osc.start();
      osc.stop(ctx.currentTime + 0.08);
    } else if (type === "park") {
      osc.type = "triangle";
      osc.frequency.setValueAtTime(440, ctx.currentTime);
      gain.gain.setValueAtTime(0.08, ctx.currentTime);
      gain.gain.exponentialRampToValueAtTime(0.0001, ctx.currentTime + 0.12);
      osc.start();
      osc.stop(ctx.currentTime + 0.12);
    } else if (type === "success") {
      osc.type = "sine";
      osc.frequency.setValueAtTime(587.33, ctx.currentTime);
      osc.frequency.setValueAtTime(880, ctx.currentTime + 0.08);
      gain.gain.setValueAtTime(0.08, ctx.currentTime);
      gain.gain.exponentialRampToValueAtTime(0.0001, ctx.currentTime + 0.22);
      osc.start();
      osc.stop(ctx.currentTime + 0.22);
    }
  } catch {
    // AudioContext muted or not permitted in current context
  }
}

export default function SalesPage() {
  const { t } = useLanguage();
  const auth = useOptionalAuth();
  const user = auth?.user;
  const { canManageRecords } = useBusinessPermissions();
  const methodLabel = (method: string) => ({ Cash: t("biz.methodCash"), "Bank transfer": t("biz.methodTransfer"), Card: t("biz.methodCard"), Other: t("biz.methodOther") }[method] ?? method);
  const queryClient = useQueryClient();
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

  const [createOpen, setCreateOpen] = useState(canManageRecords && params.get("create") === "1");
  const [editingSale, setEditingSale] = useState<Sale | null>(null);
  const [customerId, setCustomerId] = useState(params.get("customer") ?? "");
  const [isWalkIn, setIsWalkIn] = useState(false);
  const [items, setItems] = useState<DraftItem[]>([newItem()]);
  const [paymentAmount, setPaymentAmount] = useState(0);
  const [cashTendered, setCashTendered] = useState(0);
  const [paymentChoice, setPaymentChoice] = useState<"paid" | "partial" | "unpaid">("paid");
  const [paymentMethod, setPaymentMethod] = useState("Cash");
  const [discountAmount, setDiscountAmount] = useState(0);
  const [dueDate, setDueDate] = useState("");
  const [notes, setNotes] = useState("");
  const [formError, setFormError] = useState<string | null>(null);
  const formErrorRef = useRef<HTMLDivElement>(null);
  const [payingSale, setPayingSale] = useState<Sale | null>(null);
  const [laterPayment, setLaterPayment] = useState(0);
  const [laterMethod, setLaterMethod] = useState("Cash");
  const [receiptSale, setReceiptSale] = useState<Sale | null>(null);
  const [returningSale, setReturningSale] = useState<Sale | null>(null);

  // Reversal & Void state
  const [reversingPayment, setReversingPayment] = useState<{
    saleId: string;
    paymentId: string;
    amount: number;
    currency: string;
    method: string;
    saleNumber: string;
  } | null>(null);
  const [voidingSale, setVoidingSale] = useState<Sale | null>(null);

  // Barcode & rapid scan state
  const [barcodeQuery, setBarcodeQuery] = useState("");
  const barcodeInputRef = useRef<HTMLInputElement>(null);

  // Park / Held Orders state
  const [heldOrders, setHeldOrders] = useState<HeldOrder[]>(() => {
    try {
      const raw = localStorage.getItem("tenvora_held_orders");
      return raw ? JSON.parse(raw) : [];
    } catch {
      return [];
    }
  });
  const [heldOrdersOpen, setHeldOrdersOpen] = useState(false);

  useEffect(() => {
    try {
      localStorage.setItem("tenvora_held_orders", JSON.stringify(heldOrders));
    } catch {
      // ignore
    }
  }, [heldOrders]);

  const customersQuery = useQuery({
    queryKey: ["business-customers", "active"],
    queryFn: () => businessService.getCustomers(),
  });
  const productsQuery = useQuery({
    queryKey: ["products", "active"],
    queryFn: () => businessService.getProducts("", true),
  });
  const customers = useMemo(() => customersQuery.data ?? [], [customersQuery.data]);
  const products = useMemo(() => productsQuery.data ?? [], [productsQuery.data]);
  const { data: salesData, isLoading, isError, error, refetch, isFetching } = useQuery({
    queryKey: ["sales-paged", debouncedSearch, page],
    queryFn: () => businessService.getSalesPaged(debouncedSearch, undefined, undefined, undefined, page, pageSize),
  });
  const sales = salesData?.items ?? [];
  const totalCount = salesData?.totalCount ?? 0;

  const subtotal = useMemo(
    () => items.reduce((sum, item) => sum + item.quantity * item.unitPrice, 0),
    [items],
  );
  const effectiveDiscount = Math.min(Math.max(0, discountAmount), subtotal);
  const total = Math.max(0, subtotal - effectiveDiscount);
  const totalEstimatedCost = useMemo(
    () =>
      items.reduce((sum, item) => {
        const prod = products.find((p) => p.id === item.productId);
        return sum + (prod?.costPrice ?? 0) * item.quantity;
      }, 0),
    [items, products],
  );
  const totalEstimatedProfit = total - totalEstimatedCost;
  const orderMarginPercent = total > 0 ? Math.round((totalEstimatedProfit / total) * 100) : 0;
  const selectedCustomer = useMemo(
    () => customers.find((c) => c.id === customerId),
    [customers, customerId],
  );
  const walkInActive = isWalkIn || Boolean(selectedCustomer?.isWalkIn);
  const currency = products[0]?.currency || customers[0]?.currency || "VND";

  const customerOptions: ComboboxOption[] = useMemo(
    () =>
      customers.map((c) => ({
        id: c.id,
        label: c.name,
        sublabel: c.outstandingBalance > 0
          ? `${t("owes")}: ${businessMoney(c.outstandingBalance, c.currency)}`
          : undefined,
        data: c,
      })),
    [customers, t],
  );

  const productOptions: ComboboxOption[] = useMemo(
    () =>
      products.map((p) => ({
        id: p.id,
        label: p.name,
        sublabel: `/${p.unit} · ${p.trackInventory ? `${t("sales.stockShort")}: ${p.stockQuantity}` : t("products.serviceBadge")} · ${businessMoney(p.defaultPrice, p.currency)}`,
        data: p,
      })),
    [products, t],
  );

  const create = useMutation({
    mutationFn: () => {
      const payload = {
        customerId: isWalkIn ? undefined : customerId,
        isWalkIn: walkInActive,
        items,
        discountAmount: effectiveDiscount > 0 ? effectiveDiscount : undefined,
        dueDate: dueDate ? new Date(`${dueDate}T23:59:59Z`).toISOString() : undefined,
        paymentAmount: walkInActive || paymentChoice === "paid" ? total : paymentChoice === "unpaid" ? 0 : paymentAmount,
        paymentMethod,
        notes: notes || undefined,
      };
      return editingSale
        ? businessService.correctSale(editingSale.id, payload)
        : businessService.createSale(payload);
    },
    onSuccess: (sale) => {
      const wasCorrection = Boolean(editingSale);
      queryClient.invalidateQueries({ queryKey: queryKeys.salesPaged });
      queryClient.invalidateQueries({ queryKey: queryKeys.sales });
      queryClient.invalidateQueries({ queryKey: queryKeys.customers });
      queryClient.invalidateQueries({ queryKey: queryKeys.customersPaged });
      queryClient.invalidateQueries({ queryKey: ["business-customer"] });
      queryClient.invalidateQueries({ queryKey: queryKeys.products });
      queryClient.invalidateQueries({ queryKey: queryKeys.productsPaged });
      queryClient.invalidateQueries({ queryKey: queryKeys.dashboard() });
      setCreateOpen(false);
      setEditingSale(null);
      resetForm();
      playCashierSound("success");
      toast.success(
        wasCorrection
          ? t("correction.saleUpdated")
          : t("sales.toastSuccess"),
        {
          description: sale.outstandingBalance > 0
            ? t("sales.toastOwes", { name: sale.customerName, amount: businessMoney(sale.outstandingBalance, sale.currency) })
            : t("sales.toastPaidFull", { name: sale.customerName }),
          action: {
            label: t("sales.receiptBtn"),
            onClick: () => setReceiptSale(sale),
          },
        },
      );
    },
    onError: (error) =>
      toast.error(apiError(error, t("sales.toastError"))),
  });

  const openCorrectSale = (target: Sale) => {
    setEditingSale(target);
    setCustomerId(target.customerId);
    setIsWalkIn(false);
    setItems(
      target.items.map((item) => ({
        productId: item.productId,
        quantity: item.quantity,
        unitPrice: item.unitPrice,
      })),
    );
    if (target.paidAmount >= target.totalAmount) {
      setPaymentChoice("paid");
      setPaymentAmount(0);
    } else if (target.paidAmount <= 0) {
      setPaymentChoice("unpaid");
      setPaymentAmount(0);
    } else {
      setPaymentChoice("partial");
      setPaymentAmount(target.paidAmount);
    }
    const firstActivePayment = target.payments.find((p) => !p.isReversed);
    setPaymentMethod(firstActivePayment?.method || "Cash");
    setDiscountAmount(target.discountAmount ?? 0);
    setDueDate(target.dueDate ? target.dueDate.slice(0, 10) : "");
    setNotes(target.notes ?? "");
    setCreateOpen(true);
  };

  useEffect(() => {
    const correctId = params.get("correct");
    if (!correctId || !canManageRecords) return;
    let active = true;
    businessService
      .getSale(correctId)
      .then((found) => {
        if (active && found.status === "Posted") {
          openCorrectSale(found);
        }
      })
      .catch(() => {
        // Ignore invalid/unauthorized deep link
      });
    return () => {
      active = false;
    };
  }, [params, canManageRecords]);
  const pay = useMutation({
    mutationFn: () =>
      businessService.recordPayment(payingSale!.id, {
        amount: laterPayment,
        method: laterMethod,
      }),
    onSuccess: (sale) => {
      queryClient.invalidateQueries({ queryKey: queryKeys.salesPaged });
      queryClient.invalidateQueries({ queryKey: queryKeys.sales });
      queryClient.invalidateQueries({ queryKey: queryKeys.customers });
      queryClient.invalidateQueries({ queryKey: queryKeys.customersPaged });
      queryClient.invalidateQueries({ queryKey: queryKeys.dashboard() });
      setPayingSale(null);
      playCashierSound("success");
      toast.success(t("sales.payRecorded"), { description: sale.outstandingBalance > 0 ? t("sales.payRemaining", { amount: businessMoney(sale.outstandingBalance, sale.currency) }) : t("sales.payPaidFullDesc") });
    },
    onError: (error) =>
      toast.error(apiError(error, t("sales.payError"))),
  });

  const handleReversePayment = async (reason: string) => {
    if (!reversingPayment) return;
    await businessService.reverseSalePayment(reversingPayment.saleId, reversingPayment.paymentId, reason);
    queryClient.invalidateQueries({ queryKey: queryKeys.salesPaged });
    queryClient.invalidateQueries({ queryKey: queryKeys.sales });
    queryClient.invalidateQueries({ queryKey: queryKeys.customers });
    queryClient.invalidateQueries({ queryKey: queryKeys.customersPaged });
    queryClient.invalidateQueries({ queryKey: queryKeys.products });
    queryClient.invalidateQueries({ queryKey: queryKeys.productsPaged });
    queryClient.invalidateQueries({ queryKey: queryKeys.dashboard() });
  };

  const handleVoidSale = async (options: { reversePayments: boolean; reason?: string }) => {
    if (!voidingSale) return;
    await businessService.voidSale(voidingSale.id, options);
    queryClient.invalidateQueries({ queryKey: queryKeys.salesPaged });
    queryClient.invalidateQueries({ queryKey: queryKeys.sales });
    queryClient.invalidateQueries({ queryKey: queryKeys.customers });
    queryClient.invalidateQueries({ queryKey: queryKeys.customersPaged });
    queryClient.invalidateQueries({ queryKey: queryKeys.products });
    queryClient.invalidateQueries({ queryKey: queryKeys.productsPaged });
    queryClient.invalidateQueries({ queryKey: queryKeys.dashboard() });
  };

  function resetForm() {
    setCustomerId("");
    setIsWalkIn(false);
    setItems([newItem()]);
    setPaymentAmount(0);
    setCashTendered(0);
    setPaymentChoice("paid");
    setPaymentMethod("Cash");
    setDiscountAmount(0);
    setDueDate("");
    setNotes("");
    setFormError(null);
  }

  const handleSelectWalkIn = () => {
    setFormError(null);
    if (walkInActive) {
      setIsWalkIn(false);
      setCustomerId("");
      return;
    }
    setIsWalkIn(true);
    setCustomerId("");
    setPaymentChoice("paid");
    setPaymentAmount(0);
    toast.success(t("sales.walkInSelected"));
  };
  // Barcode & Rapid item matching
  const matchedProducts = useMemo(() => {
    const q = barcodeQuery.trim().toLowerCase();
    if (!q) return [];
    return products
      .filter(
        (p) =>
          p.isActive &&
          ((p.sku && p.sku.toLowerCase().includes(q)) ||
            p.name.toLowerCase().includes(q))
      )
      .slice(0, 5);
  }, [barcodeQuery, products]);

  const addProductToCart = (product: Product) => {
    setItems((prev) => {
      const existingIndex = prev.findIndex((item) => item.productId === product.id);
      if (existingIndex >= 0) {
        return prev.map((item, idx) =>
          idx === existingIndex ? { ...item, quantity: item.quantity + 1 } : item
        );
      }
      if (prev.length === 1 && !prev[0].productId) {
        return [{ productId: product.id, quantity: 1, unitPrice: product.defaultPrice }];
      }
      return [...prev, { productId: product.id, quantity: 1, unitPrice: product.defaultPrice }];
    });

    playCashierSound("scan");
    toast.success(`+1 ${product.name} (${businessMoney(product.defaultPrice, currency)})`);
  };

  const handleBarcodeSubmit = (e?: React.FormEvent) => {
    if (e) e.preventDefault();
    const q = barcodeQuery.trim().toLowerCase();
    if (!q) return;

    let target = products.find(
      (p) =>
        p.isActive &&
        ((p.sku && p.sku.toLowerCase() === q) || p.name.toLowerCase() === q)
    );

    if (!target && matchedProducts.length > 0) {
      target = matchedProducts[0];
    }

    if (target) {
      addProductToCart(target);
      setBarcodeQuery("");
    } else {
      toast.error(t("sales.barcodeNotFound", { query: barcodeQuery }));
    }
  };

  // Park & Resume Order Handlers
  const handleParkOrder = () => {
    const activeItems = items.filter((i) => i.productId);
    if (activeItems.length === 0) {
      toast.error(t("sales.parkNoItems"));
      return;
    }

    const cust = customers.find((c) => c.id === customerId);
    const custName = cust?.name || t("sales.walkInShort");
    const timeStr = new Date().toLocaleTimeString([], { hour: "2-digit", minute: "2-digit" });
    const defaultLabel = `${custName} (${timeStr})`;

    const newHeld: HeldOrder = {
      id: `held-${Date.now()}`,
      label: defaultLabel,
      customerId: customerId,
      customerName: custName,
      items: activeItems,
      total: total,
      notes: notes,
      heldAt: new Date().toISOString(),
    };

    playCashierSound("park");
    setHeldOrders((prev) => [newHeld, ...prev]);
    resetForm();
    setCreateOpen(false);
    toast.success(
      t("sales.orderParked", { label: defaultLabel }),
      {
        description: t("sales.orderParkedDesc"),
      }
    );
  };

  const handleResumeOrder = (held: HeldOrder) => {
    setCustomerId(held.customerId);
    setItems(held.items);
    setNotes(held.notes);
    setPaymentChoice("paid");
    setPaymentAmount(0);
    setHeldOrders((prev) => prev.filter((o) => o.id !== held.id));
    setHeldOrdersOpen(false);
    setCreateOpen(true);
    toast.success(t("sales.orderResumed", { label: held.label }));
  };

  const handleDiscardOrder = (heldId: string) => {
    setHeldOrders((prev) => prev.filter((o) => o.id !== heldId));
    toast.info(t("sales.orderDiscarded"));
  };

  function chooseProduct(index: number, productId: string, prodData?: Product) {
    setFormError(null);
    const product = prodData ?? products.find((p) => p.id === productId);
    const existingIndex = items.findIndex((item, i) => i !== index && item.productId === productId);
    if (existingIndex >= 0) {
      const addedQty = items[index]?.quantity || 1;
      setItems(
        items
          .map((item, i) =>
            i === existingIndex ? { ...item, quantity: item.quantity + addedQty } : item,
          )
          .filter((_, i) => i !== index),
      );
      toast.info(t("sales.mergedDuplicateLine"));
      return;
    }
    setItems(
      items.map((item, i) =>
        i === index
          ? { ...item, productId, unitPrice: product?.defaultPrice ?? 0 }
          : item,
      ),
    );
  }
  function updateItem(index: number, patch: Partial<DraftItem>) {
    setItems(
      items.map((item, i) => (i === index ? { ...item, ...patch } : item)),
    );
  }
  function submit(event: FormEvent) {
    event.preventDefault();
    const missingCustomer = !isWalkIn && !customerId;
    const missingProduct = items.some((item) => !item.productId);
    if (missingCustomer || missingProduct) {
      const message =
        missingCustomer && missingProduct
          ? t("sales.validationMissingBoth")
          : missingCustomer
          ? t("sales.validationMissingCustomer")
          : t("sales.validationMissingProduct");
      setFormError(message);
      toast.error(message);
      window.requestAnimationFrame(() => {
        formErrorRef.current?.scrollIntoView({ behavior: "smooth", block: "nearest" });
      });
      return;
    }
    if (walkInActive && paymentChoice !== "paid") {
      const message = t("sales.walkInCashOnly");
      setFormError(message);
      toast.error(message);
      window.requestAnimationFrame(() => {
        formErrorRef.current?.scrollIntoView({ behavior: "smooth", block: "nearest" });
      });
      return;
    }
    setFormError(null);
    create.mutate();
  }
  function openPayment(sale: Sale) {
    setPayingSale(sale);
    setLaterPayment(sale.outstandingBalance);
    setLaterMethod("Cash");
  }

  const handleExportCsv = async () => {
    if (exportingCsv || sales.length === 0) return;
    setExportingCsv(true);
    try {
      const allSales = (await businessService.getSalesPaged(debouncedSearch, undefined, undefined, undefined, 1, 5000)).items;
      if (allSales.length === 0) return;
      exportToCsv(
        `sales-${new Date().toISOString().split("T")[0]}`,
        [
          { header: t("sales.csvSaleNumber"), accessor: (s) => s.saleNumber },
          { header: t("reportGen.colCustomer"), accessor: (s) => s.customerName },
          { header: t("sales.csvSoldAt"), accessor: (s) => formatAppDateTime(s.soldAt) },
          { header: t("sales.csvItems"), accessor: (s) => s.items.map((i) => `${i.productName} (${i.quantity} ${i.unit})`).join("; ") },
          { header: t("sales.csvTotal"), accessor: (s) => s.totalAmount },
          { header: t("sales.csvPaid"), accessor: (s) => s.paidAmount },
          { header: t("reportGen.colOutstandingBalance"), accessor: (s) => s.outstandingBalance },
          { header: t("sales.csvPaymentStatus"), accessor: (s) => s.paymentStatus },
        ],
        allSales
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
          eyebrow={t("sales.eyebrow")}
          title={t("nav.sales")}
          description={t("sales.pageDesc")}
          actions={
            <div className="flex flex-wrap gap-2">
              {canManageRecords && <Button asChild variant="outline" className="gap-2"><Link to="/imports?type=sales"><FileUp className="h-4 w-4" />{t("biz.importInvoices")}</Link></Button>}
              {canManageRecords && heldOrders.length > 0 && (
                <Button
                  variant="outline"
                  onClick={() => setHeldOrdersOpen(true)}
                  className="gap-2 border-amber-300 bg-amber-50 text-amber-900 hover:bg-amber-100 dark:border-amber-800 dark:bg-amber-950/40 dark:text-amber-300 font-semibold"
                >
                  <PauseCircle className="h-4 w-4 text-amber-600" />
                  {t("sales.heldOrdersCount", { count: heldOrders.length })}
                </Button>
              )}
              {sales.length > 0 && (
                <Button variant="outline" onClick={handleExportCsv} disabled={exportingCsv} className="gap-2">
                  <Download className="h-4 w-4" />
                  {exportingCsv ? t("biz.exporting") : t("biz.exportCsv")}
                </Button>
              )}
              {canManageRecords && (
                <Button onClick={() => setCreateOpen(true)} className="gap-2">
                  <Plus className="h-4 w-4" />
                  {t("sales.newSaleBtn")}
                </Button>
              )}
            </div>
          }
        />
        <div className="relative max-w-xl">
          <Search className="absolute left-3 top-1/2 h-4 w-4 -translate-y-1/2 text-muted-foreground" />
          <Input
            value={search}
            onChange={(e) => {
              setSearch(e.target.value);
              setPage(1);
            }}
            placeholder={t("sales.searchPlaceholder")}
            className="pl-9"
          />
        </div>
        {isLoading ? (
          <LoadingState label={t("sales.loading")} />
        ) : isError ? (
          <QueryErrorState error={error} onRetry={() => { void refetch(); }} retrying={isFetching} />
        ) : sales.length === 0 ? (
          <EmptyState icon={ReceiptText} title={search ? t("sales.emptySearchTitle") : t("sales.emptyTitleNew")} description={search ? t("sales.emptySearchDesc") : t("sales.emptyDescNew")} action={!search && canManageRecords ? <Button onClick={() => setCreateOpen(true)}>{t("sales.recordFirst")}</Button> : undefined} />
        ) : (
          <div className="space-y-4">
            <div className="space-y-3">
              {sales.map((sale) => {
                const isVoided = sale.status === "Voided";
                return (
                  <article
                    key={sale.id}
                    className={`paper-card p-5 transition-colors sm:p-6 ${
                      isVoided ? "opacity-60 bg-muted/20 border-dashed" : "hover:border-primary/25"
                    }`}
                  >
                    <div className="flex flex-col justify-between gap-4 sm:flex-row sm:items-start">
                      <div>
                        <div className="flex flex-wrap items-center gap-2">
                          <span className="text-xs font-semibold text-muted-foreground">
                            {sale.saleNumber}
                          </span>
                          <StatusPill status={sale.paymentStatus} />
                          {sale.replacedBySaleId && (
                            <span className="inline-flex items-center rounded-full bg-amber-500/15 px-2 py-0.5 text-[11px] font-semibold text-amber-800 dark:text-amber-300">
                              {t("correction.replacedBadge")}
                            </span>
                          )}
                          {sale.replacesSaleId && (
                            <span className="inline-flex items-center rounded-full bg-primary/10 px-2 py-0.5 text-[11px] font-semibold text-primary">
                              {t("correction.correctedBadge")}
                            </span>
                          )}
                          {(sale.returnedAmount ?? 0) > 0 && (
                            <span className="inline-flex items-center rounded-full bg-amber-500/15 px-2 py-0.5 text-[11px] font-semibold text-amber-800 dark:text-amber-300">
                              {t("returns.returnedBadge", "Returned")}: {businessMoney(sale.returnedAmount ?? 0, sale.currency)}
                            </span>
                          )}
                        </div>
                        <Link
                          to={`/customers/${sale.customerId}`}
                          className="mt-2 block text-lg font-semibold hover:text-primary"
                        >
                          {sale.customerName}
                        </Link>
                        <p className="mt-1 text-sm text-muted-foreground">
                          {sale.items
                            .map(
                              (item) =>
                                `${item.quantity} ${item.unit} ${item.productName}`,
                            )
                            .join(" · ")}
                        </p>
                        <p className="mt-2 text-xs text-muted-foreground">
                          {formatAppDateTime(sale.soldAt)}
                          {sale.dueDate && (
                            <> · {t("sales.dueDateLabel", "Due")}: {formatAppDate(sale.dueDate)}</>
                          )}
                        </p>
                      </div>
                      <div className="sm:text-right">
                        <p className={`text-xl font-semibold ${isVoided ? "line-through text-muted-foreground" : ""}`}>
                          {businessMoney(sale.totalAmount, sale.currency)}
                        </p>
                        <p className="mt-1 text-sm text-muted-foreground">
                          {t("biz.paid")} {businessMoney(sale.paidAmount, sale.currency)}
                        </p>
                        {sale.outstandingBalance > 0 && !isVoided && (
                          <p className="mt-1 font-semibold text-amber-600">
                            {t("biz.owed")}{" "}
                            {businessMoney(
                              sale.outstandingBalance,
                              sale.currency,
                            )}
                          </p>
                        )}
                        <div className="mt-3 flex flex-wrap gap-2 justify-end">
                          <Button
                            size="sm"
                            variant="ghost"
                            onClick={() => setReceiptSale(sale)}
                            className="gap-1.5"
                          >
                            <Printer className="h-4 w-4" />
                            {t("sales.receiptBtn")}
                          </Button>
                          {canManageRecords && sale.outstandingBalance > 0 && !isVoided && (
                            <Button
                              size="sm"
                              variant="outline"
                              onClick={() => openPayment(sale)}
                              className="gap-1.5"
                            >
                              <WalletCards className="h-4 w-4" />
                              {t("sales.receivePayment")}
                            </Button>
                          )}
                          {canManageRecords && !isVoided && (
                            <>
                              <Button
                                size="sm"
                                variant="outline"
                                onClick={() => setReturningSale(sale)}
                                className="gap-1.5"
                              >
                                <RotateCcw className="h-3.5 w-3.5" />
                                {t("returns.action", "Return items")}
                              </Button>
                              <Button
                                size="sm"
                                variant="outline"
                                onClick={() => openCorrectSale(sale)}
                                className="gap-1.5"
                              >
                                <Pencil className="h-3.5 w-3.5" />
                                {t("correction.editOrder")}
                              </Button>
                              <Button
                                size="sm"
                                variant="ghost"
                                onClick={() => setVoidingSale(sale)}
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
                    {sale.payments.length > 0 && (
                      <div className="mt-4 border-t pt-4">
                        <p className="text-xs font-semibold uppercase tracking-wide text-muted-foreground">
                          {t("biz.paymentHistory")}
                        </p>
                        <div className="mt-2 flex flex-wrap gap-2">
                          {sale.payments.map((payment) => (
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
                                      saleId: sale.id,
                                      paymentId: payment.id,
                                      amount: payment.amount,
                                      currency: payment.currency,
                                      method: payment.method,
                                      saleNumber: sale.saleNumber,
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
        open={createOpen}
        onOpenChange={(nextOpen) => {
          setCreateOpen(nextOpen);
          if (!nextOpen) {
            setEditingSale(null);
            resetForm();
          }
        }}
      >
        <DialogContent className="max-h-[90vh] overflow-y-auto overflow-x-hidden sm:max-w-2xl">
          <DialogHeader className="pr-10 text-left">
            <span className="notebook-label w-fit">{t("sales.slipLabel")}</span>
            <DialogTitle className="mt-2">
              {editingSale
                ? `${t("correction.editOrder")} · ${editingSale.saleNumber}`
                : t("sales.newSaleBtn")}
            </DialogTitle>
            <DialogDescription>{t("sales.slipDesc")}</DialogDescription>
          </DialogHeader>
          {editingSale && (
            <div className="rounded-xl border border-amber-500/30 bg-amber-500/10 p-3 text-xs text-amber-900 dark:text-amber-200">
              {t("correction.auditNotice")}
            </div>
          )}
          {customersQuery.isError || productsQuery.isError ? (
            <QueryErrorState error={customersQuery.error ?? productsQuery.error} retrying={customersQuery.isFetching || productsQuery.isFetching} onRetry={() => { void customersQuery.refetch(); void productsQuery.refetch(); }} />
          ) : customersQuery.isPending || productsQuery.isPending ? <LoadingState /> : (
          <form onSubmit={submit} className="min-w-0 max-w-full space-y-5">
            <div className="space-y-2">
              <div className="flex flex-wrap items-center justify-between gap-2">
                <Label>{t("sales.whoBought")} *</Label>
                <Button
                  type="button"
                  variant={walkInActive ? "default" : "outline"}
                  size="sm"
                  aria-pressed={walkInActive}
                  onClick={handleSelectWalkIn}
                  className={
                    walkInActive
                      ? "h-8 text-xs gap-1.5 font-semibold border border-primary bg-primary text-primary-foreground shadow-xs"
                      : "h-8 text-xs gap-1.5 font-medium border border-border bg-card text-muted-foreground hover:border-primary/40 hover:bg-secondary/60 hover:text-foreground"
                  }
                >
                  {walkInActive ? <Check className="h-3.5 w-3.5" /> : <Zap className="h-3.5 w-3.5" />}
                  {t("sales.walkInQuick")}
                </Button>
              </div>
              {customers.length === 0 && !customerId && !isWalkIn ? (
                <PrerequisiteNotice
                  icon={UserPlus}
                  title={t("sales.noCustomersTitle")}
                  description={t("sales.noCustomersDesc")}
                  action={
                    <div className="flex flex-wrap gap-2">
                      <Button type="button" asChild><Link to="/customers?create=1&returnTo=%2Fsales%3Fcreate%3D1"><Plus />{t("sales.createCustomer")}</Link></Button>
                      <Button type="button" variant="outline" onClick={handleSelectWalkIn}><Zap className="h-4 w-4" />{t("sales.walkInQuick")}</Button>
                    </div>
                  }
                />
              ) : (
                <div className="flex flex-col gap-2 sm:flex-row">
                  <CreatableCombobox
                    value={customerId}
                    onChange={(val, item) => {
                      setFormError(null);
                      setIsWalkIn(Boolean(item?.isWalkIn));
                      setCustomerId(val);
                      if (item?.isWalkIn) {
                        setPaymentChoice("paid");
                        setPaymentAmount(0);
                      }
                    }}
                    options={customerOptions}
                    entityType="customer"
                    placeholder={
                      isWalkIn
                        ? t("sales.walkInPaidFull")
                        : t("sales.searchCustomerPlaceholder")
                    }
                    searchPlaceholder={t("sales.searchCustomerInput")}
                    className="flex-1"
                  />
                </div>
              )}
              {selectedCustomer && selectedCustomer.outstandingBalance > 0 && (
                <div className="flex items-center justify-between rounded-xl border border-amber-500/30 bg-amber-500/10 p-3 text-xs text-amber-800 dark:text-amber-300">
                  <span className="flex items-center gap-1.5 font-medium">
                    <AlertTriangle className="h-4 w-4 shrink-0 text-amber-600 dark:text-amber-400" />
                    {t("sales.existingDebtAlert", { name: selectedCustomer.name, amount: businessMoney(selectedCustomer.outstandingBalance, selectedCustomer.currency) })}
                  </span>
                  <Link
                    to={`/customers/${selectedCustomer.id}`}
                    target="_blank"
                    className="font-bold underline hover:text-primary shrink-0 ml-2"
                  >
                    {t("sales.viewStatementLink")}
                  </Link>
                </div>
              )}
            </div>
            <div className="min-w-0 max-w-full space-y-3">
              <div className="flex flex-wrap items-center justify-between gap-2">
                <Label>{t("sales.whatBought")} *</Label>
                {products.length > 0 && <div className="flex flex-wrap items-center gap-2">
                  <Button type="button" size="sm" variant="ghost" asChild><Link to="/products?create=1&returnTo=%2Fsales%3Fcreate%3D1"><Plus className="mr-1 h-3 w-3" />{t("biz.newProductShort")}</Link></Button>
                  <Button type="button" size="sm" variant="outline" onClick={() => setItems([...items, newItem()])}><Plus className="mr-1 h-3 w-3" />{t("biz.addLine")}</Button>
                </div>}
              </div>

              {products.length > 0 && (
                <div className="min-w-0 max-w-full overflow-hidden rounded-xl border bg-muted/40 p-2.5 space-y-2">
                  <div className="flex min-w-0 max-w-full items-center gap-2">
                    <div className="flex h-8 w-8 shrink-0 items-center justify-center rounded-lg bg-primary/10 text-primary">
                      <ScanBarcode className="h-4 w-4" />
                    </div>
                    <Input
                      ref={barcodeInputRef}
                      value={barcodeQuery}
                      onChange={(e) => setBarcodeQuery(e.target.value)}
                      onKeyDown={(e) => {
                        if (e.key === "Enter") {
                          e.preventDefault();
                          if (e.nativeEvent.isComposing || e.keyCode === 229) {
                            return;
                          }
                          handleBarcodeSubmit();
                        }
                      }}
                      placeholder={t("sales.barcodePlaceholder")}
                      className="h-8 min-w-0 flex-1 border-0 bg-background/90 shadow-none text-xs"
                    />
                    {barcodeQuery && (
                      <Button
                        type="button"
                        size="sm"
                        variant="ghost"
                        onClick={() => setBarcodeQuery("")}
                        className="h-7 w-7 p-0 shrink-0"
                      >
                        <X className="h-3.5 w-3.5" />
                      </Button>
                    )}
                    <Button
                      type="button"
                      size="sm"
                      variant="secondary"
                      onClick={() => handleBarcodeSubmit()}
                      disabled={!barcodeQuery.trim()}
                      className="h-8 text-xs font-semibold px-3 shrink-0"
                    >
                      {t("sales.addBtn")}
                    </Button>
                  </div>
                  {matchedProducts.length > 0 && barcodeQuery.trim() && (
                    <div className="flex flex-wrap items-center gap-1.5 pt-1.5 border-t border-border/50">
                      <span className="text-[10px] text-muted-foreground uppercase font-bold mr-1">
                        {t("sales.suggestions")}
                      </span>
                      {matchedProducts.map((p) => (
                        <button
                          key={p.id}
                          type="button"
                          onClick={() => {
                            addProductToCart(p);
                            setBarcodeQuery("");
                          }}
                          className="inline-flex items-center gap-1 rounded-md bg-background px-2.5 py-1 text-xs border border-border/70 hover:border-primary hover:text-primary transition-colors text-left font-medium"
                        >
                          <Plus className="h-3 w-3 text-primary" />
                          <span>{p.name}</span>
                          {p.sku && <span className="text-[10px] text-muted-foreground">({p.sku})</span>}
                          <span className="font-bold text-foreground ml-1">
                            {businessMoney(p.defaultPrice, p.currency)}
                          </span>
                        </button>
                      ))}
                    </div>
                  )}
                </div>
              )}

              {products.length === 0 ? (
                <PrerequisiteNotice
                  icon={PackagePlus}
                  title={t("sales.noProductsTitle")}
                  description={t("sales.noProductsDesc")}
                  action={<Button type="button" asChild><Link to="/products?create=1&returnTo=%2Fsales%3Fcreate%3D1"><Plus />{t("biz.createProduct")}</Link></Button>}
                />
              ) : items.map((item, index) => {
                const product = products.find((p) => p.id === item.productId);
                return (
                  <div
                    key={index}
                    className="grid gap-3 rounded-2xl border bg-background/35 p-4 sm:grid-cols-[1fr_110px_140px_auto] sm:items-end"
                  >
                    <div className="space-y-1">
                      <Label htmlFor={`sale-item-product-${index}`} className="text-xs font-medium text-muted-foreground">
                        {t("common.product")}
                      </Label>
                      <CreatableCombobox
                        id={`sale-item-product-${index}`}
                        value={item.productId}
                        onChange={(value, prod) => chooseProduct(index, value, prod)}
                        options={productOptions}
                        entityType="product"
                        placeholder={t("sales.chooseProduct")}
                        searchPlaceholder={t("sales.searchProductInput")}
                      />
                    </div>
                    <div className="space-y-1">
                      <Label htmlFor={`sale-item-qty-${index}`} className="text-xs font-medium text-muted-foreground">
                        {t("sales.qtyShort")}
                      </Label>
                      <Input
                        id={`sale-item-qty-${index}`}
                        aria-label={t("common.quantity")}
                        type="number"
                        min="0.0001"
                        step="0.0001"
                        value={item.quantity}
                        onChange={(e) =>
                          updateItem(index, {
                            quantity: Number(e.target.value),
                          })
                        }
                      />
                    </div>
                    <div className="space-y-1">
                      <Label htmlFor={`sale-item-price-${index}`} className="text-xs font-medium text-muted-foreground">
                        {t("sales.unitPrice")}
                      </Label>
                      <CurrencyInput
                        id={`sale-item-price-${index}`}
                        aria-label={t("sales.unitPrice")}
                        currency={product?.currency ?? currency}
                        allowEmptyZero={false}
                        min="0"
                        step="0.0001"
                        value={item.unitPrice}
                        onValueChange={(unitPrice) =>
                          updateItem(index, { unitPrice })
                        }
                      />
                    </div>
                    <Button
                      type="button"
                      size="icon"
                      variant="ghost"
                      className="justify-self-end"
                      disabled={items.length === 1}
                      onClick={() =>
                        setItems(items.filter((_, i) => i !== index))
                      }
                    >
                      <Minus size={16} />
                    </Button>
                    {product && (
                      <div className="flex flex-wrap items-center justify-between gap-2 text-xs sm:col-span-4 pt-1">
                        <span className="text-muted-foreground">
                          {item.quantity} {product.unit} × {businessMoney(item.unitPrice, product.currency)} ={" "}
                          <strong className="text-foreground">{businessMoney(item.quantity * item.unitPrice, product.currency)}</strong>
                        </span>

                        <div className="flex flex-wrap items-center gap-1.5">
                          {product.trackInventory && (
                            item.quantity > product.stockQuantity ? (
                              <span className="inline-flex items-center gap-1 font-bold text-destructive bg-destructive/10 px-2 py-0.5 rounded-md">
                                <AlertTriangle className="h-3 w-3" />
                                {t("sales.exceedsStock")} {product.stockQuantity} {product.unit} {t("sales.available")}
                              </span>
                            ) : (
                              <span className="text-muted-foreground bg-muted px-2 py-0.5 rounded-md text-[11px] font-medium">
                                {t("sales.stockColon")} {product.stockQuantity} {product.unit}
                              </span>
                            )
                          )}

                          {product.costPrice > 0 && item.unitPrice > 0 && (
                            <span className="text-emerald-700 dark:text-emerald-400 font-semibold bg-emerald-500/10 px-2 py-0.5 rounded-md text-[11px]">
                              {t("sales.estLineProfit")} {businessMoney((item.unitPrice - product.costPrice) * item.quantity, currency)} ({Math.round(((item.unitPrice - product.costPrice) / item.unitPrice) * 100)}%)
                            </span>
                          )}
                        </div>
                      </div>
                    )}
                  </div>
                );
              })}
            </div>
            <div className="grid gap-3 sm:grid-cols-2">
              <div className="space-y-1.5">
                <Label htmlFor="sale-discount" className="text-xs font-semibold">
                  {t("sales.discount", "Discount")} <span className="font-normal text-muted-foreground">({t("common.optional", "optional")})</span>
                </Label>
                <CurrencyInput
                  id="sale-discount"
                  currency={currency}
                  min="0"
                  max={subtotal}
                  step="0.0001"
                  value={discountAmount}
                  onValueChange={setDiscountAmount}
                />
              </div>
              <div className="space-y-1.5">
                <Label htmlFor="sale-due-date" className="text-xs font-semibold">
                  {t("sales.dueDate", "Payment due date")} <span className="font-normal text-muted-foreground">({t("common.optional", "optional")})</span>
                </Label>
                <Input
                  id="sale-due-date"
                  type="date"
                  value={dueDate}
                  onChange={(e) => setDueDate(e.target.value)}
                />
              </div>
            </div>
            <div className="rounded-2xl border bg-accent/55 p-5 space-y-2">
              {effectiveDiscount > 0 && (
                <div className="space-y-1 border-b border-border/60 pb-2 text-xs text-muted-foreground">
                  <div className="flex items-center justify-between">
                    <span>{t("sales.subtotal", "Subtotal")}</span>
                    <span className="tabular-nums font-medium">{businessMoney(subtotal, currency)}</span>
                  </div>
                  <div className="flex items-center justify-between text-amber-700 dark:text-amber-300">
                    <span>{t("sales.discount", "Discount")}</span>
                    <span className="tabular-nums font-medium">-{businessMoney(effectiveDiscount, currency)}</span>
                  </div>
                </div>
              )}
              <div className="flex items-center justify-between">
                <div>
                  <span className="text-sm font-bold">{t("common.total")}</span>
                  {totalEstimatedCost > 0 && total > 0 && (
                    <p className="text-xs font-semibold text-emerald-700 dark:text-emerald-400 mt-1">
                      {t("sales.estGrossProfit")} {businessMoney(totalEstimatedProfit, currency)} ({orderMarginPercent}%)
                    </p>
                  )}
                </div>
                <span className="tabular-nums text-2xl font-bold">
                  {businessMoney(total, currency)}
                </span>
              </div>
            </div>
            <fieldset className="space-y-3"><legend className="text-sm font-bold">{t("sales.didTheyPay")}</legend><div className="grid gap-2 sm:grid-cols-3">{([
              ["paid", t("sales.paidInFull")], ["partial", t("sales.partlyPaid")], ["unpaid", t("sales.notPaidYet")],
            ] as const).map(([value, label]) => {
              const disabledOption = walkInActive && value !== "paid";
              return (
                <button
                  key={value}
                  type="button"
                  disabled={disabledOption}
                  onClick={() => { setPaymentChoice(value); if (value === "unpaid") setPaymentAmount(0); }}
                  className={`friendly-focus flex min-h-12 items-center justify-center gap-2 rounded-xl border px-3 text-sm font-bold transition-colors ${paymentChoice === value ? "border-primary bg-accent text-primary" : "bg-card hover:bg-secondary"} ${disabledOption ? "opacity-50 cursor-not-allowed" : ""}`}
                >
                  {paymentChoice === value && <Check size={16} />}{label}
                </button>
              );
            })}</div>
            {walkInActive && (
              <p className="text-xs text-muted-foreground">
                {t("sales.walkInCashOnly")}
              </p>
            )}
            </fieldset>
            {paymentChoice === "partial" && <div className="grid gap-4 sm:grid-cols-2">
              <div className="space-y-2">
                <Label htmlFor="initial-payment">{t("sales.howMuchPaid")}</Label>
                <CurrencyInput
                  id="initial-payment"
                  currency={currency}
                  min="0"
                  max={total}
                  step="0.0001"
                  value={paymentAmount}
                  onValueChange={setPaymentAmount}
                />
                <p className="text-xs text-muted-foreground">
                  {t("sales.stillOwe")}{" "}
                  {businessMoney(Math.max(0, total - paymentAmount), currency)}
                </p>
              </div>
              <div className="space-y-2">
                <Label>{t("biz.paymentMethod")}</Label>
                <Select value={paymentMethod} onValueChange={setPaymentMethod}>
                  <SelectTrigger>
                    <SelectValue />
                  </SelectTrigger>
                  <SelectContent>
                    <SelectItem value="Cash">{methodLabel("Cash")}</SelectItem>
                    <SelectItem value="Bank transfer">{methodLabel("Bank transfer")}</SelectItem>
                    <SelectItem value="Card">{methodLabel("Card")}</SelectItem>
                    <SelectItem value="Other">{methodLabel("Other")}</SelectItem>
                  </SelectContent>
                </Select>
              </div></div>}
            {paymentChoice === "paid" && (
              <div className="grid gap-3 sm:grid-cols-2 items-center rounded-xl bg-accent/40 p-3.5 border">
                <div className="space-y-0.5">
                  <p className="text-xs text-muted-foreground uppercase font-bold tracking-wider">
                    {t("sales.paidInFullUpper")}
                  </p>
                  <p className="text-xl font-bold text-primary">
                    {businessMoney(total, currency)}
                  </p>
                </div>
                <div className="space-y-1.5">
                  <Label className="text-xs font-semibold">{t("biz.paymentMethod")}</Label>
                  <Select value={paymentMethod} onValueChange={setPaymentMethod}>
                    <SelectTrigger className="h-9 text-xs bg-background">
                      <SelectValue />
                    </SelectTrigger>
                    <SelectContent>
                      <SelectItem value="Cash">{methodLabel("Cash")}</SelectItem>
                      <SelectItem value="Bank transfer">{methodLabel("Bank transfer")}</SelectItem>
                      <SelectItem value="Card">{methodLabel("Card")}</SelectItem>
                      <SelectItem value="Other">{methodLabel("Other")}</SelectItem>
                    </SelectContent>
                  </Select>
                </div>
                {paymentMethod === "Cash" && total > 0 && (
                  <div className="sm:col-span-2 grid gap-3 sm:grid-cols-2 items-end pt-2 border-t border-border/50">
                    <div className="space-y-1">
                      <Label htmlFor="cash-tendered" className="text-xs font-semibold">
                        {t("sales.cashTendered")}
                      </Label>
                      <CurrencyInput
                        id="cash-tendered"
                        currency={currency}
                        value={cashTendered}
                        onValueChange={setCashTendered}
                        className="h-9 bg-background text-sm"
                      />
                    </div>
                    {cashTendered >= total && (
                      <div className="flex items-center justify-between rounded-lg bg-background px-3 py-2 border text-xs">
                        <span className="font-semibold text-muted-foreground">
                          {t("sales.changeDue")}
                        </span>
                        <span className="tabular-nums text-sm font-bold text-primary">
                          {businessMoney(cashTendered - total, currency)}
                        </span>
                      </div>
                    )}
                  </div>
                )}
              </div>
            )}
            <div className="space-y-2">
              <Label htmlFor="sale-notes">{t("sales.notesLabel")} <span className="font-normal text-muted-foreground">({t("common.optional")})</span></Label>
              <Textarea
                id="sale-notes"
                value={notes}
                onChange={(e) => setNotes(e.target.value)}
              />
            </div>
            {formError && (
              <div
                ref={formErrorRef}
                role="alert"
                aria-live="assertive"
                className="flex items-start gap-2 rounded-xl border border-destructive/35 bg-destructive/10 px-3.5 py-2.5 text-sm font-medium text-destructive"
              >
                <AlertTriangle className="mt-0.5 h-4 w-4 shrink-0" />
                <span>{formError}</span>
              </div>
            )}
            <DialogFooter className="gap-2 sm:gap-0">
              <div className="flex items-center gap-2 mr-auto">
                {items.some((i) => i.productId) && (
                  <Button
                    type="button"
                    variant="outline"
                    onClick={handleParkOrder}
                    className="gap-1.5 border-dashed border-amber-300 text-amber-900 bg-amber-50/60 hover:bg-amber-100 dark:border-amber-700 dark:bg-amber-950/40 dark:text-amber-300 text-xs h-9"
                  >
                    <PauseCircle className="h-4 w-4 text-amber-600" />
                    {t("sales.parkOrderBtn")}
                  </Button>
                )}
              </div>
              <Button
                type="button"
                variant="outline"
                onClick={() => setCreateOpen(false)}
              >
                {t("common.cancel")}
              </Button>
              <Button
                disabled={
                  create.isPending ||
                  products.length === 0
                }
              >
                {create.isPending ? t("sales.savingSale") : t("sales.saveSale")}
              </Button>
            </DialogFooter>
          </form>
          )}
        </DialogContent>
      </Dialog>

      {/* Held / Parked Orders Dialog */}
      <Dialog open={heldOrdersOpen} onOpenChange={setHeldOrdersOpen}>
        <DialogContent className="sm:max-w-lg">
          <DialogHeader>
            <DialogTitle className="flex items-center gap-2">
              <PauseCircle className="h-5 w-5 text-amber-600" />
              <span>{t("sales.heldModalTitle")}</span>
            </DialogTitle>
            <DialogDescription>
              {t("sales.heldModalDesc")}
            </DialogDescription>
          </DialogHeader>

          {heldOrders.length === 0 ? (
            <div className="py-8 text-center text-sm text-muted-foreground">
              {t("sales.heldEmpty")}
            </div>
          ) : (
            <div className="space-y-3 max-h-[60vh] overflow-y-auto pr-1">
              {heldOrders.map((held) => (
                <div
                  key={held.id}
                  className="rounded-xl border bg-card p-4 space-y-3 transition-colors hover:border-amber-300 dark:hover:border-amber-800"
                >
                  <div className="flex items-start justify-between gap-2">
                    <div>
                      <h4 className="font-bold text-sm">{held.label}</h4>
                      <p className="text-xs text-muted-foreground flex items-center gap-1 mt-0.5">
                        <Clock className="h-3 w-3" />
                        {new Date(held.heldAt).toLocaleTimeString([], { hour: "2-digit", minute: "2-digit" })} ·{" "}
                        {held.items.length} {t("sales.itemsWord")}
                      </p>
                    </div>
                    <span className="tabular-nums font-bold text-base text-primary">
                      {businessMoney(held.total, currency)}
                    </span>
                  </div>

                  <div className="flex items-center justify-end gap-2 border-t pt-2.5">
                    <Button
                      size="sm"
                      variant="ghost"
                      onClick={() => handleDiscardOrder(held.id)}
                      className="h-8 text-xs text-destructive hover:bg-destructive/10 gap-1"
                    >
                      <Trash2 className="h-3.5 w-3.5" />
                      {t("sales.discardBtn")}
                    </Button>
                    <Button
                      size="sm"
                      onClick={() => handleResumeOrder(held)}
                      className="h-8 text-xs gap-1.5 bg-amber-600 hover:bg-amber-700 text-white"
                    >
                      <PlayCircle className="h-3.5 w-3.5" />
                      {t("sales.resumeBtn")}
                    </Button>
                  </div>
                </div>
              ))}
            </div>
          )}

          <DialogFooter>
            <Button variant="outline" onClick={() => setHeldOrdersOpen(false)}>
              {t("common.cancel")}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>

      <Dialog
        open={!!payingSale}
        onOpenChange={(open) => !open && setPayingSale(null)}
      >
        <DialogContent className="sm:max-w-md">
          <DialogHeader>
            <DialogTitle>{t("sales.receivePayment")}</DialogTitle>
            <DialogDescription>{t("sales.receivePaymentDesc")}</DialogDescription>
          </DialogHeader>
          {payingSale && (
            <form
              onSubmit={(event) => {
                event.preventDefault();
                pay.mutate();
              }}
              className="space-y-4"
            >
              <div className="rounded-xl bg-secondary/60 p-4">
                <p className="font-semibold">{payingSale.customerName}</p>
                <p className="mt-1 text-sm text-muted-foreground">
                  {t("biz.outstanding")}{" "}
                  {businessMoney(
                    payingSale.outstandingBalance,
                    payingSale.currency,
                  )}
                </p>
              </div>
              <div className="space-y-2">
                <Label htmlFor="payment-amount">{t("common.amount")} *</Label>
                <CurrencyInput
                  id="payment-amount"
                  autoFocus
                  required
                  currency={payingSale.currency}
                  min="0.0001"
                  max={payingSale.outstandingBalance}
                  step="0.0001"
                  value={laterPayment}
                  onValueChange={setLaterPayment}
                />
              </div>
              <div className="space-y-2">
                <Label>{t("biz.methodShort")}</Label>
                <Select value={laterMethod} onValueChange={setLaterMethod}>
                  <SelectTrigger>
                    <SelectValue />
                  </SelectTrigger>
                  <SelectContent>
                    <SelectItem value="Cash">{methodLabel("Cash")}</SelectItem>
                    <SelectItem value="Bank transfer">{methodLabel("Bank transfer")}</SelectItem>
                    <SelectItem value="Card">{methodLabel("Card")}</SelectItem>
                    <SelectItem value="Other">{methodLabel("Other")}</SelectItem>
                  </SelectContent>
                </Select>
              </div>
              <DialogFooter>
                <Button
                  type="button"
                  variant="outline"
                  onClick={() => setPayingSale(null)}
                >
                  {t("common.cancel")}
                </Button>
                <Button disabled={pay.isPending}>
                  {pay.isPending ? t("biz.recording") : t("biz.recordPayment")}
                </Button>
              </DialogFooter>
            </form>
          )}
        </DialogContent>
      </Dialog>
      <ReceiptModal
        open={!!receiptSale}
        onOpenChange={(open) => !open && setReceiptSale(null)}
        sale={receiptSale}
        companyName={user?.companyName}
        bankBin={user?.bankBin}
        bankAccountNumber={user?.bankAccountNumber}
        bankAccountName={user?.bankAccountName}
        receiptFooter={user?.receiptFooter}
      />
      {reversingPayment && (
        <PaymentReversalModal
          open={!!reversingPayment}
          onOpenChange={(open) => !open && setReversingPayment(null)}
          paymentId={reversingPayment.paymentId}
          paymentAmount={reversingPayment.amount}
          paymentCurrency={reversingPayment.currency}
          paymentMethod={reversingPayment.method}
          referenceDocNumber={reversingPayment.saleNumber}
          onConfirm={handleReversePayment}
        />
      )}
      <SaleReturnModal
        open={!!returningSale}
        onOpenChange={(open) => !open && setReturningSale(null)}
        sale={returningSale}
      />
      {voidingSale && (
        <VoidDocumentModal
          open={!!voidingSale}
          onOpenChange={(open) => !open && setVoidingSale(null)}
          documentType="sale"
          documentNumber={voidingSale.saleNumber}
          totalAmountFormatted={businessMoney(voidingSale.totalAmount, voidingSale.currency)}
          hasPayments={voidingSale.payments.some((p) => !p.isReversed)}
          onConfirm={handleVoidSale}
        />
      )}
    </DashboardLayout>
  );
}
