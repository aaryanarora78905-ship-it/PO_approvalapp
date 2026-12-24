import { createFileRoute } from "@tanstack/react-router";
import { SalesInvoiceViewerPanel } from "@/components/invoice/SalesInvoiceViewerPanel";

export const Route = createFileRoute("/_app/sales-invoices")({
  head: () => ({ meta: [{ title: "Export / Domestic Invoices — PO Portal" }] }),
  component: SalesInvoiceViewerPanel,
});
