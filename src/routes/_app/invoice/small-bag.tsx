import { createFileRoute } from "@tanstack/react-router";
import { BagDespatchPage } from "@/components/invoice/InvoiceRuleForms";

export const Route = createFileRoute("/_app/invoice/small-bag")({
  head: () => ({ meta: [{ title: "Small bag despatch — PO Portal" }] }),
  component: () => (
    <BagDespatchPage
      title="Small bag despatch"
      fromGodown="Small Bag Godown"
      blurb="The order's bag leaves Small Bag Godown and sits on Despatch. Small Bags WIP is not touched."
    />
  ),
});
