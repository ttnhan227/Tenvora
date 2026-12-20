import { financialWrite } from "@/lib/financialWrite";
import { ensureUploadedImageUrl } from "@/lib/imageUpload";
import apiClient from "./apiClient";
import { getApiErrorMessage } from "@/lib/apiErrors";
import { formatMoney } from "@/lib/formatting";

export interface PagedResult<T> {
  items: T[];
  totalCount: number;
  page: number;
  pageSize: number;
  totalPages: number;
  totalOutstanding?: number | null;
}

export interface BusinessCustomer {
  id: string;
  name: string;
  phone?: string;
  email?: string;
  address?: string;
  notes?: string;
  status: "Active" | "Archived";
  currency: string;
  totalSales: number;
  totalPaid: number;
  outstandingBalance: number;
  salesCount: number;
  createdAt: string;
  isWalkIn?: boolean;
  updatedAt?: string;
}

export interface Product {
  id: string;
  name: string;
  sku?: string;
  category?: string | null;
  unit: string;
  defaultPrice: number;
  costPrice: number;
  stockQuantity: number;
  minStockLevel?: number;
  trackInventory: boolean;
  currency: string;
  isActive: boolean;
  notes?: string;
  imageDataUrl?: string;
  createdAt: string;
  updatedAt?: string;
}

export interface RecordDeletionResult {
  recordId: string;
  recordName: string;
  deletedPermanently: boolean;
  archived: boolean;
}

export interface SaleItem {
  id: string;
  productId: string;
  productName: string;
  unit: string;
  quantity: number;
  unitPrice: number;
  lineTotal: number;
  unitCost?: number | null;
}

export interface BusinessPayment {
  id: string;
  saleId: string;
  saleNumber: string;
  customerId: string;
  amount: number;
  currency: string;
  method: string;
  reference?: string;
  notes?: string;
  paidAt: string;
  isReversed?: boolean;
  reversedAt?: string;
  reversalReason?: string;
  paymentBatchId?: string | null;
}

export interface SaleReturnItem {
  id: string;
  saleItemId: string;
  productId: string;
  productName: string;
  unit: string;
  quantity: number;
  unitPrice: number;
  lineTotal: number;
}

export interface SaleReturn {
  id: string;
  saleId: string;
  customerId: string;
  returnNumber: string;
  returnDate: string;
  totalReturnAmount: number;
  restockInventory: boolean;
  reason?: string;
  createdAtUtc: string;
  items: SaleReturnItem[];
}

export interface CreateSaleReturnInput {
  items: Array<{ saleItemId: string; quantity: number }>;
  restockInventory: boolean;
  reason?: string;
  returnDate?: string;
}

export interface DebtAgingBucket {
  key: string;
  label: string;
  amount: number;
  invoiceCount: number;
}

export interface DebtAgingCustomer {
  customerId: string;
  customerName: string;
  phone?: string;
  totalBalance: number;
  overdueAmount: number;
  maxDaysOverdue: number;
  openInvoiceCount: number;
}

export interface DebtAgingReport {
  currency: string;
  asOfUtc: string;
  totalReceivables: number;
  totalOverdue: number;
  buckets: DebtAgingBucket[];
  topOverdueCustomers: DebtAgingCustomer[];
}

export interface Sale {
  id: string;
  saleNumber: string;
  customerId: string;
  customerName: string;
  currency: string;
  totalAmount: number;
  paidAmount: number;
  outstandingBalance: number;
  paymentStatus: "Paid" | "Partially paid" | "Unpaid";
  status: "Posted" | "Voided";
  notes?: string;
  soldAt: string;
  createdAt: string;
  items: SaleItem[];
  payments: BusinessPayment[];
  replacesSaleId?: string | null;
  replacedBySaleId?: string | null;
  discountAmount?: number;
  dueDate?: string | null;
  returnedAmount?: number;
  returns?: SaleReturn[];
}

export interface CustomerDetail {
  customer: BusinessCustomer;
  sales: Sale[];
  payments: BusinessPayment[];
}

export interface CustomerStatementEntry {
  date: string;
  type: string;
  reference: string;
  description: string;
  debit: number;
  credit: number;
  runningBalance: number;
}

export interface CustomerStatement {
  customer: BusinessCustomer;
  openingBalance: number;
  totalDebits: number;
  totalCredits: number;
  closingBalance: number;
  fromDate?: string;
  toDate?: string;
  entries: CustomerStatementEntry[];
}

export interface SupplierStatementEntry {
  date: string;
  type: string;
  reference: string;
  debit: number;
  credit: number;
  runningBalance: number;
  notes?: string;
  isReversed?: boolean;
}

export interface SupplierStatement {
  supplier: Supplier;
  from?: string;
  to?: string;
  openingBalance: number;
  totalDebits: number;
  totalCredits: number;
  closingBalance: number;
  entries: SupplierStatementEntry[];
}

export interface CustomerAccountPaymentInput {
  amount: number;
  method: string;
  reference?: string;
  notes?: string;
  paidAt?: string;
}

export interface CustomerAccountPaymentResult {
  totalAmountPaid: number;
  totalAllocated: number;
  remainingBalance: number;
  affectedSales: Sale[];
  paymentBatchId?: string | null;
}

export interface ReversePaymentBatchResult {
  paymentBatchId: string;
  reversedCount: number;
  totalReversedAmount: number;
  affectedSales: Sale[];
}

export interface StockAdjustment {
  id: string;
  productId: string;
  productName: string;
  sku?: string;
  quantityBefore: number;
  adjustmentQuantity: number;
  quantityAfter: number;
  reason: string;
  notes?: string;
  adjustedAt: string;
  adjustedByUserId?: string;
}

export interface CreateStockAdjustmentInput {
  productId: string;
  adjustmentQuantity: number;
  reason: string;
  notes?: string;
  targetQuantity?: number;
}

export interface ProductStockMovement {
  id: string;
  productId: string;
  productName: string;
  unit: string;
  type: "sale" | "purchase" | "sale_void" | "purchase_void" | "adjustment" | string;
  quantityDelta: number;
  quantityBefore?: number | null;
  quantityAfter?: number | null;
  reference: string;
  reason?: string | null;
  notes?: string | null;
  occurredAt: string;
}

export interface Supplier {
  id: string; name: string; phone?: string; email?: string; address?: string; notes?: string;
  status: "Active" | "Archived"; currency: string; totalPurchases: number; totalPaid: number;
  outstandingBalance: number; purchaseCount: number; createdAt: string; paymentTermsDays?: number; updatedAt?: string;
}

export interface PurchaseItem { id: string; productId?: string; description: string; unit: string; quantity: number; unitCost: number; lineTotal: number; }
export interface PurchasePayment {
  id: string;
  purchaseId: string;
  purchaseNumber: string;
  supplierId: string;
  amount: number;
  currency: string;
  method: string;
  reference?: string;
  notes?: string;
  paidAt: string;
  isReversed?: boolean;
  reversedAt?: string;
  reversalReason?: string;
  paymentBatchId?: string | null;
}
export interface Purchase { id: string; purchaseNumber: string; supplierId: string; supplierName: string; currency: string; totalAmount: number; paidAmount: number; outstandingBalance: number; paymentStatus: "Paid" | "Partially paid" | "Unpaid"; status: "Posted" | "Voided"; notes?: string; invoiceImageDataUrl?: string; dueDate?: string; purchasedAt: string; createdAt: string; items: PurchaseItem[]; payments: PurchasePayment[]; replacesPurchaseId?: string | null; replacedByPurchaseId?: string | null; }
export interface BusinessExpense { id: string; category: string; amount: number; currency: string; description?: string; receiptImageDataUrl?: string; expenseDate: string; createdAt: string; }
export interface BusinessActivity { type: string; id: string; title: string; detail: string; amount: number; occurredAt: string; }

export interface DashboardAttentionItem {
  id: string;
  type: "out_of_stock" | "low_stock" | "pending_ai_actions" | "supplier_bill_due" | "customer_overdue" | "unusual_activity" | "recurring_expense_due" | string;
  severity: "info" | "warn" | "urgent";
  title: string;
  subtitle: string;
  count: number;
  actionLabel: string;
  actionRoute?: string;
  actionKey?: string;
  metadata?: any;
}

export interface DashboardInsight {
  id: string;
  type: "sales_trend" | "top_mover" | "cash_flow" | string;
  headline: string;
  detail: string;
  trend?: "up" | "down" | "neutral";
  metricValue?: number;
}

export interface SupplierAccountPaymentInput {
  amount: number;
  method?: string;
  reference?: string;
  notes?: string;
  paidAt?: string;
}

export interface SupplierAccountPaymentResult {
  totalAmountPaid: number;
  totalAllocated: number;
  remainingBalance: number;
  affectedPurchases: Purchase[];
}
export interface BusinessDashboard {
  currency: string;
  period: string;
  periodSales: number;
  periodCogs: number;
  periodPayments: number;
  periodPurchases: number;
  periodSupplierPayments: number;
  periodExpenses: number;
  periodNetProfit: number;
  periodGrossProfit?: number;
  inventoryValuation?: number;
  todaySales: number;
  todayPayments: number;
  todayPurchases: number;
  todaySupplierPayments: number;
  todayExpenses: number;
  outstandingCustomers: number;
  outstandingSuppliers: number;
  unpaidCustomers: BusinessCustomer[];
  unpaidSuppliers: Supplier[];
  recentActivity: BusinessActivity[];
}

export interface CustomerInput {
  name: string;
  phone?: string;
  email?: string;
  address?: string;
  notes?: string;
  status?: "Active" | "Archived";
  isWalkIn?: boolean;
  expectedUpdatedAtUtc?: string;
}

export interface ProductInput {
  name: string;
  sku?: string;
  category?: string;
  unit: string;
  defaultPrice: number;
  costPrice?: number;
  stockQuantity?: number;
  minStockLevel?: number;
  trackInventory?: boolean;
  notes?: string;
  imageDataUrl?: string;
  removeImage?: boolean;
  isActive?: boolean;
  expectedUpdatedAtUtc?: string;
}

export interface SaleInput {
  customerId?: string;
  isWalkIn?: boolean;
  items: Array<{ productId: string; quantity: number; unitPrice?: number }>;
  paymentAmount: number;
  paymentMethod: string;
  notes?: string;
  soldAt?: string;
  discountAmount?: number;
  dueDate?: string;
}

export interface RecurringExpenseTemplate {
  id: string;
  category: string;
  amount: number;
  currency: string;
  description?: string;
  frequency: "daily" | "weekly" | "monthly" | "quarterly" | "yearly";
  nextDueDate: string;
  isActive: boolean;
  lastGeneratedAt?: string;
  createdAt: string;
  updatedAt?: string;
}

export interface CreateRecurringExpenseTemplateInput {
  category: string;
  amount: number;
  frequency: string;
  nextDueDate: string;
  description?: string;
  currency?: string;
}

export interface UpdateRecurringExpenseTemplateInput {
  category?: string;
  amount?: number;
  frequency?: string;
  nextDueDate?: string;
  description?: string;
  isActive?: boolean;
}

export interface ProcessRecurringExpensesResult {
  processedCount: number;
  draftsCreatedCount: number;
  createdActionIds: string[];
}

export interface ProductSmartDefaults {
  productId: string;
  usualSupplierId?: string;
  usualSupplierName?: string;
  lastUnitCost?: number;
  defaultPrice: number;
  unit: string;
}

export interface SupplierSmartDefaults {
  supplierId: string;
  paymentTermsDays?: number;
  usualPaymentMethod: string;
  defaultDueDate: string;
}


export const businessService = {
  async getCustomers(search = "", status = "Active"): Promise<BusinessCustomer[]> {
    const response = await apiClient.get("/customers", { params: { search: search || undefined, status } });
    return response.data.data;
  },

  async getCustomersPaged(
    search = "",
    status = "Active",
    page = 1,
    pageSize = 20,
    hasBalance?: boolean,
    sort?: string,
  ): Promise<PagedResult<BusinessCustomer>> {
    const response = await apiClient.get("/customers", {
      params: {
        search: search || undefined,
        status,
        page,
        pageSize,
        hasBalance,
        sort: sort || undefined,
      },
    });
    return response.data.data;
  },

  async getCustomer(id: string): Promise<CustomerDetail> {
    const response = await apiClient.get(`/customers/${id}/history`);
    return response.data.data;
  },

  async getCustomerStatement(id: string, from?: string, to?: string): Promise<CustomerStatement> {
    const response = await apiClient.get(`/customers/${id}/statement`, { params: { from, to } });
    return response.data.data;
  },

  async createCustomer(input: CustomerInput): Promise<BusinessCustomer> {
    const response = await apiClient.post("/customers", input);
    return response.data.data;
  },

  async updateCustomer(id: string, input: CustomerInput): Promise<BusinessCustomer> {
    const response = await apiClient.put(`/customers/${id}`, { ...input, status: input.status ?? "Active" });
    return response.data.data;
  },

  async deleteCustomer(id: string): Promise<RecordDeletionResult> {
    const response = await apiClient.delete(`/customers/${id}`);
    return response.data.data;
  },

  async recordCustomerAccountPayment(customerId: string, input: CustomerAccountPaymentInput): Promise<CustomerAccountPaymentResult> {
    const response = await financialWrite(`/customers/${customerId}/payments`, input);
    return response.data.data;
  },

  async getProducts(search = "", active?: boolean, stock?: string, category?: string): Promise<Product[]> {
    const response = await apiClient.get("/products", {
      params: { search: search || undefined, active, stock: stock || undefined, category: category || undefined },
    });
    return response.data.data;
  },

  async getProductsPaged(
    search = "",
    active?: boolean,
    page = 1,
    pageSize = 20,
    stock?: string,
    category?: string,
  ): Promise<PagedResult<Product>> {
    const response = await apiClient.get("/products", {
      params: { search: search || undefined, active, page, pageSize, stock: stock || undefined, category: category || undefined },
    });
    return response.data.data;
  },

  async getProductCategories(): Promise<string[]> {
    const response = await apiClient.get("/products/categories");
    return response.data.data;
  },

  async getProduct(id: string): Promise<Product> {
    const response = await apiClient.get(`/products/${id}`);
    return response.data.data;
  },

  async createProduct(input: ProductInput): Promise<Product> {
    const imageDataUrl = await ensureUploadedImageUrl(input.imageDataUrl, "products");
    const payload = { ...input, imageDataUrl };
    delete payload.removeImage;
    const response = await apiClient.post("/products", payload);
    return response.data.data;
  },

  async updateProduct(id: string, input: ProductInput): Promise<Product> {
    const imageDataUrl = await ensureUploadedImageUrl(input.imageDataUrl, "products");
    const response = await apiClient.put(`/products/${id}`, { ...input, imageDataUrl, isActive: input.isActive ?? true });
    return response.data.data;
  },

  async deleteProduct(id: string): Promise<RecordDeletionResult> {
    const response = await apiClient.delete(`/products/${id}`);
    return response.data.data;
  },

  async getStockAdjustments(productId?: string): Promise<StockAdjustment[]> {
    const response = await apiClient.get("/products/adjustments", { params: { productId } });
    return response.data.data;
  },

  async getProductMovements(productId: string): Promise<ProductStockMovement[]> {
    const response = await apiClient.get(`/products/${productId}/movements`);
    return response.data.data;
  },

  async createStockAdjustment(input: CreateStockAdjustmentInput): Promise<StockAdjustment> {
    const response = await financialWrite("/products/adjustments", input);
    return response.data.data;
  },

  async getSales(search = "", customerId?: string, from?: string, to?: string, status?: string, paymentStatus?: string): Promise<Sale[]> {
    const response = await apiClient.get("/sales", {
      params: { search: search || undefined, customerId, from, to, status: status || undefined, paymentStatus: paymentStatus || undefined },
    });
    return response.data.data;
  },

  async getSalesPaged(search = "", customerId?: string, from?: string, to?: string, page = 1, pageSize = 20, status?: string, paymentStatus?: string): Promise<PagedResult<Sale>> {
    const response = await apiClient.get("/sales", {
      params: { search: search || undefined, customerId, from, to, page, pageSize, status: status || undefined, paymentStatus: paymentStatus || undefined },
    });
    return response.data.data;
  },

  async getSale(id: string): Promise<Sale> {
    const response = await apiClient.get(`/sales/${id}`);
    return response.data.data;
  },

  async createSale(input: SaleInput): Promise<Sale> {
    const response = await financialWrite("/sales", input);
    return response.data.data;
  },

  async recordPayment(saleId: string, input: { amount: number; method: string; reference?: string; notes?: string }): Promise<Sale> {
    const response = await financialWrite(`/sales/${saleId}/payments`, input);
    return response.data.data;
  },

  async reverseSalePayment(saleId: string, paymentId: string, reason?: string): Promise<Sale> {
    const response = await financialWrite(`/sales/${saleId}/payments/${paymentId}/reverse`, { reason });
    return response.data.data;
  },

  async voidSale(saleId: string, options?: { reversePayments?: boolean; reason?: string }): Promise<Sale> {
    const response = await financialWrite(`/sales/${saleId}/void`, options ?? {});
    return response.data.data;
  },

  async createSaleReturn(saleId: string, input: CreateSaleReturnInput): Promise<SaleReturn> {
    const response = await financialWrite(`/sales/${saleId}/returns`, input);
    return response.data.data;
  },

  async getDebtAgingReport(): Promise<DebtAgingReport> {
    const response = await apiClient.get("/reports/debt-aging");
    return response.data.data;
  },

  async correctSale(saleId: string, input: SaleInput & { reason?: string }): Promise<Sale> {
    const response = await financialWrite(`/sales/${saleId}/correct`, input);
    return response.data.data;
  },

  async reverseCustomerPaymentBatch(customerId: string, batchId: string, reason?: string): Promise<ReversePaymentBatchResult> {
    const response = await financialWrite(`/customers/${customerId}/payment-batches/${batchId}/reverse`, { reason });
    return response.data.data;
  },

  async getSuppliers(search = "", status = "Active"): Promise<Supplier[]> {
    const response = await apiClient.get("/suppliers", { params: { search: search || undefined, status } });
    return response.data.data;
  },

  async getSuppliersPaged(
    search = "",
    status = "Active",
    page = 1,
    pageSize = 20,
    hasBalance?: boolean,
    sort?: string,
  ): Promise<PagedResult<Supplier>> {
    const response = await apiClient.get("/suppliers", {
      params: {
        search: search || undefined,
        status,
        page,
        pageSize,
        hasBalance,
        sort: sort || undefined,
      },
    });
    return response.data.data;
  },

  async getSupplier(id: string): Promise<{ supplier: Supplier; purchases: Purchase[]; payments: PurchasePayment[] }> {
    const response = await apiClient.get(`/suppliers/${id}/history`);
    return response.data.data;
  },

  async getSupplierStatement(id: string, from?: string, to?: string): Promise<SupplierStatement> {
    const response = await apiClient.get(`/suppliers/${id}/statement`, {
      params: { from: from || undefined, to: to || undefined },
    });
    return response.data.data;
  },

  async createSupplier(input: { name: string; phone?: string; email?: string; address?: string; notes?: string; paymentTermsDays?: number }): Promise<Supplier> {
    const response = await apiClient.post("/suppliers", input);
    return response.data.data;
  },

  async updateSupplier(id: string, input: { name: string; phone?: string; email?: string; address?: string; notes?: string; status?: string; paymentTermsDays?: number; expectedUpdatedAtUtc?: string }): Promise<Supplier> {
    const response = await apiClient.put(`/suppliers/${id}`, { ...input, status: input.status ?? "Active" });
    return response.data.data;
  },

  async recordSupplierAccountPayment(supplierId: string, input: SupplierAccountPaymentInput): Promise<SupplierAccountPaymentResult> {
    const response = await financialWrite(`/suppliers/${supplierId}/payments`, input);
    return response.data.data;
  },

  async getProductUnits(): Promise<string[]> {
    const response = await apiClient.get("/products/units");
    return response.data.data;
  },

  async deleteSupplier(id: string): Promise<RecordDeletionResult> {
    const response = await apiClient.delete(`/suppliers/${id}`);
    return response.data.data;
  },

  async getPurchases(search = "", supplierId?: string, from?: string, to?: string, status?: string, paymentStatus?: string): Promise<Purchase[]> {
    const response = await apiClient.get("/purchases", {
      params: { search: search || undefined, supplierId, from, to, status: status || undefined, paymentStatus: paymentStatus || undefined },
    });
    return response.data.data;
  },

  async getPurchasesPaged(search = "", supplierId?: string, from?: string, to?: string, page = 1, pageSize = 20, status?: string, paymentStatus?: string): Promise<PagedResult<Purchase>> {
    const response = await apiClient.get("/purchases", {
      params: { search: search || undefined, supplierId, from, to, page, pageSize, status: status || undefined, paymentStatus: paymentStatus || undefined },
    });
    return response.data.data;
  },

  async createPurchase(input: { supplierId: string; items: Array<{ description: string; unit: string; quantity: number; unitCost: number; productId?: string }>; paymentAmount: number; paymentMethod: string; notes?: string; purchasedAt?: string; invoiceImageDataUrl?: string; dueDate?: string }): Promise<Purchase> {
    const invoiceImageDataUrl = await ensureUploadedImageUrl(input.invoiceImageDataUrl, "purchases");
    const response = await financialWrite("/purchases", { ...input, invoiceImageDataUrl });
    return response.data.data;
  },

  async recordPurchasePayment(id: string, input: { amount: number; method: string; reference?: string; notes?: string }): Promise<Purchase> {
    const response = await financialWrite(`/purchases/${id}/payments`, input);
    return response.data.data;
  },

  async reversePurchasePayment(purchaseId: string, paymentId: string, reason?: string): Promise<Purchase> {
    const response = await financialWrite(`/purchases/${purchaseId}/payments/${paymentId}/reverse`, { reason });
    return response.data.data;
  },

  async voidPurchase(purchaseId: string, options?: { reversePayments?: boolean; reason?: string }): Promise<Purchase> {
    const response = await financialWrite(`/purchases/${purchaseId}/void`, options ?? {});
    return response.data.data;
  },

  async correctPurchase(
    purchaseId: string,
    input: {
      supplierId: string;
      items: Array<{ description: string; unit: string; quantity: number; unitCost: number; productId?: string }>;
      paymentAmount: number;
      paymentMethod: string;
      notes?: string;
      purchasedAt?: string;
      invoiceImageDataUrl?: string;
      dueDate?: string;
      reason?: string;
    },
  ): Promise<Purchase> {
    const invoiceImageDataUrl = await ensureUploadedImageUrl(input.invoiceImageDataUrl, "purchases");
    const response = await financialWrite(`/purchases/${purchaseId}/correct`, { ...input, invoiceImageDataUrl });
    return response.data.data;
  },

  async getBusinessExpenses(search = "", category = "", from?: string, to?: string): Promise<BusinessExpense[]> {
    const response = await apiClient.get("/business-expenses", { params: { search: search || undefined, category: category || undefined, from, to } });
    return response.data.data;
  },

  async getBusinessExpensesPaged(search = "", category = "", from?: string, to?: string, page = 1, pageSize = 20): Promise<PagedResult<BusinessExpense>> {
    const response = await apiClient.get("/business-expenses", { params: { search: search || undefined, category: category || undefined, from, to, page, pageSize } });
    return response.data.data;
  },

  async createBusinessExpense(input: { category: string; amount: number; expenseDate?: string; description?: string; receiptImageDataUrl?: string }): Promise<BusinessExpense> {
    const receiptImageDataUrl = await ensureUploadedImageUrl(input.receiptImageDataUrl, "expenses");
    const response = await financialWrite("/business-expenses", { ...input, receiptImageDataUrl });
    return response.data.data;
  },

  async updateBusinessExpense(id: string, input: { category: string; amount: number; expenseDate?: string; description?: string; receiptImageDataUrl?: string; removeReceiptImage?: boolean }): Promise<BusinessExpense> {
    const receiptImageDataUrl = await ensureUploadedImageUrl(input.receiptImageDataUrl, "expenses");
    const response = await apiClient.put(`/business-expenses/${id}`, { ...input, receiptImageDataUrl });
    return response.data.data;
  },

  async deleteBusinessExpense(id: string): Promise<void> {
    await apiClient.delete(`/business-expenses/${id}`);
  },

  async getDashboard(period?: string, from?: string, to?: string): Promise<BusinessDashboard> {
    const config = period || from || to ? { params: { period, from, to } } : undefined;
    const response = await (config ? apiClient.get("/business-dashboard", config) : apiClient.get("/business-dashboard"));
    return response.data.data;
  },

  async getAttentionItems(): Promise<DashboardAttentionItem[]> {
    const response = await apiClient.get("/dashboard/attention");
    return response.data.data;
  },

  async getDashboardInsights(): Promise<DashboardInsight[]> {
    const response = await apiClient.get("/dashboard/insight");
    return response.data.data;
  },

  async getRecurringExpenseTemplates(): Promise<RecurringExpenseTemplate[]> {
    const response = await apiClient.get("/business-expenses/recurring");
    return response.data.data;
  },

  async createRecurringExpenseTemplate(input: CreateRecurringExpenseTemplateInput): Promise<RecurringExpenseTemplate> {
    const response = await apiClient.post("/business-expenses/recurring", input);
    return response.data.data;
  },

  async updateRecurringExpenseTemplate(id: string, input: UpdateRecurringExpenseTemplateInput): Promise<RecurringExpenseTemplate> {
    const response = await apiClient.put(`/business-expenses/recurring/${id}`, input);
    return response.data.data;
  },

  async deleteRecurringExpenseTemplate(id: string): Promise<boolean> {
    const response = await apiClient.delete(`/business-expenses/recurring/${id}`);
    return response.data.data;
  },

  async processDueRecurringExpenses(): Promise<ProcessRecurringExpensesResult> {
    const response = await apiClient.post("/business-expenses/recurring/process-due");
    return response.data.data;
  },

  async getProductSmartDefaults(productId: string, supplierId?: string): Promise<ProductSmartDefaults> {
    const url = supplierId ? `/products/${productId}/defaults?supplierId=${supplierId}` : `/products/${productId}/defaults`;
    const response = await apiClient.get(url);
    return response.data.data;
  },

  async getSupplierSmartDefaults(supplierId: string): Promise<SupplierSmartDefaults> {
    const response = await apiClient.get(`/suppliers/${supplierId}/defaults`);
    return response.data.data;
  },
};

export const USD_TO_VND_RATE = 25000;

const CURRENCY_RATES_TO_USD: Record<string, number> = {
  USD: 1.0,
  VND: USD_TO_VND_RATE,
  EUR: 0.92,
  GBP: 0.79,
  SGD: 1.34,
};

export const convertCurrency = (
  amount: number = 0,
  fromCurrency: string = "USD",
  toCurrency: string = "VND"
): number => {
  if (!amount) return 0;
  const from = (fromCurrency || "USD").toUpperCase();
  const to = (toCurrency || "VND").toUpperCase();
  if (from === to) return amount;

  if (from === "VND" && to === "USD") {
    return Math.round((amount / USD_TO_VND_RATE) * 10000) / 10000;
  }
  if (from === "USD" && to === "VND") {
    return Math.round(amount * USD_TO_VND_RATE);
  }

  const fromRate = CURRENCY_RATES_TO_USD[from] || 1.0;
  const toRate = CURRENCY_RATES_TO_USD[to] || 1.0;
  const inUsd = amount / fromRate;
  const result = inUsd * toRate;

  if (to === "VND") {
    return Math.round(result);
  }
  return Math.round(result * 10000) / 10000;
};

export const businessMoney = (amount: number = 0, currency: string = "VND") =>
  formatMoney(amount, currency);

export function apiError(error: unknown, fallback: string) {
  return getApiErrorMessage(error, fallback);
}
