import { createFileRoute } from "@tanstack/react-router";
import { ExportInvoiceForm } from "@/components/invoice/InvoiceRuleForms";

export const Route = createFileRoute("/_app/invoice/export")({
  head: () => ({ meta: [{ title: "Export invoice" }] }),
  component: () => <ExportInvoiceForm againstOrder={false} />,
});
