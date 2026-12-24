import { createFileRoute } from "@tanstack/react-router";
import { Cylinder, Loader2, ScrollText } from "lucide-react";
import { LoomReportPage } from "@/routes/_app/loom-report";
import { PlantConsumptionPage } from "@/routes/_app/plant-consumption";
import { plantAccessDeniedMessage, usePlantAccess } from "@/lib/plant-access-api";
import { cn } from "@/lib/utils";

type PlantReportTab = "loom" | "tape";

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
    tab: search.tab === "tape" ? "tape" : "loom",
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
  const canReports =
    (access?.canAccessPlantReports ?? false) || viewAll || canLoom || canTape;
  const readOnlyRegister =
    viewAll && !(access?.canAccessLoomEntry || canTape);
  const requested: PlantReportTab = search.tab === "tape" ? "tape" : "loom";
  const tab: PlantReportTab =
    requested === "tape" && canTape
      ? "tape"
      : requested === "loom" && canLoom
        ? "loom"
        : canLoom
          ? "loom"
          : canTape
            ? "tape"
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
    (item) => (item.key === "loom" && canLoom) || (item.key === "tape" && canTape),
  );

  const title = tab === "tape" ? "Tape Plant Consumption" : "Loom Entry";

  return (
    <div className="space-y-5 md:space-y-6">
      <div className="space-y-1.5">
        <p className="text-[11px] font-semibold uppercase tracking-[0.18em] text-primary">Plant reports</p>
        <h1 className="text-xl font-semibold tracking-tight sm:text-2xl md:text-3xl">{title}</h1>
        <p className="max-w-3xl text-sm leading-relaxed text-muted-foreground">
          {viewAll
            ? readOnlyRegister
              ? "Production admin view — ERP register across units (read-only). Save still needs CrLoomEntry / CrPlantConsumption."
              : "Production admin view — ERP register across all units, plus entry for units you can save."
            : tab === "tape"
              ? "Tape plant consumption from ERP plantmaster allocation — saves to TapePlantConsumption with warehouse and stock journal."
              : "Loom entry for units you can access — rolls save to MISLOOMProductionEntryNew and consume Loom WIP."}
        </p>
      </div>

      <div className={cn("grid gap-3", visibleTabs.length >= 2 ? "grid-cols-1 sm:grid-cols-2" : "grid-cols-1")}>
        {visibleTabs.map((item) => {
          const Icon = item.icon;
          const active = tab === item.key;
          return (
            <button
              key={item.key}
              type="button"
              onClick={() => void navigate({ search: { tab: item.key }, replace: true })}
              className={cn(
                "flex min-h-14 items-start gap-3 rounded-xl border px-4 py-3 text-left transition",
                active
                  ? "border-primary bg-primary/10 text-foreground shadow-sm"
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

      {tab === "tape" ? (
        <PlantConsumptionPage embedded lockedPlant="Tape Plant" initialPlant={search.plant} initialDate={search.date} initialCompany={search.company} />
      ) : (
        <LoomReportPage embedded />
      )}
    </div>
  );
}
