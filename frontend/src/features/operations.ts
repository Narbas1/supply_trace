import { can, id, text, translations, type Entity } from "../lib/model";
import type { Company } from "../types";
import type { Field, Lines } from "../components/Workspace";
export interface Action {
  label: string;
  path: (r: Entity) => string;
  method?: string;
  fields?: Field[];
  lines?: Lines;
  hint?: string;
  show?: (r: Entity) => boolean;
  initial?: (r: Entity) => Entity;
}
export interface Resource {
  title: string;
  description: string;
  path: string;
  columns: string[];
  fields?: Field[];
  lines?: Lines;
  createLabel?: string;
  filters?: Field[];
  actions?: Action[];
  detail?: boolean;
  hint?: string;
  createPath?: (values: Entity) => string;
  createMethod?: string;
}
export function definitions(company: Company): Record<string, Resource> {
  const c = `/companies/${company.id}`;
  const source = (path: string) => c + path;
  const product: Field = {
    key: "productId",
    label: "Produktas",
    source: source("/products?status=Active"),
  };
  const batch: Field = {
    key: "batchId",
    label: "Partija",
    source: source("/batches"),
  };
  const warehouse: Field = {
    key: "warehouseId",
    label: "Sandėlis",
    source: source("/warehouses?status=Active"),
  };
  const quantity: Field = { key: "quantity", label: "Kiekis", type: "number" };
  const notes: Field = { key: "notes", label: "Pastabos", type: "textarea" };
  const reason: Field = {
    key: "reason",
    label: "Priežastis",
    type: "textarea",
  };
  const status = (states: string[]): Field => ({
    key: "status",
    label: "Būsena",
    type: "select",
    optional: true,
    options: Object.fromEntries(states.map((s) => [s, translations[s]])),
  });
  const stockFilters = [
    { ...warehouse, optional: true },
    { ...product, optional: true },
  ];
  const draft = (r: Entity) => r.status === "Draft";
  const action = (
    path: string,
    label: string,
    step: string,
    show: (r: Entity) => boolean,
  ): Action => ({ label, path: (r) => `${c}/${path}/${id(r)}/${step}`, show });
  const partnerFields: Field[] = [
    { key: "name", label: "Pavadinimas", max: 200 },
    {
      key: "partnerType",
      label: "Partnerio tipas",
      type: "select",
      options: {
        Supplier: "Tiekėjas",
        Customer: "Klientas",
        Both: "Tiekėjas ir klientas",
      },
    },
    {
      key: "email",
      label: "El. paštas",
      type: "email",
      optional: true,
      max: 254,
    },
    { key: "phone", label: "Telefonas", optional: true, max: 50 },
    { key: "address", label: "Adresas", optional: true, max: 500 },
    {
      key: "registrationCode",
      label: "Registracijos kodas",
      optional: true,
      max: 50,
    },
  ];
  const receiptRoles = can(company, "PurchasingManager", "WarehouseWorker");
  const productionRoles = can(company, "ProductionWorker");
  const logisticsRoles = can(company, "LogisticsWorker");
  const qualityRoles = can(company, "QualityManager");
  const allocation: Lines = {
    key: "consumptions",
    title: "Sunaudojamos partijos",
    hint: "Parinkite konkrečias partijas ir sandėlius. Kiekiai turi tiksliai atitikti užsakymo BOM. vnt. kiekiai turi būti sveiki.",
    fields: [
      { ...warehouse },
      {
        ...batch,
        source: (v) =>
          `${c}/batches?status=Approved${v.warehouseId ? `&warehouseId=${text(v.warehouseId)}` : ""}`,
      },
      quantity,
    ],
  };
  return {
    "external-partners": {
      title: "Tiekėjai ir klientai",
      description: "Privatūs jūsų įmonės tiekėjų bei gavėjų kontaktai.",
      path: source("/external-partners"),
      columns: ["name", "partnerType", "email", "status"],
      filters: [
        { key: "search", label: "Paieška", optional: true },
        status(["Active", "Archived"]),
      ],
      detail: true,
      ...(can(company)
        ? {
            fields: partnerFields,
            createLabel: "Naujas kontaktas",
            actions: [
              {
                label: "Redaguoti",
                method: "PUT",
                path: (r) => `${c}/external-partners/${id(r)}`,
                fields: partnerFields,
                initial: (r) => r,
              },
              {
                label: "Archyvuoti",
                method: "DELETE",
                path: (r) => `${c}/external-partners/${id(r)}`,
                show: (r) => r.status === "Active",
                hint: "Įrašas bus archyvuotas; ankstesnių operacijų istorija išliks.",
              },
            ],
          }
        : {}),
    },
    receipts: {
      title: "Prekių gavimai",
      description:
        "Registruokite priėmimą ir patvirtinkite partijas bei atsargas.",
      path: source("/goods-receipts"),
      columns: ["id", "receivedAt", "status", "warehouseId", "supplierId"],
      filters: [
        { ...warehouse, optional: true },
        status(["Draft", "Confirmed"]),
      ],
      detail: true,
      ...(receiptRoles
        ? {
            createLabel: "Naujas gavimas",
            fields: [
              warehouse,
              {
                key: "supplierId",
                label: "Tiekėjas",
                source: source("/external-partners?status=Active"),
                filter: (r) =>
                  r.partnerType === "Supplier" || r.partnerType === "Both",
              },
              {
                key: "receivedAt",
                label: "Gavimo data",
                type: "date",
                default: new Date(
                  Date.now() - new Date().getTimezoneOffset() * 60000,
                )
                  .toISOString()
                  .slice(0, 16),
              },
              { ...notes, optional: true },
            ],
            lines: {
              key: "lines",
              title: "Gavimo eilutės",
              fields: [
                product,
                { key: "batchCode", label: "Vidinis partijos kodas", max: 80 },
                {
                  key: "sourceBatchCode",
                  label: "Tiekėjo partijos kodas",
                  max: 80,
                },
                quantity,
              ],
            },
            actions: [
              action("goods-receipts", "Patvirtinti gavimą", "confirm", draft),
            ],
          }
        : {}),
    },
    batches: {
      title: "Partijos",
      description: "Partijų kilmė, kokybės būsena ir jų likučiai.",
      path: source("/batches"),
      columns: [
        "batchCode",
        "sourceBatchCode",
        "productId",
        "quantityCreated",
        "unit",
        "qualityStatus",
      ],
      filters: [
        { key: "search", label: "Partijos kodo paieška", optional: true },
        ...stockFilters,
        status(["Approved", "Defective", "Blocked"]),
      ],
      detail: true,
      actions: qualityRoles
        ? [
            {
              label: "Atblokuoti po patikros",
              path: (r) => `${c}/batches/${id(r)}/unblock`,
              fields: [notes],
              show: (r) => r.qualityStatus !== "Approved",
              hint: "Galima tik uždarius susijusius incidentus ir išsprendus atšaukimus. Bus atlaisvintos blokuotos atsargos.",
            },
          ]
        : [],
    },
    balances: {
      title: "Atsargų likučiai",
      description:
        "Prieinamos ir blokuotos atsargos pagal sandėlį bei partiją.",
      path: source("/inventory/balances"),
      columns: [
        "warehouseId",
        "batchId",
        "productId",
        "availableQuantity",
        "blockedQuantity",
        "unit",
      ],
      filters: stockFilters,
    },
    movements: {
      title: "Atsargų judėjimai",
      description:
        "Nekintama operacijų istorija; neigiami kiekiai reiškia nurašymą.",
      path: source("/inventory/movements"),
      columns: [
        "createdAt",
        "type",
        "batchId",
        "warehouseId",
        "quantity",
        "unit",
      ],
      filters: stockFilters,
      detail: false,
    },
    transfers: {
      title: "Pervežimai",
      description:
        "Perkelkite tos pačios partijos atsargas tarp įmonės sandėlių.",
      path: source("/inventory/transfers"),
      columns: [
        "id",
        "sourceWarehouseId",
        "destinationWarehouseId",
        "quantity",
        "unit",
        "status",
      ],
      detail: true,
      ...(can(company, "WarehouseWorker")
        ? {
            createLabel: "Naujas pervežimas",
            fields: [
              { ...warehouse, key: "sourceWarehouseId", label: "Iš sandėlio" },
              {
                ...warehouse,
                key: "destinationWarehouseId",
                label: "Į sandėlį",
              },
              batch,
              quantity,
            ],
            actions: [
              action(
                "inventory/transfers",
                "Patvirtinti pervežimą",
                "confirm",
                draft,
              ),
            ],
          }
        : {}),
    },
    production: {
      title: "Gamyba",
      description: "Nuo BOM versijos ir sunaudojamų partijų iki naujo gaminio.",
      path: source("/production-orders"),
      columns: ["id", "productId", "quantity", "status", "createdAt"],
      filters: [
        status(["Draft", "Completed", "Cancelled"]),
        { ...product, optional: true },
      ],
      detail: true,
      ...(productionRoles
        ? {
            createLabel: "Naujas užsakymas",
            fields: [
              { ...product, filter: (r) => r.productType !== "RawMaterial" },
              {
                key: "bomVersionId",
                label: "BOM versija",
                source: (v) =>
                  v.productId
                    ? `${c}/products/${text(v.productId)}/bom-versions`
                    : "",
              },
              quantity,
            ],
            actions: [
              {
                ...action(
                  "production-orders",
                  "Užbaigti gamybą",
                  "complete",
                  draft,
                ),
                fields: [
                  {
                    ...warehouse,
                    key: "destinationWarehouseId",
                    label: "Produkcijos sandėlis",
                  },
                  {
                    key: "outputBatchCode",
                    label: "Naujos partijos kodas",
                    max: 80,
                  },
                ],
                lines: allocation,
                hint: "Užbaigimas nurašys įvesties partijas ir sukurs naują produkcijos partiją vienoje transakcijoje.",
              },
              action("production-orders", "Atšaukti užsakymą", "cancel", draft),
            ],
          }
        : {}),
    },
    shipments: {
      title: "Siuntos",
      description:
        "Siuntų komplektavimas, išsiuntimas ir pristatymo patvirtinimas.",
      path: source("/shipments"),
      columns: ["id", "recipientName", "warehouseId", "status", "createdAt"],
      filters: [
        status(["Draft", "Dispatched", "Delivered", "Cancelled"]),
        { ...warehouse, optional: true },
        { key: "search", label: "Gavėjas arba partijos kodas", optional: true },
      ],
      detail: true,
      ...(logisticsRoles
        ? {
            createLabel: "Nauja siunta",
            fields: [
              warehouse,
              {
                key: "recipientId",
                label: "Gavėjas",
                source: source("/external-partners?status=Active"),
                filter: (r) =>
                  r.partnerType === "Customer" || r.partnerType === "Both",
              },
            ],
            lines: {
              key: "lines",
              title: "Siuntos partijos",
              fields: [
                { ...batch, source: source("/batches?status=Approved") },
                quantity,
              ],
            },
            actions: [
              action("shipments", "Išsiųsti siuntą", "dispatch", draft),
              action(
                "shipments",
                "Patvirtinti pristatymą",
                "deliver",
                (r) => r.status === "Dispatched",
              ),
              action("shipments", "Atšaukti siuntą", "cancel", draft),
            ],
          }
        : {}),
    },
    incidents: {
      title: "Kokybės incidentai",
      description: "Fiksuokite broką ir informuokite susijusius partnerius.",
      path: source("/quality-incidents"),
      columns: ["id", "batchId", "reason", "status", "createdAt"],
      filters: [status(["Open", "Closed"])],
      detail: true,
      ...(qualityRoles
        ? {
            createLabel: "Naujas incidentas",
            fields: [batch, reason],
            actions: [
              {
                ...action(
                  "quality-incidents",
                  "Uždaryti incidentą",
                  "close",
                  (r) => r.status === "Open",
                ),
                fields: [notes],
                hint: "Incidento uždarymas savaime neatblokuoja atsargų. Jas atlaisvinkite atskirai po patikros.",
              },
            ],
          }
        : {}),
    },
    recalls: {
      title: "Produktų atšaukimai",
      description:
        "Paveiktų partijų momentinė kopija, užduotys ir jų pakeitimų istorija.",
      path: source("/recalls"),
      columns: ["id", "batchId", "reason", "status", "createdAt"],
      detail: true,
      ...(qualityRoles
        ? {
            createLabel: "Naujas atšaukimas",
            fields: [batch, reason],
            actions: [
              action("recalls", "Išspręsti atšaukimą", "resolve", (r) =>
                ["Open", "InProgress"].includes(text(r.status)),
              ),
            ],
          }
        : {}),
    },
    audit: {
      title: "Veiksmų auditas",
      description: "Įmonės veiksmų žurnalas ir jų vykdytojai.",
      path: source("/audit-logs"),
      columns: ["createdAt", "action", "actorUserId", "entityId"],
    },
    members: {
      title: "Komanda",
      description: "Įmonės nariai, jų prieiga ir kelių rolių deriniai.",
      path: source("/members"),
      columns: ["name", "email", "roles", "active"],
      detail: false,
      ...(can(company)
        ? {
            actions: [
              {
                label: "Keisti roles",
                method: "PATCH",
                path: (r) => `${c}/members/${id(r)}/roles`,
                fields: [
                  {
                    key: "roles",
                    label: "Rolės",
                    type: "roles",
                    options: roleOptionsLocal,
                  },
                ],
                initial: (r) => ({ roles: r.roles }),
                show: (r) =>
                  !((r.roles || [r.role]) as string[]).includes("Owner"),
              },
              {
                label: "Pašalinti narį",
                method: "DELETE",
                path: (r) => `${c}/members/${id(r)}`,
                show: (r) =>
                  r.active === true &&
                  !((r.roles || [r.role]) as string[]).includes("Owner"),
                hint: "Narystė bus išjungta. Norint sugrąžinti prieigą reikės naujo kvietimo.",
              },
            ],
          }
        : {}),
    },
    invitations: {
      title: "Kvietimai",
      description:
        "Pakvieskite darbuotoją pagal jo paskyros el. paštą. Kvietimas galioja 7 dienas.",
      path: source("/invitations"),
      columns: ["email", "roles", "status", "expiresAt"],
      ...(can(company)
        ? {
            createLabel: "Pakviesti narį",
            fields: [
              { key: "email", label: "El. paštas", type: "email", max: 254 },
              {
                key: "roles",
                label: "Rolės",
                type: "roles",
                options: roleOptionsLocal,
              },
            ],
          }
        : {}),
    },
    partnerships: {
      title: "Partnerystės",
      description:
        "Abipusis įmonių sutikimas keistis ribotais atsekamumo duomenimis.",
      path: source("/partners/requests"),
      columns: [
        "id",
        "senderCompanyId",
        "receiverCompanyId",
        "status",
        "generation",
      ],
      ...(can(company)
        ? {
            createLabel: "Pakviesti įmonę",
            fields: [
              {
                key: "targetCompanyId",
                label: "Partnerio įmonės ID",
                hint: "Įmonės ID gaukite tiesiogiai iš partnerio.",
              },
            ],
            actions: [
              action(
                "partners/requests",
                "Patvirtinti partnerystę",
                "approve",
                (r) =>
                  r.status === "Pending" && r.receiverCompanyId === company.id,
              ),
              action(
                "partners/requests",
                "Atmesti prašymą",
                "reject",
                (r) =>
                  r.status === "Pending" && r.receiverCompanyId === company.id,
              ),
              {
                ...action(
                  "partners/requests",
                  "Atšaukti partnerystę",
                  "revoke",
                  (r) => r.status === "Approved",
                ),
                hint: "Visi šio sutikimo bendrinami ryšiai bus atšaukti. Jūsų operacijų istorija išliks.",
              },
            ],
          }
        : {}),
    },
    notifications: {
      title: "Pranešimai",
      description: "Kvietimai ir su jūsų įmonėmis susiję kokybės perspėjimai.",
      path: "/notifications",
      columns: ["createdAt", "kind", "message", "read"],
      actions: [
        {
          label: "Pažymėti perskaitytu",
          path: (r) => `/notifications/${id(r)}/read`,
          show: (r) => !r.read,
        },
      ],
    },
    "dead-letters": {
      title: "Nepristatyti įvykiai",
      description:
        "Sustabdyti analitikos įvykiai. Pataisykite duomenis arba kartokite pristatymą.",
      path: source("/analytics/dead-letters"),
      columns: ["id", "eventType", "attempts", "lastError", "deadLetteredAt"],
      actions: [
        {
          label: "Kartoti pristatymą",
          path: (r) => `${c}/analytics/outbox/${id(r)}/replay`,
          fields: [
            {
              key: "metadata",
              label: "Pataisytas JSON turinys",
              type: "textarea",
              optional: true,
              max: 100000,
              hint: "Palikus tuščią kartojamas esamas įvykis. Pildyti tik žinant įvykio schemą.",
            },
          ],
        },
      ],
    },
  };
}
const roleOptionsLocal = {
  Admin: "Administratorius",
  PurchasingManager: "Pirkimų vadybininkas",
  WarehouseWorker: "Sandėlio darbuotojas",
  ProductionWorker: "Gamybos darbuotojas",
  LogisticsWorker: "Logistikos darbuotojas",
  QualityManager: "Kokybės vadovas",
  Viewer: "Stebėtojas",
};
