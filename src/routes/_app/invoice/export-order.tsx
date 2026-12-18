import { createFileRoute } from "@tanstack/react-router";
import { ExportInvoiceForm } from "@/components/invoice/InvoiceRuleForms";

export const Route = createFileRoute("/_app/invoice/export-order")({
  head: () => ({ meta: [{ title: "Export invoice against order" }] }),
  component: () => <ExportInvoiceForm againstOrder />,
});
