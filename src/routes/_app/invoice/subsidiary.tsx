import { createFileRoute } from "@tanstack/react-router";
import { SubsidiaryChallanForm } from "@/components/invoice/InvoiceRuleForms";

export const Route = createFileRoute("/_app/invoice/subsidiary")({
  head: () => ({ meta: [{ title: "Subsidiary challan" }] }),
  component: SubsidiaryChallanForm,
});
