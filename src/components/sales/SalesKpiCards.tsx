import type { SalesDashboardSummary } from "@/lib/sales-dashboard-types";
import {
  formatSalesCurrency,
  formatSalesQuantity,
  formatSalesRate,
} from "@/lib/sales-dashboard-api";
import {
  BarChart3,
  ChevronRight,
  PieChart as PieChartIcon,
  ShoppingCart,
  FileText,
  type LucideIcon,
} from "lucide-react";
import { cn } from "@/lib/utils";

interface SalesKpiCardsProps {
  summary: SalesDashboardSummary;
  isPurchase?: boolean;
  loading?: boolean;
  /** Makes the Total Sales / Purchase card a button (opens the company bifurcation). */
  onTotalClick?: () => void;
}

export function SalesKpiCards({ summary, isPurchase, loading, onTotalClick }: SalesKpiCardsProps) {
  const cards: {
    label: string;
    value: string;
    icon: LucideIcon;
    tone: string;
    bar: string;
    onClick?: () => void;
  }[] = [
    {
      label: isPurchase ? "Total Purchase" : "Total Sales",
      value: formatSalesCurrency(isPurchase ? summary.totalPurchase : summary.totalSales),
      icon: BarChart3,
      tone: "bg-primary/15 text-primary border-primary/25",
      bar: "bg-primary",
      onClick: onTotalClick,
    },
    {
      label: "Total Quantity",
      value: formatSalesQuantity(summary.totalQuantity),
      icon: ShoppingCart,
      tone: "bg-success/15 text-success border-success/25",
      bar: "bg-success",
    },
    {
      label: "Average Rate",
      value: formatSalesRate(summary.averageRate),
      icon: FileText,
      tone: "bg-warning/15 text-warning border-warning/25",
      bar: "bg-warning",
    },
  ];

  return (
    <div className="grid grid-cols-1 gap-2.5 sm:grid-cols-3 sm:gap-3 md:gap-4">
      {cards.map((card) => {
        const interactive = Boolean(card.onClick);
        const body = (
          <>
            <div className={cn("absolute inset-x-0 top-0 h-1.5", card.bar)} />
            <div className="flex items-start justify-between gap-2">
              <div
                className={cn(
                  "icon-3d mb-2 inline-flex h-8 w-8 items-center justify-center rounded-xl border sm:mb-3 sm:h-9 sm:w-9",
                  card.tone,
                )}
              >
                <card.icon className="h-3.5 w-3.5 sm:h-4 sm:w-4" aria-hidden />
              </div>
              {interactive && (
                <span className="inline-flex items-center gap-1 rounded-full border border-primary/25 bg-primary/10 px-2 py-0.5 text-[10px] font-medium text-primary transition-colors group-hover:bg-primary/20">
                  <PieChartIcon className="h-3 w-3" aria-hidden />
                  <span className="hidden min-[380px]:inline">Company split</span>
                  <ChevronRight
                    className="h-3 w-3 transition-transform group-hover:translate-x-0.5"
                    aria-hidden
                  />
                </span>
              )}
            </div>
            <div className="text-[11px] text-muted-foreground sm:text-xs">{card.label}</div>
            <div
              className={cn(
                "mt-1 text-base font-semibold tabular-nums leading-tight break-words sm:text-lg md:text-xl",
                loading && "animate-pulse text-muted-foreground",
              )}
            >
              {loading ? "…" : card.value}
            </div>
          </>
        );

        return interactive ? (
          <button
            key={card.label}
            type="button"
            onClick={card.onClick}
            aria-haspopup="dialog"
            aria-label={`${card.label}: ${card.value}. View group company bifurcation`}
            title="View group company bifurcation"
            className="card-3d group relative w-full cursor-pointer overflow-hidden rounded-2xl p-3 text-left transition-all hover:-translate-y-0.5 hover:shadow-lg hover:ring-2 hover:ring-primary/40 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-primary active:translate-y-0 sm:p-4"
          >
            {body}
          </button>
        ) : (
          <div key={card.label} className="card-3d overflow-hidden rounded-2xl p-3 sm:p-4">
            {body}
          </div>
        );
      })}
    </div>
  );
}
