import { createFileRoute } from "@tanstack/react-router";
import { PackingListRulePage } from "@/components/invoice/InvoiceRuleForms";

export const Route = createFileRoute("/_app/invoice/export")({
  head: () => ({ meta: [{ title: "Export invoice — PO Portal" }] }),
  component: () => (
    <PackingListRulePage
      title="Export invoice"
      blurb="When the packing list is mapped on the export invoice, those kilograms leave Despatch. Removing the map puts them back. The roll card moves with the kilograms."
    />
  ),
});
