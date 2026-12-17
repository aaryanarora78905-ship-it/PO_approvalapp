import { createFileRoute } from "@tanstack/react-router";
import { PackingListRulePage } from "@/components/invoice/InvoiceRuleForms";

export const Route = createFileRoute("/_app/invoice/challan")({
  head: () => ({ meta: [{ title: "Challan 5A — PO Portal" }] }),
  component: () => (
    <PackingListRulePage
      title="Challan 5A"
      blurb="Job-work outward. Mapping the packing list on the challan takes those kilograms off Despatch."
    />
  ),
});
