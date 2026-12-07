import { useState } from "react";
import { useSession } from "../auth/Session";
import { ErrorBanner, Icon, Modal } from "../components/UI";
import {
  DataState,
  EntityForm,
  FormFields,
  Heading,
  Pager,
  RecordView,
  Table,
  useData,
  type Field,
} from "../components/Workspace";
import {
  can,
  id,
  records,
  text,
  translations,
  type Entity,
} from "../lib/model";
import type { Company, Page } from "../types";
import {
  definitions,
  type Action,
  type Resource,
} from "../features/operations";

export function OperationsPage({
  company,
  resource,
  override,
}: {
  company: Company;
  resource: string;
  override?: Resource;
}) {
  const { request } = useSession();
  const config = override || definitions(company)[resource];
  const [page, setPage] = useState(1);
  const [filters, setFilters] = useState<Entity>({});
  const [revision, setRevision] = useState(0);
  const [selected, setSelected] = useState<Entity | null>(null);
  const [action, setAction] = useState<Action | null>(null);
  const [creating, setCreating] = useState(false);
  const [busy, setBusy] = useState(false);
  const [outcome, setOutcome] = useState<Entity | null>(null);
  const params = new URLSearchParams({ page: String(page), pageSize: "10" });
  Object.entries(filters).forEach(([k, v]) => {
    if (v) params.set(k, text(v));
  });
  const state = useData<Page<Entity>>(
    `${config.path}${config.path.includes("?") ? "&" : "?"}${params}`,
    revision,
  );
  const detail = useData<Entity>(
    selected && config.detail ? `${config.path}/${id(selected)}` : null,
    revision,
  );
  const current = config.detail ? detail.data : selected;
  const actions = current
    ? (config.actions || []).filter((a) => !a.show || a.show(current))
    : [];
  function refreshed() {
    setRevision((r) => r + 1);
  }
  async function mutate(value: Entity) {
    setBusy(true);
    try {
      if ("metadata" in value && value.metadata) {
        try {
          value.metadata = JSON.parse(text(value.metadata));
        } catch {
          throw new Error(
            "Neteisingas JSON. Patikrinkite kabutes ir skliaustus.",
          );
        }
      }
      const path = creating
        ? config.createPath?.(value) || config.path
        : action!.path(current!);
      const result = await request<Entity | undefined>(path, {
        method: creating
          ? config.createMethod || "POST"
          : action!.method || "POST",
        body: action?.method === "DELETE" ? undefined : JSON.stringify(value),
      });
      if (result?.token) setOutcome(result);
      if (creating) {
        setCreating(false);
        if (result?.id && config.detail) setSelected(result);
      } else {
        setAction(null);
        if (action?.method === "DELETE" || !config.detail) setSelected(null);
      }
      refreshed();
    } finally {
      setBusy(false);
    }
  }
  const recallOpen =
    resource === "recalls" &&
    current &&
    ["Open", "InProgress"].includes(text(current.status)) &&
    can(company, "QualityManager");
  const actionTypes = Object.fromEntries(
    [
      "BlockInventory",
      "NotifyPartner",
      "ContactRecipient",
      "InspectBatch",
      "ReleaseAfterInspection",
      "DisposeBatch",
    ].map((k) => [k, translations[k]]),
  );
  return (
    <>
      <Heading title={config.title} description={config.description}>
        <button className="button" onClick={refreshed}>
          Atnaujinti
        </button>
        {config.fields && (
          <button className="button primary" onClick={() => setCreating(true)}>
            <Icon name="plus" />
            {config.createLabel}
          </button>
        )}
      </Heading>
      {config.filters && (
        <details className="panel filters">
          <summary>Filtrai</summary>
          <div className="filter-grid">
            <FormFields
              fields={config.filters}
              values={filters}
              busy={false}
              onChange={(k, v) => {
                setFilters((old) => ({ ...old, [k]: v }));
                setPage(1);
              }}
            />
          </div>
          <button
            className="text-button"
            onClick={() => {
              setFilters({});
              setPage(1);
            }}
          >
            Išvalyti filtrus
          </button>
        </details>
      )}
      <section className="panel">
        <DataState loading={state.loading} error={state.error}>
          {state.data && (
            <>
              <Table
                items={state.data.items}
                columns={config.columns}
                onOpen={(r) => setSelected(r)}
              />
              <Pager
                page={page}
                total={state.data.totalCount}
                onPage={setPage}
              />
            </>
          )}
        </DataState>
      </section>
      {selected && (
        <Modal
          title={`${config.title} · ${text(selected.batchCode || selected.name || id(selected).slice(0, 8))}`}
          busy={busy}
          onClose={() => {
            setSelected(null);
            setAction(null);
          }}
        >
          <DataState
            loading={config.detail ? detail.loading : false}
            error={detail.error}
          >
            {current && (
              <>
                {resource === "production" && current.status === "Draft" && (
                  <ProductionGuide company={company} order={current} />
                )}
                <RecordView
                  record={current}
                  skip={resource === "recalls" ? ["actions"] : []}
                />
                <div className="document-actions">
                  {actions.map((a) => (
                    <button
                      className="button"
                      key={a.label}
                      onClick={() => setAction(a)}
                    >
                      {a.label}
                    </button>
                  ))}
                  {recallOpen && (
                    <button
                      className="button primary"
                      onClick={() =>
                        setAction({
                          label: "Pridėti atšaukimo užduotį",
                          path: () => `${config.path}/${id(current)}/actions`,
                          fields: [
                            {
                              key: "type",
                              label: "Užduoties tipas",
                              type: "select",
                              options: actionTypes,
                            },
                            {
                              key: "notes",
                              label: "Užduoties pastabos",
                              type: "textarea",
                              optional: true,
                            },
                          ],
                          hint: "Tai užduoties registravimas. Blokavimą ir kitus faktinius atsargų veiksmus atlikite atskirai.",
                        })
                      }
                    >
                      Pridėti užduotį
                    </button>
                  )}
                </div>
                {resource === "recalls" && (
                  <section className="detail-section">
                    <h3>Atšaukimo užduotys</h3>
                    {!records(current.actions).length && (
                      <p>Užduočių dar nėra.</p>
                    )}
                    {records(current.actions).map((a) => (
                      <div className="nested-record" key={id(a)}>
                        <RecordView record={a} />
                        {recallOpen && (
                          <button
                            className="button small"
                            onClick={() =>
                              setAction({
                                label: "Atnaujinti užduotį",
                                method: "PATCH",
                                path: () =>
                                  `${config.path}/${id(current)}/actions/${id(a)}`,
                                initial: () => a,
                                fields: [
                                  {
                                    key: "status",
                                    label: "Užduoties būsena",
                                    type: "select",
                                    options: {
                                      Pending: "Laukiama",
                                      Completed: "Užbaigta",
                                      Cancelled: "Atšaukta",
                                    },
                                  },
                                  {
                                    key: "notes",
                                    label: "Pastabos",
                                    type: "textarea",
                                    optional: true,
                                  },
                                ],
                              })
                            }
                          >
                            Keisti užduotį
                          </button>
                        )}
                      </div>
                    ))}
                  </section>
                )}
              </>
            )}
          </DataState>
        </Modal>
      )}
      {(creating || action) && (
        <Modal
          title={
            creating ? config.createLabel || "Naujas įrašas" : action!.label
          }
          busy={busy}
          onClose={() => {
            setCreating(false);
            setAction(null);
          }}
        >
          <EntityForm
            fields={creating ? config.fields || [] : action!.fields || []}
            lines={creating ? config.lines : action!.lines}
            initial={
              !creating && action?.initial && current
                ? action.initial(current)
                : {}
            }
            hint={
              creating
                ? config.hint
                : action?.hint ||
                  "Patvirtinkite veiksmą. Operacijos būseną ir prieigos teises patikrins serveris."
            }
            submitLabel={creating ? "Sukurti" : action!.label}
            onSubmit={mutate}
            onCancel={() => {
              setCreating(false);
              setAction(null);
            }}
          />
        </Modal>
      )}
      {outcome && (
        <Modal title="Kvietimas sukurtas" onClose={() => setOutcome(null)}>
          <p className="form-help">
            Nukopijuokite kodą ir saugiai perduokite gavėjui. Prisijungęs savo
            paskyra jis gali pasirinkti „Priimti kvietimą“. Kodas rodomas tik
            dabar.
          </p>
          <RecordView record={outcome} />
          <label>
            Kvietimo kodas
            <input
              readOnly
              value={text(outcome.token)}
              onFocus={(e) => e.target.select()}
            />
          </label>
        </Modal>
      )}
    </>
  );
}
function ProductionGuide({
  company,
  order,
}: {
  company: Company;
  order: Entity;
}) {
  const state = useData<Entity>(
    order.productId && order.bomVersionId
      ? `/companies/${company.id}/products/${text(order.productId)}/bom-versions/${text(order.bomVersionId)}`
      : null,
  );
  return (
    <details className="bom-guide" open>
      <summary>Reikalingi komponentai pagal BOM</summary>
      <ErrorBanner>{state.error}</ErrorBanner>
      <Table
        items={records(state.data?.lines).map((r) => ({
          ...r,
          quantity: Number(r.quantity) * Number(order.quantity),
        }))}
        columns={["productId", "quantity", "unit"]}
      />
    </details>
  );
}
