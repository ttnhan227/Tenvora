import React, { useState } from "react";
import { Link, useNavigate } from "react-router-dom";
import { useAuth } from "@/contexts/AuthContext";
import { useLanguage } from "@/contexts/LanguageContext";
import { LanguageToggle } from "@/components/LanguageToggle";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { Alert, AlertDescription } from "@/components/ui/alert";
import { AlertCircle, ArrowLeft, Eye, EyeOff, Loader2 } from "lucide-react";
import { BrandLogo } from "@/components/BrandLogo";
import { AuthAside } from "@/components/auth/AuthAside";
import { GoogleSignInButton } from "@/components/auth/GoogleSignInButton";
import { isGoogleAuthEnabled } from "@/lib/googleAuthConfig";

export default function Login() {
  const navigate = useNavigate();
  const { login, googleLogin } = useAuth();
  const { t } = useLanguage();
  const [email, setEmail] = useState("");
  const [password, setPassword] = useState("");
  const [error, setError] = useState("");
  const [fieldErrors, setFieldErrors] = useState<{ email?: string; password?: string }>({});
  const [isLoading, setIsLoading] = useState(false);
  const [googleBusy, setGoogleBusy] = useState(false);
  const [showPassword, setShowPassword] = useState(false);

  const handleGoogleCredential = async (cred: string) => {
    setGoogleBusy(true);
    setError("");
    setFieldErrors({});
    try {
      const result = await googleLogin(cred);
      if (result.success) {
        navigate("/dashboard");
      } else {
        setError(result.message || result.errors?.[0] || t("auth.googleSignInFailed"));
      }
    } catch {
      setError(t("login.googleError"));
    } finally {
      setGoogleBusy(false);
    }
  };

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    setError("");
    setFieldErrors({});

    const validationErrors: { email?: string; password?: string } = {};
    if (!email.trim()) validationErrors.email = t("auth.enterEmail");
    else if (!/^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(email.trim())) validationErrors.email = t("auth.enterValidEmail");
    if (!password) validationErrors.password = t("login.enterPassword");
    if (Object.keys(validationErrors).length > 0) {
      setFieldErrors(validationErrors);
      setError(t("auth.fixHighlightedFields"));
      window.setTimeout(() => document.getElementById(validationErrors.email ? "email" : "password")?.focus(), 0);
      return;
    }

    setIsLoading(true);

    try {
      const success = await login(email, password);
      if (success) {
        navigate("/dashboard");
      } else {
        setError(t("login.invalidCredentials"));
      }
    } catch {
      setError(t("login.authError"));
    } finally {
      setIsLoading(false);
    }
  };

  const isBusy = isLoading || googleBusy;

  return (
    <div className="grid min-h-screen overflow-x-clip bg-background text-foreground lg:grid-cols-[1fr_1fr]">
      <AuthAside title={t("login.asideTitle")} />
      <main className="flex min-h-screen min-w-0 items-center justify-center px-4 py-8 sm:px-8 sm:py-10">
        <div className="w-full min-w-0 max-w-md">
          <div className="mb-8 flex items-center justify-between gap-2">
            <Link to="/" className="friendly-focus inline-flex min-w-0 items-center gap-2 rounded-lg text-sm font-bold text-muted-foreground hover:text-foreground">
              <ArrowLeft size={16} className="shrink-0" />
              <span className="truncate">{t("auth.backHome")}</span>
            </Link>
            <LanguageToggle />
          </div>
          <BrandLogo to="/" size="lg" />
          <div className="paper-card mt-7 min-w-0 p-5 sm:p-8">
            <h1 className="text-3xl font-bold">{t("login.welcomeBack")}</h1>
            <p className="mt-2 text-sm text-muted-foreground">
              {t("login.subtitle")}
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
                  text="continue_with"
                />
                <div className="relative flex items-center justify-center">
                  <div className="absolute inset-0 flex items-center">
                    <div className="w-full border-t border-border" />
                  </div>
                  <span className="relative bg-card px-3 text-xs uppercase tracking-wider text-muted-foreground font-medium">
                    {t("login.orEmail")}
                  </span>
                </div>
              </div>
            )}

            <form onSubmit={handleSubmit} className="mt-6 space-y-5" noValidate>
              <div className="space-y-1.5">
                <Label htmlFor="email">{t("login.emailLabel")}</Label>
                <Input
                  id="email"
                  type="email"
                  autoComplete="username"
                  spellCheck={false}
                  placeholder="you@yourbusiness.com"
                  value={email}
                  onChange={(e) => {
                    setEmail(e.target.value);
                    setFieldErrors((current) => ({ ...current, email: undefined }));
                    setError("");
                  }}
                  disabled={isBusy}
                  aria-invalid={!!fieldErrors.email}
                  aria-describedby={fieldErrors.email ? "login-email-error" : undefined}
                  className={fieldErrors.email ? "border-destructive" : ""}
                />
                {fieldErrors.email && <p id="login-email-error" role="alert" className="text-[11px] font-medium text-destructive">{fieldErrors.email}</p>}
              </div>

              <div className="space-y-1.5">
                <Label htmlFor="password">{t("login.passwordLabel")}</Label>
                <div className="relative">
                  <Input
                    id="password"
                    type={showPassword ? "text" : "password"}
                    autoComplete="current-password"
                    placeholder="••••••••"
                    value={password}
                    onChange={(e) => {
                      setPassword(e.target.value);
                      setFieldErrors((current) => ({ ...current, password: undefined }));
                      setError("");
                    }}
                    disabled={isBusy}
                    aria-invalid={!!fieldErrors.password}
                    aria-describedby={fieldErrors.password ? "login-password-error" : undefined}
                    className={`pr-11 ${fieldErrors.password ? "border-destructive" : ""}`}
                  />
                  <button
                    type="button"
                    aria-label={showPassword ? t("auth.hidePassword") : t("auth.showPassword")}
                    aria-pressed={showPassword}
                    onClick={() => setShowPassword((prev) => !prev)}
                    disabled={isBusy}
                    className="friendly-focus absolute right-1 top-1/2 flex h-9 w-9 -translate-y-1/2 items-center justify-center rounded-lg text-muted-foreground hover:text-foreground"
                  >
                    {showPassword ? <EyeOff className="h-4 w-4" /> : <Eye className="h-4 w-4" />}
                  </button>
                </div>
                {fieldErrors.password && <p id="login-password-error" role="alert" className="text-[11px] font-medium text-destructive">{fieldErrors.password}</p>}
              </div>

              <Button
                type="submit"
                disabled={isBusy}
                size="lg"
                className="w-full"
              >
                {isLoading && <Loader2 className="h-4 w-4 animate-spin mr-2" />}
                {isLoading ? t("login.submitting") : t("login.submit")}
              </Button>
            </form>
            <p className="mt-6 border-t pt-5 text-center text-sm text-muted-foreground">
              {t("login.newTo")}{" "}
              <Link to="/register" className="font-bold text-primary hover:underline">
                {t("login.startNotebook")}
              </Link>
            </p>
          </div>
        </div>
      </main>
    </div>
  );
}
