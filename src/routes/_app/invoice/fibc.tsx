import { createFileRoute } from "@tanstack/react-router";
import { FibcDespatchForm } from "@/components/invoice/FibcDespatchForm";

export const Route = createFileRoute("/_app/invoice/fibc")({
  head: () => ({ meta: [{ title: "FIBC despatch" }] }),
  component: FibcDespatchForm,
});
