import { FormEvent, useEffect, useMemo, useState } from "react";
import { Link, useNavigate, useSearchParams } from "react-router-dom";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { AlertTriangle, Boxes, Download, History, Package, Pencil, Plus, Search, SlidersHorizontal, Trash2, TrendingUp, Upload } from "lucide-react";
import { toast } from "sonner";
import { QueryErrorState } from "@/components/business/QueryErrorState";
import { DashboardLayout } from "@/components/DashboardLayout";
import { EmptyState, LoadingState, PageHeader } from "@/components/business/BusinessUI";
import { PaginationBar } from "@/components/business/PaginationBar";
import { SafeDeleteDialog } from "@/components/business/SafeDeleteDialog";
import { RecordImageField } from "@/components/business/RecordImageField";
import { StockAdjustmentModal } from "@/components/business/StockAdjustmentModal";
import { StockAdjustmentHistoryModal } from "@/components/business/StockAdjustmentHistoryModal";
import { UnitCombobox } from "@/components/business/UnitCombobox";
import { Button } from "@/components/ui/button";
import { CurrencyInput } from "@/components/ui/currency-input";
import { Dialog, DialogContent, DialogDescription, DialogFooter, DialogHeader, DialogTitle } from "@/components/ui/dialog";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { Textarea } from "@/components/ui/textarea";
import { useLanguage } from "@/contexts/LanguageContext";
import { useBusinessPermissions } from "@/hooks/useBusinessPermissions";
import { exportToCsv } from "@/lib/csvExport";
import { useDebouncedValue } from "@/hooks/useDebouncedValue";
import { queryKeys } from "@/lib/queryKeys";
import { resolveRecordMediaUrl } from "@/lib/imageUpload";
import { apiError, businessMoney, businessService, Product, ProductInput } from "@/services/businessService";

const createEmptyProduct = (defaultUnit: string): ProductInput => ({
  name: "",
  sku: "",
  category: "",
  unit: defaultUnit,
  defaultPrice: 0,
  costPrice: 0,
  stockQuantity: 0,
  minStockLevel: 0,
  trackInventory: true,
  notes: "",
  imageDataUrl: undefined,
  removeImage: false,
  isActive: true,
});

export default function ProductsPage() {
  const { t } = useLanguage();
  const { canManageRecords } = useBusinessPermissions();
  const queryClient = useQueryClient();
  const navigate = useNavigate();
  const [params, setSearchParams] = useSearchParams();
  const returnTo = params.get("returnTo");
  const initialStock = params.get("stock");
  const initialCategory = params.get("category") ?? "";
  const [search, setSearch] = useState(params.get("search") ?? "");
  const debouncedSearch = useDebouncedValue(search, 300);
  const [exportingCsv, setExportingCsv] = useState(false);
  const [statusFilter, setStatusFilter] = useState<"active" | "archived" | "all">("active");
  const [stockFilter, setStockFilter] = useState<"all" | "low_stock" | "out_of_stock">(
    initialStock === "low_stock" || initialStock === "out_of_stock" ? initialStock : "all",
  );
  const [categoryFilter, setCategoryFilter] = useState(initialCategory);
  const [page, setPage] = useState(1);

  useEffect(() => {
    const qSearch = params.get("search");
    if (qSearch !== null) {
      setSearch(qSearch);
      setPage(1);
    }
    const qStock = params.get("stock");
    if (qStock === "low_stock" || qStock === "out_of_stock") {
      setStockFilter(qStock);
      setPage(1);
    } else if (qStock === "all") {
      setStockFilter("all");
      setPage(1);
    }
    const qCategory = params.get("category");
    if (qCategory !== null) {
      setCategoryFilter(qCategory);
      setPage(1);
    }
  }, [params]);
  const defaultUnit = t("products.defaultUnit");
  const [dialogOpen, setDialogOpen] = useState(params.get("create") === "1");
  const [editing, setEditing] = useState<Product | null>(null);
  const [deletingProduct, setDeletingProduct] = useState<Product | null>(null);
  const [form, setForm] = useState<ProductInput>(() => createEmptyProduct(defaultUnit));

  // Stock Adjustment modals
  const [adjustModalProduct, setAdjustModalProduct] = useState<Product | null>(null);
  const [historyModalProduct, setHistoryModalProduct] = useState<Product | null>(null);
  const [globalHistoryOpen, setGlobalHistoryOpen] = useState(false);

  const activeParam = statusFilter === "all" ? undefined : statusFilter === "active";
  const stockParam = stockFilter === "all" ? undefined : stockFilter;
  const categoryParam = categoryFilter.trim() || undefined;

  const { data: pagedResult, isLoading, isError, error, refetch, isFetching } = useQuery({
    queryKey: [...queryKeys.productsPaged, debouncedSearch, statusFilter, stockFilter, categoryFilter, page],
    queryFn: () => {
      if (categoryParam) {
        return businessService.getProductsPaged(debouncedSearch, activeParam, page, 20, stockParam, categoryParam);
      }
      return stockParam
        ? businessService.getProductsPaged(debouncedSearch, activeParam, page, 20, stockParam)
        : businessService.getProductsPaged(debouncedSearch, activeParam, page, 20);
    },
  });

  const { data: categoriesData } = useQuery({
    queryKey: queryKeys.productCategories,
    queryFn: () => businessService.getProductCategories(),
  });
  const categories = useMemo(() => categoriesData ?? [], [categoriesData]);

  const products = useMemo(() => pagedResult?.items ?? [], [pagedResult?.items]);
  const totalCount = pagedResult?.totalCount ?? 0;
  const totalPages = pagedResult?.totalPages ?? 1;

  const { data: allProducts } = useQuery({
    queryKey: queryKeys.productsSummary,
    queryFn: () => businessService.getProducts(),
  });

  const kpiMetrics = useMemo(() => {
    if (!allProducts || allProducts.length === 0) return null;
    const tracked = allProducts.filter((p) => p.trackInventory);
    const lowStockCount = tracked.filter(
      (p) => (p.stockQuantity ?? 0) <= (p.minStockLevel ?? 0) && (p.stockQuantity ?? 0) > 0,
    ).length;
    const outOfStockCount = tracked.filter((p) => (p.stockQuantity ?? 0) <= 0).length;
    const totalCostValuation = allProducts.reduce(
      (sum, p) => sum + Math.max(0, p.stockQuantity ?? 0) * (p.costPrice ?? 0),
      0,
    );
    const totalRetailValuation = allProducts.reduce(
      (sum, p) => sum + Math.max(0, p.stockQuantity ?? 0) * p.defaultPrice,
      0,
    );
    const currency = allProducts[0]?.currency ?? "VND";
    return {
      totalProducts: allProducts.length,
      activeProducts: allProducts.filter((p) => p.isActive).length,
      lowStockCount,
      outOfStockCount,
      totalCostValuation,
      totalRetailValuation,
      currency,
    };
  }, [allProducts]);

  const save = useMutation({
    mutationFn: () =>
      editing
        ? businessService.updateProduct(editing.id, { ...form, expectedUpdatedAtUtc: editing.updatedAt })
        : businessService.createProduct(form),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: queryKeys.productsPaged });
      queryClient.invalidateQueries({ queryKey: queryKeys.products });
      queryClient.invalidateQueries({ queryKey: queryKeys.productsSummary });
      queryClient.invalidateQueries({ queryKey: queryKeys.productCategories });
      setDialogOpen(false);
      toast.success(editing ? t("products.toastUpdated") : t("products.toastAdded"));
      if (!editing && returnTo?.startsWith("/") && !returnTo.startsWith("//")) {
        navigate(returnTo);
      }
    },
    onError: (error) => {
      const info = (error as { response?: { status?: number; data?: { code?: string } } });
      if (info?.response?.status === 409 || info?.response?.data?.code === "concurrency_conflict") {
        queryClient.invalidateQueries({ queryKey: queryKeys.productsPaged });
        queryClient.invalidateQueries({ queryKey: queryKeys.products });
        queryClient.invalidateQueries({ queryKey: queryKeys.productsSummary });
      }
      toast.error(apiError(error, t("products.toastSaveError")));
    },
  });

  const remove = useMutation({
    mutationFn: (product: Product) => businessService.deleteProduct(product.id),
    onSuccess: (result) => {
      queryClient.invalidateQueries({ queryKey: queryKeys.productsPaged });
      queryClient.invalidateQueries({ queryKey: queryKeys.products });
      queryClient.invalidateQueries({ queryKey: queryKeys.productsSummary });
      queryClient.invalidateQueries({ queryKey: queryKeys.productCategories });
      setDeletingProduct(null);
      toast.success(
        result.deletedPermanently ? t("products.toastDeleted") : t("products.toastArchived")
      );
    },
    onError: (error) =>
      toast.error(apiError(error, t("products.toastDeleteError"))),
  });

  const openCreate = () => {
    setEditing(null);
    setForm(createEmptyProduct(defaultUnit));
    setDialogOpen(true);
  };

  const openEdit = (product: Product) => {
    setEditing(product);
    setForm({
      name: product.name,
      sku: product.sku ?? "",
      category: product.category ?? "",
      unit: product.unit,
      defaultPrice: product.defaultPrice,
      costPrice: product.costPrice ?? 0,
      stockQuantity: product.stockQuantity ?? 0,
      minStockLevel: product.minStockLevel ?? 0,
      trackInventory: product.trackInventory ?? true,
      notes: product.notes ?? "",
      imageDataUrl: product.imageDataUrl,
      removeImage: false,
      isActive: product.isActive,
    });
    setDialogOpen(true);
  };

  const submit = (event: FormEvent) => {
    event.preventDefault();
    save.mutate();
  };

  const handleExportCsv = async () => {
    if (exportingCsv || products.length === 0) return;
    setExportingCsv(true);
    try {
      const allProductsList = (
        categoryParam
          ? await businessService.getProductsPaged(debouncedSearch, activeParam, 1, 5000, stockParam, categoryParam)
          : stockParam
            ? await businessService.getProductsPaged(debouncedSearch, activeParam, 1, 5000, stockParam)
            : await businessService.getProductsPaged(debouncedSearch, activeParam, 1, 5000)
      ).items;
      if (allProductsList.length === 0) return;
      exportToCsv<Product>(
        `products-${new Date().toISOString().split("T")[0]}`,
        [
          { header: t("products.csvName"), accessor: (p) => p.name },
          { header: t("products.csvSku"), accessor: (p) => p.sku ?? "" },
          { header: t("products.category"), accessor: (p) => p.category ?? "" },
          { header: t("products.unitLabel"), accessor: (p) => p.unit },
          { header: t("products.csvSellingPrice"), accessor: (p) => p.defaultPrice },
          { header: t("products.csvCostPrice"), accessor: (p) => p.costPrice ?? 0 },
          { header: t("products.csvStockQty"), accessor: (p) => p.stockQuantity ?? 0 },
          { header: t("products.csvMinStock"), accessor: (p) => p.minStockLevel ?? "" },
          { header: t("common.status"), accessor: (p) => (p.isActive ? "Active" : "Inactive") },
          { header: t("common.notes"), accessor: (p) => p.notes ?? "" },
        ],
        allProductsList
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
          actionsFullWidth
          eyebrow={t("products.eyebrow")}
          title={t("products.pageTitle")}
          description={t("products.pageDesc")}
          actions={
            <div className="flex w-full flex-wrap items-center gap-2 lg:flex-nowrap">
              {canManageRecords && (
                <Button onClick={openCreate} className="h-10 shrink-0 gap-2 sm:order-last lg:ml-auto">
                  <Plus className="h-4 w-4" />
                  {t("products.addBtn")}
                </Button>
              )}
              <Button
                variant="outline"
                size="sm"
                onClick={() => setGlobalHistoryOpen(true)}
                className="h-9 sm:h-10 shrink-0 gap-1.5 text-xs sm:text-sm text-muted-foreground sm:text-foreground"
              >
                <History className="h-4 w-4" />
                {t("products.stockAdjustmentsBtn")}
              </Button>
              {canManageRecords && (
                <Button asChild variant="outline" size="sm" className="h-9 sm:h-10 shrink-0 gap-1.5 text-xs sm:text-sm text-muted-foreground sm:text-foreground">
                  <Link to="/imports?type=products">
                    <Upload className="h-4 w-4" />
                    {t("products.importCsvBtn")}
                  </Link>
                </Button>
              )}
              {products.length > 0 && (
                <Button variant="outline" size="sm" onClick={handleExportCsv} disabled={exportingCsv} className="h-9 sm:h-10 shrink-0 gap-1.5 text-xs sm:text-sm text-muted-foreground sm:text-foreground">
                  <Download className="h-4 w-4" />
                  {exportingCsv ? t("biz.exporting") : t("biz.exportCsv")}
                </Button>
              )}
            </div>
          }
        />

        {/* Commercial & Inventory Intelligence KPI Banner */}
        {kpiMetrics && (
          <div className="grid grid-cols-1 gap-3 sm:grid-cols-2 xl:grid-cols-3">
            <div className="paper-card p-4 flex items-center justify-between gap-3">
              <div className="min-w-0">
                <p className="text-xs font-medium text-muted-foreground">
                  {t("products.kpiValuationCost")}
                </p>
                <p className="text-xl font-bold tabular-nums text-foreground mt-1">
                  {businessMoney(kpiMetrics.totalCostValuation, kpiMetrics.currency)}
                </p>
                <p className="text-[11px] text-muted-foreground mt-0.5">
                  {t("products.kpiRetailEst")}{" "}
                  {businessMoney(kpiMetrics.totalRetailValuation, kpiMetrics.currency)}
                </p>
              </div>
              <div className="h-10 w-10 rounded-xl bg-primary/10 flex items-center justify-center text-primary shrink-0">
                <Boxes className="h-5 w-5" />
              </div>
            </div>

            <div className="paper-card p-4 flex items-center justify-between gap-3">
              <div className="min-w-0">
                <p className="text-xs font-medium text-muted-foreground">
                  {t("products.kpiActiveCatalog")}
                </p>
                <p className="text-xl font-bold tabular-nums text-foreground mt-1">
                  {kpiMetrics.activeProducts}{" "}
                  <span className="text-xs font-normal text-muted-foreground">
                    / {kpiMetrics.totalProducts} {t("products.kpiItemsUnit")}
                  </span>
                </p>
                <p className="text-[11px] text-muted-foreground mt-0.5">
                  {t("products.kpiTrackedStock")}
                </p>
              </div>
              <div className="h-10 w-10 rounded-xl bg-emerald-500/10 flex items-center justify-center text-emerald-600 dark:text-emerald-400 shrink-0">
                <TrendingUp className="h-5 w-5" />
              </div>
            </div>

            <div className="paper-card p-4 flex items-center justify-between gap-3 sm:col-span-2 xl:col-span-1">
              <div className="min-w-0">
                <p className="text-xs font-medium text-muted-foreground">
                  {t("products.kpiRestockAlerts")}
                </p>
                <p className="text-xl font-bold tabular-nums mt-1">
                  {kpiMetrics.outOfStockCount > 0 || kpiMetrics.lowStockCount > 0 ? (
                    <span className="text-amber-600 dark:text-amber-400">
                      {kpiMetrics.outOfStockCount + kpiMetrics.lowStockCount}{" "}
                      <span className="text-xs font-semibold">
                        {t("products.kpiNeedRestock")}
                      </span>
                    </span>
                  ) : (
                    <span className="text-emerald-600 dark:text-emerald-400 text-base font-semibold">
                      {t("products.kpiStockHealthy")}
                    </span>
                  )}
                </p>
                <p className="text-[11px] text-muted-foreground mt-0.5">
                  {kpiMetrics.outOfStockCount} {t("products.kpiOutOfStock")} ·{" "}
                  {kpiMetrics.lowStockCount} {t("products.kpiBelowMin")}
                </p>
              </div>
              <div
                className={`h-10 w-10 rounded-xl flex items-center justify-center shrink-0 ${
                  kpiMetrics.outOfStockCount > 0 || kpiMetrics.lowStockCount > 0
                    ? "bg-amber-500/15 text-amber-600 dark:text-amber-400"
                    : "bg-muted text-muted-foreground"
                }`}
              >
                <AlertTriangle className="h-5 w-5" />
              </div>
            </div>
          </div>
        )}

        {/* Search and Status Filters */}
        <div className="flex flex-col sm:flex-row items-stretch sm:items-center justify-between gap-3">
          <div className="relative flex-1 max-w-xl">
            <Search className="absolute left-3 top-1/2 h-4 w-4 -translate-y-1/2 text-muted-foreground" />
            <Input
              value={search}
              onChange={(e) => {
                setSearch(e.target.value);
                setPage(1);
              }}
              placeholder={t("products.searchPlaceholder")}
              className="pl-9"
            />
          </div>

          <div className="flex flex-wrap items-center gap-2 shrink-0">
            <div className="inline-flex rounded-xl border bg-muted/40 p-1">
              {(
                [
                  { key: "all", label: t("products.stockFilterAll") },
                  { key: "low_stock", label: t("products.stockFilterLow") },
                  { key: "out_of_stock", label: t("products.stockFilterOut") },
                ] as const
              ).map((f) => (
                <button
                  key={f.key}
                  type="button"
                  onClick={() => {
                    setStockFilter(f.key);
                    setPage(1);
                    const next = new URLSearchParams(params);
                    if (f.key === "all") next.delete("stock");
                    else next.set("stock", f.key);
                    setSearchParams(next, { replace: true });
                  }}
                  className={`rounded-lg px-3 py-1.5 text-xs font-semibold transition-all ${
                    stockFilter === f.key
                      ? "bg-card text-foreground shadow-sm font-bold"
                      : "text-muted-foreground hover:text-foreground"
                  }`}
                >
                  {f.label}
                </button>
              ))}
            </div>

            <div className="inline-flex rounded-xl border bg-muted/40 p-1">
              {(
                [
                  { key: "active", label: t("products.filterActive") },
                  { key: "archived", label: t("products.filterInactive") },
                  { key: "all", label: t("common.all") },
                ] as const
              ).map((f) => (
                <button
                  key={f.key}
                  type="button"
                  onClick={() => {
                    setStatusFilter(f.key);
                    setPage(1);
                  }}
                  className={`rounded-lg px-3 py-1.5 text-xs font-semibold transition-all ${
                    statusFilter === f.key
                      ? "bg-card text-foreground shadow-sm font-bold"
                      : "text-muted-foreground hover:text-foreground"
                  }`}
                >
                  {f.label}
                </button>
              ))}
            </div>
          </div>
        </div>

        {(categories.length > 0 || categoryFilter) && (
          <div className="flex flex-wrap items-center gap-1.5" role="group" aria-label={t("products.category")}>
            <button
              type="button"
              onClick={() => {
                setCategoryFilter("");
                setPage(1);
                const next = new URLSearchParams(params);
                next.delete("category");
                setSearchParams(next, { replace: true });
              }}
              className={`rounded-full border px-3 py-1.5 text-xs font-semibold transition-all ${
                !categoryFilter
                  ? "border-primary bg-primary text-primary-foreground shadow-sm"
                  : "border-border bg-card text-muted-foreground hover:border-primary/40 hover:text-foreground"
              }`}
            >
              {t("products.categoryFilterAll")}
            </button>
            {categories.map((cat) => (
              <button
                key={cat}
                type="button"
                onClick={() => {
                  setCategoryFilter(cat);
                  setPage(1);
                  const next = new URLSearchParams(params);
                  next.set("category", cat);
                  setSearchParams(next, { replace: true });
                }}
                className={`rounded-full border px-3 py-1.5 text-xs font-semibold transition-all ${
                  categoryFilter.toLowerCase() === cat.toLowerCase()
                    ? "border-primary bg-primary text-primary-foreground shadow-sm"
                    : "border-border bg-card text-muted-foreground hover:border-primary/40 hover:text-foreground"
                }`}
              >
                {cat}
              </button>
            ))}
          </div>
        )}

        {isLoading ? (
          <LoadingState label={t("products.loading")} />
        ) : isError ? (
          <QueryErrorState error={error} onRetry={() => { void refetch(); }} retrying={isFetching} />
        ) : products.length === 0 ? (
          <EmptyState
            icon={Package}
            title={search ? t("products.emptySearchTitle") : t("products.emptyTitleNew")}
            description={search ? t("products.emptySearchDesc") : t("products.emptyDescNew")}
            action={!search && canManageRecords && <Button onClick={openCreate}>{t("products.addFirst")}</Button>}
          />
        ) : (
          <div className="space-y-4">
            <div className="grid gap-4 sm:grid-cols-2 lg:grid-cols-3">
              {products.map((product) => {
                const tracksStock = product.trackInventory !== false;
                const stock = product.stockQuantity ?? 0;
                const minLevel = product.minStockLevel ?? 5;
                const isOutOfStock = tracksStock && stock <= 0;
                const isLowStock = tracksStock && !isOutOfStock && stock <= minLevel;

                const productImageUrl = resolveRecordMediaUrl(product.imageDataUrl);

                return (
                  <article
                    key={product.id}
                    className={`paper-card overflow-hidden transition-colors hover:border-primary/25 ${!product.isActive ? "opacity-60" : ""}`}
                  >
                    <div className="flex h-36 items-center justify-center overflow-hidden border-b bg-linear-to-br from-secondary/80 to-accent/35">
                      {productImageUrl ? (
                        <img src={productImageUrl} alt={product.name} className="h-full w-full object-cover" />
                      ) : (
                        <Package className="h-10 w-10 text-primary/45" aria-hidden="true" />
                      )}
                    </div>
                    <div className="p-5">
                    <div className="flex items-start justify-between gap-3">
                      <div className="min-w-0">
                        <h2 className="font-bold text-base">{product.name}</h2>
                        <p className="mt-1 text-xs text-muted-foreground">
                          {product.sku || t("products.noSku")} · {t("products.perUnit")} {product.unit}
                        </p>
                        {product.category && (
                          <span className="mt-1.5 inline-flex items-center rounded-full bg-primary/10 px-2.5 py-0.5 text-[11px] font-semibold text-primary">
                            {product.category}
                          </span>
                        )}
                      </div>
                      <div className="flex items-center gap-1">
                        {canManageRecords && (
                          <>
                            {tracksStock && (
                              <Button
                                variant="ghost"
                                size="icon"
                                onClick={() => setAdjustModalProduct(product)}
                                title={t("products.adjustTitle")}
                                aria-label={`${t("stockAdj.modalTitle")} ${product.name}`}
                              >
                                <SlidersHorizontal size={15} />
                              </Button>
                            )}
                            <Button
                              variant="ghost"
                              size="icon"
                              onClick={() => openEdit(product)}
                              title={t("products.editTitle")}
                              aria-label={`${t("common.edit")} ${product.name}`}
                            >
                              <Pencil size={15} />
                            </Button>
                            <Button
                              variant="ghost"
                              size="icon"
                              onClick={() => setDeletingProduct(product)}
                              className="text-muted-foreground hover:bg-destructive/10 hover:text-destructive"
                              title={t("products.deleteTitle")}
                              aria-label={`${t("common.delete")} ${product.name}`}
                            >
                              <Trash2 size={15} />
                            </Button>
                          </>
                        )}
                      </div>
                    </div>

                    <div className="mt-5 space-y-1">
                      <div className="flex items-baseline justify-between">
                        <span className="text-xs text-muted-foreground">{t("products.csvSellingPrice")}</span>
                        <span className="tabular-nums text-xl font-bold text-foreground">
                          {businessMoney(product.defaultPrice, product.currency)}
                        </span>
                      </div>
                      <div className="flex items-baseline justify-between text-xs text-muted-foreground">
                        <span>{t("products.csvCostPrice")}</span>
                        <span className="tabular-nums font-medium">
                          {businessMoney(product.costPrice ?? 0, product.currency)}
                        </span>
                      </div>
                      {(() => {
                        const defaultPrice = product.defaultPrice;
                        const costPrice = product.costPrice ?? 0;
                        if (costPrice <= 0) {
                          return (
                            <div className="flex items-center justify-between text-xs pt-1.5 border-t border-muted/30">
                              <span className="text-muted-foreground">{t("products.grossMargin")}</span>
                              <span className="font-medium text-muted-foreground">
                                {t("products.noCostPrice")}
                              </span>
                            </div>
                          );
                        }
                        const grossProfit = defaultPrice - costPrice;
                        const marginPercent = defaultPrice > 0 ? Math.round((grossProfit / defaultPrice) * 100) : 0;
                        return (
                          <div className="flex items-center justify-between text-xs pt-1.5 border-t border-muted/30">
                            <span className="text-muted-foreground">{t("products.grossMargin")}</span>
                            <span
                              className={`font-semibold tabular-nums ${
                                marginPercent >= 20
                                  ? "text-emerald-600 dark:text-emerald-400"
                                  : marginPercent >= 5
                                  ? "text-amber-600 dark:text-amber-400"
                                  : "text-destructive"
                              }`}
                            >
                              {marginPercent > 0 ? `+${marginPercent}%` : `${marginPercent}%`} ({businessMoney(grossProfit, product.currency)})
                            </span>
                          </div>
                        );
                      })()}
                    </div>

                    {/* Stock inventory badge & Quick adjust link */}
                    <div className="mt-4 pt-3 border-t border-dashed flex items-center justify-between">
                      <div className="flex items-center gap-1.5 text-xs">
                        {!tracksStock ? (
                          <span className="inline-flex items-center gap-1 rounded-full bg-secondary px-2 py-0.5 font-medium text-muted-foreground">
                            {t("products.serviceBadge")}
                          </span>
                        ) : isOutOfStock ? (
                          <span className="inline-flex items-center gap-1 rounded-full bg-destructive/10 text-destructive px-2 py-0.5 font-bold">
                            <AlertTriangle className="h-3 w-3" />
                            {t("products.outOfStock")}
                          </span>
                        ) : isLowStock ? (
                          <span className="inline-flex items-center gap-1 rounded-full bg-amber-500/15 text-amber-700 dark:text-amber-400 px-2 py-0.5 font-bold">
                            <AlertTriangle className="h-3 w-3" />
                            {t("products.lowStockBadge", { qty: stock, unit: product.unit })}
                          </span>
                        ) : (
                          <span className="text-muted-foreground font-medium">
                            {t("products.stockBadge", { qty: stock, unit: product.unit })}
                          </span>
                        )}
                      </div>
                      <div className="flex items-center gap-2">
                        <button
                          type="button"
                          onClick={() => setHistoryModalProduct(product)}
                          className="text-[11px] text-muted-foreground hover:text-foreground underline underline-offset-2"
                        >
                          {t("products.historyLink")}
                        </button>
                        {!product.isActive && (
                          <span className="text-xs font-bold text-amber-700">
                            {t("common.inactive")}
                          </span>
                        )}
                      </div>
                    </div>
                    </div>
                  </article>
                );
              })}
            </div>

            <PaginationBar
              page={page}
              totalPages={totalPages}
              totalCount={totalCount}
              pageSize={20}
              onPageChange={setPage}
              itemName={t("products.paginationItems")}
            />
          </div>
        )}
      </div>

      {/* Create / Edit Modal */}
      <Dialog open={dialogOpen} onOpenChange={setDialogOpen}>
        <DialogContent className="sm:max-w-lg">
          <DialogHeader>
            <DialogTitle>
              {editing ? t("products.dialogEditTitle") : t("products.dialogAddTitle")}
            </DialogTitle>
            <DialogDescription>
              {t("products.dialogDesc")}
            </DialogDescription>
          </DialogHeader>

          <form onSubmit={submit} className="space-y-4">
            <RecordImageField
              label={t("products.imageLabel")}
              helpText={t("products.imageHelp")}
              value={form.imageDataUrl}
              onChange={(value, removed) => setForm({ ...form, imageDataUrl: value, removeImage: removed })}
            />
            <div className="space-y-2">
              <Label htmlFor="product-name">{t("products.csvName")} *</Label>
              <Input
                id="product-name"
                required
                autoFocus
                value={form.name}
                onChange={(e) => setForm({ ...form, name: e.target.value })}
                placeholder={t("products.namePlaceholder")}
              />
            </div>

            <div className="grid gap-4 sm:grid-cols-2">
              <div className="space-y-2">
                <Label htmlFor="product-sku">{t("products.skuLabel")}</Label>
                <Input
                  id="product-sku"
                  value={form.sku}
                  onChange={(e) => setForm({ ...form, sku: e.target.value })}
                  placeholder="SKU-001"
                />
              </div>
              <div className="space-y-2">
                <Label htmlFor="product-unit">{t("products.unitLabel")} *</Label>
                <Input
                  id="product-unit"
                  required
                  value={form.unit}
                  onChange={(e) => setForm({ ...form, unit: e.target.value })}
                  placeholder={t("products.unitPlaceholder")}
                />
              </div>
            </div>

            <div className="space-y-2">
              <Label htmlFor="product-category">
                {t("products.category")}{" "}
                <span className="text-xs font-normal text-muted-foreground">({t("common.optional")})</span>
              </Label>
              <Input
                id="product-category"
                list="product-category-suggestions"
                maxLength={80}
                value={form.category ?? ""}
                onChange={(e) => setForm({ ...form, category: e.target.value })}
                placeholder={t("products.categoryPlaceholder")}
              />
              {categories.length > 0 && (
                <datalist id="product-category-suggestions">
                  {categories.map((cat) => (
                    <option key={cat} value={cat} />
                  ))}
                </datalist>
              )}
            </div>

            <div className="grid gap-4 sm:grid-cols-2">
              <div className="space-y-2">
                <Label htmlFor="product-price">{t("products.csvSellingPrice")} *</Label>
                <CurrencyInput
                  id="product-price"
                  required
                  currency={editing?.currency ?? kpiMetrics?.currency ?? "VND"}
                  min="0"
                  step="any"
                  value={form.defaultPrice}
                  onValueChange={(defaultPrice) => setForm({ ...form, defaultPrice })}
                />
              </div>
              <div className="space-y-2">
                <Label htmlFor="product-cost">{t("products.costLabelForm")}</Label>
                <CurrencyInput
                  id="product-cost"
                  currency={editing?.currency ?? kpiMetrics?.currency ?? "VND"}
                  min="0"
                  step="any"
                  value={form.costPrice}
                  onValueChange={(costPrice) => setForm({ ...form, costPrice })}
                />
              </div>
            </div>

            <div className="grid gap-4 sm:grid-cols-2">
              {editing ? (
                <div className="space-y-2">
                  <Label>{t("products.stockQtyLabel")}</Label>
                  <div className="flex items-center justify-between rounded-xl border p-2.5 bg-muted/30">
                    <span className="font-bold text-sm text-foreground">
                      {editing.stockQuantity ?? 0} {editing.unit}
                    </span>
                    <Button
                      type="button"
                      size="sm"
                      variant="outline"
                      onClick={() => {
                        setDialogOpen(false);
                        setAdjustModalProduct(editing);
                      }}
                      className="h-7 text-xs gap-1"
                    >
                      <SlidersHorizontal className="h-3.5 w-3.5" />
                      <span>{t("products.adjustShort")}</span>
                    </Button>
                  </div>
                </div>
              ) : (
                <div className="space-y-2">
                  <Label htmlFor="product-stock">{t("products.initialStockLabel")}</Label>
                  <Input
                    id="product-stock"
                    type="number"
                    min="0"
                    step="any"
                    value={form.stockQuantity === 0 ? "" : form.stockQuantity}
                    onChange={(e) => setForm({ ...form, stockQuantity: e.target.value === "" ? 0 : Number(e.target.value) })}
                    placeholder="0"
                  />
                </div>
              )}
              <div className="space-y-2">
                <Label htmlFor="product-min-stock">{t("products.minStockLabel")}</Label>
                <Input
                  id="product-min-stock"
                  type="number"
                  min="0"
                  step="any"
                  value={form.minStockLevel === 0 ? "" : form.minStockLevel}
                  onChange={(e) => setForm({ ...form, minStockLevel: e.target.value === "" ? 0 : Number(e.target.value) })}
                  placeholder="e.g. 5"
                />
              </div>
            </div>

            <div className="space-y-2">
              <Label htmlFor="product-notes">{t("common.notes")}</Label>
              <Textarea
                id="product-notes"
                value={form.notes}
                onChange={(e) => setForm({ ...form, notes: e.target.value })}
                placeholder={t("products.notesPlaceholder")}
              />
            </div>

            <div className="space-y-2 pt-1">
              <label className="flex items-center gap-3 rounded-xl border p-3 text-sm cursor-pointer hover:bg-muted/40">
                <input
                  type="checkbox"
                  checked={form.trackInventory ?? true}
                  onChange={(e) => setForm({ ...form, trackInventory: e.target.checked })}
                  className="h-4 w-4 rounded border-input text-primary accent-primary cursor-pointer focus:ring-2 focus:ring-ring focus:ring-offset-2"
                />
                <div className="space-y-0.5">
                  <span className="font-medium">{t("products.trackAutoLabel")}</span>
                  <p className="text-xs text-muted-foreground">
                    {t("products.trackAutoDesc")}
                  </p>
                </div>
              </label>

              {editing && (
                <label className="flex items-center gap-3 rounded-xl border p-3 text-sm cursor-pointer hover:bg-muted/40">
                  <input
                    type="checkbox"
                    checked={form.isActive}
                    onChange={(e) => setForm({ ...form, isActive: e.target.checked })}
                    className="h-4 w-4 rounded border-input text-primary accent-primary cursor-pointer focus:ring-2 focus:ring-ring focus:ring-offset-2"
                  />
                  {t("products.availableForSales")}
                </label>
              )}
            </div>

            <DialogFooter>
              <Button type="button" variant="outline" onClick={() => setDialogOpen(false)}>
                {t("common.cancel")}
              </Button>
              <Button disabled={save.isPending}>
                {save.isPending ? t("common.saving") : t("products.saveBtn")}
              </Button>
            </DialogFooter>
          </form>
        </DialogContent>
      </Dialog>

      <SafeDeleteDialog
        open={!!deletingProduct}
        onOpenChange={(open) => !open && setDeletingProduct(null)}
        recordType={t("products.recordType")}
        recordName={deletingProduct?.name ?? ""}
        historyAware
        isPending={remove.isPending}
        onConfirm={() => deletingProduct && remove.mutate(deletingProduct)}
      />

      {/* Stock Adjustment Modal */}
      <StockAdjustmentModal
        open={!!adjustModalProduct}
        onOpenChange={(open) => !open && setAdjustModalProduct(null)}
        product={adjustModalProduct}
        onSuccess={() => {
          queryClient.invalidateQueries({ queryKey: ["products-paged"] });
        }}
      />

      {/* Stock Adjustment History Modal */}
      <StockAdjustmentHistoryModal
        open={!!historyModalProduct || globalHistoryOpen}
        onOpenChange={(open) => {
          if (!open) {
            setHistoryModalProduct(null);
            setGlobalHistoryOpen(false);
          }
        }}
        productId={historyModalProduct?.id}
        productName={historyModalProduct?.name}
      />
    </DashboardLayout>
  );
}
