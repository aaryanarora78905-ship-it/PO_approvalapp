import { createFileRoute, Link } from "@tanstack/react-router";
import {
  ArrowLeftRight,
  BookOpen,
  ChevronRight,
  CopyPlus,
  LayoutGrid,
  LineChart,
  Package,
} from "lucide-react";
import { CopyLedgerPanel } from "@/components/ledgers/CopyLedgerPanel";
import { useAuth } from "@/lib/auth-context";
import { canAccessGstBillReco } from "@/lib/feature-flags";
import { cn } from "@/lib/utils";

type LedgersView = "overview" | "copy";

type LedgersSearch = {
  view?: "copy";
};

export const Route = createFileRoute("/_app/ledgers")({
  head: () => ({ meta: [{ title: "Ledgers — PO Portal" }] }),
  validateSearch: (search: Record<string, unknown>): LedgersSearch =>
    search.view === "copy" ? { view: "copy" } : {},
  component: LedgersHubPage,
});

const VIEWS: { key: LedgersView; label: string; icon: typeof BookOpen }[] = [
  { key: "overview", label: "Overview", icon: LayoutGrid },
  { key: "copy", label: "Copy Ledger", icon: CopyPlus },
];

function LedgersHubPage() {
  const search = Route.useSearch();
  const navigate = Route.useNavigate();
  const view: LedgersView = search.view === "copy" ? "copy" : "overview";

  return (
    <div className="space-y-4 md:space-y-5">
      <div>
        <h1 className="text-2xl font-semibold tracking-tight md:text-3xl">Ledgers</h1>
        <p className="mt-1 text-sm text-muted-foreground">
          {view === "copy"
            ? "Copy ledgers from one company into others."
            : "View company P&L, ledger summaries, or reconcile two Excel ledgers."}
        </p>
      </div>

      <div className="-mx-4 overflow-x-auto px-4 md:mx-0 md:px-0">
        <div
          role="tablist"
          aria-label="Ledgers sections"
          className="inline-flex min-w-full gap-1 rounded-xl border border-border bg-muted/60 p-1 sm:min-w-0"
        >
          {VIEWS.map((item) => {
            const Icon = item.icon;
            const active = view === item.key;
            return (
              <button
                key={item.key}
                type="button"
                role="tab"
                aria-selected={active}
                onClick={() =>
                  void navigate({
                    search: item.key === "copy" ? { view: "copy" } : {},
                    replace: true,
                  })
                }
                className={cn(
                  "flex min-h-11 flex-1 shrink-0 items-center justify-center gap-2 whitespace-nowrap rounded-lg px-4 text-sm font-medium transition sm:flex-none sm:px-5",
                  active
                    ? "bg-card text-foreground shadow-sm ring-1 ring-border"
                    : "text-muted-foreground hover:bg-card/60 hover:text-foreground",
                )}
              >
                <Icon className={cn("h-4 w-4", active && "text-primary")} />
                {item.label}
              </button>
            );
          })}
        </div>
      </div>

      {view === "copy" ? <CopyLedgerPanel /> : <LedgersOverview />}
    </div>
  );
}

function LedgersOverview() {
  const { user } = useAuth();
  const showGstBillReco = canAccessGstBillReco(user?.username);
  return (
    <div className="grid gap-4 md:grid-cols-2">
      <HubCard
        to="/pnl"
        icon={LineChart}
        title="P&L Inputs"
        description="Maintain monthly stock, provision, and Common / HO inputs used by the result page."
      />
      <HubCard
        to="/pnl-result"
        icon={LineChart}
        title="P&L / EBITDA Result"
        description="Select company and month to generate the final P&L and EBITDA statement."
      />
      <HubCard
        to="/item-stock"
        icon={Package}
        title="Item Stock"
        description="Opening, purchase, sales, production, and consumption for one item, with the roll list when the item has rolls."
      />
      <HubCard
        to="/ledger-summary"
        icon={BookOpen}
        title="Ledger Summary"
        description="Filter by company, ledger, and date range to view voucher-wise ledger balances from ERP."
      />
      <HubCard
        to="/reconciliation"
        icon={ArrowLeftRight}
        title="Ledger Reconciliation"
        description="Upload two company Excel ledgers and match Bill No + Bill Date (with voucher-date fallback)."
      />
      {showGstBillReco && (
        <HubCard
          to="/gst-bill-reco"
          icon={ArrowLeftRight}
          title="GST Bill Reconciliation"
          description="Upload the monthly GSTR-2B file and match bill number, bill date, and GSTIN with the ERP GST summary."
        />
      )}
    </div>
  );
}

function HubCard({
  to,
  icon: Icon,
  title,
  description,
}: {
  to: string;
  icon: typeof BookOpen;
  title: string;
  description: string;
}) {
  return (
    <Link
      to={to}
      className="group rounded-xl border border-border bg-card p-5 shadow-sm transition hover:border-primary/40 hover:bg-secondary/30"
    >
      <div className="flex items-start justify-between gap-3">
        <div className="flex h-10 w-10 items-center justify-center rounded-lg bg-primary/10 text-primary">
          <Icon className="h-5 w-5" />
        </div>
        <ChevronRight className="h-5 w-5 text-muted-foreground transition group-hover:translate-x-0.5 group-hover:text-foreground" />
      </div>
      <h2 className="mt-4 text-lg font-semibold">{title}</h2>
      <p className="mt-1.5 text-sm leading-relaxed text-muted-foreground">{description}</p>
    </Link>
  );
}
