import { FormEvent, useState } from "react";
import { Link, useParams } from "react-router-dom";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { ArrowLeft, Ban, FileText, Mail, MapPin, MessageCircle, Pencil, Phone, Plus, Printer, ReceiptText, RotateCcw, Undo2, WalletCards } from "lucide-react";
import { toast } from "sonner";
import { QueryErrorState } from "@/components/business/QueryErrorState";
import { DashboardLayout } from "@/components/DashboardLayout";
import { EmptyState, LoadingState, MoneyCard, StatusPill } from "@/components/business/BusinessUI";
import { ReceiptModal } from "@/components/business/ReceiptModal";
import { SaleReturnModal } from "@/components/business/SaleReturnModal";
import { DebtReminderModal } from "@/components/business/DebtReminderModal";
import { CustomerStatementModal } from "@/components/business/CustomerStatementModal";
import { PaymentReversalModal } from "@/components/business/PaymentReversalModal";
import { VoidDocumentModal } from "@/components/business/VoidDocumentModal";
import { Button } from "@/components/ui/button";
import { CurrencyInput } from "@/components/ui/currency-input";
import { formatAppDate, formatAppDateTime } from "@/lib/formatting";
import { Dialog, DialogContent, DialogDescription, DialogFooter, DialogHeader, DialogTitle } from "@/components/ui/dialog";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from "@/components/ui/select";
import { Textarea } from "@/components/ui/textarea";
import { apiError, businessMoney, businessService, Sale } from "@/services/businessService";
import { useAuth } from "@/contexts/AuthContext";
import { useLanguage } from "@/contexts/LanguageContext";
import { useBusinessPermissions } from "@/hooks/useBusinessPermissions";

export default function CustomerDetailPage() {
  const { user } = useAuth();
  const { t } = useLanguage();
  const { canManageRecords } = useBusinessPermissions();
  const methodLabel = (method: string) =>
    ({ Cash: t("biz.methodCash"), "Bank transfer": t("biz.methodTransfer"), Card: t("biz.methodCard"), Other: t("biz.methodOther") }[method] ?? method);

  const { id = "" } = useParams();
  const queryClient = useQueryClient();

  // Individual sale payment
  const [sale, setSale] = useState<Sale | null>(null);
  const [voidingSale, setVoidingSale] = useState<Sale | null>(null);
  const [returningSale, setReturningSale] = useState<Sale | null>(null);
  const [amount, setAmount] = useState(0);
  const [method, setMethod] = useState("Cash");

  // Account-level lump-sum payment
  const [accountPaymentOpen, setAccountPaymentOpen] = useState(false);
  const [accountAmount, setAccountAmount] = useState(0);
  const [accountMethod, setAccountMethod] = useState("Cash");
  const [accountRef, setAccountRef] = useState("");
  const [accountNotes, setAccountNotes] = useState("");

  // Receipt & Reminder & Statement modals
  const [receiptSale, setReceiptSale] = useState<Sale | null>(null);
  const [reminderOpen, setReminderOpen] = useState(false);
  const [statementOpen, setStatementOpen] = useState(false);
  const [editOpen, setEditOpen] = useState(false);
  const [editName, setEditName] = useState("");
  const [editPhone, setEditPhone] = useState("");
  const [editEmail, setEditEmail] = useState("");
  const [editAddress, setEditAddress] = useState("");
  const [editNotes, setEditNotes] = useState("");
  const [editStatus, setEditStatus] = useState<"Active" | "Archived">("Active");

  // Reversal state
  const [reversingPayment, setReversingPayment] = useState<{
    saleId: string;
    paymentId: string;
    amount: number;
    currency: string;
    method: string;
    saleNumber: string;
  } | null>(null);

  const query = useQuery({
    queryKey: ["business-customer", id],
    queryFn: () => businessService.getCustomer(id),
    enabled: !!id,
  });

  const payment = useMutation({
    mutationFn: () => businessService.recordPayment(sale!.id, { amount, method }),
    onSuccess: (updated) => {
      queryClient.invalidateQueries({ queryKey: ["business-customer", id] });
      queryClient.invalidateQueries({ queryKey: ["business-customers"] });
      queryClient.invalidateQueries({ queryKey: ["business-customers-paged"] });
      queryClient.invalidateQueries({ queryKey: ["sales"] });
      queryClient.invalidateQueries({ queryKey: ["sales-paged"] });
      queryClient.invalidateQueries({ queryKey: ["business-dashboard"] });
      setSale(null);
      toast.success(t("sales.payRecorded"), {
        description:
          updated.outstandingBalance > 0
            ? t("sales.payRemaining", { amount: businessMoney(updated.outstandingBalance, updated.currency) })
            : t("sales.payPaidFullDesc"),
      });
    },
    onError: (error) =>
      toast.error(apiError(error, t("sales.payError"))),
  });

  const accountPayment = useMutation({
    mutationFn: () =>
      businessService.recordCustomerAccountPayment(id, {
        amount: accountAmount,
        method: accountMethod,
        reference: accountRef || undefined,
        notes: accountNotes || undefined,
      }),
    onSuccess: (result) => {
      queryClient.invalidateQueries({ queryKey: ["business-customer", id] });
      queryClient.invalidateQueries({ queryKey: ["business-customers"] });
      queryClient.invalidateQueries({ queryKey: ["business-customers-paged"] });
      queryClient.invalidateQueries({ queryKey: ["sales"] });
      queryClient.invalidateQueries({ queryKey: ["sales-paged"] });
      queryClient.invalidateQueries({ queryKey: ["business-dashboard"] });
      setAccountPaymentOpen(false);
      toast.success(t("custDetail.allocSuccessTitle"), {
        description: t("custDetail.allocSuccessDesc", {
          allocated: businessMoney(result.totalAllocated, query.data?.customer.currency ?? "USD"),
          count: result.affectedSales.length,
          remaining: businessMoney(result.remainingBalance, query.data?.customer.currency ?? "USD"),
        }),
      });
    },
    onError: (error) =>
      toast.error(apiError(error, t("custDetail.allocError"))),
  });

  const openPayment = (selected: Sale) => {
    setSale(selected);
    setAmount(selected.outstandingBalance);
    setMethod("Cash");
  };

  const openAccountPayment = () => {
    if (!query.data) return;
    setAccountAmount(query.data.customer.outstandingBalance);
    setAccountMethod("Cash");
    setAccountRef("");
    setAccountNotes("");
    setAccountPaymentOpen(true);
  };

  const handleReversePayment = async (reason: string) => {
    if (!reversingPayment) return;
    await businessService.reverseSalePayment(reversingPayment.saleId, reversingPayment.paymentId, reason);
    queryClient.invalidateQueries({ queryKey: ["business-customer", id] });
    queryClient.invalidateQueries({ queryKey: ["business-customers"] });
    queryClient.invalidateQueries({ queryKey: ["business-customers-paged"] });
    queryClient.invalidateQueries({ queryKey: ["sales"] });
    queryClient.invalidateQueries({ queryKey: ["sales-paged"] });
    queryClient.invalidateQueries({ queryKey: ["business-dashboard"] });
  };

  const updateCustomerMutation = useMutation({
    mutationFn: () =>
      businessService.updateCustomer(id, {
        name: editName.trim(),
        phone: editPhone.trim() || undefined,
        email: editEmail.trim() || undefined,
        address: editAddress.trim() || undefined,
        notes: editNotes.trim() || undefined,
        status: editStatus,
        expectedUpdatedAtUtc: query.data?.customer.updatedAt,
      }),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: ["business-customer", id] });
      queryClient.invalidateQueries({ queryKey: ["business-customers"] });
      queryClient.invalidateQueries({ queryKey: ["business-customers-paged"] });
      setEditOpen(false);
      toast.success(t("customers.toastUpdated"));
    },
    onError: (e) => {
      const info = (e as { response?: { status?: number; data?: { code?: string } } });
      if (info?.response?.status === 409 || info?.response?.data?.code === "concurrency_conflict") {
        queryClient.invalidateQueries({ queryKey: ["business-customer", id] });
        queryClient.invalidateQueries({ queryKey: ["business-customers"] });
        queryClient.invalidateQueries({ queryKey: ["business-customers-paged"] });
      }
      toast.error(apiError(e, t("customers.toastUpdateError")));
    },
  });

  const openEditCustomer = () => {
    if (!query.data) return;
    const c = query.data.customer;
    setEditName(c.name);
    setEditPhone(c.phone ?? "");
    setEditEmail(c.email ?? "");
    setEditAddress(c.address ?? "");
    setEditNotes(c.notes ?? "");
    setEditStatus(c.status);
    setEditOpen(true);
  };

  if (query.isLoading)
    return (
      <DashboardLayout>
        <LoadingState label={t("custDetail.loading")} />
      </DashboardLayout>
    );

  if (query.isError) return <DashboardLayout><QueryErrorState error={query.error} onRetry={() => { void query.refetch(); }} retrying={query.isFetching} /></DashboardLayout>;

  if (!query.data)
    return (
      <DashboardLayout>
        <EmptyState
          icon={ReceiptText}
          title={t("custDetail.notFoundTitle")}
          description={t("custDetail.notFoundDesc")}
          action={
            <Button asChild variant="outline">
              <Link to="/customers">{t("custDetail.backToList")}</Link>
            </Button>
          }
        />
      </DashboardLayout>
    );

  const { customer, sales } = query.data;

  return (
    <DashboardLayout>
      <div className="space-y-7">
        <Button asChild variant="ghost" className="-ml-3">
          <Link to="/customers">
            <ArrowLeft className="h-4 w-4 mr-1" />
            {t("nav.customers")}
          </Link>
        </Button>

        <header className="flex flex-col gap-5">
          <div>
            <span className="notebook-label">{t("custDetail.eyebrow")}</span>
            <h1 className="page-title mt-3">{customer.name}</h1>
            <div className="mt-3 flex flex-wrap gap-x-5 gap-y-2 text-sm text-muted-foreground">
              {customer.phone && (
                <span className="inline-flex items-center gap-2">
                  <Phone size={15} />
                  {customer.phone}
                </span>
              )}
              {customer.email && (
                <span className="inline-flex items-center gap-2">
                  <Mail size={15} />
                  {customer.email}
                </span>
              )}
              {customer.address && (
                <span className="inline-flex items-center gap-2">
                  <MapPin size={15} />
                  {customer.address}
                </span>
              )}
            </div>
          </div>
          <div className="flex w-full flex-wrap gap-2 [&_button]:h-10 [&_a]:h-10">
            <Button
              variant="outline"
              onClick={() => setStatementOpen(true)}
              className="gap-2"
            >
              <FileText className="h-4 w-4" />
              {t("custDetail.statementBtn")}
            </Button>
            {canManageRecords && (
              <Button
                type="button"
                variant="outline"
                onClick={openEditCustomer}
                className="gap-2"
              >
                <Pencil className="h-4 w-4" />
                {t("customers.editCustomer")}
              </Button>
            )}
            {customer.outstandingBalance > 0 && (
              <>
                <Button
                  variant="outline"
                  onClick={() => setReminderOpen(true)}
                  className="gap-2 border-sky-300 hover:border-sky-400 hover:bg-sky-50 dark:border-sky-800 dark:hover:bg-sky-950/40 text-sky-700 dark:text-sky-300 font-medium"
                >
                  <MessageCircle className="h-4 w-4 text-sky-600 dark:text-sky-400" />
                  {t("custDetail.remindBtn")}
                </Button>
                {canManageRecords && (
                  <Button variant="outline" onClick={openAccountPayment} className="gap-2">
                    <WalletCards className="h-4 w-4" />
                    {t("custDetail.payOnAccount")}
                  </Button>
                )}
              </>
            )}
            {canManageRecords && (
              <Button asChild className="gap-2 lg:ml-auto">
                <Link to={`/sales?create=1&customer=${customer.id}`}>
                  <Plus className="h-4 w-4" />
                  {t("sales.newSaleBtn")}
                </Link>
              </Button>
            )}
          </div>
        </header>

        <section className="grid gap-4 sm:grid-cols-3">
          <MoneyCard
            label={t("custDetail.currentBalance")}
            value={businessMoney(customer.outstandingBalance, customer.currency)}
            detail={
              customer.outstandingBalance > 0
                ? t("custDetail.stillToCollect")
                : t("custDetail.nothingOutstanding")
            }
            icon={WalletCards}
            tone={customer.outstandingBalance > 0 ? "attention" : "good"}
          />
          <MoneyCard
            label={t("customers.csvTotalSales")}
            value={businessMoney(customer.totalSales, customer.currency)}
            detail={
              customer.salesCount === 1
                ? t("custDetail.recordedSalesOne")
                : t("custDetail.recordedSalesCount", { count: customer.salesCount })
            }
            icon={ReceiptText}
          />
          <MoneyCard
            label={t("Money received")}
            value={businessMoney(customer.totalPaid, customer.currency)}
            detail={t("custDetail.acrossAllPayments")}
            icon={WalletCards}
            tone="good"
          />
        </section>

        <section>
          <div className="mb-4">
            <h2 className="text-xl font-bold">{t("custDetail.salesAndPayments")}</h2>
            <p className="mt-1 text-sm text-muted-foreground">
              {t("custDetail.newestFirst")}
            </p>
          </div>

          {sales.length === 0 ? (
            <EmptyState
              compact
              icon={ReceiptText}
              title={t("custDetail.noSalesTitle")}
              description={t("custDetail.noSalesDesc")}
              action={canManageRecords ? (
                <Button asChild>
                  <Link to={`/sales?create=1&customer=${customer.id}`}>{t("custDetail.recordSaleBtn")}</Link>
                </Button>
              ) : undefined}
            />
          ) : (
            <div className="relative space-y-4 before:absolute before:bottom-5 before:left-5 before:top-5 before:w-px before:bg-border sm:before:left-6">
              {sales.map((entry) => (
                <article key={entry.id} className="paper-card relative ml-10 p-5 sm:ml-12 sm:p-6">
                  <span className="absolute left-[-2.68rem] top-5 flex h-8 w-8 items-center justify-center rounded-full border-4 border-background bg-primary text-primary-foreground sm:left-[-3.17rem]">
                    <ReceiptText size={13} />
                  </span>
                  <div className="flex flex-col justify-between gap-4 sm:flex-row">
                    <div className="min-w-0">
                      <div className="flex flex-wrap items-center gap-2">
                        <p className="text-xs font-bold text-muted-foreground">{entry.saleNumber}</p>
                        <StatusPill status={entry.paymentStatus} />
                        {entry.replacedBySaleId && (
                          <span className="inline-flex items-center rounded-full bg-amber-500/15 px-2 py-0.5 text-[11px] font-semibold text-amber-800 dark:text-amber-300">
                            {t("correction.replacedBadge")}
                          </span>
                        )}
                        {entry.replacesSaleId && (
                          <span className="inline-flex items-center rounded-full bg-primary/10 px-2 py-0.5 text-[11px] font-semibold text-primary">
                            {t("correction.correctedBadge")}
                          </span>
                        )}
                        {(entry.returnedAmount ?? 0) > 0 && (
                          <span className="inline-flex items-center rounded-full bg-amber-500/15 px-2 py-0.5 text-[11px] font-semibold text-amber-800 dark:text-amber-300">
                            {t("returns.returnedBadge", "Returned")}: {businessMoney(entry.returnedAmount ?? 0, entry.currency)}
                          </span>
                        )}
                      </div>
                      <p className="mt-3 font-bold">
                        {entry.items.map((item) => `${item.quantity} ${item.unit} ${item.productName}`).join(" · ")}
                      </p>
                      <p className="mt-2 text-sm text-muted-foreground">{formatAppDateTime(entry.soldAt)}</p>
                    </div>
                    <div className="sm:text-right">
                      <p className="tabular-nums text-xl font-bold">{businessMoney(entry.totalAmount, entry.currency)}</p>
                      <p className="mt-1 text-sm text-muted-foreground">
                        {t("custDetail.receivedShort")} {businessMoney(entry.paidAmount, entry.currency)}
                      </p>
                      <div className="mt-3 flex flex-wrap gap-2 justify-end">
                        <Button size="sm" variant="ghost" onClick={() => setReceiptSale(entry)} className="gap-1.5">
                          <Printer className="h-3.5 w-3.5" />
                          {t("sales.receiptBtn")}
                        </Button>
                        {canManageRecords && entry.outstandingBalance > 0 && entry.status !== "Voided" && (
                          <Button size="sm" variant="outline" onClick={() => openPayment(entry)} className="gap-1.5">
                            <WalletCards className="h-3.5 w-3.5" />
                            {t("sales.receivePayment")}
                          </Button>
                        )}
                        {canManageRecords && entry.status !== "Voided" && (
                          <>
                            <Button
                              size="sm"
                              variant="outline"
                              onClick={() => setReturningSale(entry)}
                              className="gap-1.5"
                            >
                              <RotateCcw className="h-3.5 w-3.5" />
                              {t("returns.action", "Return items")}
                            </Button>
                            <Button asChild size="sm" variant="outline" className="gap-1.5">
                              <Link to={`/sales?correct=${entry.id}`}>
                                <Pencil className="h-3.5 w-3.5" />
                                {t("correction.editOrder")}
                              </Link>
                            </Button>
                            <Button
                              size="sm"
                              variant="ghost"
                              onClick={() => setVoidingSale(entry)}
                              className="gap-1.5 text-muted-foreground hover:text-destructive hover:bg-destructive/10"
                            >
                              <Ban className="h-3.5 w-3.5" />
                              {t("biz.void")}
                            </Button>
                          </>
                        )}
                      </div>
                    </div>
                  </div>

                  {entry.payments.length > 0 && (
                    <div className="mt-5 rounded-xl bg-secondary/55 p-4">
                      <p className="micro-label">{t("custDetail.paymentsReceived")}</p>
                      <div className="mt-2 divide-y">
                        {entry.payments.map((item) => (
                          <div key={item.id} className="flex items-center justify-between gap-3 py-2 text-sm">
                            <span className={`text-muted-foreground ${item.isReversed ? "line-through text-destructive/70" : ""}`}>
                              {formatAppDate(item.paidAt)} · {methodLabel(item.method)}
                              {item.reference && ` · Ref: ${item.reference}`}
                            </span>
                            <div className="flex items-center gap-2">
                              <span className={`tabular-nums font-bold ${item.isReversed ? "line-through text-muted-foreground" : ""}`}>
                                {businessMoney(item.amount, item.currency)}
                              </span>
                              {item.isReversed ? (
                                <span className="rounded bg-destructive/15 px-1.5 py-0.5 text-[10px] font-semibold text-destructive">
                                  {t("biz.reversed")}
                                </span>
                              ) : canManageRecords ? (
                                <button
                                  type="button"
                                  onClick={() =>
                                    setReversingPayment({
                                      saleId: entry.id,
                                      paymentId: item.id,
                                      amount: item.amount,
                                      currency: item.currency,
                                      method: item.method,
                                      saleNumber: entry.saleNumber,
                                    })
                                  }
                                  title={t("biz.reversePaymentTooltip")}
                                  className="text-muted-foreground hover:text-destructive transition-colors"
                                >
                                  <Undo2 className="h-3.5 w-3.5" />
                                </button>
                              ) : null}
                            </div>
                          </div>
                        ))}
                      </div>
                    </div>
                  )}
                </article>
              ))}
            </div>
          )}
        </section>
      </div>

      {/* Sale-level Payment Dialog */}
      <Dialog open={!!sale} onOpenChange={(open) => !open && setSale(null)}>
        <DialogContent className="sm:max-w-md">
          <DialogHeader>
            <span className="notebook-label w-fit">{t("custDetail.paymentReceiptLabel")}</span>
            <DialogTitle className="mt-2">
              {t("custDetail.receiveFromTitle", { name: customer.name })}
            </DialogTitle>
            <DialogDescription>
              {t("custDetail.receiveFromDesc")}
            </DialogDescription>
          </DialogHeader>
          {sale && (
            <form
              onSubmit={(event: FormEvent) => {
                event.preventDefault();
                payment.mutate();
              }}
              className="space-y-5"
            >
              <div className="rounded-2xl border bg-[hsl(var(--warning)/.1)] p-4 text-sm">
                <p className="text-muted-foreground">
                  {t("custDetail.currentlyOwedFor", { number: sale.saleNumber })}
                </p>
                <strong className="mt-1 block text-xl">{businessMoney(sale.outstandingBalance, sale.currency)}</strong>
              </div>
              <div className="space-y-2">
                <Label htmlFor="customer-payment">
                  {t("sales.howMuchPaid")} *
                </Label>
                <CurrencyInput
                  id="customer-payment"
                  autoFocus
                  required
                  currency={sale.currency}
                  min="0.0001"
                  max={sale.outstandingBalance}
                  step="any"
                  value={amount}
                  onValueChange={setAmount}
                />
              </div>
              <div className="space-y-2">
                <Label>{t("biz.paymentMethod")}</Label>
                <Select value={method} onValueChange={setMethod}>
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
                <Button type="button" variant="outline" onClick={() => setSale(null)}>
                  {t("common.cancel")}
                </Button>
                <Button disabled={payment.isPending}>
                  {payment.isPending ? t("custDetail.savingPayment") : t("custDetail.savePayment")}
                </Button>
              </DialogFooter>
            </form>
          )}
        </DialogContent>
      </Dialog>

      {/* Account-level Lump-Sum Payment Dialog */}
      <Dialog open={accountPaymentOpen} onOpenChange={setAccountPaymentOpen}>
        <DialogContent className="sm:max-w-md">
          <DialogHeader>
            <span className="notebook-label w-fit">{t("custDetail.payOnAccount")}</span>
            <DialogTitle className="mt-2">
              {t("custDetail.lumpSumTitle", { name: customer.name })}
            </DialogTitle>
            <DialogDescription>
              {t("custDetail.lumpSumDesc")}
            </DialogDescription>
          </DialogHeader>

          <form
            onSubmit={(event: FormEvent) => {
              event.preventDefault();
              accountPayment.mutate();
            }}
            className="space-y-4"
          >
            <div className="rounded-2xl border bg-[hsl(var(--warning)/.1)] p-4 text-sm">
              <p className="text-muted-foreground">
                {t("customers.currentOutstanding")}
              </p>
              <strong className="mt-1 block text-2xl font-bold">
                {businessMoney(customer.outstandingBalance, customer.currency)}
              </strong>
            </div>

            <div className="space-y-2">
              <Label htmlFor="account-payment-amount">
                {t("customers.paymentAmountLabel")} *
              </Label>
              <CurrencyInput
                id="account-payment-amount"
                autoFocus
                required
                currency={customer.currency}
                min="0.0001"
                max={customer.outstandingBalance}
                step="any"
                value={accountAmount}
                onValueChange={setAccountAmount}
              />
            </div>

            <div className="space-y-2">
              <Label>{t("biz.methodShort")}</Label>
              <Select value={accountMethod} onValueChange={setAccountMethod}>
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

            <div className="space-y-2">
              <Label htmlFor="account-ref">{t("custDetail.refLabel")}</Label>
              <Input
                id="account-ref"
                value={accountRef}
                onChange={(e) => setAccountRef(e.target.value)}
                placeholder="e.g. VCB-123456"
              />
            </div>

            <div className="space-y-2">
              <Label htmlFor="account-notes">{t("common.notes")}</Label>
              <Textarea
                id="account-notes"
                value={accountNotes}
                onChange={(e) => setAccountNotes(e.target.value)}
                placeholder={t("custDetail.notesPlaceholder")}
              />
            </div>

            <DialogFooter>
              <Button type="button" variant="outline" onClick={() => setAccountPaymentOpen(false)}>
                {t("common.cancel")}
              </Button>
              <Button disabled={accountPayment.isPending}>
                {accountPayment.isPending ? t("custDetail.allocating") : t("customers.confirmCollectBtn")}
              </Button>
            </DialogFooter>
          </form>
        </DialogContent>
      </Dialog>

      {/* Edit Customer Dialog */}
      <Dialog open={editOpen} onOpenChange={setEditOpen}>
        <DialogContent className="sm:max-w-md">
          <DialogHeader>
            <DialogTitle>{t("customers.editCustomer")}</DialogTitle>
            <DialogDescription>
              {t("custDetail.editCustomerDesc")}
            </DialogDescription>
          </DialogHeader>
          <form
            onSubmit={(event: FormEvent) => {
              event.preventDefault();
              if (!editName.trim()) return;
              updateCustomerMutation.mutate();
            }}
            className="space-y-4"
          >
            <div className="space-y-2">
              <Label htmlFor="detail-edit-name">{t("customers.name")} *</Label>
              <Input id="detail-edit-name" required value={editName} onChange={(e) => setEditName(e.target.value)} />
            </div>
            <div className="grid gap-3 sm:grid-cols-2">
              <div className="space-y-2">
                <Label htmlFor="detail-edit-phone">{t("reportGen.colPhone")}</Label>
                <Input id="detail-edit-phone" value={editPhone} onChange={(e) => setEditPhone(e.target.value)} />
              </div>
              <div className="space-y-2">
                <Label htmlFor="detail-edit-email">Email</Label>
                <Input id="detail-edit-email" type="email" value={editEmail} onChange={(e) => setEditEmail(e.target.value)} />
              </div>
            </div>
            <div className="space-y-2">
              <Label htmlFor="detail-edit-address">{t("common.address")}</Label>
              <Input id="detail-edit-address" value={editAddress} onChange={(e) => setEditAddress(e.target.value)} />
            </div>
            <div className="space-y-2">
              <Label htmlFor="detail-edit-notes">{t("common.notes")}</Label>
              <Textarea id="detail-edit-notes" rows={2} value={editNotes} onChange={(e) => setEditNotes(e.target.value)} />
            </div>
            <DialogFooter>
              <Button type="button" variant="outline" onClick={() => setEditOpen(false)}>
                {t("common.cancel")}
              </Button>
              <Button type="submit" disabled={updateCustomerMutation.isPending}>
                {updateCustomerMutation.isPending ? t("common.saving") : t("common.save")}
              </Button>
            </DialogFooter>
          </form>
        </DialogContent>
      </Dialog>

      {/* Printable Receipt Slip Modal */}
      <ReceiptModal
        open={!!receiptSale}
        onOpenChange={(open) => !open && setReceiptSale(null)}
        sale={receiptSale}
        companyName={user?.companyName || undefined}
        bankBin={user?.bankBin}
        bankAccountNumber={user?.bankAccountNumber}
        bankAccountName={user?.bankAccountName}
        receiptFooter={user?.receiptFooter}
      />

      {/* Debt Collection Reminder Modal */}
      {customer.outstandingBalance > 0 && (
        <DebtReminderModal
          open={reminderOpen}
          onOpenChange={setReminderOpen}
          customer={customer}
          sales={sales}
          storeName={user?.companyName || undefined}
        />
      )}

      {/* Customer Account Statement Modal */}
      <CustomerStatementModal
        open={statementOpen}
        onOpenChange={setStatementOpen}
        customerId={customer.id}
        customerName={customer.name}
        companyName={user?.companyName || undefined}
      />

      {/* Payment Reversal Modal */}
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

      {/* Partial Sale Return Modal */}
      <SaleReturnModal
        open={!!returningSale}
        onOpenChange={(open) => !open && setReturningSale(null)}
        sale={returningSale}
      />

      {/* Void Sale Modal */}
      {voidingSale && (
        <VoidDocumentModal
          open={!!voidingSale}
          onOpenChange={(open) => !open && setVoidingSale(null)}
          documentType="sale"
          documentNumber={voidingSale.saleNumber}
          totalAmountFormatted={businessMoney(voidingSale.totalAmount, voidingSale.currency)}
          hasPayments={voidingSale.payments.some((p) => !p.isReversed)}
          onConfirm={async ({ reversePayments, reason }) => {
            await businessService.voidSale(voidingSale.id, { reversePayments, reason });
            await Promise.all([
              queryClient.invalidateQueries({ queryKey: ["business-customer", id] }),
              queryClient.invalidateQueries({ queryKey: ["business-customers"] }),
              queryClient.invalidateQueries({ queryKey: ["business-customers-paged"] }),
              queryClient.invalidateQueries({ queryKey: ["sales"] }),
              queryClient.invalidateQueries({ queryKey: ["sales-paged"] }),
              queryClient.invalidateQueries({ queryKey: ["products"] }),
              queryClient.invalidateQueries({ queryKey: ["products-paged"] }),
              queryClient.invalidateQueries({ queryKey: ["business-dashboard"] }),
            ]);
            setVoidingSale(null);
            toast.success(t("customerDetail.saleVoided"));
          }}
        />
      )}
    </DashboardLayout>
  );
}
