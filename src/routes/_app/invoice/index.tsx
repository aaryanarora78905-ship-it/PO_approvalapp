import { createFileRoute, Link } from "@tanstack/react-router";
import { ChevronRight, FileSearch } from "lucide-react";

export const Route = createFileRoute("/_app/invoice/")({
  head: () => ({ meta: [{ title: "Invoice — PO Portal" }] }),
  component: InvoiceHome,
});

const links = [
  { to: "/domestic-invoice", label: "Domestic invoice", note: "Full invoice. Mapping a packing list takes those kg off Despatch." },
  { to: "/invoice/export", label: "Export invoice", note: "Buyer, ports, shipping bill, then the packing list leaves Despatch." },
  { to: "/invoice/export-order", label: "Export against order", note: "Order lines. An update rewrites the packing list and Despatch." },
  { to: "/invoice/packing-list", label: "Packing list", note: "Direct export and SEZ. Invoice, vessel, container, then the list." },
  { to: "/invoice/challan", label: "Challan 5A", note: "Job worker outward. Does not touch Despatch." },
  { to: "/invoice/subsidiary", label: "Subsidiary challan", note: "Subsidiary buyer and processor. Separate from Challan 5A." },
  { to: "/invoice/fibc", label: "FIBC despatch", note: "Load bails, then move them from FIBC Bag Godown onto Despatch." },
  { to: "/invoice/small-bag", label: "Small bag despatch", note: "Party, order type, invoice, then the bails." },
] as const;

function InvoiceHome() {
  return (
    <div className="space-y-4 pb-24 md:pb-0">
      <div>
        <h1 className="text-2xl font-semibold tracking-tight">Invoice</h1>
        <p className="mt-1 max-w-2xl text-sm text-muted-foreground">
          Fabric stays on Despatch until the packing list is mapped. These screens apply that rule. Receipt warehouse is not part of this.
        </p>
      </div>
      <Link
        to="/sales-invoices"
        className="flex min-h-[72px] items-center gap-3 rounded-2xl border border-primary/40 bg-primary/5 p-4 shadow-soft hover:bg-primary/10 active:bg-primary/15"
      >
        <span className="flex h-11 w-11 shrink-0 items-center justify-center rounded-xl bg-primary text-primary-foreground">
          <FileSearch className="h-5 w-5" />
        </span>
        <span className="min-w-0 flex-1">
          <span className="block text-base font-semibold leading-snug">View Export / Domestic Invoices</span>
          <span className="mt-0.5 block text-sm text-muted-foreground">
            Search, view &amp; download PDF for Domestic and Export sales invoices
          </span>
        </span>
        <ChevronRight className="h-5 w-5 shrink-0 text-muted-foreground" />
      </Link>
      <ul className="grid gap-2 sm:grid-cols-2">
        {links.map((item) => (
          <li key={item.to}>
            <Link to={item.to} className="block min-h-[44px] rounded-xl border border-border bg-card p-4 hover:bg-muted/40">
              <div className="font-medium">{item.label}</div>
              <div className="mt-1 text-sm text-muted-foreground">{item.note}</div>
            </Link>
          </li>
        ))}
      </ul>
    </div>
  );
}
