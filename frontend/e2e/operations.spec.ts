import { expect, test, type Page } from "@playwright/test";

test("real operational chain: receipt, BOM, production, transfer, shipment, quality, recall and CSV", async ({
  page,
}) => {
  test.setTimeout(180_000);
  await page.goto("/");
  const suffix = Date.now().toString(36);
  async function auth(path: string, body: unknown) {
    const response = await page.request.post("/api/v1" + path, { data: body });
    expect(response.ok(), `${path}: ${await response.text()}`).toBeTruthy();
    return response.json();
  }
  await auth("/auth/register", {
    email: `operations-${suffix}@example.test`,
    password: "OperationsPassword123!",
    name: "Operacijų Testas",
  });
  const token = (
    await auth("/auth/login", {
      email: `operations-${suffix}@example.test`,
      password: "OperationsPassword123!",
    })
  ).accessToken;
  async function api(path: string, body?: unknown) {
    const response = await page.request.fetch("/api/v1" + path, {
      method: body === undefined ? "GET" : "POST",
      headers: { Authorization: `Bearer ${token}` },
      data: body,
    });
    expect(response.ok(), `${path}: ${await response.text()}`).toBeTruthy();
    return response.status() === 204 ? null : response.json();
  }
  const company = await api("/companies", {
    name: `Operacijos ${suffix}`,
    email: `company-${suffix}@example.test`,
  });
  const c = `/companies/${company.id}`;
  const warehouse = await api(c + "/warehouses", {
    name: "Pagrindinis sandėlis",
    address: "Vilnius",
  });
  const warehouse2 = await api(c + "/warehouses", {
    name: "Antras sandėlis",
    address: "Kaunas",
  });
  const raw = await api(c + "/products", {
    sku: "RAW",
    name: "Žaliava",
    productType: "RawMaterial",
    unit: "pcs",
  });
  const product = await api(c + "/products", {
    sku: "FIN",
    name: "Gaminys",
    productType: "FinishedProduct",
    unit: "pcs",
  });
  const supplier = await api(c + "/external-partners", {
    name: "Tiekėjas",
    partnerType: "Supplier",
  });
  const customer = await api(c + "/external-partners", {
    name: "Klientas",
    partnerType: "Customer",
  });
  await page.evaluate(
    (t) => sessionStorage.setItem("supplytrace.session", t),
    token,
  );
  await page.reload();
  await expect(
    page.getByRole("heading", { name: "Sveiki, Operacijų" }),
  ).toBeVisible();
  const errors: string[] = [];
  page.on("pageerror", (e) => errors.push(e.message));
  const nav = async (name: string) => {
    await page
      .getByRole("navigation")
      .getByRole("button", { name, exact: true })
      .click();
  };
  const close = async () => {
    while (await page.getByRole("dialog").count())
      await page
        .getByRole("dialog")
        .last()
        .getByRole("button", { name: "Uždaryti", exact: true })
        .click();
  };
  const action = async (name: string) => {
    await page
      .getByRole("dialog")
      .last()
      .getByRole("button", { name, exact: true })
      .click();
    await page
      .getByRole("dialog")
      .last()
      .getByRole("button", { name, exact: true })
      .click();
  };
  await nav("Prekių gavimai");
  await page.getByRole("button", { name: "Naujas gavimas" }).click();
  await page
    .getByRole("dialog")
    .last()
    .getByLabel("Sandėlis", { exact: true })
    .selectOption(warehouse.id);
  await page
    .getByRole("dialog")
    .last()
    .getByLabel("Tiekėjas", { exact: true })
    .selectOption(supplier.id);
  await page
    .getByRole("dialog")
    .last()
    .getByLabel("Eilutė 1: Produktas", { exact: true })
    .selectOption(raw.id);
  await page
    .getByRole("dialog")
    .last()
    .getByLabel("Eilutė 1: Vidinis partijos kodas", { exact: true })
    .fill("RAW-UI");
  await page
    .getByRole("dialog")
    .last()
    .getByLabel("Eilutė 1: Tiekėjo partijos kodas", { exact: true })
    .fill("SUP-UI");
  await page
    .getByRole("dialog")
    .last()
    .getByLabel("Eilutė 1: Kiekis", { exact: true })
    .fill("100");
  await page
    .getByRole("dialog")
    .getByRole("button", { name: "Sukurti", exact: true })
    .click();
  await action("Patvirtinti gavimą");
  await expect(
    page.getByRole("dialog").last().getByText("Patvirtintas", { exact: true }),
  ).toBeVisible();
  await close();
  const receipt = (await api(c + "/goods-receipts")).items[0];
  const receiptDetail = await api(c + "/goods-receipts/" + receipt.id);
  const batchId = receiptDetail.lines[0].batchId;
  await nav("BOM specifikacijos");
  await page
    .getByLabel("BOM gaminys", { exact: true })
    .selectOption(product.id);
  await page.getByRole("button", { name: "Nauja BOM versija" }).click();
  await page
    .getByRole("dialog")
    .last()
    .getByLabel("Eilutė 1: Komponentas", { exact: true })
    .selectOption(raw.id);
  await page
    .getByRole("dialog")
    .last()
    .getByLabel("Eilutė 1: Kiekis vienam gaminiui", { exact: true })
    .fill("2");
  await page
    .getByRole("dialog")
    .getByRole("button", { name: "Sukurti", exact: true })
    .click();
  await close();
  const bom = (await api(`${c}/products/${product.id}/bom-versions`)).items[0];
  await nav("Gamyba");
  await page.getByRole("button", { name: "Naujas užsakymas" }).click();
  await page
    .getByRole("dialog")
    .last()
    .getByLabel("Produktas", { exact: true })
    .selectOption(product.id);
  await page
    .getByRole("dialog")
    .last()
    .getByLabel("BOM versija", { exact: true })
    .selectOption(bom.id);
  await page
    .getByRole("dialog")
    .last()
    .getByLabel("Kiekis", { exact: true })
    .fill("10");
  await page
    .getByRole("dialog")
    .getByRole("button", { name: "Sukurti", exact: true })
    .click();
  await page
    .getByRole("button", { name: "Užbaigti gamybą", exact: true })
    .click();
  await page
    .getByRole("dialog")
    .last()
    .getByLabel("Produkcijos sandėlis", { exact: true })
    .selectOption(warehouse.id);
  await page
    .getByRole("dialog")
    .last()
    .getByLabel("Naujos partijos kodas", { exact: true })
    .fill("FIN-UI");
  await page
    .getByRole("dialog")
    .last()
    .getByLabel("Eilutė 1: Sandėlis", { exact: true })
    .selectOption(warehouse.id);
  await page
    .getByRole("dialog")
    .last()
    .getByLabel("Eilutė 1: Partija", { exact: true })
    .selectOption(batchId);
  await page
    .getByRole("dialog")
    .last()
    .getByLabel("Eilutė 1: Kiekis", { exact: true })
    .fill("20");
  await page
    .getByRole("dialog")
    .last()
    .getByRole("button", { name: "Užbaigti gamybą", exact: true })
    .click();
  await expect(
    page.getByRole("dialog").last().getByText("Užbaigtas", { exact: true }),
  ).toBeVisible();
  await close();
  const output = (await api(c + "/batches?search=FIN-UI")).items[0];
  await nav("Pervežimai");
  await page.getByRole("button", { name: "Naujas pervežimas" }).click();
  await page
    .getByRole("dialog")
    .last()
    .getByLabel("Iš sandėlio", { exact: true })
    .selectOption(warehouse.id);
  await page
    .getByRole("dialog")
    .last()
    .getByLabel("Į sandėlį", { exact: true })
    .selectOption(warehouse2.id);
  await page
    .getByRole("dialog")
    .last()
    .getByLabel("Partija", { exact: true })
    .selectOption(batchId);
  await page
    .getByRole("dialog")
    .last()
    .getByLabel("Kiekis", { exact: true })
    .fill("2");
  await page
    .getByRole("dialog")
    .getByRole("button", { name: "Sukurti", exact: true })
    .click();
  await action("Patvirtinti pervežimą");
  await close();
  await nav("Siuntos");
  await page.getByRole("button", { name: "Nauja siunta" }).click();
  await page
    .getByRole("dialog")
    .last()
    .getByLabel("Sandėlis", { exact: true })
    .selectOption(warehouse.id);
  await page
    .getByRole("dialog")
    .last()
    .getByLabel("Gavėjas", { exact: true })
    .selectOption(customer.id);
  await page
    .getByRole("dialog")
    .last()
    .getByLabel("Eilutė 1: Partija", { exact: true })
    .selectOption(output.id);
  await page
    .getByRole("dialog")
    .last()
    .getByLabel("Eilutė 1: Kiekis", { exact: true })
    .fill("3");
  await page
    .getByRole("dialog")
    .getByRole("button", { name: "Sukurti", exact: true })
    .click();
  await action("Išsiųsti siuntą");
  await action("Patvirtinti pristatymą");
  await close();
  await nav("Incidentai");
  await page.getByRole("button", { name: "Naujas incidentas" }).click();
  await page
    .getByRole("dialog")
    .last()
    .getByLabel("Partija", { exact: true })
    .selectOption(batchId);
  await page
    .getByRole("dialog")
    .last()
    .getByLabel("Priežastis", { exact: true })
    .fill("UI kokybės patikra");
  await page
    .getByRole("dialog")
    .getByRole("button", { name: "Sukurti", exact: true })
    .click();
  await close();
  await nav("Atsekamumas");
  await page
    .getByLabel("Analizės partija", { exact: true })
    .selectOption(batchId);
  await page.getByRole("button", { name: "Analizuoti partiją" }).click();
  await expect(
    page.getByRole("img", { name: "Partijų ryšiai nuo įvesties iki gaminio" }),
  ).toBeVisible();
  await page.getByRole("button", { name: "Blokuoti partijos poveikį" }).click();
  await page
    .getByRole("dialog")
    .getByRole("button", { name: "Blokuoti atsargas" })
    .click();
  await expect(
    page.getByRole("img", { name: "Partijų ryšiai nuo įvesties iki gaminio" }),
  ).toBeVisible();
  await page.screenshot({
    path: "test-results/trace-desktop.png",
    fullPage: true,
  });
  await nav("Atšaukimai");
  await page.getByRole("button", { name: "Naujas atšaukimas" }).click();
  await page
    .getByRole("dialog")
    .last()
    .getByLabel("Partija", { exact: true })
    .selectOption(batchId);
  await page
    .getByRole("dialog")
    .last()
    .getByLabel("Priežastis", { exact: true })
    .fill("UI atšaukimo patikra");
  await page
    .getByRole("dialog")
    .getByRole("button", { name: "Sukurti", exact: true })
    .click();
  await page.getByRole("button", { name: "Pridėti užduotį" }).click();
  await page
    .getByRole("dialog")
    .last()
    .getByLabel("Užduoties tipas", { exact: true })
    .selectOption("InspectBatch");
  await page
    .getByRole("dialog")
    .last()
    .getByLabel("Užduoties pastabos", { exact: true })
    .fill("Patikrinti partiją");
  await page
    .getByRole("dialog")
    .last()
    .getByRole("button", { name: "Pridėti atšaukimo užduotį" })
    .click();
  await page.getByRole("button", { name: "Keisti užduotį" }).click();
  await page
    .getByRole("dialog")
    .last()
    .getByLabel("Užduoties būsena", { exact: true })
    .selectOption("Completed");
  await page
    .getByRole("dialog")
    .last()
    .getByRole("button", { name: "Atnaujinti užduotį" })
    .click();
  await action("Išspręsti atšaukimą");
  await close();
  await nav("Incidentai");
  await page
    .getByRole("button", { name: /Peržiūrėti/ })
    .first()
    .click();
  await page
    .getByRole("button", { name: "Uždaryti incidentą", exact: true })
    .click();
  await page
    .getByRole("dialog")
    .last()
    .getByLabel("Pastabos", { exact: true })
    .fill("Patikrinta");
  await page
    .getByRole("dialog")
    .last()
    .getByRole("button", { name: "Uždaryti incidentą", exact: true })
    .click();
  await close();
  await nav("Partijos");
  await page
    .getByRole("button", { name: /Peržiūrėti/ })
    .first()
    .click();
  await page
    .getByRole("button", { name: "Atblokuoti po patikros", exact: true })
    .click();
  await page
    .getByRole("dialog")
    .last()
    .getByLabel("Pastabos", { exact: true })
    .fill("Patikra baigta");
  await page
    .getByRole("dialog")
    .last()
    .getByRole("button", { name: "Atblokuoti po patikros", exact: true })
    .click();
  await close();
  await nav("Analitika");
  await expect(
    page.getByRole("heading", { name: "Analitinis skydelis" }),
  ).toBeVisible();
  const download = page.waitForEvent("download");
  await page.getByRole("button", { name: "Atsisiųsti CSV" }).click();
  expect((await download).suggestedFilename()).toBe(
    "supplytrace-dashboard.csv",
  );
  await page.getByRole("button", { name: "Įvykių perdavimas" }).click();
  await expect(
    page.getByRole("heading", { name: "Įvykių perdavimo būsena" }),
  ).toBeVisible();
  await expect(
    page.getByRole("heading", { name: "Nepristatyti įvykiai" }),
  ).toBeVisible();
  await expect(page.getByRole("alert")).toHaveCount(0);
  for (const name of [
    "Likučiai",
    "Judėjimai",
    "Komanda",
    "Kvietimai",
    "Partnerystės",
    "Perdavimo ryšiai",
    "Pranešimai",
    "Auditas",
    "Nustatymai",
  ]) {
    await nav(name);
    await expect(page.getByRole("alert")).toHaveCount(0);
  }
  await page.setViewportSize({ width: 390, height: 844 });
  await nav("Analitika");
  await expect(
    page.getByRole("heading", { name: "Analitinis skydelis" }),
  ).toBeVisible();
  expect(
    await page.evaluate(
      () => document.documentElement.scrollWidth <= window.innerWidth,
    ),
  ).toBe(true);
  await page.screenshot({
    path: "test-results/analytics-mobile.png",
    fullPage: true,
  });
  expect(errors).toEqual([]);
});
