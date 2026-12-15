import { translationsMap, type SupportedLanguage } from "@/locales";
import { lazy, Suspense, useEffect, type ReactNode } from "react";
import { BrowserRouter, Navigate, Route, Routes, useLocation } from "react-router-dom";
import { MutationCache, QueryCache, QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { toast } from "sonner";
import { AuthProvider } from "@/contexts/AuthContext";
import { LanguageProvider, useLanguage } from "@/contexts/LanguageContext";
import { ErrorBoundary } from "@/components/ErrorBoundary";
import { ProtectedRoute } from "@/components/ProtectedRoute";
import { RequestActivityIndicator } from "@/components/RequestActivityIndicator";
import { TooltipProvider } from "@/components/ui/tooltip";
import { Toaster } from "@/components/ui/toaster";
import { Toaster as Sonner } from "@/components/ui/sonner";
import { getApiErrorInfo } from "@/lib/apiErrors";
import { AiDataConsent } from "@/components/assistant/AiDataConsent";

const Index = lazy(() => import("./pages/Index"));
const Login = lazy(() => import("./pages/auth/Login"));
const Register = lazy(() => import("./pages/auth/Register"));
const BusinessHome = lazy(() => import("./pages/business/BusinessHome"));
const CustomersPage = lazy(() => import("./pages/business/CustomersPage"));
const CustomerDetailPage = lazy(() => import("./pages/business/CustomerDetailPage"));
const ProductsPage = lazy(() => import("./pages/business/ProductsPage"));
const SalesPage = lazy(() => import("./pages/business/SalesPage"));
const SuppliersPage = lazy(() => import("./pages/business/SuppliersPage"));
const SupplierDetailPage = lazy(() => import("./pages/business/SupplierDetailPage"));
const PurchasesPage = lazy(() => import("./pages/business/PurchasesPage"));
const BusinessExpensesPage = lazy(() => import("./pages/business/BusinessExpensesPage"));
const ReportsPage = lazy(() => import("./pages/business/ReportsPage"));
const UserManagement = lazy(() => import("./pages/admin/UserManagement"));
const AuditLogView = lazy(() => import("./pages/audit/AuditLogView"));
const SettingsPage = lazy(() => import("./pages/settings/SettingsPage"));
const AgentChatPage = lazy(() => import("./pages/business/AgentChatPage"));
const ReviewQueuePage = lazy(() => import("./pages/business/ReviewQueuePage"));
const DataImportsPage = lazy(() => import("./pages/business/DataImportsPage"));
const MobileLandingPage = lazy(() => import("./pages/MobileLandingPage"));
const NotFound = lazy(() => import("./pages/NotFound"));
const PrivacyPage = lazy(() => import("./pages/PrivacyPage"));
const TermsPage = lazy(() => import("./pages/TermsPage"));
const DeleteAccountPage = lazy(() => import("./pages/DeleteAccountPage"));

const isPublicPage = (pathname: string) => ["/", "/mobile", "/download", "/privacy", "/terms", "/delete-account"].includes(pathname.replace(/\/$/, "") || "/");

const getCurrentLanguage = (): SupportedLanguage => {
  if (isPublicPage(window.location.pathname)) return "en";
  try {
    const saved = localStorage.getItem("tenvora_lang") as SupportedLanguage | null;
    if (saved && saved in translationsMap) return saved;
  } catch {
    // ignore
  }
  return "en";
};

const queryClient = new QueryClient({
  queryCache: new QueryCache({
    onError: (error, query) => {
      if (query.meta?.suppressErrorToast) return;
      const lang = getCurrentLanguage();
      const info = getApiErrorInfo(error, "Could not load data. Please try again.", lang);
      // Several dashboard queries can fail together (for example when the API is
      // offline). Keep that as one actionable notification instead of a toast storm.
      toast.error(info.message, { id: "api-query-error" });
    },
  }),
  mutationCache: new MutationCache({
    onError: (error, _variables, _context, mutation) => {
      if (mutation.meta?.suppressErrorToast || mutation.options.onError) return;
      const lang = getCurrentLanguage();
      const info = getApiErrorInfo(error, "Could not complete the operation.", lang);
      toast.error(info.message);
    },
  }),
  defaultOptions: {
    queries: {
      staleTime: 30_000,
      retry: (failureCount, error) => getApiErrorInfo(error).retryable && failureCount < 1,
      refetchOnWindowFocus: false,
    },
    mutations: { retry: false },
  },
});

const ROUTE_TITLES: Record<string, string> = {
  "/": "Tenvora — Your Business, Clearly Recorded",
  "/mobile": "Mobile App — Tenvora",
  "/privacy": "Privacy Policy — Tenvora",
  "/terms": "Terms of Service — Tenvora",
  "/delete-account": "Delete Account — Tenvora",
  "/login": "Sign In — Tenvora",
  "/register": "Create Account — Tenvora",
  "/dashboard": "Overview — Tenvora",
  "/agent": "AI Assistant — Tenvora",
  "/review": "Review Queue — Tenvora",
  "/imports": "Data Imports — Tenvora",
  "/customers": "Customers — Tenvora",
  "/products": "Products — Tenvora",
  "/sales": "Sales — Tenvora",
  "/suppliers": "Suppliers — Tenvora",
  "/purchases": "Purchases — Tenvora",
  "/expenses": "Expenses — Tenvora",
  "/reports": "Reports — Tenvora",
  "/settings": "Settings — Tenvora",
  "/team": "Team — Tenvora",
  "/audit": "Audit Log — Tenvora",
};

function getTitleForPath(pathname: string): string {
  const normalized = pathname.replace(/\/+$/, "") || "/";
  if (normalized.startsWith("/customers/")) return "Customer Details — Tenvora";
  if (normalized.startsWith("/suppliers/")) return "Supplier Details — Tenvora";
  return ROUTE_TITLES[normalized] ?? "Tenvora — Your Business, Clearly Recorded";
}

function RouteLanguageProvider({ children }: { children: ReactNode }) {
  const { pathname } = useLocation();
  const publicPage = isPublicPage(pathname);
  useEffect(() => {
    document.title = getTitleForPath(pathname);
  }, [pathname]);
  return <LanguageProvider fixedLanguage={publicPage ? "en" : undefined}>{children}</LanguageProvider>;
}

function RedirectWithSearch({ to }: { to: string }) {
  const { search } = useLocation();
  return <Navigate to={`${to}${search}`} replace />;
}

function RouteFallback() {
  const { t } = useLanguage();
  return (
    <div role="status" className="flex min-h-screen items-center justify-center bg-background p-8 text-sm font-bold text-muted-foreground">
      <span className="mr-3 h-3 w-3 animate-pulse rounded-full bg-primary" />
      {t("common.openingApp", "Opening Tenvora…")}
    </div>
  );
}

export default function App() {
  return <QueryClientProvider client={queryClient}><AuthProvider><BrowserRouter><RouteLanguageProvider><TooltipProvider>
    <Toaster /><Sonner /><RequestActivityIndicator /><AiDataConsent />
    <ErrorBoundary><Suspense fallback={<RouteFallback />}>
      <Routes>
        <Route path="/" element={<Index />} />
        <Route path="/mobile" element={<MobileLandingPage />} />
        <Route path="/privacy" element={<PrivacyPage />} />
        <Route path="/terms" element={<TermsPage />} />
        <Route path="/delete-account" element={<DeleteAccountPage />} />
        <Route path="/download" element={<Navigate to="/mobile" replace />} />
        <Route path="/login" element={<Login />} />
        <Route path="/register" element={<Register />} />
        <Route path="/dashboard" element={<ProtectedRoute><BusinessHome /></ProtectedRoute>} />
        <Route path="/agent" element={<ProtectedRoute><AgentChatPage /></ProtectedRoute>} />
        <Route path="/review" element={<ProtectedRoute requiredRole={["TenantAdmin", "OperationsManager"]}><ReviewQueuePage /></ProtectedRoute>} />
        <Route path="/imports" element={<ProtectedRoute requiredRole={["TenantAdmin", "OperationsManager"]}><DataImportsPage /></ProtectedRoute>} />
        <Route path="/settings/import" element={<RedirectWithSearch to="/imports" />} />
        <Route path="/customers" element={<ProtectedRoute><CustomersPage /></ProtectedRoute>} />
        <Route path="/customers/:id" element={<ProtectedRoute><CustomerDetailPage /></ProtectedRoute>} />
        <Route path="/products" element={<ProtectedRoute><ProductsPage /></ProtectedRoute>} />
        <Route path="/sales" element={<ProtectedRoute><SalesPage /></ProtectedRoute>} />
        <Route path="/suppliers" element={<ProtectedRoute><SuppliersPage /></ProtectedRoute>} />
        <Route path="/suppliers/:id" element={<ProtectedRoute><SupplierDetailPage /></ProtectedRoute>} />
        <Route path="/purchases" element={<ProtectedRoute><PurchasesPage /></ProtectedRoute>} />
        <Route path="/expenses" element={<ProtectedRoute><BusinessExpensesPage /></ProtectedRoute>} />
        <Route path="/reports" element={<ProtectedRoute><ReportsPage /></ProtectedRoute>} />
        <Route path="/settings" element={<ProtectedRoute><SettingsPage /></ProtectedRoute>} />
        <Route path="/team" element={<ProtectedRoute requiredRole={["TenantAdmin"]}><UserManagement /></ProtectedRoute>} />
        <Route path="/audit" element={<ProtectedRoute requiredRole={["TenantAdmin"]}><AuditLogView /></ProtectedRoute>} />
        <Route path="/admin/users" element={<Navigate to="/team" replace />} />
        <Route path="*" element={<NotFound />} />
      </Routes>
    </Suspense></ErrorBoundary>
  </TooltipProvider></RouteLanguageProvider></BrowserRouter></AuthProvider></QueryClientProvider>;
}
