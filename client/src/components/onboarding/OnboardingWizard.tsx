import { useState } from "react";
import {
  Briefcase,
  Coffee,
  ShoppingBag,
  BookOpenCheck,
  Check,
  ArrowRight,
  ArrowLeft,
  Sparkles,
  Loader2,
  Store,
  Coins,
  User,
  Phone,
} from "lucide-react";
import {
  Dialog,
  DialogContent,
  DialogHeader,
  DialogTitle,
  DialogDescription,
} from "@/components/ui/dialog";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { useAuth } from "@/contexts/AuthContext";
import { useLanguage } from "@/contexts/LanguageContext";
import {
  BUSINESS_PROFILES,
  COMMON_CURRENCIES,
  BusinessType,
} from "@/data/businessProfiles";

interface OnboardingWizardProps {
  open: boolean;
  onOpenChange: (open: boolean) => void;
  onCompleted?: () => void;
}

export function OnboardingWizard({ open, onOpenChange, onCompleted }: OnboardingWizardProps) {
  const { user, completeOnboarding } = useAuth();
  const { language, t } = useLanguage();
  const [step, setStep] = useState<1 | 2 | 3>(1);
  const [selectedType, setSelectedType] = useState<BusinessType>(
    (user?.businessType as BusinessType) || "retail"
  );
  const [fullName, setFullName] = useState(user?.fullName || "");
  const [phoneNumber, setPhoneNumber] = useState(user?.phoneNumber || "");
  const hasPrefilledCompany = Boolean(user?.companyName?.trim() && user.companyName.trim() !== "Tenvora");
  const [companyName, setCompanyName] = useState(user?.companyName || "");
  const [currency, setCurrency] = useState(user?.preferredCurrency || (language === "vi" ? "VND" : "USD"));
  const [customCurrency, setCustomCurrency] = useState("");
  const [isCustomCurrency, setIsCustomCurrency] = useState(false);
  const [isSubmitting, setIsSubmitting] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const activeProfile = BUSINESS_PROFILES[selectedType];
  const activeCurrency = isCustomCurrency ? customCurrency.toUpperCase() : currency;

  const handleNext = () => {
    setError(null);
    if (step === 1) {
      setStep(2);
    } else if (step === 2) {
      if (!companyName.trim()) {
        setError(t("onboarding.errBusinessName"));
        return;
      }
      if (isCustomCurrency && (!customCurrency.trim() || customCurrency.trim().length !== 3)) {
        setError(t("onboarding.errCurrencyCode"));
        return;
      }
      setStep(3);
    }
  };

  const handleBack = () => {
    setError(null);
    if (step > 1) {
      setStep((s) => (s - 1) as 1 | 2);
    }
  };

  const handleFinish = async () => {
    setIsSubmitting(true);
    setError(null);
    try {
      const finalCurrency = isCustomCurrency
        ? customCurrency.trim().toUpperCase()
        : currency;

      const trimmedFull = fullName.trim();
      const trimmedPhone = phoneNumber.trim();

      const result = (trimmedFull || trimmedPhone)
        ? await completeOnboarding(
            companyName.trim() || user?.companyName || "My Business",
            finalCurrency,
            selectedType,
            trimmedFull || undefined,
            trimmedPhone || undefined
          )
        : await completeOnboarding(
            companyName.trim() || user?.companyName || "My Business",
            finalCurrency,
            selectedType
          );

      if (result.success) {
        onOpenChange(false);
        onCompleted?.();
      } else {
        setError(result.message || t("onboarding.errSaveSetup"));
      }
    } catch {
      setError(t("onboarding.errUnexpected"));
    } finally {
      setIsSubmitting(false);
    }
  };

  const handleSkip = async () => {
    setIsSubmitting(true);
    setError(null);
    try {
      const trimmedFull = fullName.trim();
      const trimmedPhone = phoneNumber.trim();

      const result = trimmedFull || trimmedPhone
        ? await completeOnboarding(
          companyName.trim() || user?.companyName || "My Business",
          currency || (language === "vi" ? "VND" : "USD"),
          selectedType || "retail",
          trimmedFull || undefined,
          trimmedPhone || undefined
        )
        : await completeOnboarding(
          companyName.trim() || user?.companyName || "My Business",
          currency || (language === "vi" ? "VND" : "USD"),
          selectedType || "retail"
        );

      if (result.success) {
        onOpenChange(false);
        onCompleted?.();
      } else {
        setError(result.message || t("onboarding.errCompleteSetup"));
      }
    } catch {
      setError(t("onboarding.errUnexpected"));
    } finally {
      setIsSubmitting(false);
    }
  };

  return (
    <Dialog open={open} onOpenChange={onOpenChange}>
      <DialogContent
        className="max-w-2xl gap-5 overflow-x-hidden p-4 sm:gap-6 sm:p-8"
        showCloseButton={false}
        onEscapeKeyDown={(event) => event.preventDefault()}
        onPointerDownOutside={(event) => event.preventDefault()}
      >
        <DialogHeader className="space-y-2 text-left">
          <div className="flex items-center gap-2 text-xs font-bold uppercase tracking-wider text-primary">
            <Sparkles className="h-4 w-4" />
            <span>{t("onboarding.welcomeStep", { step })}</span>
          </div>
          <DialogTitle className="text-2xl font-bold tracking-tight sm:text-3xl">
            {step === 1 && t("onboarding.step1Title")}
            {step === 2 && t("onboarding.step2Title")}
            {step === 3 && t("onboarding.step3Title")}
          </DialogTitle>
          <DialogDescription className="text-sm text-muted-foreground">
            {step === 1 && t("onboarding.step1Desc")}
            {step === 2 && t("onboarding.step2Desc")}
            {step === 3 && t("onboarding.step3Desc")}
          </DialogDescription>
        </DialogHeader>

        {error && (
          <div
            role="alert"
            className="rounded-xl border border-destructive/30 bg-destructive/10 p-3 text-sm font-medium text-destructive"
          >
            {error}
          </div>
        )}

        {/* STEP 1: What do you use it for? */}
        {step === 1 && (
          <div className="grid gap-3 sm:grid-cols-2">
            <OptionCard
              title={t("profile.retail")}
              badge={t("onboarding.badge.retail")}
              description={t("profile.retailDesc")}
              icon={ShoppingBag}
              selected={selectedType === "retail"}
              onClick={() => setSelectedType("retail")}
              selectedLabel={t("onboarding.selected")}
              clickLabel={t("onboarding.clickToSelect")}
            />
            <OptionCard
              title={t("profile.services")}
              badge={t("onboarding.badge.services")}
              description={t("profile.servicesDesc")}
              icon={Briefcase}
              selected={selectedType === "services"}
              onClick={() => setSelectedType("services")}
              selectedLabel={t("onboarding.selected")}
              clickLabel={t("onboarding.clickToSelect")}
            />
            <OptionCard
              title={t("profile.food")}
              badge={t("onboarding.badge.food")}
              description={t("profile.foodDesc")}
              icon={Coffee}
              selected={selectedType === "food"}
              onClick={() => setSelectedType("food")}
              selectedLabel={t("onboarding.selected")}
              clickLabel={t("onboarding.clickToSelect")}
            />
            <OptionCard
              title={t("profile.simple")}
              badge={t("onboarding.badge.simple")}
              description={t("profile.simpleDesc")}
              icon={BookOpenCheck}
              selected={selectedType === "simple"}
              onClick={() => setSelectedType("simple")}
              selectedLabel={t("onboarding.selected")}
              clickLabel={t("onboarding.clickToSelect")}
            />
          </div>
        )}

        {/* STEP 2: Business Basics (Name & Currency) */}
        {step === 2 && (
          <div className="space-y-6">
            <div className="grid gap-4 sm:grid-cols-2">
              <div className="space-y-2">
                <Label htmlFor="full-name" className="text-sm font-bold flex items-center gap-1.5">
                  <User className="h-4 w-4 text-primary" />
                  <span>{t("onboarding.fullNameLabel")}</span>
                </Label>
                <Input
                  id="full-name"
                  value={fullName}
                  onChange={(e) => setFullName(e.target.value)}
                  placeholder={t("onboarding.fullNamePlaceholder")}
                  className="h-11"
                />
              </div>

              <div className="space-y-2">
                <Label htmlFor="phone-number" className="text-sm font-bold flex items-center gap-1.5">
                  <Phone className="h-4 w-4 text-primary" />
                  <span>{t("onboarding.phoneLabel")}</span>
                </Label>
                <Input
                  id="phone-number"
                  value={phoneNumber}
                  onChange={(e) => setPhoneNumber(e.target.value)}
                  placeholder={t("onboarding.phonePlaceholder")}
                  className="h-11"
                />
              </div>
            </div>

            <div className="space-y-2">
              <div className="flex items-center justify-between gap-2">
                <Label htmlFor="business-name" className="text-sm font-bold">
                  {t("onboarding.businessNameLabel")}
                </Label>
                {hasPrefilledCompany && (
                  <span className="text-xs font-medium text-primary">
                    {t("onboarding.prefilled")}
                  </span>
                )}
              </div>
              <Input
                id="business-name"
                value={companyName}
                onChange={(e) => setCompanyName(e.target.value)}
                placeholder={t("onboarding.businessNamePlaceholder")}
                className="h-11"
              />
              <p className="text-xs text-muted-foreground">
                {t("onboarding.businessNameHelp")}
              </p>
            </div>

            <div className="space-y-3">
              <div className="flex items-center justify-between">
                <Label className="text-sm font-bold">{t("onboarding.primaryCurrency")}</Label>
                <button
                  type="button"
                  onClick={() => setIsCustomCurrency(!isCustomCurrency)}
                  className="text-xs font-semibold text-primary hover:underline"
                >
                  {isCustomCurrency ? t("onboarding.pickCommonCurrency") : t("onboarding.enterOtherCurrency")}
                </button>
              </div>

              {!isCustomCurrency ? (
                <div className="grid grid-cols-2 gap-2 sm:grid-cols-3">
                  {COMMON_CURRENCIES.map((curr) => {
                    const isSelected = currency === curr.code;
                    return (
                      <button
                        key={curr.code}
                        type="button"
                        onClick={() => setCurrency(curr.code)}
                        className={`friendly-focus flex items-center justify-between rounded-xl border p-3 text-left transition-all ${
                          isSelected
                            ? "border-primary bg-accent/60 shadow-sm font-bold"
                            : "bg-card hover:bg-secondary/60 text-muted-foreground"
                        }`}
                      >
                        <div className="min-w-0">
                          <p className="truncate text-xs text-muted-foreground">{curr.name}</p>
                          <p className="mt-0.5 font-bold text-foreground">
                            {curr.symbol} {curr.code}
                          </p>
                        </div>
                        {isSelected && <Check className="h-4 w-4 text-primary shrink-0" />}
                      </button>
                    );
                  })}
                </div>
              ) : (
                <div className="space-y-2">
                  <Input
                    value={customCurrency}
                    onChange={(e) => setCustomCurrency(e.target.value.toUpperCase().slice(0, 3))}
                    placeholder="e.g. AUD, CHF, MYR"
                    maxLength={3}
                    className="h-11 uppercase"
                  />
                  <p className="text-xs text-muted-foreground">
                    {t("onboarding.isoCurrencyHelp")}
                  </p>
                </div>
              )}
            </div>

            <div className="rounded-xl border bg-secondary/35 p-3.5 text-xs text-muted-foreground">
              <span className="font-bold text-foreground">{t("onboarding.previewLabel")} </span>
              {t("onboarding.previewText", {
                company: companyName || t("onboarding.yourBusinessLower"),
                currency: activeCurrency,
                type: t(`profile.${selectedType}`),
              })}
            </div>
          </div>
        )}

        {/* STEP 3: Summary & Ready */}
        {step === 3 && (
          <div className="min-w-0 space-y-5">
            <div className="min-w-0 rounded-2xl border bg-card p-4 sm:p-6 shadow-sm">
              <div className="flex flex-wrap items-start justify-between gap-3">
                <div className="min-w-0 flex-1">
                  <span className="inline-block rounded-full bg-primary/10 px-2.5 py-0.5 text-xs font-bold text-primary">
                    {t(`onboarding.badge.${selectedType}`)}
                  </span>
                  <h3 className="mt-2 break-words text-xl font-bold">{companyName || t("onboarding.yourBusiness")}</h3>
                  <p className="text-sm text-muted-foreground">{t(`profile.${selectedType}Desc`)}</p>
                </div>
                <div className="shrink-0 text-right">
                  <p className="text-xs font-semibold text-muted-foreground">{t("onboarding.notebookCurrency")}</p>
                  <p className="text-lg font-bold text-primary">{activeCurrency}</p>
                </div>
              </div>

              <div className="mt-6 border-t pt-4">
                <p className="text-xs font-bold uppercase tracking-wider text-muted-foreground">
                  {t("onboarding.gettingStartedTitle")}
                </p>
                <div className="mt-3 space-y-2.5">
                  {activeProfile.starterSteps.map((s, index) => (
                    <div key={s.title} className="flex min-w-0 items-start gap-3 text-sm">
                      <span className="flex h-5 w-5 shrink-0 items-center justify-center rounded-full bg-accent font-bold text-primary text-xs">
                        {index + 1}
                      </span>
                      <div className="min-w-0 flex-1">
                        <p className="font-bold text-foreground">{t(onboardingStepTitleKey(s.actionHref))}</p>
                        <p className="text-xs text-muted-foreground">{t("onboarding.stepOpenHint")}</p>
                      </div>
                    </div>
                  ))}
                </div>
              </div>

              <div className="mt-5 flex min-w-0 items-center gap-3 rounded-xl border border-primary/20 bg-primary/5 p-3.5">
                <div className="flex h-9 w-9 shrink-0 items-center justify-center rounded-xl bg-primary text-primary-foreground">
                  <Sparkles className="h-5 w-5" />
                </div>
                <div className="min-w-0 flex-1 text-xs">
                  <p className="font-bold text-foreground">{t("onboarding.aiTitle")}</p>
                  <p className="text-muted-foreground">{t("onboarding.aiDesc")}</p>
                </div>
              </div>
            </div>

            <p className="text-xs text-muted-foreground text-center">
              {t("onboarding.adjustAnytime")}
            </p>
          </div>
        )}

        <div className="flex flex-wrap items-center justify-between gap-2 border-t pt-4">
          {step > 1 ? (
            <Button
              type="button"
              variant="ghost"
              onClick={handleBack}
              disabled={isSubmitting}
              className="gap-2"
            >
              <ArrowLeft className="h-4 w-4" />
              <span>{t("common.back")}</span>
            </Button>
          ) : (
            <button
              type="button"
              onClick={handleSkip}
              disabled={isSubmitting}
              className="text-xs font-medium text-muted-foreground hover:text-foreground hover:underline"
            >
              {t("onboarding.useDefault")}
            </button>
          )}

          <div className="flex items-center gap-2">
            {step < 3 ? (
              <Button type="button" onClick={handleNext} className="gap-2">
                <span>{t("onboarding.continue")}</span>
                <ArrowRight className="h-4 w-4" />
              </Button>
            ) : (
              <Button
                type="button"
                onClick={handleFinish}
                disabled={isSubmitting}
                className="gap-2 bg-primary font-bold text-primary-foreground shadow"
              >
                {isSubmitting ? (
                  <>
                    <Loader2 className="h-4 w-4 animate-spin" />
                    <span>{t("onboarding.openingShop")}</span>
                  </>
                ) : (
                  <>
                    <span>{t("onboarding.launchShop")}</span>
                    <ArrowRight className="h-4 w-4" />
                  </>
                )}
              </Button>
            )}
          </div>
        </div>
      </DialogContent>
    </Dialog>
  );
}

function OptionCard({
  title,
  badge,
  description,
  icon: Icon,
  selected,
  onClick,
  selectedLabel,
  clickLabel,
}: {
  title: string;
  badge: string;
  description: string;
  icon: typeof Store;
  selected: boolean;
  onClick: () => void;
  selectedLabel: string;
  clickLabel: string;
}) {
  return (
    <button
      type="button"
      onClick={onClick}
      className={`friendly-focus flex flex-col justify-between rounded-2xl border p-4 text-left transition-all ${
        selected
          ? "border-primary bg-accent/40 shadow-sm ring-1 ring-primary"
          : "border-border bg-card hover:border-primary/40 hover:bg-secondary/40"
      }`}
    >
      <div>
        <div className="flex items-center justify-between">
          <span
            className={`flex h-10 w-10 items-center justify-center rounded-xl ${
              selected ? "bg-primary text-primary-foreground" : "bg-secondary text-primary"
            }`}
          >
            <Icon className="h-5 w-5" />
          </span>
          <span
            className={`rounded-full px-2.5 py-0.5 text-[11px] font-bold ${
              selected ? "bg-primary/15 text-primary" : "bg-muted text-muted-foreground"
            }`}
          >
            {badge}
          </span>
        </div>
        <h4 className="mt-3 font-bold text-foreground">{title}</h4>
        <p className="mt-1 text-xs leading-relaxed text-muted-foreground">{description}</p>
      </div>
      <div className="mt-4 flex items-center gap-1.5 text-xs font-semibold text-primary">
        {selected ? (
          <>
            <Check className="h-4 w-4" />
            <span>{selectedLabel}</span>
          </>
        ) : (
          <span className="text-muted-foreground group-hover:text-foreground">{clickLabel}</span>
        )}
      </div>
    </button>
  );
}

function onboardingStepTitleKey(href: string) {
  if (href.startsWith("/products")) return "onboarding.stepTitle.products";
  if (href.startsWith("/customers")) return "onboarding.stepTitle.customers";
  if (href.startsWith("/suppliers")) return "onboarding.stepTitle.suppliers";
  if (href.startsWith("/expenses")) return "onboarding.stepTitle.expenses";
  if (href.startsWith("/sales")) return "onboarding.stepTitle.sales";
  return "onboarding.stepTitle.default";
}
