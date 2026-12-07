import { useState, useEffect } from "react";
import { Link } from "react-router-dom";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import {
  Activity,
  Store,
  Globe,
  Shield,
  Sparkles,
  Check,
  Save,
  Loader2,
  Lock,
  Phone,
  User,
  ShoppingBag,
  Coffee,
  Briefcase,
  BookOpenCheck,
  Sun,
  Moon,
  Trash2,
} from "lucide-react";
import { useTheme } from "next-themes";
import { DashboardLayout } from "@/components/DashboardLayout";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from "@/components/ui/card";
import { useAuth } from "@/contexts/AuthContext";
import { useLanguage, SUPPORTED_LANGUAGES } from "@/contexts/LanguageContext";
import { COMMON_CURRENCIES, BusinessType } from "@/data/businessProfiles";
import { toast } from "sonner";
import apiClient from "@/services/apiClient";
import { telemetryService } from "@/services/telemetryService";
import { getApiErrorMessage } from "@/lib/apiErrors";

// Categories accepted by POST /account/data/delete. Deleting them never deletes the
// account itself; full account deletion stays on /delete-account.
const DATA_CATEGORIES = [
  {
    id: "ai_history",
    labelKey: "settings.dataCategory.ai_history.label",
    descKey: "settings.dataCategory.ai_history.desc",
    defaultLabel: "AI conversations",
    defaultDesc: "Delete your AI conversations, messages and proposed actions. Business records created through the assistant are not affected.",
  },
  {
    id: "activity_trail",
    labelKey: "settings.dataCategory.activity_trail.label",
    descKey: "settings.dataCategory.activity_trail.desc",
    defaultLabel: "My activity history",
    defaultDesc: "Remove your name, email and device IP from the workspace activity history. Business records themselves stay with your team.",
  },
  {
    id: "sessions",
    labelKey: "settings.dataCategory.sessions.label",
    descKey: "settings.dataCategory.sessions.desc",
    defaultLabel: "Signed-in devices",
    defaultDesc: "Sign out every device that is currently signed in to your account.",
  },
] as const;

export default function SettingsPage() {
  const { user, updateSettings, setPassword } = useAuth();
  const { t, language, setLanguage, isVietnamese } = useLanguage();
  const { theme, setTheme } = useTheme();
  const queryClient = useQueryClient();
  const canManageWorkspace = user?.role === "TenantAdmin";

  const [activeTab, setActiveTab] = useState<"store" | "display" | "account" | "telemetry">(
    user?.role === "TenantAdmin" ? "store" : "display"
  );

  const { data: telemetryResult } = useQuery({
    queryKey: ["telemetry-summary"],
    queryFn: () => telemetryService.getSummary(),
    enabled: canManageWorkspace && activeTab === "telemetry",
  });
  const telemetry = telemetryResult?.data;

  // Store profile form state
  const [companyName, setCompanyName] = useState(user?.companyName || "");
  const [businessType, setBusinessType] = useState<BusinessType>(
    (user?.businessType as BusinessType) || "retail"
  );
  const [currency, setCurrency] = useState(user?.preferredCurrency || "VND");
  const [fullName, setFullName] = useState(user?.fullName || "");
  const [phoneNumber, setPhoneNumber] = useState(user?.phoneNumber || "");
  const [bankBin, setBankBin] = useState(user?.bankBin || "");
  const [bankAccountNumber, setBankAccountNumber] = useState(user?.bankAccountNumber || "");
  const [bankAccountName, setBankAccountName] = useState(user?.bankAccountName || "");
  const [receiptFooter, setReceiptFooter] = useState(user?.receiptFooter || "");
  const [isSavingStore, setIsSavingStore] = useState(false);

  // Password form state
  const [currentPassword, setCurrentPassword] = useState("");
  const [newPassword, setNewPassword] = useState("");
  const [confirmPassword, setConfirmPassword] = useState("");
  const [isSavingPassword, setIsSavingPassword] = useState(false);
  const [passwordError, setPasswordError] = useState<string | null>(null);

  // Partial data deletion state (keeps the account)
  const [selectedData, setSelectedData] = useState<string[]>([]);
  const [isDeletingData, setIsDeletingData] = useState(false);
  const [confirmDataDeletion, setConfirmDataDeletion] = useState(false);

  const profileId = user?.id;
  const profileCompanyName = user?.companyName || "";
  const profileBusinessType = (user?.businessType as BusinessType) || "retail";
  const profileCurrency = user?.preferredCurrency || "VND";
  const profileFullName = user?.fullName || "";
  const profilePhoneNumber = user?.phoneNumber || "";
  const profileBankBin = user?.bankBin || "";
  const profileBankAccountNumber = user?.bankAccountNumber || "";
  const profileBankAccountName = user?.bankAccountName || "";
  const profileReceiptFooter = user?.receiptFooter || "";

  // Keep state synced if user profile loads asynchronously
  useEffect(() => {
    if (!profileId) return;
    setCompanyName(profileCompanyName);
    setBusinessType(profileBusinessType);
    setCurrency(profileCurrency);
    setFullName(profileFullName);
    setPhoneNumber(profilePhoneNumber);
    setBankBin(profileBankBin);
    setBankAccountNumber(profileBankAccountNumber);
    setBankAccountName(profileBankAccountName);
    setReceiptFooter(profileReceiptFooter);
  }, [
    profileBankAccountName,
    profileBankAccountNumber,
    profileBankBin,
    profileBusinessType,
    profileCompanyName,
    profileCurrency,
    profileFullName,
    profileId,
    profilePhoneNumber,
    profileReceiptFooter,
  ]);

  const handleSaveStore = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!companyName.trim()) {
      toast.error(isVietnamese ? "Vui lòng nhập tên cửa hàng / tiệm." : "Please enter your store name.");
      return;
    }

    const hasBankChanges =
      bankBin.trim() !== profileBankBin ||
      bankAccountNumber.trim() !== profileBankAccountNumber ||
      bankAccountName.trim() !== profileBankAccountName ||
      receiptFooter.trim() !== profileReceiptFooter;

    setIsSavingStore(true);
    try {
      const res = hasBankChanges
        ? await updateSettings(
            companyName.trim(),
            currency.trim().toUpperCase(),
            businessType,
            fullName.trim() || undefined,
            phoneNumber.trim() || undefined,
            {
              bankBin: bankBin.trim(),
              bankAccountNumber: bankAccountNumber.trim(),
              bankAccountName: bankAccountName.trim(),
              receiptFooter: receiptFooter.trim(),
            }
          )
        : await updateSettings(
            companyName.trim(),
            currency.trim().toUpperCase(),
            businessType,
            fullName.trim() || undefined,
            phoneNumber.trim() || undefined
          );

      if (res.success) {
        queryClient.invalidateQueries();
        toast.success(t("settings.savedSuccess", "Đã lưu cài đặt thành công!"));
      } else {
        toast.error(res.message || t("settings.savedFailed", "Lưu cài đặt thất bại."));
      }
    } catch {
      toast.error(t("settings.savedFailed", "Lưu cài đặt thất bại."));
    } finally {
      setIsSavingStore(false);
    }
  };

  const toggleDataCategory = (id: string) => {
    setConfirmDataDeletion(false);
    setSelectedData((current) =>
      current.includes(id) ? current.filter((item) => item !== id) : [...current, id]
    );
  };

  const handleDeleteData = async () => {
    if (selectedData.length === 0) return;
    if (!confirmDataDeletion) {
      setConfirmDataDeletion(true);
      return;
    }

    setIsDeletingData(true);
    try {
      const response = await apiClient.post("/account/data/delete", { categories: selectedData });
      if (response.data.success !== true) throw new Error(response.data.message || "Deletion failed");
      toast.success(t("settings.deleteDataSuccess", "Selected data deleted. Your account was kept."));
      setSelectedData([]);
      setConfirmDataDeletion(false);
      queryClient.invalidateQueries();
    } catch (failure) {
      toast.error(
        getApiErrorMessage(
          failure,
          t("settings.deleteDataError", "Could not delete your data. Try again."),
          isVietnamese
        )
      );
    } finally {
      setIsDeletingData(false);
    }
  };

  const handleSavePassword = async (e: React.FormEvent) => {
    e.preventDefault();
    setPasswordError(null);

    if (newPassword.length < 12) {
      setPasswordError(t("settings.passwordMinLength", "New password must be at least 12 characters."));
      return;
    }

    if (newPassword !== confirmPassword) {
      setPasswordError(t("settings.passwordMismatch", "Passwords do not match."));
      return;
    }

    setIsSavingPassword(true);
    try {
      const res = await setPassword(
        user?.hasPassword ? currentPassword : undefined,
        newPassword
      );

      if (res.success) {
        toast.success(t("settings.passwordUpdatedSuccess", "Đổi mật khẩu thành công!"));
        setCurrentPassword("");
        setNewPassword("");
        setConfirmPassword("");
      } else {
        setPasswordError(res.message || (isVietnamese ? "Không thể cập nhật mật khẩu" : "Failed to update password"));
      }
    } catch {
      setPasswordError(isVietnamese ? "Đã xảy ra lỗi khi cập nhật mật khẩu." : "An unexpected error occurred while updating password.");
    } finally {
      setIsSavingPassword(false);
    }
  };

  return (
    <DashboardLayout>
      <div className="space-y-6">
        {/* Header Title */}
        <div className="flex flex-col gap-1">
          <div className="flex items-center gap-3">
            <div className="flex h-11 w-11 items-center justify-center rounded-2xl bg-primary/10 text-primary">
              <Store className="h-6 w-6" />
            </div>
            <div>
              <h1 className="text-2xl font-black tracking-tight sm:text-3xl">
                {t("settings.pageTitle", "Cài đặt")}
              </h1>
              <p className="text-sm text-muted-foreground">
                {t("settings.pageSubtitle", "Quản lý thông tin cửa hàng, giao diện và tài khoản của bạn.")}
              </p>
            </div>
          </div>
        </div>

        {/* Tab Navigation */}
        <div className={`grid grid-cols-1 gap-2 border-b pb-2 ${canManageWorkspace ? "sm:grid-cols-4" : "sm:grid-cols-2"}`}>
          {canManageWorkspace && (
            <button
              type="button"
              aria-pressed={activeTab === "store"}
              onClick={() => setActiveTab("store")}
              className={`friendly-focus flex min-h-[48px] items-center justify-center gap-2 rounded-xl px-4 py-2.5 text-sm font-bold transition-all ${
                activeTab === "store"
                  ? "bg-primary text-primary-foreground shadow-sm"
                  : "bg-secondary/60 text-muted-foreground hover:bg-secondary hover:text-foreground"
              }`}
            >
              <Store size={18} />
              <span>{t("settings.tabStore", "Cửa hàng")}</span>
            </button>
          )}

          <button
            type="button"
            aria-pressed={activeTab === "display"}
            onClick={() => setActiveTab("display")}
            className={`friendly-focus flex min-h-[48px] items-center justify-center gap-2 rounded-xl px-4 py-2.5 text-sm font-bold transition-all ${
              activeTab === "display"
                ? "bg-primary text-primary-foreground shadow-sm"
                : "bg-secondary/60 text-muted-foreground hover:bg-secondary hover:text-foreground"
            }`}
          >
            <Globe size={18} />
            <span>{t("settings.tabDisplay", "Ngôn ngữ & Hiển thị")}</span>
          </button>

          <button
            type="button"
            aria-pressed={activeTab === "account"}
            onClick={() => setActiveTab("account")}
            className={`friendly-focus flex min-h-[48px] items-center justify-center gap-2 rounded-xl px-4 py-2.5 text-sm font-bold transition-all ${
              activeTab === "account"
                ? "bg-primary text-primary-foreground shadow-sm"
                : "bg-secondary/60 text-muted-foreground hover:bg-secondary hover:text-foreground"
            }`}
          >
            <Shield size={18} />
            <span>{t("settings.tabAccount", "Tài khoản & Mật khẩu")}</span>
          </button>

          {canManageWorkspace && (
            <button
              type="button"
              aria-pressed={activeTab === "telemetry"}
              onClick={() => setActiveTab("telemetry")}
              className={`friendly-focus flex min-h-[48px] items-center justify-center gap-2 rounded-xl px-4 py-2.5 text-sm font-bold transition-all ${
                activeTab === "telemetry"
                  ? "bg-primary text-primary-foreground shadow-sm"
                  : "bg-secondary/60 text-muted-foreground hover:bg-secondary hover:text-foreground"
              }`}
            >
              <Activity size={18} />
              <span>{t("settings.tabTelemetry", "AI Metrics & Trust")}</span>
            </button>
          )}
        </div>

        {/* TAB 1: Store & Business Profile */}
        {canManageWorkspace && activeTab === "store" && (
          <form onSubmit={handleSaveStore} className="space-y-6 animate-fade-in">
            <Card className="rounded-2xl border">
              <CardHeader>
                <CardTitle className="text-xl font-bold flex items-center gap-2">
                  <Store className="h-5 w-5 text-primary" />
                  {t("settings.storeTitle", "Thông tin cửa hàng & Kinh doanh")}
                </CardTitle>
                <CardDescription>
                  {t("settings.storeSubtitle", "Tên tiệm và loại hình buôn bán giúp Tenvora tối ưu sổ sách phù hợp nhất.")}
                </CardDescription>
              </CardHeader>
              <CardContent className="space-y-5">
                <div className="space-y-2">
                  <Label htmlFor="store-name" className="text-sm font-bold">
                    {t("settings.storeName", "Tên cửa hàng / Tên tiệm")} <span className="text-destructive">*</span>
                  </Label>
                  <Input
                    id="store-name"
                    value={companyName}
                    onChange={(e) => setCompanyName(e.target.value)}
                    placeholder={t("settings.storeNamePlaceholder", "Ví dụ: Tiệm Tạp Hoá Cô Ba, Quán Cơm...")}
                    className="min-h-[48px] text-base rounded-xl"
                    required
                  />
                </div>

                {/* Business Type Cards */}
                <div className="space-y-2">
                  <Label className="text-sm font-bold">
                    {t("settings.businessType", "Loại hình kinh doanh")}
                  </Label>
                  <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
                    {/* Retail */}
                    <button
                      type="button"
                      aria-pressed={businessType === "retail"}
                      onClick={() => setBusinessType("retail")}
                      className={`friendly-focus cursor-pointer rounded-2xl border-2 p-4 text-left transition-all ${
                        businessType === "retail"
                          ? "border-primary bg-primary/5 shadow-sm"
                          : "border-border hover:border-primary/40 bg-card"
                      }`}
                    >
                      <div className="flex items-start gap-3">
                        <div className="rounded-xl bg-emerald-500/10 p-2.5 text-emerald-600">
                          <ShoppingBag size={22} />
                        </div>
                        <div className="flex-1">
                          <span className="flex items-center justify-between text-sm font-bold">
                            {t("profile.retail", "Tạp hoá & Cửa hàng bán lẻ")}
                            {businessType === "retail" && <Check size={18} className="text-primary" />}
                          </span>
                          <span className="mt-1 block text-xs text-muted-foreground leading-relaxed">
                            {t("profile.retailDesc", "Bán hàng hoá, bánh kẹo, đồ uống, quần áo, quản lý tồn kho và sổ nợ khách.")}
                          </span>
                        </div>
                      </div>
                    </button>

                    {/* Food & Drink */}
                    <button
                      type="button"
                      aria-pressed={businessType === "food"}
                      onClick={() => setBusinessType("food")}
                      className={`friendly-focus cursor-pointer rounded-2xl border-2 p-4 text-left transition-all ${
                        businessType === "food"
                          ? "border-primary bg-primary/5 shadow-sm"
                          : "border-border hover:border-primary/40 bg-card"
                      }`}
                    >
                      <div className="flex items-start gap-3">
                        <div className="rounded-xl bg-amber-500/10 p-2.5 text-amber-600">
                          <Coffee size={22} />
                        </div>
                        <div className="flex-1">
                          <span className="flex items-center justify-between text-sm font-bold">
                            {t("profile.food", "Quán ăn / Café / Trà sữa")}
                            {businessType === "food" && <Check size={18} className="text-primary" />}
                          </span>
                          <span className="mt-1 block text-xs text-muted-foreground leading-relaxed">
                            {t("profile.foodDesc", "Bán món ăn, thức uống, ghi nhanh thu chi trong ca và mua nguyên vật liệu.")}
                          </span>
                        </div>
                      </div>
                    </button>

                    {/* Services */}
                    <button
                      type="button"
                      aria-pressed={businessType === "services"}
                      onClick={() => setBusinessType("services")}
                      className={`friendly-focus cursor-pointer rounded-2xl border-2 p-4 text-left transition-all ${
                        businessType === "services"
                          ? "border-primary bg-primary/5 shadow-sm"
                          : "border-border hover:border-primary/40 bg-card"
                      }`}
                    >
                      <div className="flex items-start gap-3">
                        <div className="rounded-xl bg-blue-500/10 p-2.5 text-blue-600">
                          <Briefcase size={22} />
                        </div>
                        <div className="flex-1">
                          <span className="flex items-center justify-between text-sm font-bold">
                            {t("profile.services", "Dịch vụ & Khách hàng")}
                            {businessType === "services" && <Check size={18} className="text-primary" />}
                          </span>
                          <span className="mt-1 block text-xs text-muted-foreground leading-relaxed">
                            {t("profile.servicesDesc", "Sửa chữa, làm đẹp, tư vấn, dịch vụ tính tiền theo lượt hoặc theo công việc.")}
                          </span>
                        </div>
                      </div>
                    </button>

                    {/* Simple Cashbook */}
                    <button
                      type="button"
                      aria-pressed={businessType === "simple"}
                      onClick={() => setBusinessType("simple")}
                      className={`friendly-focus cursor-pointer rounded-2xl border-2 p-4 text-left transition-all ${
                        businessType === "simple"
                          ? "border-primary bg-primary/5 shadow-sm"
                          : "border-border hover:border-primary/40 bg-card"
                      }`}
                    >
                      <div className="flex items-start gap-3">
                        <div className="rounded-xl bg-purple-500/10 p-2.5 text-purple-600">
                          <BookOpenCheck size={22} />
                        </div>
                        <div className="flex-1">
                          <span className="flex items-center justify-between text-sm font-bold">
                            {t("profile.simple", "Sổ tay thu chi cá nhân")}
                            {businessType === "simple" && <Check size={18} className="text-primary" />}
                          </span>
                          <span className="mt-1 block text-xs text-muted-foreground leading-relaxed">
                            {t("profile.simpleDesc", "Ghi chép tiền vào, tiền ra hàng ngày đơn giản nhất như một cuốn sổ giấy.")}
                          </span>
                        </div>
                      </div>
                    </button>
                  </div>
                </div>

                <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
                  {/* Currency */}
                  <div className="space-y-2">
                    <Label htmlFor="currency-select" className="text-sm font-bold">
                      {t("settings.currency", "Đơn vị tiền tệ chính")}
                    </Label>
                    <select
                      id="currency-select"
                      value={currency}
                      onChange={(e) => setCurrency(e.target.value)}
                      className="w-full min-h-[48px] rounded-xl border border-input bg-background px-3 py-2 text-base font-semibold focus:outline-none focus:ring-2 focus:ring-primary"
                    >
                      {COMMON_CURRENCIES.map((c) => (
                        <option key={c.code} value={c.code}>
                          {c.code} ({c.symbol}) - {c.name}
                        </option>
                      ))}
                    </select>
                  </div>

                  {/* Phone */}
                  <div className="space-y-2">
                    <Label htmlFor="store-phone" className="text-sm font-bold">
                      {t("settings.phone", "Số điện thoại cửa hàng / Liên hệ")}
                    </Label>
                    <div className="relative">
                      <Phone className="absolute left-3.5 top-1/2 -translate-y-1/2 h-4 w-4 text-muted-foreground" />
                      <Input
                        id="store-phone"
                        type="tel"
                        value={phoneNumber}
                        onChange={(e) => setPhoneNumber(e.target.value)}
                        placeholder={t("settings.phonePlaceholder", "090xxxxxxx")}
                        className="pl-10 min-h-[48px] text-base rounded-xl"
                      />
                    </div>
                  </div>
                </div>

                {/* Owner Full Name */}
                <div className="space-y-2">
                  <Label htmlFor="owner-name" className="text-sm font-bold">
                    {t("settings.ownerName", "Họ và tên chủ tiệm")}
                  </Label>
                  <div className="relative">
                    <User className="absolute left-3.5 top-1/2 -translate-y-1/2 h-4 w-4 text-muted-foreground" />
                    <Input
                      id="owner-name"
                      value={fullName}
                      onChange={(e) => setFullName(e.target.value)}
                      placeholder={t("settings.ownerNamePlaceholder", "Nguyễn Văn An, Cô Ba...")}
                      className="pl-10 min-h-[48px] text-base rounded-xl"
                    />
                  </div>
                </div>

                {/* Merchant Bank / VietQR & Receipt Footer */}
                <div className="space-y-4 rounded-2xl border bg-muted/20 p-4">
                  <div>
                    <h3 className="text-sm font-bold text-foreground">
                      {t("settings.bankSectionTitle", "Tài khoản ngân hàng & Phiếu bán hàng")}
                    </h3>
                    <p className="text-xs text-muted-foreground">
                      {t("settings.bankSectionDesc", "Dùng để tạo mã VietQR chuyển khoản và lời cảm ơn trên phiếu bán hàng.")}
                    </p>
                  </div>
                  <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
                    <div className="space-y-2">
                      <Label htmlFor="bank-bin" className="text-sm font-bold">
                        {t("settings.bankBin", "Mã ngân hàng / BIN (VietQR)")}
                      </Label>
                      <Input
                        id="bank-bin"
                        value={bankBin}
                        onChange={(e) => setBankBin(e.target.value)}
                        placeholder={t("settings.bankBinPlaceholder", "VD: VCB, MB, TCB, BIDV, ACB")}
                        maxLength={16}
                        className="min-h-[44px] rounded-xl"
                      />
                    </div>
                    <div className="space-y-2">
                      <Label htmlFor="bank-account-number" className="text-sm font-bold">
                        {t("settings.bankAccountNumber", "Số tài khoản ngân hàng")}
                      </Label>
                      <Input
                        id="bank-account-number"
                        value={bankAccountNumber}
                        onChange={(e) => setBankAccountNumber(e.target.value)}
                        placeholder={t("settings.bankAccountNumberPlaceholder", "Nhập số tài khoản nhận tiền")}
                        maxLength={34}
                        className="min-h-[44px] rounded-xl"
                      />
                    </div>
                  </div>
                  <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
                    <div className="space-y-2">
                      <Label htmlFor="bank-account-name" className="text-sm font-bold">
                        {t("settings.bankAccountName", "Tên chủ tài khoản")}
                      </Label>
                      <Input
                        id="bank-account-name"
                        value={bankAccountName}
                        onChange={(e) => setBankAccountName(e.target.value)}
                        placeholder={t("settings.bankAccountNamePlaceholder", "VD: NGUYEN THI BA")}
                        maxLength={120}
                        className="min-h-[44px] rounded-xl"
                      />
                    </div>
                    <div className="space-y-2">
                      <Label htmlFor="receipt-footer" className="text-sm font-bold">
                        {t("settings.receiptFooter", "Lời nhắn cuối phiếu bán hàng")}
                      </Label>
                      <Input
                        id="receipt-footer"
                        value={receiptFooter}
                        onChange={(e) => setReceiptFooter(e.target.value)}
                        placeholder={t("settings.receiptFooterPlaceholder", "Cảm ơn quý khách và hẹn gặp lại!")}
                        maxLength={300}
                        className="min-h-[44px] rounded-xl"
                      />
                    </div>
                  </div>
                </div>

                <div className="pt-2">
                  <Button
                    type="submit"
                    disabled={isSavingStore}
                    className="min-h-[50px] px-6 text-base font-bold rounded-xl gap-2 shadow-sm"
                  >
                    {isSavingStore ? (
                      <>
                        <Loader2 className="h-5 w-5 animate-spin" />
                        <span>{t("common.saving", "Đang lưu...")}</span>
                      </>
                    ) : (
                      <>
                        <Save className="h-5 w-5" />
                        <span>{t("settings.saveStoreBtn", "Lưu thông tin cửa hàng")}</span>
                      </>
                    )}
                  </Button>
                </div>
              </CardContent>
            </Card>
          </form>
        )}

        {/* TAB 2: Language & Display */}
        {activeTab === "display" && (
          <div className="space-y-6 animate-fade-in">
            {/* Language Selection Card */}
            <Card className="rounded-2xl border">
              <CardHeader>
                <CardTitle className="text-xl font-bold flex items-center gap-2">
                  <Globe className="h-5 w-5 text-primary" />
                  {t("settings.languageSection", "Ngôn ngữ hiển thị")}
                </CardTitle>
                <CardDescription>
                  {t("settings.displaySubtitle", "Chọn tiếng Việt thân thiện hoặc tiếng Anh tuỳ ý thích.")}
                </CardDescription>
              </CardHeader>
              <CardContent className="space-y-4">
                <div className="grid grid-cols-1 gap-3 sm:grid-cols-2 lg:grid-cols-3">
                  {SUPPORTED_LANGUAGES.map((langItem) => {
                    const isSelected = language === langItem.code;
                    return (
                      <button
                        key={langItem.code}
                        type="button"
                        aria-pressed={isSelected}
                        onClick={() => setLanguage(langItem.code)}
                        className={`friendly-focus cursor-pointer rounded-2xl border-2 p-4 text-left transition-all ${
                          isSelected
                            ? "border-primary bg-primary/5 shadow-sm"
                            : "border-border hover:border-primary/40 bg-card"
                        }`}
                      >
                        <div className="flex items-start gap-3">
                          <span className="text-3xl" role="img" aria-hidden="true">{langItem.flag}</span>
                          <div className="flex-1">
                            <span className="flex items-center justify-between">
                              <span className="font-bold text-base">{langItem.name}</span>
                              {isSelected && <Check className="h-5 w-5 text-primary" />}
                            </span>
                            <span className="mt-1 block text-xs text-muted-foreground leading-relaxed">
                              {langItem.englishName}
                            </span>
                          </div>
                        </div>
                      </button>
                    );
                  })}
                </div>
              </CardContent>
            </Card>

            {/* Theme Card */}
            <Card className="rounded-2xl border">
              <CardHeader>
                <CardTitle className="text-xl font-bold flex items-center gap-2">
                  <Sun className="h-5 w-5 text-primary" />
                  {t("settings.themeSection", "Màu sắc giao diện")}
                </CardTitle>
              </CardHeader>
              <CardContent>
                <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
                  <button
                    type="button"
                    onClick={() => setTheme("light")}
                    className={`friendly-focus flex min-h-[50px] items-center gap-3 rounded-2xl border-2 p-3 text-left transition-all ${
                      theme === "light"
                        ? "border-primary bg-primary/5"
                        : "border-border hover:bg-secondary/40"
                    }`}
                  >
                    <Sun className="h-5 w-5 text-amber-500" />
                    <span className="font-bold text-sm">{t("settings.themeLight", "Giao diện Sáng (Ban ngày)")}</span>
                  </button>

                  <button
                    type="button"
                    onClick={() => setTheme("dark")}
                    className={`friendly-focus flex min-h-[50px] items-center gap-3 rounded-2xl border-2 p-3 text-left transition-all ${
                      theme === "dark"
                        ? "border-primary bg-primary/5"
                        : "border-border hover:bg-secondary/40"
                    }`}
                  >
                    <Moon className="h-5 w-5 text-indigo-400" />
                    <span className="font-bold text-sm">{t("settings.themeDark", "Giao diện Tối (Ban đêm dịu mắt)")}</span>
                  </button>
                </div>
              </CardContent>
            </Card>
          </div>
        )}

        {/* TAB 4: AI Telemetry & Trust */}
        {activeTab === "telemetry" && canManageWorkspace && (
          <div className="space-y-6 animate-fade-in">
            <Card className="rounded-2xl border">
              <CardHeader>
                <CardTitle className="flex items-center gap-2 text-xl font-bold">
                  <Sparkles className="h-5 w-5 text-primary" />
                  {t("telemetry.title", undefined, "AI Metrics, Telemetry & Trust")}
                </CardTitle>
                <CardDescription>
                  {t(
                    "telemetry.desc",
                    undefined,
                    "Real-time measurement of AI assistant throughput, user correction frequency, and draft acceptance.",
                  )}
                </CardDescription>
              </CardHeader>
              <CardContent className="space-y-6">
                <div className="grid grid-cols-2 md:grid-cols-4 gap-4">
                  <div className="p-4 rounded-xl border bg-muted/20">
                    <p className="text-xs text-muted-foreground font-medium">
                      {t("telemetry.total_drafts", undefined, "Total Drafts Recorded")}
                    </p>
                    <p className="text-2xl font-bold mt-1 text-foreground">
                      {telemetry?.totalDraftsRecorded ?? 0}
                    </p>
                    <p className="text-[11px] text-muted-foreground mt-0.5">
                      {telemetry?.totalConfirmed ?? 0} {t("telemetry.confirmed", undefined, "confirmed")}
                    </p>
                  </div>

                  <div className="p-4 rounded-xl border bg-emerald-500/10 border-emerald-500/30">
                    <p className="text-xs text-emerald-700 dark:text-emerald-400 font-medium">
                      {t("telemetry.acceptance_rate", undefined, "Accepted Without Edits")}
                    </p>
                    <p className="text-2xl font-bold mt-1 text-emerald-700 dark:text-emerald-300">
                      {telemetry?.acceptanceRate ?? 0}%
                    </p>
                    <p className="text-[11px] text-emerald-600/80 dark:text-emerald-400/80 mt-0.5">
                      {telemetry?.confirmedWithoutEdits ?? 0} {t("telemetry.clean_records", undefined, "clean records")}
                    </p>
                  </div>

                  <div className="p-4 rounded-xl border bg-primary/10 border-primary/30">
                    <p className="text-xs text-primary font-medium">
                      {t("telemetry.avg_time", undefined, "Avg Time to Record")}
                    </p>
                    <p className="text-2xl font-bold mt-1 text-foreground font-mono">
                      {(((telemetry?.averageRecordingTimeMs ?? 0) / 1000) || 0).toFixed(1)}s
                    </p>
                    <p className="text-[11px] text-muted-foreground mt-0.5">
                      {t("telemetry.input_to_saved", undefined, "Capture to save")}
                    </p>
                  </div>

                  <div className="p-4 rounded-xl border bg-muted/20">
                    <p className="text-xs text-muted-foreground font-medium">
                      {t("telemetry.corrections_per_draft", undefined, "Fields Corrected / Draft")}
                    </p>
                    <p className="text-2xl font-bold mt-1 text-foreground font-mono">
                      {telemetry?.averageFieldsCorrected ?? 0}
                    </p>
                    <p className="text-[11px] text-muted-foreground mt-0.5">
                      {telemetry?.totalErrors ?? 0} {t("telemetry.errors_flagged", undefined, "errors flagged")} ({telemetry?.errorRate ?? 0}%)
                    </p>
                  </div>
                </div>

                <div className="rounded-xl border border-primary/20 bg-primary/5 p-4 text-xs text-muted-foreground flex items-start gap-3">
                  <Shield className="w-5 h-5 text-primary shrink-0 mt-0.5" />
                  <div>
                    <p className="font-semibold text-foreground">
                      {t("telemetry.trust_principles", undefined, "Privacy & Integrity Principles")}
                    </p>
                    <p className="mt-1 leading-relaxed">
                      {t(
                        "telemetry.trust_details",
                        undefined,
                        "All AI actions operate in a staged PendingConfirmation state. The AI model has no direct database write access. Every mutation creates an audit log entry and allows a 15-minute rollback window.",
                      )}
                    </p>
                  </div>
                </div>

                <div>
                  <h4 className="text-sm font-bold text-foreground mb-3">
                    {t("telemetry.recent_activity", undefined, "Recent AI Operations")}
                  </h4>
                  <div className="overflow-x-auto rounded-xl border">
                    <table className="w-full text-left text-xs">
                      <thead className="bg-muted text-muted-foreground">
                        <tr>
                          <th className="p-2.5">{t("telemetry.event", undefined, "Event")}</th>
                          <th className="p-2.5">{t("telemetry.intent", undefined, "Intent")}</th>
                          <th className="p-2.5">{t("telemetry.duration", undefined, "Duration")}</th>
                          <th className="p-2.5">{t("telemetry.corrections", undefined, "Corrections")}</th>
                          <th className="p-2.5">{t("common.status", undefined, "Status")}</th>
                          <th className="p-2.5">{t("common.date", undefined, "Date")}</th>
                        </tr>
                      </thead>
                      <tbody className="divide-y">
                        {(!telemetry?.recentEvents || telemetry.recentEvents.length === 0) ? (
                          <tr>
                            <td colSpan={6} className="p-4 text-center text-muted-foreground">
                              {t("telemetry.no_events", undefined, "No AI telemetry events recorded yet.")}
                            </td>
                          </tr>
                        ) : (
                          telemetry.recentEvents.map((evt) => (
                            <tr key={evt.id} className="hover:bg-muted/30">
                              <td className="p-2.5 font-medium">{evt.eventType}</td>
                              <td className="p-2.5 text-muted-foreground">{evt.intent}</td>
                              <td className="p-2.5 font-mono text-muted-foreground">{evt.durationMs}ms</td>
                              <td className="p-2.5 font-mono">{evt.fieldsCorrectedCount}</td>
                              <td className="p-2.5">
                                {evt.isError ? (
                                  <span className="inline-flex rounded-full bg-rose-500/10 px-2 py-0.5 text-[10px] font-bold text-rose-600">
                                    Error
                                  </span>
                                ) : evt.acceptedWithoutEdits ? (
                                  <span className="inline-flex rounded-full bg-emerald-500/10 px-2 py-0.5 text-[10px] font-bold text-emerald-600">
                                    Accepted Clean
                                  </span>
                                ) : (
                                  <span className="inline-flex rounded-full bg-amber-500/10 px-2 py-0.5 text-[10px] font-bold text-amber-600">
                                    Edited
                                  </span>
                                )}
                              </td>
                              <td className="p-2.5 text-muted-foreground">
                                {new Date(evt.createdAt).toLocaleTimeString()}
                              </td>
                            </tr>
                          ))
                        )}
                      </tbody>
                    </table>
                  </div>
                </div>
              </CardContent>
            </Card>
          </div>
        )}

        {/* TAB 3: Account & Security */}
        {activeTab === "account" && (
          <div className="space-y-6 animate-fade-in">
            {/* Account Info Card */}
            <Card className="rounded-2xl border">
              <CardHeader>
                <CardTitle className="text-xl font-bold flex items-center gap-2">
                  <Shield className="h-5 w-5 text-primary" />
                  {t("settings.accountTitle", "Tài khoản & Bảo mật cá nhân")}
                </CardTitle>
                <CardDescription>
                  {t("settings.accountSubtitle", "Quản lý họ tên chủ tiệm, email và thiết lập mật khẩu đăng nhập.")}
                </CardDescription>
              </CardHeader>
              <CardContent className="space-y-4">
                <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
                  <div className="rounded-xl border bg-muted/30 p-4 space-y-1">
                    <p className="text-xs text-muted-foreground">{t("settings.email", "Email đăng nhập")}</p>
                    <p className="font-mono text-sm font-bold truncate">{user?.email || "user@example.com"}</p>
                  </div>

                  <div className="rounded-xl border bg-muted/30 p-4 space-y-1">
                    <p className="text-xs text-muted-foreground">{isVietnamese ? "Trạng thái đăng nhập Google" : "Google sign-in status"}</p>
                    <div className="flex items-center gap-2">
                      <span className="h-2 w-2 rounded-full bg-emerald-500" />
                      <p className="text-sm font-bold">
                        {user?.googleLinked ? t("settings.googleConnected", "Đã liên kết với Google") : (isVietnamese ? "Tài khoản email" : "Email account")}
                      </p>
                    </div>
                  </div>
                </div>

                {user?.googleLinked && (
                  <p className="text-xs text-muted-foreground leading-relaxed">
                    💡 {t("settings.googleDesc", "Bạn có thể đăng nhập nhanh 1 chạm bằng Google mà không cần nhớ mật khẩu.")}
                  </p>
                )}
              </CardContent>
            </Card>

            {/* Change Password Card */}
            <Card className="rounded-2xl border">
              <CardHeader>
                <CardTitle className="text-xl font-bold flex items-center gap-2">
                  <Lock className="h-5 w-5 text-primary" />
                  {t("settings.passwordSection", "Đổi / Thiết lập mật khẩu")}
                </CardTitle>
                <CardDescription>
                  {user?.hasPassword
                    ? (isVietnamese ? "Nhập mật khẩu hiện tại và mật khẩu mới an toàn." : "Enter your current password and a secure new password.")
                    : (isVietnamese ? "Tài khoản của bạn đăng ký qua Google. Bạn có thể đặt thêm mật khẩu để đăng nhập bằng cả hai cách." : "Your account uses Google. You can also set a password for direct email sign-in.")}
                </CardDescription>
              </CardHeader>
              <CardContent>
                <form onSubmit={handleSavePassword} className="space-y-4 max-w-lg">
                  {passwordError && (
                    <div className="rounded-xl border border-destructive/30 bg-destructive/10 p-3 text-xs font-semibold text-destructive">
                      {passwordError}
                    </div>
                  )}

                  {user?.hasPassword && (
                    <div className="space-y-2">
                      <Label htmlFor="current-pw" className="text-sm font-bold">
                        {t("settings.currentPassword", "Mật khẩu hiện tại")}
                      </Label>
                      <Input
                        id="current-pw"
                        type="password"
                        autoComplete="current-password"
                        value={currentPassword}
                        onChange={(e) => setCurrentPassword(e.target.value)}
                        className="min-h-[48px] rounded-xl text-base"
                        required
                      />
                    </div>
                  )}

                  <div className="space-y-2">
                    <Label htmlFor="new-pw" className="text-sm font-bold">
                      {t("settings.newPassword", "Mật khẩu mới (tối thiểu 12 ký tự)")}
                    </Label>
                    <Input
                      id="new-pw"
                      type="password"
                      autoComplete="new-password"
                      value={newPassword}
                      onChange={(e) => setNewPassword(e.target.value)}
                      placeholder={isVietnamese ? "Ít nhất 12 ký tự, gồm chữ hoa, thường & số" : "At least 12 characters with upper, lower & number"}
                      className="min-h-[48px] rounded-xl text-base"
                      required
                    />
                  </div>

                  <div className="space-y-2">
                    <Label htmlFor="confirm-pw" className="text-sm font-bold">
                      {t("settings.confirmPassword", "Nhập lại mật khẩu mới")}
                    </Label>
                    <Input
                      id="confirm-pw"
                      type="password"
                      autoComplete="new-password"
                      value={confirmPassword}
                      onChange={(e) => setConfirmPassword(e.target.value)}
                      className="min-h-[48px] rounded-xl text-base"
                      required
                    />
                  </div>

                  <Button
                    type="submit"
                    disabled={isSavingPassword}
                    className="min-h-[48px] px-6 text-sm font-bold rounded-xl gap-2"
                  >
                    {isSavingPassword ? (
                      <>
                        <Loader2 className="h-4 w-4 animate-spin" />
                        <span>{t("common.saving", "Đang lưu...")}</span>
                      </>
                    ) : (
                      <>
                        <Lock className="h-4 w-4" />
                        <span>{t("settings.savePasswordBtn", "Cập nhật mật khẩu")}</span>
                      </>
                    )}
                  </Button>
                </form>
              </CardContent>
            </Card>

            {/* Your data: partial deletion without deleting the account */}
            <Card className="rounded-2xl border">
              <CardHeader>
                <CardTitle className="text-xl font-bold flex items-center gap-2">
                  <Trash2 className="h-5 w-5 text-primary" />
                  {t("settings.dataSection", "Dữ liệu của bạn")}
                </CardTitle>
                <CardDescription>
                  {isVietnamese
                    ? "Chọn dữ liệu cá nhân muốn xóa mà không cần xóa tài khoản. Sổ sách dùng chung của doanh nghiệp không bị xóa."
                    : "Choose which personal data to delete without deleting your account. Your business records are not removed."}
                </CardDescription>
              </CardHeader>
              <CardContent className="space-y-4">
                <div className="space-y-3">
                  {DATA_CATEGORIES.map((category) => {
                    const label = t(category.labelKey, category.defaultLabel);
                    const desc = t(category.descKey, category.defaultDesc);
                    const checked = selectedData.includes(category.id);
                    return (
                      <label
                        key={category.id}
                        className="flex cursor-pointer items-start gap-3 rounded-xl border bg-muted/30 p-4"
                      >
                        <input
                          type="checkbox"
                          className="mt-1 h-5 w-5 shrink-0 accent-primary"
                          checked={checked}
                          onChange={() => toggleDataCategory(category.id)}
                        />
                        <span className="space-y-1">
                          <span className="block text-sm font-bold">{label}</span>
                          <span className="block text-xs text-muted-foreground leading-relaxed">{desc}</span>
                        </span>
                      </label>
                    );
                  })}
                </div>

                {confirmDataDeletion && (
                  <div className="rounded-xl border border-destructive/30 bg-destructive/10 p-3 text-xs font-semibold text-destructive">
                    {t("settings.deleteSelectedDataConfirm", { count: selectedData.length }, `Permanently delete ${selectedData.length} selected item(s)? This cannot be undone. Press the button again to confirm.`)}
                  </div>
                )}

                <div className="flex flex-wrap items-center gap-3">
                  <Button
                    type="button"
                    variant="destructive"
                    disabled={isDeletingData || selectedData.length === 0}
                    onClick={() => void handleDeleteData()}
                    className="min-h-[48px] px-6 text-sm font-bold rounded-xl gap-2"
                  >
                    {isDeletingData ? (
                      <>
                        <Loader2 className="h-4 w-4 animate-spin" />
                        <span>{t("common.deleting", "Deleting...")}</span>
                      </>
                    ) : (
                      <>
                        <Trash2 className="h-4 w-4" />
                        <span>
                          {confirmDataDeletion
                            ? t("settings.confirmDelete", "Confirm delete")
                            : t("settings.deleteSelectedData", "Delete selected data")}
                        </span>
                      </>
                    )}
                  </Button>
                  {confirmDataDeletion && !isDeletingData && (
                    <Button
                      type="button"
                      variant="outline"
                      className="min-h-[48px] px-6 text-sm font-bold rounded-xl"
                      onClick={() => setConfirmDataDeletion(false)}
                    >
                      {t("common.cancel", "Cancel")}
                    </Button>
                  )}
                </div>

                <p className="text-xs text-muted-foreground leading-relaxed">
                  {t("settings.deleteDataNote", "Deleting data here does not delete your account.")}{" "}
                  <Link className="underline" to="/delete-account">
                    {t("settings.deleteAccount", "Delete account")}
                  </Link>
                </p>
              </CardContent>
            </Card>
          </div>
        )}

        {/* TAB 4: AI Telemetry & Trust */}
        {activeTab === "telemetry" && canManageWorkspace && (
          <div className="space-y-6 animate-fade-in">
            <Card className="rounded-2xl border">
              <CardHeader>
                <CardTitle className="flex items-center gap-2 text-xl font-bold">
                  <Sparkles className="h-5 w-5 text-primary" />
                  {t("telemetry.title", undefined, "AI Metrics, Telemetry & Trust")}
                </CardTitle>
                <CardDescription>
                  {t(
                    "telemetry.desc",
                    undefined,
                    "Real-time measurement of AI assistant throughput, user correction frequency, and draft acceptance.",
                  )}
                </CardDescription>
              </CardHeader>
              <CardContent className="space-y-6">
                <div className="grid grid-cols-2 md:grid-cols-4 gap-4">
                  <div className="p-4 rounded-xl border bg-muted/20">
                    <p className="text-xs text-muted-foreground font-medium">
                      {t("telemetry.total_drafts", undefined, "Total Drafts Recorded")}
                    </p>
                    <p className="text-2xl font-bold mt-1 text-foreground">
                      {telemetry?.totalDraftsRecorded ?? 0}
                    </p>
                    <p className="text-[11px] text-muted-foreground mt-0.5">
                      {telemetry?.totalConfirmed ?? 0} {t("telemetry.confirmed", undefined, "confirmed")}
                    </p>
                  </div>

                  <div className="p-4 rounded-xl border bg-emerald-500/10 border-emerald-500/30">
                    <p className="text-xs text-emerald-700 dark:text-emerald-400 font-medium">
                      {t("telemetry.acceptance_rate", undefined, "Accepted Without Edits")}
                    </p>
                    <p className="text-2xl font-bold mt-1 text-emerald-700 dark:text-emerald-300">
                      {telemetry?.acceptanceRate ?? 0}%
                    </p>
                    <p className="text-[11px] text-emerald-600/80 dark:text-emerald-400/80 mt-0.5">
                      {telemetry?.confirmedWithoutEdits ?? 0} {t("telemetry.clean_records", undefined, "clean records")}
                    </p>
                  </div>

                  <div className="p-4 rounded-xl border bg-primary/10 border-primary/30">
                    <p className="text-xs text-primary font-medium">
                      {t("telemetry.avg_time", undefined, "Avg Time to Record")}
                    </p>
                    <p className="text-2xl font-bold mt-1 text-foreground font-mono">
                      {(((telemetry?.averageRecordingTimeMs ?? 0) / 1000) || 0).toFixed(1)}s
                    </p>
                    <p className="text-[11px] text-muted-foreground mt-0.5">
                      {t("telemetry.input_to_saved", undefined, "Capture to save")}
                    </p>
                  </div>

                  <div className="p-4 rounded-xl border bg-muted/20">
                    <p className="text-xs text-muted-foreground font-medium">
                      {t("telemetry.corrections_per_draft", undefined, "Fields Corrected / Draft")}
                    </p>
                    <p className="text-2xl font-bold mt-1 text-foreground font-mono">
                      {telemetry?.averageFieldsCorrected ?? 0}
                    </p>
                    <p className="text-[11px] text-muted-foreground mt-0.5">
                      {telemetry?.totalErrors ?? 0} {t("telemetry.errors_flagged", undefined, "errors flagged")} ({telemetry?.errorRate ?? 0}%)
                    </p>
                  </div>
                </div>

                <div className="rounded-xl border border-primary/20 bg-primary/5 p-4 text-xs text-muted-foreground flex items-start gap-3">
                  <Shield className="w-5 h-5 text-primary shrink-0 mt-0.5" />
                  <div>
                    <p className="font-semibold text-foreground">
                      {t("telemetry.trust_principles", undefined, "Privacy & Integrity Principles")}
                    </p>
                    <p className="mt-1 leading-relaxed">
                      {t(
                        "telemetry.trust_details",
                        undefined,
                        "All AI actions operate in a staged PendingConfirmation state. The AI model has no direct database write access. Every mutation creates an audit log entry and allows a 15-minute rollback window.",
                      )}
                    </p>
                  </div>
                </div>

                <div>
                  <h4 className="text-sm font-bold text-foreground mb-3">
                    {t("telemetry.recent_activity", undefined, "Recent AI Operations")}
                  </h4>
                  <div className="overflow-x-auto rounded-xl border">
                    <table className="w-full text-left text-xs">
                      <thead className="bg-muted text-muted-foreground">
                        <tr>
                          <th className="p-2.5">{t("telemetry.event", undefined, "Event")}</th>
                          <th className="p-2.5">{t("telemetry.intent", undefined, "Intent")}</th>
                          <th className="p-2.5">{t("telemetry.duration", undefined, "Duration")}</th>
                          <th className="p-2.5">{t("telemetry.corrections", undefined, "Corrections")}</th>
                          <th className="p-2.5">{t("common.status", undefined, "Status")}</th>
                          <th className="p-2.5">{t("common.date", undefined, "Date")}</th>
                        </tr>
                      </thead>
                      <tbody className="divide-y">
                        {(!telemetry?.recentEvents || telemetry.recentEvents.length === 0) ? (
                          <tr>
                            <td colSpan={6} className="p-4 text-center text-muted-foreground">
                              {t("telemetry.no_events", undefined, "No AI telemetry events recorded yet.")}
                            </td>
                          </tr>
                        ) : (
                          telemetry.recentEvents.map((evt) => (
                            <tr key={evt.id} className="hover:bg-muted/30">
                              <td className="p-2.5 font-medium">{evt.eventType}</td>
                              <td className="p-2.5 text-muted-foreground">{evt.intent}</td>
                              <td className="p-2.5 font-mono text-muted-foreground">{evt.durationMs}ms</td>
                              <td className="p-2.5 font-mono">{evt.fieldsCorrectedCount}</td>
                              <td className="p-2.5">
                                {evt.isError ? (
                                  <span className="inline-flex rounded-full bg-rose-500/10 px-2 py-0.5 text-[10px] font-bold text-rose-600">
                                    Error
                                  </span>
                                ) : evt.acceptedWithoutEdits ? (
                                  <span className="inline-flex rounded-full bg-emerald-500/10 px-2 py-0.5 text-[10px] font-bold text-emerald-600">
                                    Accepted Clean
                                  </span>
                                ) : (
                                  <span className="inline-flex rounded-full bg-amber-500/10 px-2 py-0.5 text-[10px] font-bold text-amber-600">
                                    Edited
                                  </span>
                                )}
                              </td>
                              <td className="p-2.5 text-muted-foreground">
                                {new Date(evt.createdAt).toLocaleTimeString()}
                              </td>
                            </tr>
                          ))
                        )}
                      </tbody>
                    </table>
                  </div>
                </div>
              </CardContent>
            </Card>
          </div>
        )}

        <div className="flex flex-wrap gap-5 border-t pt-5 text-sm">
          <Link className="underline" to="/privacy">{t("settings.privacyPolicy", "Privacy policy")}</Link>
          <Link className="text-destructive underline" to="/delete-account">{t("settings.deleteAccount", "Delete account")}</Link>
        </div>
      </div>
    </DashboardLayout>
  );
}
