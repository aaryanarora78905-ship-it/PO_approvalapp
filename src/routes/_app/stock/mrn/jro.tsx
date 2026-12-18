import { createFileRoute } from "@tanstack/react-router";
import { MrnEntryForm } from "@/components/stock/MrnEntryForm";

export const Route = createFileRoute("/_app/stock/mrn/jro")({
  head: () => ({ meta: [{ title: "Store Inwards Against Job Receipt Order" }] }),
  component: () => <MrnEntryForm kind="jro" />,
});
