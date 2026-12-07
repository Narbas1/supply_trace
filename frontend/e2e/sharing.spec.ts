import { expect, test } from "@playwright/test";

test("real invitations, combined roles, partner consent, shared line and revocation", async ({
  page,
  browser,
}) => {
  test.setTimeout(180_000);
  await page.goto("/");
  const suffix = Date.now().toString(36);
  async function auth(path: string, body: unknown) {
    const r = await page.request.post("/api/v1" + path, { data: body });
    expect(r.ok(), await r.text()).toBeTruthy();
    return r.json();
  }
  const email = `sharing-${suffix}@example.test`;
  await auth("/auth/register", {
    email,
    password: "SharingPassword123!",
    name: "Partnerių Testas",
  });
  const token = (
    await auth("/auth/login", { email, password: "SharingPassword123!" })
  ).accessToken;
  async function api(path: string, body?: unknown) {
    const r = await page.request.fetch("/api/v1" + path, {
      method: body === undefined ? "GET" : "POST",
      headers: { Authorization: `Bearer ${token}` },
      data: body,
    });
    expect(r.ok(), `${path}: ${await r.text()}`).toBeTruthy();
    return r.json();
  }
  const a = await api("/companies", { name: `Partneris A ${suffix}`, email });
  const b = await api("/companies", { name: `Partneris B ${suffix}`, email });
  const ca = `/companies/${a.id}`;
  const cb = `/companies/${b.id}`;
  const wa = await api(ca + "/warehouses", {
    name: "A sandėlis",
    address: "Vilnius",
  });
  const wb = await api(cb + "/warehouses", {
    name: "B sandėlis",
    address: "Kaunas",
  });
  const pa = await api(ca + "/products", {
    sku: "P",
    name: "A prekė",
    productType: "RawMaterial",
    unit: "pcs",
  });
  const pb = await api(cb + "/products", {
    sku: "P",
    name: "B prekė",
    productType: "RawMaterial",
    unit: "pcs",
  });
  const sa = await api(ca + "/external-partners", {
    name: "A tiekėjas",
    partnerType: "Both",
  });
  const sb = await api(cb + "/external-partners", {
    name: "B tiekėjas",
    partnerType: "Both",
  });
  const ra = await api(ca + "/goods-receipts", {
    warehouseId: wa.id,
    supplierId: sa.id,
    receivedAt: new Date().toISOString(),
    lines: [
      {
        productId: pa.id,
        batchCode: "A-BATCH",
        sourceBatchCode: "SOURCE",
        quantity: 10,
      },
    ],
  });
  const rca = await api(ca + "/goods-receipts/" + ra.id + "/confirm", {});
  const rb = await api(cb + "/goods-receipts", {
    warehouseId: wb.id,
    supplierId: sb.id,
    receivedAt: new Date().toISOString(),
    lines: [
      {
        productId: pb.id,
        batchCode: "B-BATCH",
        sourceBatchCode: "A-BATCH",
        quantity: 4,
      },
    ],
  });
  const rcb = await api(cb + "/goods-receipts/" + rb.id + "/confirm", {});
  const shipment = await api(ca + "/shipments", {
    warehouseId: wa.id,
    recipientId: sa.id,
    lines: [{ batchId: rca.lines[0].batchId, quantity: 4 }],
  });
  await api(ca + "/shipments/" + shipment.id + "/dispatch", {});
  const memberEmail = `member-${suffix}@example.test`;
  await auth("/auth/register", {
    email: memberEmail,
    password: "MemberPassword123!",
    name: "Komandos Narys",
  });
  const memberToken = (
    await auth("/auth/login", {
      email: memberEmail,
      password: "MemberPassword123!",
    })
  ).accessToken;
  await page.evaluate(
    (t) => sessionStorage.setItem("supplytrace.session", t),
    token,
  );
  await page.reload();
  await page.getByLabel("Aktyvi įmonė").selectOption(a.id);
  const nav = async (name: string) =>
    page
      .getByRole("navigation")
      .getByRole("button", { name, exact: true })
      .click();
  const close = async () => {
    while (await page.getByRole("dialog").count())
      await page
        .getByRole("dialog")
        .last()
        .getByRole("button", { name: "Uždaryti", exact: true })
        .click();
  };
  await nav("Kvietimai");
  await page.getByRole("button", { name: "Pakviesti narį" }).click();
  await page
    .getByRole("dialog")
    .getByLabel("El. paštas", { exact: true })
    .fill(memberEmail);
  await page.getByLabel("Rolės: Stebėtojas").check();
  await page
    .getByRole("dialog")
    .getByRole("button", { name: "Sukurti", exact: true })
    .click();
  const invite = await page
    .getByRole("textbox", { name: "Kvietimo kodas", exact: true })
    .inputValue();
  expect(invite.length).toBeGreaterThan(30);
  await close();
  const context = await browser.newContext();
  await context.addInitScript(
    (t) => sessionStorage.setItem("supplytrace.session", t),
    memberToken,
  );
  const memberPage = await context.newPage();
  await memberPage.goto("http://localhost:5173");
  await memberPage
    .getByRole("button", { name: "Priimti kvietimą", exact: true })
    .click();
  await memberPage.getByLabel("Kvietimo kodas", { exact: true }).fill(invite);
  await memberPage
    .getByRole("dialog")
    .getByRole("button", { name: "Priimti kvietimą", exact: true })
    .click();
  await expect(
    memberPage.getByRole("dialog").getByRole("status"),
  ).toContainText("Kvietimas priimtas");
  await memberPage.getByRole("button", { name: "Tęsti", exact: true }).click();
  await expect(
    memberPage.getByRole("heading", { name: "Sveiki, Komandos" }),
  ).toBeVisible();
  await memberPage
    .getByRole("navigation")
    .getByRole("button", { name: "Produktai", exact: true })
    .click();
  await expect(
    memberPage.getByRole("button", { name: "Naujas produktas" }),
  ).toHaveCount(0);
  await nav("Komanda");
  const memberRow = page.getByRole("row").filter({ hasText: memberEmail });
  await memberRow.getByRole("button", { name: /Peržiūrėti/ }).click();
  await page.getByRole("button", { name: "Keisti roles", exact: true }).click();
  await page.getByLabel("Rolės: Kokybės vadovas").check();
  await page
    .getByRole("dialog")
    .last()
    .getByRole("button", { name: "Keisti roles", exact: true })
    .click();
  await expect(memberRow).toContainText("Kokybės vadovas");
  await nav("Partnerystės");
  await page.getByRole("button", { name: "Pakviesti įmonę" }).click();
  await page.getByLabel("Partnerio įmonės ID", { exact: true }).fill(b.id);
  await page
    .getByRole("dialog")
    .getByRole("button", { name: "Sukurti", exact: true })
    .click();
  await expect
    .poll(async () => (await api(ca + "/partners/requests")).items.length)
    .toBe(1);
  const partnership = (await api(ca + "/partners/requests")).items[0];
  await page.getByLabel("Aktyvi įmonė").selectOption(b.id);
  await nav("Partnerystės");
  await page
    .getByRole("button", { name: /Peržiūrėti/ })
    .first()
    .click();
  await page
    .getByRole("button", { name: "Patvirtinti partnerystę", exact: true })
    .click();
  await page
    .getByRole("dialog")
    .last()
    .getByRole("button", { name: "Patvirtinti partnerystę", exact: true })
    .click();
  await expect(
    page.getByRole("row").filter({ hasText: partnership.id }),
  ).toContainText("Patvirtinta");
  await page.getByLabel("Aktyvi įmonė").selectOption(a.id);
  await nav("Perdavimo ryšiai");
  await page.getByRole("button", { name: "Pasiūlyti perdavimo ryšį" }).click();
  await page
    .getByLabel("Partnerystė", { exact: true })
    .selectOption(partnership.id);
  await page
    .getByLabel("Jūsų siunta", { exact: true })
    .selectOption(shipment.id);
  await page
    .getByLabel("Jūsų siuntos eilutė", { exact: true })
    .selectOption(shipment.lines[0].id);
  await page
    .getByLabel("Partnerio priėmimo eilutės ID", { exact: true })
    .fill(rcb.lines[0].id);
  const response = page.waitForResponse(
    (r) =>
      r.url().endsWith("/transfers/links") && r.request().method() === "POST",
  );
  await page
    .getByRole("dialog")
    .getByRole("button", { name: "Pasiūlyti ryšį" })
    .click();
  const link = await (await response).json();
  await expect(
    page.getByRole("heading", { name: "Perdavimo ryšys", exact: true }),
  ).toBeVisible();
  await page.getByLabel("Aktyvi įmonė").selectOption(b.id);
  await nav("Perdavimo ryšiai");
  await page.getByLabel("Ryšio ID", { exact: true }).fill(link.id);
  await page
    .getByRole("button", { name: "Peržiūrėti ryšį", exact: true })
    .click();
  await page
    .getByRole("button", { name: "Patvirtinti ryšį", exact: true })
    .click();
  await expect(page.getByText("Patvirtintas", { exact: true })).toBeVisible();
  await api(ca + "/quality-incidents", {
    batchId: rca.lines[0].batchId,
    reason: "Bendrinamas kokybės perspėjimas",
  });
  await nav("Pranešimai");
  await page
    .getByRole("button", { name: /Peržiūrėti/ })
    .first()
    .click();
  await page
    .getByRole("button", { name: "Pažymėti perskaitytu", exact: true })
    .click();
  await page
    .getByRole("dialog")
    .last()
    .getByRole("button", { name: "Pažymėti perskaitytu", exact: true })
    .click();
  await expect(
    page.getByRole("cell", { name: "Taip", exact: true }).first(),
  ).toBeVisible();
  await nav("Partnerystės");
  await page
    .getByRole("button", { name: /Peržiūrėti/ })
    .first()
    .click();
  await page
    .getByRole("button", { name: "Atšaukti partnerystę", exact: true })
    .click();
  await page
    .getByRole("dialog")
    .last()
    .getByRole("button", { name: "Atšaukti partnerystę", exact: true })
    .click();
  await nav("Perdavimo ryšiai");
  await page.getByLabel("Ryšio ID", { exact: true }).fill(link.id);
  await page
    .getByRole("button", { name: "Peržiūrėti ryšį", exact: true })
    .click();
  await expect(page.getByRole("alert")).toBeVisible();
  await page.getByLabel("Aktyvi įmonė").selectOption(a.id);
  await nav("Komanda");
  await page
    .getByRole("row")
    .filter({ hasText: memberEmail })
    .getByRole("button", { name: /Peržiūrėti/ })
    .click();
  await page
    .getByRole("button", { name: "Pašalinti narį", exact: true })
    .click();
  await page
    .getByRole("dialog")
    .last()
    .getByRole("button", { name: "Pašalinti narį", exact: true })
    .click();
  await memberPage.reload();
  await expect(
    memberPage.getByRole("heading", { name: "Sukurkite savo darbo erdvę." }),
  ).toBeVisible();
  await context.close();
});
