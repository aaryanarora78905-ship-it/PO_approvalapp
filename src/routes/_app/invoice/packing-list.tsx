import { createFileRoute } from "@tanstack/react-router";
import { PackingListRulePage } from "@/components/invoice/InvoiceRuleForms";

export const Route = createFileRoute("/_app/invoice/packing-list")({
  head: () => ({ meta: [{ title: "Packing list — PO Portal" }] }),
  component: () => (
    <PackingListRulePage
      title="Packing list"
      blurb="Direct export and SEZ use this map. Mapping the packing list takes the kilograms off Despatch Godown."
    />
  ),
});
