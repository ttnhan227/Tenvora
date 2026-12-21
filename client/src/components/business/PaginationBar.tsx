import { ChevronLeft, ChevronRight } from "lucide-react";
import { Button } from "@/components/ui/button";
import { useLanguage } from "@/contexts/LanguageContext";

interface PaginationBarProps {
  page?: number;
  currentPage?: number;
  totalPages?: number;
  totalCount?: number;
  totalItems?: number;
  pageSize: number;
  onPageChange: (newPage: number) => void;
  itemName?: string;
}

export function PaginationBar({
  page,
  currentPage,
  totalPages,
  totalCount,
  totalItems,
  pageSize,
  onPageChange,
  itemName,
}: PaginationBarProps) {
  const { t } = useLanguage();

  const activePage = page ?? currentPage ?? 1;
  const count = totalCount ?? totalItems ?? 0;
  const pages = totalPages ?? Math.max(1, Math.ceil(count / pageSize));
  const resolvedItem = itemName ?? t("pagination.items");

  if (pages <= 1 && count <= pageSize) {
    return (
      <div className="flex items-center justify-between text-xs text-muted-foreground px-2 py-3 border-t">
        <span>
          {t("pagination.total", { count, item: resolvedItem })}
        </span>
      </div>
    );
  }

  const startIdx = count === 0 ? 0 : (activePage - 1) * pageSize + 1;
  const endIdx = Math.min(activePage * pageSize, count);

  return (
    <div className="flex items-center justify-between flex-wrap gap-3 text-xs text-muted-foreground px-2 py-3 border-t">
      <div>
        <span>
          {t("pagination.showingPrefix")} <strong>{startIdx}</strong> - <strong>{endIdx}</strong> {t("pagination.of")} <strong>{count}</strong> {resolvedItem}
        </span>
      </div>

      <div className="flex items-center gap-2">
        <Button
          size="sm"
          variant="outline"
          disabled={activePage <= 1}
          onClick={() => onPageChange(activePage - 1)}
          className="h-8 gap-1 px-2.5 text-xs"
        >
          <ChevronLeft className="h-3.5 w-3.5" />
          <span>{t("pagination.prev")}</span>
        </Button>

        <span className="font-medium text-foreground px-2">
          {activePage} / {pages}
        </span>

        <Button
          size="sm"
          variant="outline"
          disabled={activePage >= pages}
          onClick={() => onPageChange(activePage + 1)}
          className="h-8 gap-1 px-2.5 text-xs"
        >
          <span>{t("common.next")}</span>
          <ChevronRight className="h-3.5 w-3.5" />
        </Button>
      </div>
    </div>
  );
}
