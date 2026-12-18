import { createFileRoute, Link } from "@tanstack/react-router";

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
    <div className="space-y-4">
      <div>
        <h1 className="text-2xl font-semibold tracking-tight">Invoice</h1>
        <p className="mt-1 max-w-2xl text-sm text-muted-foreground">
          Fabric stays on Despatch until the packing list is mapped. These screens apply that rule. Receipt warehouse is not part of this.
        </p>
      </div>
      <ul className="grid gap-2 sm:grid-cols-2">
        {links.map((item) => (
          <li key={item.to}>
            <Link to={item.to} className="block rounded-xl border border-border bg-card p-4 hover:bg-muted/40">
              <div className="font-medium">{item.label}</div>
              <div className="mt-1 text-sm text-muted-foreground">{item.note}</div>
            </Link>
          </li>
        ))}
      </ul>
    </div>
  );
}
