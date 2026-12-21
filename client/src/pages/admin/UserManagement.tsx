import React, { useEffect, useState } from "react";
import { useLatestCallback } from "@/hooks/useLatestCallback";
import { DashboardLayout } from "@/components/DashboardLayout";
import { Button } from "@/components/ui/button";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
  DialogTrigger,
} from "@/components/ui/dialog";
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "@/components/ui/select";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import {
  Users,
  UserPlus,
  ShieldCheck,
  Shield,
  RefreshCw,
  Search,
  CheckCircle2,
  XCircle,
  Lock,
  User,
} from "lucide-react";
import {
  StatusBadge,
  MonospaceId,
  DataTable,
  Column,
} from "@/components/design-system";
import { adminUserService, AdminUser } from "@/services/adminUserService";
import { PageHeader } from "@/components/business/BusinessUI";
import { useLanguage } from "@/contexts/LanguageContext";
import { resolveLocaleTag } from "@/lib/formatting";

export default function UserManagement() {
  const { language, t } = useLanguage();
  const localeTag = resolveLocaleTag(language);
  const [users, setUsers] = useState<AdminUser[]>([]);
  const [loading, setLoading] = useState(true);
  const [inviteOpen, setInviteOpen] = useState(false);
  const [email, setEmail] = useState("");
  const [password, setPassword] = useState("");
  const [role, setRole] = useState("OperationsManager");
  const [creating, setCreating] = useState(false);
  const [errorMessage, setErrorMessage] = useState<string | null>(null);

  const loadUsers = useLatestCallback(async () => {
    setLoading(true);
    const res = await adminUserService.getUsers();
    if (res.success && res.data) {
      setUsers(res.data);
    }
    if (!res.success) setErrorMessage(res.errors?.join(" ") || t("team.loadError"));
    setLoading(false);
  });

  useEffect(() => { void loadUsers(); }, [loadUsers]);

  async function handleCreateUser(e: React.FormEvent) {
    e.preventDefault();
    if (!email || !password) return;
    setCreating(true);
    setErrorMessage(null);

    const res = await adminUserService.createUser({ email, password, role });
    setCreating(false);

    if (res.success) {
      setInviteOpen(false);
      setEmail("");
      setPassword("");
      loadUsers();
    } else {
      setErrorMessage(res.errors?.[0] || t("team.addError"));
    }
  }

  async function handleToggleStatus(user: AdminUser) {
    const res = await adminUserService.toggleUserActive(user.id);
    if (res.success) {
      loadUsers();
    } else setErrorMessage(res.errors?.join(" ") || t("team.toggleError"));
  }

  const columns: Column<AdminUser>[] = [
    {
      key: "email",
      header: t("team.colMember"),
      sortable: true,
      render: (u) => (
        <div className="font-semibold text-foreground flex items-center gap-2">
          <div className="h-7 w-7 rounded-full bg-muted flex items-center justify-center text-muted-foreground shrink-0">
            <User className="h-3.5 w-3.5" />
          </div>
          <span>{u.email}</span>
        </div>
      ),
    },
    {
      key: "role",
      header: t("team.colRole"),
      align: "center",
      sortable: true,
      render: (u) => (
        <span className="font-mono text-xs font-semibold px-2 py-0.5 rounded bg-muted text-foreground">
          {u.role}
        </span>
      ),
    },
    {
      key: "isActive",
      header: t("common.status"),
      align: "center",
      sortable: true,
      render: (u) => (
        <StatusBadge status={u.isActive ? "Active" : "Disabled"} size="sm" />
      ),
    },
    {
      key: "createdAt",
      header: t("team.colJoined"),
      align: "right",
      sortable: true,
      render: (u) => (
        <span className="font-mono text-[11px] text-muted-foreground">
          {new Date(u.createdAt).toLocaleDateString(localeTag)}
        </span>
      ),
    },
    {
      key: "actions",
      header: t("common.actions"),
      align: "right",
      render: (u) => (
        <Button
          variant="outline"
          size="sm"
          onClick={() => handleToggleStatus(u)}
          className="h-7 px-2.5 text-xs font-medium border-border bg-card hover:bg-muted"
        >
          {u.isActive ? t("team.deactivate") : t("team.activate")}
        </Button>
      ),
    },
  ];

  return (
    <DashboardLayout>
      <div className="space-y-6">
        <PageHeader
          eyebrow={t("team.eyebrow")}
          title={t("team.title")}
          description={t("team.description")}
          actions={<>
            <Button
              variant="outline"
              onClick={loadUsers}
              disabled={loading}
            >
              <RefreshCw className={`h-4 w-4 mr-2 ${loading ? "animate-spin" : ""}`} />
              {t("common.refresh")}
            </Button>

            <Dialog open={inviteOpen} onOpenChange={setInviteOpen}>
              <DialogTrigger asChild>
                <Button>
                  <UserPlus className="h-4 w-4 mr-2" />
                  {t("team.addBtn")}
                </Button>
              </DialogTrigger>
              <DialogContent className="sm:max-w-[420px] bg-card border border-border text-xs rounded-xl p-6">
                <form onSubmit={handleCreateUser} className="space-y-4">
                  <DialogHeader className="space-y-1.5">
                    <DialogTitle className="text-base font-bold flex items-center gap-2">
                      <Shield className="h-4 w-4 text-emerald-700 dark:text-emerald-400" />
                      {t("team.addBtn")}
                    </DialogTitle>
                    <DialogDescription className="text-xs text-muted-foreground">
                      {t("team.addDesc")}
                    </DialogDescription>
                  </DialogHeader>

                  {errorMessage && (
                    <div role="alert" className="p-2.5 rounded-lg bg-red-500/10 border border-red-500/25 text-red-600 text-xs">
                      {errorMessage}
                    </div>
                  )}

                  <div className="space-y-1.5">
                    <Label htmlFor="team-email" className="text-xs font-medium text-foreground">{t("team.workEmail")}</Label>
                    <Input
                      id="team-email"
                      type="email"
                      value={email}
                      onChange={(e) => setEmail(e.target.value)}
                      placeholder="teammate@company.com"
                      required
                      className="h-9 text-xs"
                    />
                  </div>

                  <div className="space-y-1.5">
                    <Label htmlFor="team-password" className="text-xs font-medium text-foreground">{t("security.password")}</Label>
                    <Input
                      id="team-password"
                      type="password"
                      value={password}
                      onChange={(e) => setPassword(e.target.value)}
                      placeholder="••••••••••••"
                      minLength={12}
                      required
                      className="h-9 text-xs font-mono"
                    />
                    <p className="text-[11px] text-muted-foreground">{t("team.passwordHint")}</p>
                  </div>

                  <div className="space-y-1.5">
                    <Label htmlFor="team-role" className="text-xs font-medium text-foreground">{t("team.roleLabel")}</Label>
                    <Select value={role} onValueChange={setRole}>
                      <SelectTrigger id="team-role" className="h-9 text-xs">
                        <SelectValue placeholder={t("team.selectRole")} />
                      </SelectTrigger>
                      <SelectContent>
                        <SelectItem value="TenantAdmin">{t("team.roleAdmin")}</SelectItem>
                        <SelectItem value="OperationsManager">{t("team.roleManager")}</SelectItem>
                        <SelectItem value="ReadOnly">{t("team.roleReadOnly")}</SelectItem>

                      </SelectContent>
                    </Select>
                  </div>

                  <DialogFooter className="pt-3">
                    <Button type="submit" disabled={creating} className="w-full h-9 text-xs font-semibold rounded-md shadow-sm">
                      {creating ? t("team.adding") : t("team.addSubmit")}
                    </Button>
                  </DialogFooter>
                </form>
              </DialogContent>
            </Dialog>
          </>}
        />

        {errorMessage && <p role="alert" className="text-sm text-red-600">{errorMessage}</p>}
        {/* Users DataTable */}
        <DataTable
          data={users}
          columns={columns}
          keyExtractor={(u) => u.id}
          loading={loading}
          pageSize={15}
          emptyTitle={t("team.emptyTitle")}
          emptyDescription={t("team.emptyDesc")}
        />
      </div>
    </DashboardLayout>
  );
}
