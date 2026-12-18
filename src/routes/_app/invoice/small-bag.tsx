import { createFileRoute } from "@tanstack/react-router";
import { SmallBagDespatchForm } from "@/components/invoice/InvoiceRuleForms";

export const Route = createFileRoute("/_app/invoice/small-bag")({
  head: () => ({ meta: [{ title: "Small bag despatch" }] }),
  component: SmallBagDespatchForm,
});
