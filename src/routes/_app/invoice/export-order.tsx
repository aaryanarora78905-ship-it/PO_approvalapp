import { createFileRoute } from "@tanstack/react-router";
import { PackingListRulePage } from "@/components/invoice/InvoiceRuleForms";

export const Route = createFileRoute("/_app/invoice/export-order")({
  head: () => ({ meta: [{ title: "Export invoice by order — PO Portal" }] }),
  component: () => (
    <PackingListRulePage
      title="Export invoice by order"
      blurb="Same Despatch rule as the export invoice. Updating the invoice also rewrites the packing-list map: the old list goes back on Despatch, then the new list comes off."
    />
  ),
});
