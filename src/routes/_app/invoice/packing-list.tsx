import { createFileRoute } from "@tanstack/react-router";
import { PackingListForm } from "@/components/invoice/InvoiceRuleForms";

export const Route = createFileRoute("/_app/invoice/packing-list")({
  head: () => ({ meta: [{ title: "Packing list" }] }),
  component: PackingListForm,
});
