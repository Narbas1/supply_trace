import { expect, test } from "@playwright/test";

test("real registration, company, catalog CRUD, mobile navigation and logout", async ({
  page,
}) => {
  const suffix = Date.now().toString(36);
  const email = `frontend-${suffix}@example.test`;
  const company = `Frontend ${suffix}`;
  const errors: string[] = [];
  page.on("pageerror", (e) => errors.push(e.message));
  await page.goto("/");
  await page.getByRole("button", { name: "Registruokitės" }).click();
  await page.getByLabel("Vardas ir pavardė").fill("Frontend Testas");
  await page.getByLabel("El. paštas", { exact: true }).fill(email);
  await page.getByLabel("Slaptažodis").fill(`Frontend-${suffix}-123!`);
  await page.getByRole("button", { name: "Sukurti paskyrą" }).click();
  await expect(
    page.getByRole("heading", { name: "Sukurkite savo darbo erdvę." }),
  ).toBeVisible();
  await page
    .getByRole("button", { name: "Sukurti įmonę", exact: true })
    .last()
    .click();
  await page.getByLabel("Įmonės pavadinimas").fill(company);
  await page
    .getByRole("dialog")
    .getByRole("button", { name: "Sukurti įmonę", exact: true })
    .click();
  await expect(
    page.getByRole("heading", { name: "Sveiki, Frontend" }),
  ).toBeVisible();
  await expect(page.getByLabel("Aktyvi įmonė")).toHaveValue(/.+/);
  await page.screenshot({
    path: "test-results/dashboard-desktop.png",
    fullPage: true,
  });
  await page.getByRole("button", { name: "Produktai", exact: true }).click();
  await page.getByRole("button", { name: "Naujas produktas" }).click();
  await page
    .getByLabel("Pavadinimas", { exact: true })
    .fill("Testinis komponentas");
  await page.getByLabel("SKU", { exact: true }).fill(`FE-${suffix}`);
  await page.getByRole("button", { name: "Išsaugoti" }).click();
  await expect(
    page.getByRole("cell", { name: "Testinis komponentas", exact: true }),
  ).toBeVisible();
  await page
    .getByRole("button", { name: "Redaguoti Testinis komponentas" })
    .click();
  await page
    .getByLabel("Pavadinimas", { exact: true })
    .fill("Atnaujintas komponentas");
  await page.getByRole("button", { name: "Išsaugoti" }).click();
  await expect(
    page.getByRole("cell", { name: "Atnaujintas komponentas", exact: true }),
  ).toBeVisible();
  await page
    .getByRole("button", { name: "Archyvuoti Atnaujintas komponentas" })
    .click();
  await page
    .getByRole("dialog")
    .getByRole("button", { name: "Archyvuoti", exact: true })
    .click();
  await expect(
    page.getByRole("cell", { name: "Atnaujintas komponentas", exact: true }),
  ).not.toBeVisible();
  await page.getByLabel("Būsena", { exact: true }).selectOption("Archived");
  await expect(
    page.getByRole("cell", { name: "Atnaujintas komponentas", exact: true }),
  ).toBeVisible();
  await page.getByRole("button", { name: "Sandėliai", exact: true }).click();
  await page.getByRole("button", { name: "Naujas sandėlis" }).click();
  await page
    .getByLabel("Pavadinimas", { exact: true })
    .fill("Vilniaus sandėlis");
  await page
    .getByLabel("Adresas", { exact: true })
    .fill("Testavimo g. 1, Vilnius");
  await page.getByRole("button", { name: "Išsaugoti" }).click();
  await expect(
    page.getByRole("cell", { name: "Vilniaus sandėlis", exact: true }),
  ).toBeVisible();
  await page.reload();
  await expect(
    page.getByRole("cell", { name: "Vilniaus sandėlis", exact: true }),
  ).toBeVisible();
  await page.setViewportSize({ width: 390, height: 844 });
  await page.getByRole("button", { name: "Apžvalga", exact: true }).click();
  await expect(
    page.getByRole("heading", { name: "Sveiki, Frontend" }),
  ).toBeVisible();
  await expect
    .poll(() =>
      page.evaluate(
        () => document.documentElement.scrollWidth <= window.innerWidth,
      ),
    )
    .toBe(true);
  await page.screenshot({
    path: "test-results/dashboard-mobile.png",
    fullPage: true,
  });
  await page.getByRole("button", { name: "Atsijungti" }).click();
  await expect(
    page.getByRole("button", { name: "Prisijungti", exact: true }),
  ).toBeVisible();
  expect(errors).toEqual([]);
});
