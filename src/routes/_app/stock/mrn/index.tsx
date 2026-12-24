import { Link, createFileRoute } from "@tanstack/react-router";
import { ChevronRight, FileInput, FileX, PackagePlus, ScrollText, Truck } from "lucide-react";

export const Route = createFileRoute("/_app/stock/mrn/")({
  head: () => ({ meta: [{ title: "MRN — PO Portal" }] }),
  component: MrnHubPage,
});

const ENTRIES = [
  { to: "/stock/mrn/multi-po", title: "Store Inwards with PO", note: "Approved PO lines", icon: PackagePlus },
  { to: "/stock/mrn/multi-po-without-indent", title: "Store Inwards with PO w/o Indent", note: "PO only, no indent", icon: PackagePlus },
  { to: "/stock/mrn/multi-indent", title: "Store Inwards with Indent", note: "Approved indent, then PO", icon: ScrollText },
  { to: "/stock/mrn/pi-without-indent", title: "Store Inwards with Purchase Invoice", note: "Purchase invoice lines", icon: FileInput },
  { to: "/stock/mrn/without-po", title: "Store Inwards without PO", note: "Typed lines or jobwork order", icon: FileInput },
  { to: "/stock/mrn/jobwork", title: "Store Inwards Against Jobwork", note: "Jobwork outward order", icon: PackagePlus },
  { to: "/stock/mrn/jro", title: "Store Inwards Against Job Receipt Order", note: "Job receipt order", icon: ScrollText },
  { to: "/stock/mrn/sales-return", title: "Store Inwards for Sales Return", note: "Sales invoice coming back", icon: FileInput },
  { to: "/stock/mrn/roll-inward", title: "Roll Inwards Internal", note: "Despatch rolls for an internal vendor", icon: Truck },
  { to: "/stock/mrn/bill-date", title: "Bill date change", note: "Change the date on a saved inward", icon: ScrollText },
  { to: "/stock/mrn/cancellation-request", title: "MRN Cancellation Request", note: "Ask to cancel a saved inward", icon: FileX },
  { to: "/stock/mrn/modification-request", title: "MRN Modification Request", note: "Ask to change a saved inward", icon: ScrollText },
  { to: "/stock/mrn/cancel", title: "Cancel MRN", note: "Reverse the kilograms", icon: FileX },
  { to: "/stock/mrn/send-to-ho", title: "Send MRN to HO", note: "Account head and send flag", icon: ScrollText },
] as const;

function MrnHubPage() {
  return (
    <div className="space-y-6">
      <div>
        <h1 className="text-2xl font-semibold tracking-tight md:text-3xl">MRN entry</h1>
        <p className="mt-1 max-w-2xl text-sm text-muted-foreground">
          Each screen is its own form from MM - Copy. The document it asks for is what makes it a different inward.
          Roll Material then follows the party: internal vendors tick despatch rolls, any other vendor types the rolls.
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
                <p className="text-xs text-muted-foreground">{entry.note}</p>
              </div>
              <ChevronRight className="h-5 w-5 shrink-0 text-muted-foreground" />
            </Link>
          );
        })}
      </div>
    </div>
  );
}