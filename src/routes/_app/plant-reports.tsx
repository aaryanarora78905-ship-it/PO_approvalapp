import { createFileRoute } from "@tanstack/react-router";
import { Loader2, Scissors, ScrollText } from "lucide-react";
import { CuttingReportPage } from "@/routes/_app/cutting-report";
import { LoomReportPage } from "@/routes/_app/loom-report";
import { plantAccessDeniedMessage, usePlantAccess } from "@/lib/plant-access-api";
import { cn } from "@/lib/utils";

type PlantReportTab = "loom" | "cutting";

type PlantReportsSearch = {
  tab?: PlantReportTab;
};

export const Route = createFileRoute("/_app/plant-reports")({
  head: () => ({ meta: [{ title: "Loom Entry / Cutting Entry — PO Portal" }] }),
  validateSearch: (search: Record<string, unknown>): PlantReportsSearch => ({
    tab: search.tab === "cutting" ? "cutting" : "loom",
  }),
  component: PlantReportsPage,
});

const TABS: { key: PlantReportTab; label: string; short: string; hint: string; icon: typeof ScrollText }[] = [
  {
    key: "loom",
    label: "Loom Entry",
    short: "Loom",
    hint: "ERP CrLoomEntry → MISLOOMProductionEntryNew",
    icon: ScrollText,
  },
  {
    key: "cutting",
    label: "Order Wise Cutting Entry",
    short: "Cutting",
    hint: "ERP DisRoll → CuttingEntry",
    icon: Scissors,
  },
];

function PlantReportsPage() {
  const search = Route.useSearch();
  const navigate = Route.useNavigate();
  const plantAccess = usePlantAccess();
  const access = plantAccess.data;

  const viewAll = access?.canViewAllUnits ?? false;
  const canLoom = (access?.canAccessLoomEntry ?? false) || viewAll;
  const canCutting = (access?.canAccessCuttingEntry ?? false) || viewAll;
  const canReports = (access?.canAccessPlantReports ?? false) || viewAll || canLoom || canCutting;
  const readOnlyRegister = viewAll && !(access?.canAccessLoomEntry || access?.canAccessCuttingEntry);
  const requested: PlantReportTab = search.tab === "cutting" ? "cutting" : "loom";
  const tab: PlantReportTab =
    requested === "cutting" && canCutting
      ? "cutting"
      : requested === "loom" && canLoom
        ? "loom"
        : canLoom
          ? "loom"
          : canCutting
            ? "cutting"
            : requested;

  if (plantAccess.isLoading) {
    return (
      <div className="flex items-center gap-2 py-16 text-sm text-muted-foreground">
        <Loader2 className="h-4 w-4 animate-spin" />
        Checking ERP plant rights…
      </div>
    );
  }

  if (!canReports) {
    return (
      <div className="space-y-2 rounded-xl border border-border bg-card p-6">
        <h1 className="text-xl font-semibold">Access denied</h1>
        <p className="text-sm text-muted-foreground">{plantAccessDeniedMessage(access, "reports")}</p>
      </div>
    );
  }

  const visibleTabs = TABS.filter(
    (item) => (item.key === "loom" && canLoom) || (item.key === "cutting" && canCutting),
  );

  return (
    <div className="space-y-4 md:space-y-5">
      <div>
        <p className="text-[11px] font-semibold uppercase tracking-[0.18em] text-primary">Plant reports</p>
        <h1 className="text-xl font-semibold tracking-tight sm:text-2xl md:text-3xl">
          {tab === "cutting" ? "Order Wise Cutting Entry" : "Loom Entry"}
        </h1>
        <p className="mt-1 max-w-3xl text-sm text-muted-foreground">
          {viewAll
            ? readOnlyRegister
              ? "Production admin view — ERP register across units (read-only). Save still needs CrLoomEntry / DisRoll."
              : "Production admin view — ERP register across all units, plus entry for units you can save."
            : tab === "cutting"
              ? "Order-wise cutting for units you can access — CuttingEntry plus stock journal / warehouse when FG codes are present."
              : "Loom entry for units you can access — rolls save to MISLOOMProductionEntryNew with bobbin consumption."}
        </p>
      </div>

      <div className="grid grid-cols-2 gap-2 sm:flex sm:flex-wrap">
        {visibleTabs.map((item) => {
          const Icon = item.icon;
          const active = tab === item.key;
          return (
            <button
              key={item.key}
              type="button"
              onClick={() => void navigate({ search: { tab: item.key }, replace: true })}
              className={cn(
                "flex min-h-12 items-start gap-2 rounded-xl border px-3 py-2.5 text-left transition sm:min-w-[12rem] sm:flex-1 sm:flex-none",
                active
                  ? "border-primary bg-primary/10 text-foreground"
                  : "border-border bg-card text-muted-foreground hover:bg-secondary/40",
              )}
            >
              <Icon className={cn("mt-0.5 h-4 w-4 shrink-0", active ? "text-primary" : "")} />
              <span className="min-w-0">
                <span className="block text-sm font-semibold text-foreground sm:hidden">{item.short}</span>
                <span className="hidden text-sm font-semibold text-foreground sm:block">{item.label}</span>
                <span className="mt-0.5 block text-[11px] leading-snug">{item.hint}</span>
              </span>
            </button>
          );
        })}
      </div>

      {tab === "cutting" ? <CuttingReportPage embedded /> : <LoomReportPage embedded />}
    </div>
  );
}
