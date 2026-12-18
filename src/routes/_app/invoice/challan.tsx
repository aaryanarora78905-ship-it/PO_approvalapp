import { createFileRoute } from "@tanstack/react-router";
import { Challan5AForm } from "@/components/invoice/InvoiceRuleForms";

export const Route = createFileRoute("/_app/invoice/challan")({
  head: () => ({ meta: [{ title: "Challan 5A" }] }),
  component: Challan5AForm,
});
