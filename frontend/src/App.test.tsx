import { render, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, it, expect, vi } from "vitest";
import App from "./App";
import { SessionProvider } from "./auth/Session";

const companies = [
  { id: "a", name: "Įmonė A", roles: ["Owner"] },
  { id: "b", name: "Įmonė B", roles: ["Viewer"] },
];
function fixture(options: { expired?: boolean; rejectSave?: boolean } = {}) {
  const fetch = vi.fn(async (input: string, init?: RequestInit) => {
    const json = (value: unknown, status = 200) =>
      new Response(JSON.stringify(value), { status });
    if (input.endsWith("/auth/login"))
      return json({ accessToken: "test-token" });
    if (input.endsWith("/auth/me"))
      return options.expired
        ? new Response(null, { status: 401 })
        : json({
            id: "u",
            name: "Jonas Testas",
            email: "jonas@example.test",
            companies,
          });
    if (input.endsWith("/auth/logout"))
      return new Response(null, { status: 204 });
    if (input.endsWith("/dashboard"))
      return json({
        warehouses: input.includes("/a/") ? 2 : 8,
        batches: 3,
        draftProduction: 0,
        dispatchedShipments: 1,
        openIncidents: 0,
      });
    if (init?.method === "POST" && input.includes("/products"))
      return options.rejectSave
        ? json({ title: "SKU jau naudojamas." }, 409)
        : json({ id: "p" }, 201);
    if (input.includes("/products?"))
      return json({
        items: [
          {
            id: input.includes("/a/") ? "pa" : "pb",
            name: input.includes("/a/") ? "A produktas" : "B produktas",
            sku: "SKU-1",
            unit: "pcs",
            productType: "Component",
            status: "Active",
          },
        ],
        totalCount: 1,
        page: 1,
        pageSize: 10,
      });
    throw new Error(`Unexpected API request: ${input}`);
  });
  vi.stubGlobal("fetch", fetch);
  return fetch;
}
function start(authenticated = true) {
  if (authenticated)
    sessionStorage.setItem("supplytrace.session", "test-token");
  return render(
    <SessionProvider>
      <App />
    </SessionProvider>,
  );
}

describe("First frontend workflows", () => {
  it("signs in, loads real API shape and revokes session on logout", async () => {
    const fetch = fixture();
    const user = userEvent.setup();
    start(false);
    await user.type(screen.getByLabelText("El. paštas"), "jonas@example.test");
    await user.type(screen.getByLabelText("Slaptažodis"), "Password12345!");
    await user.click(screen.getByRole("button", { name: "Prisijungti" }));
    expect(await screen.findByText("Sveiki, Jonas")).toBeInTheDocument();
    await user.click(screen.getByRole("button", { name: "Atsijungti" }));
    expect(
      await screen.findByRole("button", { name: "Prisijungti" }),
    ).toBeInTheDocument();
    expect(sessionStorage.getItem("supplytrace.session")).toBeNull();
    expect(
      fetch.mock.calls.some(
        ([url, init]) =>
          url.endsWith("/auth/logout") && init?.method === "POST",
      ),
    ).toBe(true);
  });
  it("clears expired sessions instead of showing private content", async () => {
    fixture({ expired: true });
    start();
    expect(
      await screen.findByRole("button", { name: "Prisijungti" }),
    ).toBeInTheDocument();
    expect(sessionStorage.getItem("supplytrace.session")).toBeNull();
    expect(screen.queryByRole("navigation")).not.toBeInTheDocument();
  });
  it("switches tenant data and removes editing controls for Viewer", async () => {
    fixture();
    const user = userEvent.setup();
    start();
    await screen.findByText("Sveiki, Jonas");
    await user.click(screen.getByRole("button", { name: "Produktai" }));
    expect(
      await screen.findByText("A produktas", { selector: ".table-name" }),
    ).toBeInTheDocument();
    expect(
      screen.getByRole("button", { name: "Naujas produktas" }),
    ).toBeInTheDocument();
    await user.selectOptions(screen.getByLabelText("Aktyvi įmonė"), "b");
    await user.click(screen.getByRole("button", { name: "Produktai" }));
    expect(await screen.findByText("B produktas")).toBeInTheDocument();
    expect(screen.queryByText("A produktas")).not.toBeInTheDocument();
    expect(
      screen.queryByRole("button", { name: "Naujas produktas" }),
    ).not.toBeInTheDocument();
    expect(
      screen.queryByRole("button", { name: /Redaguoti/ }),
    ).not.toBeInTheDocument();
  });
  it("keeps entered product data when backend rejects a duplicate SKU", async () => {
    fixture({ rejectSave: true });
    const user = userEvent.setup();
    start();
    await screen.findByText("Sveiki, Jonas");
    await user.click(screen.getByRole("button", { name: "Produktai" }));
    await screen.findByText("A produktas", { selector: ".table-name" });
    await user.click(screen.getByRole("button", { name: "Naujas produktas" }));
    await user.type(screen.getByLabelText("Pavadinimas"), "Naujas komponentas");
    await user.type(screen.getByLabelText("SKU"), "SKU-1");
    await user.click(screen.getByRole("button", { name: "Išsaugoti" }));
    expect(await screen.findByRole("alert")).toHaveTextContent(
      "SKU jau naudojamas.",
    );
    expect(screen.getByLabelText("Pavadinimas")).toHaveValue(
      "Naujas komponentas",
    );
    await waitFor(() =>
      expect(screen.getByRole("button", { name: "Išsaugoti" })).toBeEnabled(),
    );
  });
});
