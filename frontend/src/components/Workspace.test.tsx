import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { expect, it, vi } from "vitest";
import { EntityForm } from "./Workspace";
import { definitions } from "../features/operations";

it("submits actual multi-line decimal quantities and keeps values after rejection", async () => {
  const user = userEvent.setup();
  const submit = vi.fn().mockRejectedValue(new Error("Nepakanka atsargų."));
  render(
    <EntityForm
      fields={[{ key: "name", label: "Pavadinimas" }]}
      lines={{
        key: "lines",
        title: "Eilutės",
        fields: [{ key: "quantity", label: "Kiekis", type: "number" }],
      }}
      onSubmit={submit}
      onCancel={() => {}}
    />,
  );
  await user.type(screen.getByLabelText("Pavadinimas"), "Gamyba");
  await user.type(screen.getByLabelText("Eilutė 1: Kiekis"), "1.25");
  await user.click(screen.getByRole("button", { name: "+ Pridėti eilutę" }));
  await user.type(screen.getByLabelText("Eilutė 2: Kiekis"), "2.5");
  await user.click(screen.getByRole("button", { name: "Išsaugoti" }));
  expect(submit).toHaveBeenCalledWith({
    name: "Gamyba",
    lines: [{ quantity: 1.25 }, { quantity: 2.5 }],
  });
  expect(await screen.findByRole("alert")).toHaveTextContent(
    "Nepakanka atsargų.",
  );
  expect(screen.getByLabelText("Eilutė 1: Kiekis")).toHaveValue(1.25);
});
it("supports a union of roles instead of overwriting one role", async () => {
  const user = userEvent.setup();
  const submit = vi.fn().mockResolvedValue(undefined);
  render(
    <EntityForm
      fields={[
        {
          key: "roles",
          label: "Rolės",
          type: "roles",
          options: { Viewer: "Stebėtojas", QualityManager: "Kokybės vadovas" },
        },
      ]}
      onSubmit={submit}
      onCancel={() => {}}
    />,
  );
  await user.click(screen.getByLabelText("Rolės: Stebėtojas"));
  await user.click(screen.getByLabelText("Rolės: Kokybės vadovas"));
  await user.click(screen.getByRole("button", { name: "Išsaugoti" }));
  expect(submit).toHaveBeenCalledWith({ roles: ["Viewer", "QualityManager"] });
});
it("restricts operation forms and transitions to their role and state", () => {
  const viewer = definitions({ id: "c", name: "C", roles: ["Viewer"] });
  expect(viewer.receipts.fields).toBeUndefined();
  expect(viewer.production.actions).toBeUndefined();
  expect(viewer.shipments.fields).toBeUndefined();
  expect(viewer.recalls.actions).toBeUndefined();
  const logistic = definitions({
    id: "c",
    name: "C",
    roles: ["LogisticsWorker"],
  });
  expect(logistic.shipments.fields).toBeDefined();
  expect(logistic.production.fields).toBeUndefined();
  const deliver = logistic.shipments.actions!.find(
    (a) => a.label === "Patvirtinti pristatymą",
  )!;
  expect(deliver.show!({ status: "Draft" })).toBe(false);
  expect(deliver.show!({ status: "Dispatched" })).toBe(true);
  const owner = definitions({ id: "c", name: "C", roles: ["Owner"] });
  expect(owner.members.detail).toBe(false);
  expect(owner.members.actions![0].show!({ roles: ["Owner"] })).toBe(false);
});
