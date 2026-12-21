import { ChangeEvent, useMemo, useRef, useState } from "react";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { useSearchParams } from "react-router-dom";
import {
  AlertCircle,
  CheckCircle2,
  Download,
  FileSpreadsheet,
  Loader2,
  PackageCheck,
  RotateCcw,
  Upload,
  Users,
  Truck,
  ReceiptText,
  PackageOpen,
  ShieldAlert,
  Sparkles,
  WalletCards,
} from "lucide-react";
import { toast } from "sonner";
import { DashboardLayout } from "@/components/DashboardLayout";
import { PageHeader } from "@/components/business/BusinessUI";
import { Button } from "@/components/ui/button";
import { useLanguage } from "@/contexts/LanguageContext";
import { useBusinessPermissions } from "@/hooks/useBusinessPermissions";
import {
  ColumnMappingSuggestion,
  ImportKind,
  ParsedImportRow,
  downloadImportTemplate,
  importDate,
  importDefinitions,
  importNumber,
  importString,
  inspectImportHeaders,
  normalizeImportText,
  readImportFile,
} from "@/lib/dataImport";
import {
  BusinessCustomer,
  Product,
  Supplier,
  apiError,
  businessService,
} from "@/services/businessService";

type RowState = "ready" | "skip" | "error" | "imported" | "failed";

interface AnalyzedRow extends ParsedImportRow {
  errors: string[];
  warnings: string[];
  state: RowState;
}

interface ImportRunResult {
  imported: number;
  skipped: number;
  failed: number;
}

const importIcons = {
  customers: Users,
  suppliers: Truck,
  products: PackageCheck,
  sales: ReceiptText,
  purchases: PackageOpen,
  expenses: WalletCards,
} satisfies Record<ImportKind, typeof Users>;

const importKinds = Object.keys(importDefinitions) as ImportKind[];

function text(value: unknown) {
  return importString(value as never);
}

function appendImportReference(notes: string, reference: string) {
  const marker = `[Imported ref: ${reference}]`;
  return notes ? `${notes}\n${marker}` : marker;
}

function uniqueMatch<T>(items: T[], value: string, selector: (item: T) => string): T | undefined {
  const key = normalizeImportText(value);
  if (!key) return undefined;
  const matches = items.filter((item) => normalizeImportText(selector(item)) === key);
  return matches.length === 1 ? matches[0] : undefined;
}

function matchProduct(products: Product[], name: string, sku: string): Product | undefined {
  if (sku) {
    const bySku = products.filter((product) => normalizeImportText(product.sku) === normalizeImportText(sku));
    if (bySku.length === 1) return bySku[0];
  }
  return uniqueMatch(products, name, (product) => product.name);
}

export default function DataImportsPage() {
  const { t } = useLanguage();
  const { canManageRecords } = useBusinessPermissions();
  const queryClient = useQueryClient();
  const inputRef = useRef<HTMLInputElement>(null);
  const [params, setParams] = useSearchParams();
  const requestedKind = params.get("type") as ImportKind | null;
  const [kind, setKindState] = useState<ImportKind>(requestedKind && importKinds.includes(requestedKind) ? requestedKind : "products");
  const [rows, setRows] = useState<ParsedImportRow[]>([]);
  const [fileName, setFileName] = useState("");
  const [fileError, setFileError] = useState("");
  const [isReading, setIsReading] = useState(false);
  const [isImporting, setIsImporting] = useState(false);
  const [progress, setProgress] = useState({ current: 0, total: 0 });
  const [rowResults, setRowResults] = useState<Record<number, RowState>>({});
  const [runResult, setRunResult] = useState<ImportRunResult | null>(null);

  const [currentFile, setCurrentFile] = useState<File | null>(null);
  const [availableHeaders, setAvailableHeaders] = useState<string[]>([]);
  const [columnMappings, setColumnMappings] = useState<ColumnMappingSuggestion[]>([]);
  const [customMapping, setCustomMapping] = useState<Record<string, number>>({});
  const [isMappingOpen, setIsMappingOpen] = useState(false);

  const { data: customers = [] } = useQuery({ queryKey: ["customers", "import-all"], queryFn: () => businessService.getCustomers("", "Active"), enabled: canManageRecords });
  const { data: suppliers = [] } = useQuery({ queryKey: ["suppliers", "import-all"], queryFn: () => businessService.getSuppliers("", "Active"), enabled: canManageRecords });
  const { data: products = [] } = useQuery({ queryKey: ["products", "import-all"], queryFn: () => businessService.getProducts("", true), enabled: canManageRecords });
  const { data: sales = [] } = useQuery({ queryKey: ["sales", "import-existing"], queryFn: () => businessService.getSales(), enabled: canManageRecords });
  const { data: purchases = [] } = useQuery({ queryKey: ["purchases", "import-existing"], queryFn: () => businessService.getPurchases(), enabled: canManageRecords });

  const definition = importDefinitions[kind];

  const resetFile = () => {
    setRows([]);
    setFileName("");
    setFileError("");
    setRowResults({});
    setRunResult(null);
    setProgress({ current: 0, total: 0 });
    setCurrentFile(null);
    setAvailableHeaders([]);
    setColumnMappings([]);
    setCustomMapping({});
    setIsMappingOpen(false);
    if (inputRef.current) inputRef.current.value = "";
  };

  const selectKind = (next: ImportKind) => {
    setKindState(next);
    setParams({ type: next }, { replace: true });
    resetFile();
  };

  const analyzedRows = useMemo<AnalyzedRow[]>(() => {
    const seen = new Set<string>();
    const existingCustomerKeys = new Set(customers.map((item) => normalizeImportText(item.name)));
    const existingSupplierKeys = new Set(suppliers.map((item) => normalizeImportText(item.name)));
    const existingProductKeys = new Set(products.flatMap((item) => [
      `name:${normalizeImportText(item.name)}`,
      ...(item.sku ? [`sku:${normalizeImportText(item.sku)}`] : []),
    ]));

    return rows.map((row) => {
      const errors: string[] = [];
      const warnings: string[] = [];
      const data = row.data;
      let state: RowState = "ready";
      const required = definition.fields.filter((field) => field.required && !text(data[field.key]));
      if (required.length) errors.push(`Missing ${required.map((field) => field.label).join(", ")}`);

      if ((kind === "customers" || kind === "suppliers") && text(data.email) && !/^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(text(data.email))) {
        errors.push("Invalid email address");
      }

      if (kind === "customers" || kind === "suppliers") {
        const key = normalizeImportText(data.name);
        const existing = kind === "customers" ? existingCustomerKeys : existingSupplierKeys;
        if (key && (existing.has(key) || seen.has(key))) {
          warnings.push("Already exists; this row will be skipped");
          state = "skip";
        }
        if (key) seen.add(key);
      }

      if (kind === "products") {
        const keys = [
          `name:${normalizeImportText(data.name)}`,
          ...(text(data.sku) ? [`sku:${normalizeImportText(data.sku)}`] : []),
        ];
        for (const field of ["defaultPrice", "costPrice", "stockQuantity", "minStockLevel"] as const) {
          const value = text(data[field]);
          if (value && (importNumber(data[field]) === null || importNumber(data[field])! < 0)) errors.push(`${definition.fields.find((item) => item.key === field)?.label} must be zero or greater`);
        }
        if (keys.some((key) => key !== "name:" && (existingProductKeys.has(key) || seen.has(key)))) {
          warnings.push("SKU or product already exists; this row will be skipped");
          state = "skip";
        }
        keys.forEach((key) => seen.add(key));
      }

      if (kind === "expenses") {
        const amount = importNumber(data.amount);
        if (amount === null || amount <= 0) errors.push("Amount must be greater than zero");
        if (text(data.date) && !importDate(data.date)) errors.push("Date is not recognized");
      }

      if (kind === "sales") {
        const customerName = text(data.customer);
        const product = matchProduct(products, text(data.product), text(data.sku));
        if (customerName && !uniqueMatch(customers, customerName, (item) => item.name)) errors.push(`Customer “${customerName}” was not found or is ambiguous`);
        if ((text(data.product) || text(data.sku)) && !product) errors.push(`Product “${text(data.sku) || text(data.product)}” was not found or is ambiguous`);
        if (!text(data.product) && !text(data.sku)) errors.push("Product or SKU is required");
        const quantity = importNumber(data.quantity);
        if (quantity === null || quantity <= 0) errors.push("Quantity must be greater than zero");
        const price = text(data.unitPrice) ? importNumber(data.unitPrice) : product?.defaultPrice;
        if (price === null || price === undefined || price < 0) errors.push("Unit price is invalid");
        if (text(data.paidAmount) && (importNumber(data.paidAmount) === null || importNumber(data.paidAmount)! < 0)) errors.push("Paid amount is invalid");
        if (text(data.date) && !importDate(data.date)) errors.push("Date is not recognized");
        const reference = text(data.documentRef);
        if (reference && sales.some((sale) => sale.notes?.includes(`[Imported ref: ${reference}]`))) {
          warnings.push("This document reference was already imported");
          state = "skip";
        }
      }

      if (kind === "purchases") {
        const supplierName = text(data.supplier);
        const hasProduct = Boolean(text(data.product) || text(data.sku));
        if (supplierName && !uniqueMatch(suppliers, supplierName, (item) => item.name)) errors.push(`Supplier “${supplierName}” was not found or is ambiguous`);
        if (hasProduct && !matchProduct(products, text(data.product), text(data.sku))) errors.push(`Product “${text(data.sku) || text(data.product)}” was not found or is ambiguous`);
        if (!hasProduct && !text(data.description)) errors.push("Product or description is required");
        const quantity = importNumber(data.quantity);
        const cost = importNumber(data.unitCost);
        if (quantity === null || quantity <= 0) errors.push("Quantity must be greater than zero");
        if (cost === null || cost < 0) errors.push("Unit cost must be zero or greater");
        if (text(data.paidAmount) && (importNumber(data.paidAmount) === null || importNumber(data.paidAmount)! < 0)) errors.push("Paid amount is invalid");
        if (text(data.date) && !importDate(data.date)) errors.push("Date is not recognized");
        const reference = text(data.documentRef);
        if (reference && purchases.some((purchase) => purchase.notes?.includes(`[Imported ref: ${reference}]`))) {
          warnings.push("This document reference was already imported");
          state = "skip";
        }
      }

      if (errors.length > 0) state = "error";
      if (rowResults[row.rowNumber]) state = rowResults[row.rowNumber];
      return { ...row, errors, warnings, state };
    });
  }, [customers, definition.fields, kind, products, purchases, rowResults, rows, sales, suppliers]);

  const documentErrors = useMemo(() => {
    if (kind !== "sales" && kind !== "purchases") return new Map<string, string>();
    const messages = new Map<string, string>();
    const groups = new Map<string, AnalyzedRow[]>();
    for (const row of analyzedRows) {
      const reference = text(row.data.documentRef);
      if (!reference) continue;
      groups.set(reference, [...(groups.get(reference) ?? []), row]);
    }
    for (const [reference, group] of groups) {
      const errors: string[] = [];
      const partyKey = kind === "sales" ? "customer" : "supplier";
      const parties = new Set(group.map((row) => normalizeImportText(row.data[partyKey])).filter(Boolean));
      if (parties.size > 1) errors.push(`Rows use different ${partyKey}s`);
      const dates = new Set(group.map((row) => importDate(row.data.date)).filter(Boolean));
      if (dates.size > 1) errors.push("Rows use different dates");
      const paidAmounts = new Set(group.map((row) => text(row.data.paidAmount) ? importNumber(row.data.paidAmount) : null).filter((value) => value !== null));
      if (paidAmounts.size > 1) errors.push("Rows use different paid amounts; enter it on the first line only");
      const paidAmount = [...paidAmounts][0] ?? 0;
      const total = group.reduce((sum, row) => {
        const quantity = importNumber(row.data.quantity) ?? 0;
        if (kind === "sales") {
          const product = matchProduct(products, text(row.data.product), text(row.data.sku));
          const price = text(row.data.unitPrice) ? importNumber(row.data.unitPrice) ?? 0 : product?.defaultPrice ?? 0;
          return sum + quantity * price;
        }
        return sum + quantity * (importNumber(row.data.unitCost) ?? 0);
      }, 0);
      if (paidAmount > total) errors.push("Paid amount cannot exceed the document total");
      if (errors.length) messages.set(reference, `${reference}: ${errors.join("; ")}`);
    }
    return messages;
  }, [analyzedRows, kind, products]);

  const readyRows = analyzedRows.filter((row) => row.state === "ready" && !documentErrors.has(text(row.data.documentRef)));
  const errorCount = analyzedRows.filter((row) => row.state === "error" || documentErrors.has(text(row.data.documentRef))).length;
  const skipCount = analyzedRows.filter((row) => row.state === "skip").length;

  const handleFile = async (event: ChangeEvent<HTMLInputElement>) => {
    const file = event.target.files?.[0];
    if (!file) return;
    setIsReading(true);
    setFileError("");
    setRows([]);
    setRowResults({});
    setRunResult(null);
    setFileName(file.name);
    setCurrentFile(file);
    try {
      const inspected = await inspectImportHeaders(file, definition);
      setAvailableHeaders(inspected.headers);
      setColumnMappings(inspected.suggestions);

      const initialMap: Record<string, number> = {};
      for (const s of inspected.suggestions) {
        if (s.headerIndex >= 0) initialMap[s.fieldKey] = s.headerIndex;
      }
      setCustomMapping(initialMap);

      const parsed = await readImportFile(file, definition, initialMap);
      setRows(parsed);
      if (parsed.length === 0) setFileError(t("imports.noDataRows"));
    } catch (error) {
      setFileError(error instanceof Error ? error.message : t("imports.couldNotReadFile"));
    } finally {
      setIsReading(false);
    }
  };

  const handleMappingChange = async (fieldKey: string, newHeaderIndex: number) => {
    const nextMap = { ...customMapping, [fieldKey]: newHeaderIndex };
    setCustomMapping(nextMap);
    if (!currentFile) return;
    setIsReading(true);
    try {
      const parsed = await readImportFile(currentFile, definition, nextMap);
      setRows(parsed);
      setRowResults({});
    } catch (e) {
      toast.error(e instanceof Error ? e.message : "Error applying mapping");
    } finally {
      setIsReading(false);
    }
  };

  const markRows = (target: AnalyzedRow[], state: RowState) => {
    setRowResults((current) => {
      const next = { ...current };
      target.forEach((row) => { next[row.rowNumber] = state; });
      return next;
    });
  };

  const executeImport = async () => {
    if (!readyRows.length || isImporting) return;
    setIsImporting(true);
    setRunResult(null);
    let imported = 0;
    let failed = 0;

    const jobs: AnalyzedRow[][] = [];
    if (kind === "sales" || kind === "purchases") {
      const grouped = new Map<string, AnalyzedRow[]>();
      for (const row of readyRows) {
        const reference = text(row.data.documentRef);
        grouped.set(reference, [...(grouped.get(reference) ?? []), row]);
      }
      jobs.push(...grouped.values());
    } else {
      jobs.push(...readyRows.map((row) => [row]));
    }
    if (["sales", "purchases", "expenses"].includes(kind) && jobs.length > 100) {
      setIsImporting(false);
      setFileError(t("imports.max100Docs"));
      return;
    }
    setProgress({ current: 0, total: jobs.length });

    for (let index = 0; index < jobs.length; index++) {
      const group = jobs[index];
      try {
        const first = group[0].data;
        if (kind === "customers") {
          await businessService.createCustomer({ name: text(first.name), phone: text(first.phone) || undefined, email: text(first.email) || undefined, address: text(first.address) || undefined, notes: text(first.notes) || undefined });
        } else if (kind === "suppliers") {
          await businessService.createSupplier({ name: text(first.name), phone: text(first.phone) || undefined, email: text(first.email) || undefined, address: text(first.address) || undefined, notes: text(first.notes) || undefined });
        } else if (kind === "products") {
          await businessService.createProduct({
            name: text(first.name), sku: text(first.sku) || undefined, unit: text(first.unit),
            defaultPrice: importNumber(first.defaultPrice) ?? 0, costPrice: importNumber(first.costPrice) ?? 0,
            stockQuantity: importNumber(first.stockQuantity) ?? 0, minStockLevel: importNumber(first.minStockLevel) ?? undefined,
            notes: text(first.notes) || undefined,
          });
        } else if (kind === "expenses") {
          await businessService.createBusinessExpense({ category: text(first.category), amount: importNumber(first.amount)!, expenseDate: importDate(first.date), description: text(first.description) || undefined });
        } else if (kind === "sales") {
          const customer = uniqueMatch(customers, text(first.customer), (item) => item.name)!;
          const reference = text(first.documentRef);
          const paidRow = group.find((row) => text(row.data.paidAmount));
          const methodRow = group.find((row) => text(row.data.paymentMethod));
          const noteRow = group.find((row) => text(row.data.notes));
          await businessService.createSale({
            customerId: customer.id,
            items: group.map((row) => {
              const product = matchProduct(products, text(row.data.product), text(row.data.sku))!;
              return { productId: product.id, quantity: importNumber(row.data.quantity)!, unitPrice: text(row.data.unitPrice) ? importNumber(row.data.unitPrice)! : product.defaultPrice };
            }),
            paymentAmount: paidRow ? importNumber(paidRow.data.paidAmount) ?? 0 : 0,
            paymentMethod: methodRow ? text(methodRow.data.paymentMethod) : "Other",
            soldAt: importDate(first.date),
            notes: appendImportReference(noteRow ? text(noteRow.data.notes) : "", reference),
          });
        } else {
          const supplier = uniqueMatch(suppliers, text(first.supplier), (item) => item.name)!;
          const reference = text(first.documentRef);
          const paidRow = group.find((row) => text(row.data.paidAmount));
          const methodRow = group.find((row) => text(row.data.paymentMethod));
          const noteRow = group.find((row) => text(row.data.notes));
          await businessService.createPurchase({
            supplierId: supplier.id,
            items: group.map((row) => {
              const product = matchProduct(products, text(row.data.product), text(row.data.sku));
              return {
                productId: product?.id,
                description: text(row.data.description) || product?.name || text(row.data.product),
                unit: text(row.data.unit) || product?.unit || "item",
                quantity: importNumber(row.data.quantity)!,
                unitCost: importNumber(row.data.unitCost)!,
              };
            }),
            paymentAmount: paidRow ? importNumber(paidRow.data.paidAmount) ?? 0 : 0,
            paymentMethod: methodRow ? text(methodRow.data.paymentMethod) : "Other",
            purchasedAt: importDate(first.date),
            notes: appendImportReference(noteRow ? text(noteRow.data.notes) : "", reference),
          });
        }
        imported += 1;
        markRows(group, "imported");
      } catch (error) {
        failed += 1;
        markRows(group, "failed");
        toast.error(apiError(error, `${t("imports.couldNotImport")} ${text(group[0].data.documentRef) || `${t("imports.rowLower")} ${group[0].rowNumber}`}`));
      }
      setProgress({ current: index + 1, total: jobs.length });
    }

    setIsImporting(false);
    setRunResult({ imported, skipped: skipCount, failed });
    await Promise.all([
      queryClient.invalidateQueries({ queryKey: ["customers"] }), queryClient.invalidateQueries({ queryKey: ["suppliers"] }),
      queryClient.invalidateQueries({ queryKey: ["products"] }), queryClient.invalidateQueries({ queryKey: ["sales"] }),
      queryClient.invalidateQueries({ queryKey: ["purchases"] }), queryClient.invalidateQueries({ queryKey: ["business-expenses"] }),
      queryClient.invalidateQueries({ queryKey: ["business-dashboard"] }),
    ]);
    if (failed === 0) toast.success(t(kind === "sales" || kind === "purchases" ? "imports.importedDocs" : "imports.importedRecords", { count: imported }));
  };

  const summary = (row: AnalyzedRow) => {
    if (kind === "customers" || kind === "suppliers" || kind === "products") return text(row.data.name);
    if (kind === "expenses") return `${text(row.data.category)} · ${text(row.data.amount)}`;
    return `${text(row.data.documentRef)} · ${text(row.data[kind === "sales" ? "customer" : "supplier"])} · ${text(row.data.product) || text(row.data.description)}`;
  };

  if (!canManageRecords) {
    return (
      <DashboardLayout>
        <div className="space-y-6">
          <PageHeader
            eyebrow={t("imports.protectedEyebrow")}
            title={t("imports.pageTitle")}
            description={t("imports.restrictedDesc")}
          />
          <section className="paper-card flex items-start gap-4 p-6">
            <span className="flex h-11 w-11 shrink-0 items-center justify-center rounded-xl bg-amber-500/10 text-amber-700 dark:text-amber-300">
              <ShieldAlert className="h-5 w-5" />
            </span>
            <div>
              <h2 className="font-bold">{t("imports.restrictedHeading")}</h2>
              <p className="mt-1 text-sm text-muted-foreground">
                {t("imports.restrictedBody")}
              </p>
            </div>
          </section>
        </div>
      </DashboardLayout>
    );
  }

  return (
    <DashboardLayout>
      <div className="space-y-6">
        <PageHeader
          eyebrow={t("imports.eyebrow")}
          title={t("imports.pageTitle")}
          description={t("imports.pageDesc")}
        />

        <section className="grid gap-3 sm:grid-cols-2 lg:grid-cols-3" aria-label={t("imports.importType")}>
          {importKinds.map((item) => {
            const Icon = importIcons[item];
            const selected = item === kind;
            return (
              <button key={item} type="button" onClick={() => selectKind(item)} className={`friendly-focus rounded-2xl border p-4 text-left transition-all ${selected ? "border-primary bg-primary/8 shadow-sm" : "bg-card hover:border-primary/35 hover:bg-muted/30"}`}>
                <div className="flex items-start gap-3">
                  <span className={`flex h-10 w-10 shrink-0 items-center justify-center rounded-xl ${selected ? "bg-primary text-primary-foreground" : "bg-secondary text-muted-foreground"}`}><Icon size={19} /></span>
                  <div><p className="text-sm font-bold">{t(`imports.kind.${item}.label`)}</p><p className="mt-1 text-xs leading-5 text-muted-foreground">{t(`imports.kind.${item}.desc`)}</p></div>
                </div>
              </button>
            );
          })}
        </section>

        <section className="rounded-2xl border bg-card p-5 shadow-sm sm:p-6">
          <div className="flex flex-col gap-4 sm:flex-row sm:items-start sm:justify-between">
            <div>
              <p className="text-base font-bold">{t(`imports.kind.${kind}.label`)}</p>
              <p className="mt-1 max-w-2xl text-sm text-muted-foreground">{t("imports.acceptedFiles")}</p>
            </div>
            <Button type="button" variant="outline" onClick={() => downloadImportTemplate(definition)} className="gap-2"><Download size={16} />{t("imports.downloadTemplate")}</Button>
          </div>

          <div className="mt-5 rounded-2xl border border-dashed bg-muted/20 p-6 text-center">
            <FileSpreadsheet className="mx-auto h-9 w-9 text-primary" />
            <p className="mt-3 text-sm font-bold">{fileName || t("imports.chooseFile")}</p>
            <p className="mt-1 text-xs text-muted-foreground">{t("imports.upTo5000")}</p>
            <div className="mt-4 flex flex-wrap justify-center gap-2">
              <Button type="button" onClick={() => inputRef.current?.click()} disabled={isReading || isImporting} className="gap-2">
                {isReading ? <Loader2 className="animate-spin" size={16} /> : <Upload size={16} />}{t("imports.selectFile")}
              </Button>
              {fileName && <Button type="button" variant="ghost" onClick={resetFile} disabled={isImporting} className="gap-2"><RotateCcw size={15} />{t("imports.startOver")}</Button>}
            </div>
            <input ref={inputRef} type="file" accept=".csv,.xlsx,text/csv,application/vnd.openxmlformats-officedocument.spreadsheetml.sheet" className="hidden" onChange={handleFile} />
          </div>

          {fileError && <div className="mt-4 flex gap-2 rounded-xl border border-destructive/30 bg-destructive/8 p-3 text-sm text-destructive"><AlertCircle className="mt-0.5 shrink-0" size={17} /><span>{fileError}</span></div>}

          {availableHeaders.length > 0 && (
            <div className="mt-4 rounded-xl border bg-muted/20 p-4">
              <div className="flex items-center justify-between">
                <div className="flex items-center gap-2">
                  <Sparkles className="w-4 h-4 text-primary" />
                  <span className="text-sm font-bold">
                    {t("imports.smartMapping")}
                  </span>
                </div>
                <Button
                  type="button"
                  variant="ghost"
                  size="sm"
                  onClick={() => setIsMappingOpen(!isMappingOpen)}
                  className="text-xs text-primary h-7 px-2"
                >
                  {isMappingOpen ? t("imports.hideMapping") : t("imports.editMapping")}
                </Button>
              </div>

              {isMappingOpen && (
                <div className="mt-4 grid grid-cols-1 md:grid-cols-2 gap-3">
                  {definition.fields.map((field) => {
                    const mappedIndex = customMapping[field.key] ?? -1;
                    const suggestion = columnMappings.find((s) => s.fieldKey === field.key);
                    const confidence = suggestion?.headerIndex === mappedIndex ? suggestion.confidence : (mappedIndex >= 0 ? 1 : 0);

                    return (
                      <div key={field.key} className="flex items-center justify-between gap-2 p-2.5 rounded-lg border bg-background text-xs">
                        <div className="min-w-0">
                          <span className="font-semibold">{field.label}</span>
                          {field.required && <span className="text-destructive ml-1">*</span>}
                          <div className="text-[10px] text-muted-foreground">
                            {confidence === 1 ? (
                              <span className="text-emerald-600 dark:text-emerald-400 font-medium">✓ 100% {t("imports.match")}</span>
                            ) : confidence > 0.7 ? (
                              <span className="text-amber-600 dark:text-amber-400 font-medium">⚡ 85% {t("imports.heuristicMatch")}</span>
                            ) : (
                              <span className="text-muted-foreground">{t("imports.manualAssign")}</span>
                            )}
                          </div>
                        </div>

                        <select
                          value={mappedIndex}
                          onChange={(e) => handleMappingChange(field.key, Number(e.target.value))}
                          className="h-8 rounded-md border border-input bg-background px-2 text-xs max-w-[160px] truncate"
                        >
                          <option value={-1}>{t("imports.selectColumn")}</option>
                          {availableHeaders.map((header, idx) => (
                            <option key={idx} value={idx}>
                              {header || `Column ${idx + 1}`}
                            </option>
                          ))}
                        </select>
                      </div>
                    );
                  })}
                </div>
              )}
            </div>
          )}

          {rows.length > 0 && (
            <div className="mt-6 space-y-4">
              <div className="grid grid-cols-3 gap-3">
                <div className="rounded-xl border bg-emerald-500/8 p-3"><p className="text-xl font-bold text-emerald-700 dark:text-emerald-300">{readyRows.length}</p><p className="text-xs text-muted-foreground">{t("imports.readyRows")}</p></div>
                <div className="rounded-xl border bg-amber-500/8 p-3"><p className="text-xl font-bold text-amber-700 dark:text-amber-300">{skipCount}</p><p className="text-xs text-muted-foreground">{t("imports.duplicatesSkipped")}</p></div>
                <div className="rounded-xl border bg-rose-500/8 p-3"><p className="text-xl font-bold text-rose-700 dark:text-rose-300">{errorCount}</p><p className="text-xs text-muted-foreground">{t("imports.needAttention")}</p></div>
              </div>

              <div className="max-h-108 overflow-auto rounded-xl border">
                <table className="w-full min-w-2xl text-left text-xs">
                  <thead className="sticky top-0 bg-muted"><tr><th className="p-3">{t("imports.colRow")}</th><th className="p-3">{t("imports.colRecord")}</th><th className="p-3">{t("common.status")}</th><th className="p-3">{t("imports.colDetails")}</th></tr></thead>
                  <tbody className="divide-y">
                    {analyzedRows.map((row) => {
                      const groupError = documentErrors.get(text(row.data.documentRef));
                      const state = groupError ? "error" : row.state;
                      return <tr key={row.rowNumber} className="align-top"><td className="p-3 font-mono text-muted-foreground">{row.rowNumber}</td><td className="p-3 font-semibold">{summary(row) || "—"}</td><td className="p-3"><span className={`inline-flex rounded-full px-2 py-1 text-[10px] font-bold uppercase ${state === "ready" ? "bg-emerald-500/12 text-emerald-700 dark:text-emerald-300" : state === "skip" ? "bg-amber-500/12 text-amber-700 dark:text-amber-300" : state === "imported" ? "bg-primary/12 text-primary" : "bg-rose-500/12 text-rose-700 dark:text-rose-300"}`}>{state}</span></td><td className="p-3 text-muted-foreground">{[...row.errors, ...row.warnings, ...(groupError ? [groupError] : [])].join(" · ") || t("imports.readyToImport")}</td></tr>;
                    })}
                  </tbody>
                </table>
              </div>

              {isImporting && <div className="rounded-xl border bg-muted/30 p-4"><div className="flex items-center justify-between text-sm font-semibold"><span className="flex items-center gap-2"><Loader2 className="animate-spin text-primary" size={16} />{t("imports.importingProgress")}</span><span>{progress.current}/{progress.total}</span></div><div className="mt-3 h-2 overflow-hidden rounded-full bg-secondary"><div className="h-full bg-primary transition-all" style={{ width: `${progress.total ? (progress.current / progress.total) * 100 : 0}%` }} /></div></div>}

              {runResult && <div className={`flex gap-3 rounded-xl border p-4 ${runResult.failed ? "border-amber-500/30 bg-amber-500/8" : "border-emerald-500/30 bg-emerald-500/8"}`}><CheckCircle2 className="mt-0.5 shrink-0 text-emerald-600" size={18} /><div><p className="text-sm font-bold">{t("imports.finished")}</p><p className="mt-1 text-xs text-muted-foreground">{runResult.imported} {t("imports.importedWord")} · {runResult.skipped} {t("imports.skippedWord")} · {runResult.failed} {t("imports.failedWord")}</p></div></div>}

              <div className="flex flex-col-reverse gap-2 sm:flex-row sm:items-center sm:justify-between">
                <p className="text-xs text-muted-foreground">{errorCount > 0 ? t("imports.fixSourceHint") : t("imports.allValidHint")}</p>
                <Button type="button" onClick={executeImport} disabled={!readyRows.length || isImporting} className="shrink-0 gap-2">{isImporting ? <Loader2 className="animate-spin" size={16} /> : <Upload size={16} />}{t("imports.importNReady", { count: readyRows.length })}</Button>
              </div>
            </div>
          )}
        </section>
      </div>
    </DashboardLayout>
  );
}
