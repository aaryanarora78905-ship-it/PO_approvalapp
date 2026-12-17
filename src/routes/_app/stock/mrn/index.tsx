import { Link, createFileRoute } from "@tanstack/react-router";
import { ChevronRight, FileInput, FileX, PackagePlus, ScrollText, Truck } from "lucide-react";

export const Route = createFileRoute("/_app/stock/mrn/")({
  head: () => ({ meta: [{ title: "MRN — PO Portal" }] }),
  component: MrnHubPage,
});

const ENTRIES = [
  { to: "/stock/mrn/pi-without-indent", title: "PI — multi PO without indent", icon: FileInput },
  { to: "/stock/mrn/multi-po-without-indent", title: "Multi PO without indent", icon: PackagePlus },
  { to: "/stock/mrn/multi-po", title: "Multi PO", icon: PackagePlus },
  { to: "/stock/mrn/multi-indent", title: "Multi indent", icon: ScrollText },
  { to: "/stock/mrn/without-po", title: "Without PO", icon: FileInput },
  { to: "/stock/mrn/roll-inward", title: "Roll inward (internal)", icon: Truck },
  { to: "/stock/mrn/cancel", title: "Cancel / lookup", icon: FileX },
] as const;

function MrnHubPage() {
  return (
    <div className="space-y-6">
      <div>
        <h1 className="text-2xl font-semibold tracking-tight md:text-3xl">MRN entry</h1>
        <p className="mt-1 max-w-2xl text-sm text-muted-foreground">
          All screens follow MRNGodown_Fixes. Search and open any saved inward; godown is from StoreInwardsPayment and
          MRNLineGodown. New save and roll boxes roll out per form next.
        </p>
      </div>
      <div className="grid gap-3 sm:grid-cols-2">
        {ENTRIES.map((entry) => {
          const Icon = entry.icon;
          return (
            <Link
              key={entry.to}
              to={entry.to}
              className="flex items-center gap-3 rounded-xl border border-border bg-card p-4 shadow-sm transition-colors hover:border-primary/40 hover:bg-muted/30"
            >
              <div className="flex h-10 w-10 items-center justify-center rounded-lg bg-primary/10 text-primary">
                <Icon className="h-5 w-5" />
              </div>
              <div className="min-w-0 flex-1">
                <p className="font-medium">{entry.title}</p>
                <p className="text-xs text-muted-foreground">View / search</p>
              </div>
              <ChevronRight className="h-5 w-5 shrink-0 text-muted-foreground" />
            </Link>
          );
        })}
      </div>
    </div>
  );
}