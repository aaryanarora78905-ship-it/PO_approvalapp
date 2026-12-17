import { createFileRoute } from "@tanstack/react-router";
import { PackingListRulePage } from "@/components/invoice/InvoiceRuleForms";

export const Route = createFileRoute("/_app/invoice/subsidiary")({
  head: () => ({ meta: [{ title: "Subsidiary challan — PO Portal" }] }),
  component: () => (
    <PackingListRulePage
      title="Subsidiary challan"
      blurb="Subsidiary multi issue. Mapping the packing list takes those kilograms off Despatch."
    />
  ),
});
