import { createFileRoute } from "@tanstack/react-router";
import { Cylinder, Grid3x3, Loader2, ScrollText } from "lucide-react";
import { LoomAllocationPage } from "@/routes/_app/loom-allocation";
import { LoomReportPage } from "@/routes/_app/loom-report";
import { PlantConsumptionPage } from "@/routes/_app/plant-consumption";
import { plantAccessDeniedMessage, usePlantAccess } from "@/lib/plant-access-api";
import { isTestApiBase } from "@/lib/api-config";
import { cn } from "@/lib/utils";

type PlantReportTab = "loom" | "allocation" | "tape";

type PlantReportsSearch = {
  tab?: PlantReportTab;
  plant?: string;
  date?: string;
  company?: string;
};

export const Route = createFileRoute("/_app/plant-reports")({
  head: () => ({ meta: [{ title: "Plant Report Entry — PO Portal" }] }),
  validateSearch: (search: Record<string, unknown>): PlantReportsSearch => ({
    // Cutting temporarily hidden — ignore ?tab=cutting
    tab: search.tab === "tape" ? "tape" : search.tab === "allocation" ? "allocation" : "loom",
    plant: typeof search.plant === "string" ? search.plant : undefined,
    date: typeof search.date === "string" ? search.date : undefined,
    company: typeof search.company === "string" ? search.company : undefined,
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
    key: "allocation",
    label: "Loom Allocation",
    short: "Allocation",
    hint: "ERP Allocation Master → Prod_LoomAlocationMaster",
    icon: Grid3x3,
  },
  {
    key: "tape",
    label: "Tape Plant Consumption",
    short: "Tape",
    hint: "ERP CrPlantConsumption → TapePlantConsumption",
    icon: Cylinder,
  },
];

function PlantReportsPage() {
  const search = Route.useSearch();
  const navigate = Route.useNavigate();
  const plantAccess = usePlantAccess();
  const access = plantAccess.data;

  const viewAll = access?.canViewAllUnits ?? false;
  const canLoom = (access?.canAccessLoomEntry ?? false) || viewAll;
  // Tape tab only when ERP right + Tape Plant on plantmaster (same as ERP dropdown).
  const canTape = access?.canAccessTapePlant ?? false;
  const canAllocation = access?.canAccessLoomAllocation ?? false;
  const canReports =
    (access?.canAccessPlantReports ?? false) || viewAll || canLoom || canTape || canAllocation;
  const readOnlyRegister =
    viewAll && !(access?.canAccessLoomEntry || canTape);
  const requested: PlantReportTab = search.tab ?? "loom";
  const allowed: Record<PlantReportTab, boolean> = { loom: canLoom, allocation: canAllocation, tape: canTape };
  const tab: PlantReportTab = allowed[requested]
    ? requested
    : (["loom", "allocation", "tape"] as const).find((k) => allowed[k]) ?? requested;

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

  const visibleTabs = TABS.filter((item) => allowed[item.key]);

  const title = tab === "tape" ? "Tape Plant Consumption" : tab === "allocation" ? "Loom Allocation Master" : "Loom Entry";

  return (
    <div className="space-y-5 md:space-y-6">
      <div className="space-y-1.5">
        <p className="text-[11px] font-semibold uppercase tracking-[0.18em] text-primary">Plant reports</p>
        <h1 className="text-xl font-semibold tracking-tight sm:text-2xl md:text-3xl">{title}</h1>
        <p className="max-w-3xl text-sm leading-relaxed text-muted-foreground">
          {tab === "allocation"
            ? "ERP Allocation Master — which formula, party and order each loom runs. Saves to Prod_LoomAlocationMaster."
            : viewAll
              ? readOnlyRegister
                ? "Production admin view — ERP register across units (read-only). Save still needs CrLoomEntry / CrPlantConsumption."
                : "Production admin view — ERP register across all units, plus entry for units you can save."
              : tab === "tape"
                ? "Tape plant consumption from ERP plantmaster allocation — saves to TapePlantConsumption with warehouse and stock journal."
                : isTestApiBase()
                  ? "Loom entry for units you can access — rolls save to MISLOOMProductionEntryNew and consume Loom WIP."
                  : "Loom entry for units you can access — rolls save to MISLOOMProductionEntryNew and consume the allocated bobbins."}
        </p>
      </div>

      <div
        className={cn(
          "grid",
          visibleTabs.length >= 3
            ? "grid-cols-3 gap-2 sm:gap-3"
            : visibleTabs.length === 2
              ? "grid-cols-1 gap-3 sm:grid-cols-2"
              : "grid-cols-1 gap-3",
        )}
      >
        {visibleTabs.map((item) => {
          const Icon = item.icon;
          const active = tab === item.key;
          const compact = visibleTabs.length >= 3;
          return (
            <button
              key={item.key}
              type="button"
              onClick={() => void navigate({ search: { tab: item.key }, replace: true })}
              className={cn(
                "flex rounded-xl border text-left transition",
                compact
                  ? "min-h-12 flex-col items-center justify-center gap-1 px-2 py-2 text-center sm:min-h-14 sm:flex-row sm:items-start sm:justify-start sm:gap-3 sm:px-4 sm:py-3 sm:text-left"
                  : "min-h-14 items-start gap-3 px-4 py-3",
                active
                  ? "border-primary bg-primary/10 text-foreground shadow-sm"
                  : "border-border bg-card text-muted-foreground hover:bg-secondary/40",
              )}
            >
              <Icon className={cn("h-4 w-4 shrink-0 sm:mt-0.5", active ? "text-primary" : "")} />
              <span className="min-w-0">
                <span className="block text-sm font-semibold text-foreground sm:hidden">{item.short}</span>
                <span className="hidden text-sm font-semibold text-foreground sm:block">{item.label}</span>
                <span className={cn("mt-0.5 text-[11px] leading-snug", compact ? "hidden sm:block" : "block")}>{item.hint}</span>
              </span>
            </button>
          );
        })}
      </div>

      {tab === "tape" ? (
        <PlantConsumptionPage embedded lockedPlant="Tape Plant" initialPlant={search.plant} initialDate={search.date} initialCompany={search.company} />
      ) : tab === "allocation" ? (
        <LoomAllocationPage embedded />
      ) : (
        <LoomReportPage embedded />
      )}
    </div>
  );
}
