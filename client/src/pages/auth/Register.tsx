import React, { useState } from "react";
import { Link, useNavigate } from "react-router-dom";
import { AlertCircle, ArrowLeft, Check, Loader2 } from "lucide-react";
import { useAuth } from "@/contexts/AuthContext";
import { useLanguage } from "@/contexts/LanguageContext";
import { LanguageToggle } from "@/components/LanguageToggle";
import { AuthAside } from "@/components/auth/AuthAside";
import { BrandLogo } from "@/components/BrandLogo";
import { Alert, AlertDescription } from "@/components/ui/alert";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { PasswordInput } from "@/components/ui/password-input";
import { Label } from "@/components/ui/label";
import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from "@/components/ui/select";
import { GoogleSignInButton } from "@/components/auth/GoogleSignInButton";
import { isGoogleAuthEnabled } from "@/lib/googleAuthConfig";

type Field = "companyName" | "email" | "password" | "baseCurrency";
type Errors = Partial<Record<Field, string>>;
const serverFieldMap: Record<string, Field> = { companyname: "companyName", company: "companyName", email: "email", password: "password", basecurrency: "baseCurrency", currency: "baseCurrency" };
function inferField(message: string): Field | undefined { const value = message.toLowerCase(); if (value.includes("email")) return "email"; if (value.includes("company") || value.includes("business")) return "companyName"; if (value.includes("password")) return "password"; if (value.includes("currency")) return "baseCurrency"; }

export default function Register() {
  const navigate = useNavigate();
  const { register, googleLogin } = useAuth();
  const { t } = useLanguage();
  const [companyName, setCompanyName] = useState("");
  const [email, setEmail] = useState("");
  const [password, setPassword] = useState("");
  const [baseCurrency, setBaseCurrency] = useState("VND");
  const [error, setError] = useState("");
  const [fieldErrors, setFieldErrors] = useState<Errors>({});
  const [isLoading, setIsLoading] = useState(false);
  const [googleBusy, setGoogleBusy] = useState(false);

  const clear = (field: Field) => { setFieldErrors((current) => ({ ...current, [field]: undefined })); setError(""); };
  const focusFirst = (errors: Errors) => { const field = (["companyName", "email", "password", "baseCurrency"] as Field[]).find((key) => errors[key]); if (field) window.setTimeout(() => document.getElementById(field === "companyName" ? "company" : field === "baseCurrency" ? "currency" : field)?.focus(), 0); };

  const handleGoogleCredential = async (cred: string) => {
    setGoogleBusy(true);
    setError("");
    setFieldErrors({});
    try {
      const result = await googleLogin(cred);
      if (result.success) {
        navigate("/dashboard");
      } else {
        setError(result.message || result.errors?.[0] || t("register.googleFailed"));
      }
    } catch {
      setError(t("register.googleError"));
    } finally {
      setGoogleBusy(false);
    }
  };

  async function submit(event: React.FormEvent) {
    event.preventDefault(); setError(""); setFieldErrors({});
    const errors: Errors = {};
    if (!companyName.trim()) errors.companyName = t("register.enterBusinessName");
    if (!email.trim()) errors.email = t("auth.enterEmail"); else if (!/^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(email.trim())) errors.email = t("auth.enterValidEmail");
    if (!password) errors.password = t("register.createPasswordError"); else if (password.length < 12 || !/[A-Z]/.test(password) || !/[a-z]/.test(password) || !/\d/.test(password)) errors.password = t("register.passwordRuleError");
    if (Object.keys(errors).length) { setFieldErrors(errors); setError(t("register.fixFields")); focusFirst(errors); return; }
    setIsLoading(true);
    try {
      const result = await register(companyName.trim(), email.trim(), password, baseCurrency);
      if (result.success) { navigate("/dashboard"); return; }
      const serverErrors: Errors = {}; const remaining: string[] = [];
      for (const [serverField, messages] of Object.entries(result.fieldErrors || {})) { const field = serverFieldMap[serverField.replace(/[^a-z]/gi, "").toLowerCase()]; if (field && messages[0]) serverErrors[field] = messages[0]; else remaining.push(...messages); }
      for (const message of result.errors || []) { const field = inferField(message); if (field && !serverErrors[field]) serverErrors[field] = message; else remaining.push(message); }
      setFieldErrors(serverErrors); setError(remaining[0] || result.message || t("register.createFailed")); focusFirst(serverErrors);
    } catch { setError(t("register.createNetworkError")); } finally { setIsLoading(false); }
  }

  const isBusy = isLoading || googleBusy;

  return (
    <div className="grid min-h-screen overflow-x-clip bg-background text-foreground lg:grid-cols-[1fr_1fr]">
      <AuthAside title={t("register.asideTitle")} />
      <main className="flex min-h-screen min-w-0 items-center justify-center px-4 py-8 sm:px-8 sm:py-10">
        <div className="w-full min-w-0 max-w-lg">
          <div className="mb-7 flex items-center justify-between gap-2">
            <Link to="/" className="friendly-focus inline-flex min-w-0 items-center gap-2 rounded-lg text-sm font-bold text-muted-foreground hover:text-foreground">
              <ArrowLeft size={16} className="shrink-0" />
              <span className="truncate">{t("auth.backHome")}</span>
            </Link>
            <LanguageToggle />
          </div>
          <BrandLogo to="/" size="lg" />
          <div className="paper-card mt-6 min-w-0 p-5 sm:p-8">
            <span className="notebook-label">{t("register.eyebrow")}</span>
            <h1 className="mt-4 text-3xl font-bold">{t("register.title")}</h1>
            <p className="mt-2 text-sm text-muted-foreground">
              {t("register.subtitle")}
            </p>

            {error && (
              <Alert variant="destructive" role="alert" className="mt-5">
                <AlertCircle className="h-4 w-4" />
                <AlertDescription>{error}</AlertDescription>
              </Alert>
            )}

            {isGoogleAuthEnabled && (
              <div className="mt-6 space-y-4">
                <GoogleSignInButton
                  disabled={isBusy}
                  onCredential={handleGoogleCredential}
                  onError={(msg) => setError(msg)}
                  text="signup_with"
                />
                <div className="relative flex items-center justify-center">
                  <div className="absolute inset-0 flex items-center">
                    <div className="w-full border-t border-border" />
                  </div>
                  <span className="relative bg-card px-3 text-xs uppercase tracking-wider text-muted-foreground font-medium">
                    {t("register.orManual")}
                  </span>
                </div>
              </div>
            )}

            <form onSubmit={submit} className="mt-6 space-y-5" noValidate>
              <FieldBlock
                label={t("register.businessLabel")}
                htmlFor="company"
                error={fieldErrors.companyName}
              >
                <Input
                  id="company"
                  autoComplete="organization"
                  autoFocus
                  value={companyName}
                  onChange={(e) => { setCompanyName(e.target.value); clear("companyName"); }}
                  placeholder={t("register.businessPlaceholder")}
                  disabled={isBusy}
                  aria-invalid={!!fieldErrors.companyName}
                  aria-describedby={fieldErrors.companyName ? "company-error" : undefined}
                />
              </FieldBlock>

              <FieldBlock
                label={t("register.emailLabel")}
                htmlFor="email"
                error={fieldErrors.email}
              >
                <Input
                  id="email"
                  type="email"
                  autoComplete="username"
                  spellCheck={false}
                  value={email}
                  onChange={(e) => { setEmail(e.target.value); clear("email"); }}
                  placeholder="you@yourbusiness.com"
                  disabled={isBusy}
                  aria-invalid={!!fieldErrors.email}
                  aria-describedby={fieldErrors.email ? "email-error" : undefined}
                />
              </FieldBlock>

              <FieldBlock
                label={t("register.passwordLabel")}
                htmlFor="password"
                error={fieldErrors.password}
                help={t("register.passwordHelp")}
              >
                <PasswordInput
                  id="password"
                  autoComplete="new-password"
                  value={password}
                  onChange={(e) => { setPassword(e.target.value); clear("password"); }}
                  placeholder={t("register.passwordPlaceholder")}
                  disabled={isBusy}
                  minLength={12}
                  aria-invalid={!!fieldErrors.password}
                  aria-describedby={fieldErrors.password ? "password-error" : "password-help"}
                />
              </FieldBlock>

              <div className="space-y-2">
                <Label htmlFor="currency">{t("register.currencyLabel")}</Label>
                <Select value={baseCurrency} onValueChange={(value) => { setBaseCurrency(value); clear("baseCurrency"); }} disabled={isBusy}>
                  <SelectTrigger id="currency" className="w-full min-w-0"><SelectValue /></SelectTrigger>
                  <SelectContent>
                    <SelectItem value="VND">VND (₫) — Vietnamese Đồng</SelectItem>
                    <SelectItem value="USD">USD ($) — US Dollar</SelectItem>
                    <SelectItem value="EUR">EUR (€) — Euro</SelectItem>
                    <SelectItem value="GBP">GBP (£) — British Pound</SelectItem>
                    <SelectItem value="SGD">SGD (S$) — Singapore Dollar</SelectItem>
                  </SelectContent>
                </Select>
              </div>

              <div className="rounded-2xl border bg-accent/45 p-4 text-sm">
                <p className="flex items-center gap-2 font-bold text-primary">
                  <Check size={17} />
                  {t("register.readyTitle")}
                </p>
                <p className="mt-1 text-muted-foreground">
                  {t("register.readyDesc")}
                </p>
              </div>

              <Button type="submit" disabled={isBusy} size="lg" className="w-full">
                {isLoading && <Loader2 className="animate-spin mr-2" />}
                {isLoading ? t("register.submitting") : t("register.submit")}
              </Button>
            </form>

            <p className="mt-5 text-center text-sm text-muted-foreground">
              <Link to="/privacy" className="underline">{t("register.privacyLink")}</Link>
            </p>
            <p className="mt-6 border-t pt-5 text-center text-sm text-muted-foreground">
              {t("register.haveAccount")}{" "}
              <Link to="/login" className="font-bold text-primary hover:underline">
                {t("register.signIn")}
              </Link>
            </p>
          </div>
        </div>
      </main>
    </div>
  );
}

function FieldBlock({ label, htmlFor, error, help, children }: { label: string; htmlFor: string; error?: string; help?: string; children: React.ReactNode }) {
  return (
    <div className="space-y-2">
      <Label htmlFor={htmlFor}>{label}</Label>
      {children}
      {error ? (
        <p id={`${htmlFor}-error`} role="alert" className="text-xs font-bold text-destructive">
          {error}
        </p>
      ) : help ? (
        <p id={`${htmlFor}-help`} className="text-xs text-muted-foreground">
          {help}
        </p>
      ) : null}
    </div>
  );
}
