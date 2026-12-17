import { createFileRoute } from "@tanstack/react-router";
import { BagDespatchPage } from "@/components/invoice/InvoiceRuleForms";

export const Route = createFileRoute("/_app/invoice/fibc")({
  head: () => ({ meta: [{ title: "FIBC despatch — PO Portal" }] }),
  component: () => (
    <BagDespatchPage
      title="FIBC despatch"
      fromGodown="FIBC Bag Godown"
      blurb="The order's bag leaves FIBC Bag Godown and sits on Despatch. FIBC WIP is not touched."
    />
  ),
});
