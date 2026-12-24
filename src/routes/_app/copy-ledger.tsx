import { createFileRoute, redirect } from "@tanstack/react-router";

export const Route = createFileRoute("/_app/copy-ledger")({
  beforeLoad: () => {
    throw redirect({ to: "/ledgers", search: { view: "copy" }, replace: true });
  },
});
