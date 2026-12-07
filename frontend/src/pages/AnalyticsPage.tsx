import { useState, type FormEvent } from "react";
import { useSession } from "../auth/Session";
import { message } from "../api/client";
import {
  DataState,
  FormFields,
  Heading,
  Pager,
  Table,
  useData,
} from "../components/Workspace";
import { ErrorBanner } from "../components/UI";
import { can, display, labels, text, type Entity } from "../lib/model";
import type { Company } from "../types";
import { OperationsPage } from "./OperationsPage";
const reports: Record<string, string> = {
  dashboard: "Analitinis skydelis",
  overview: "Įvykių apžvalga",
  receipts: "Prekių gavimai",
  production: "Gamyba",
  shipments: "Siuntos",
  quality: "Kokybė",
  "delivery-times": "Pristatymo trukmės",
  "recall-times": "Atšaukimo trukmės",
};
interface Report {
  report: string;
  items: Entity[];
  truncated: boolean;
  isEventuallyConsistent: boolean;
}
export function AnalyticsPage({ company }: { company: Company }) {
  const { request } = useSession();
  const c = `/companies/${company.id}`;
  const [admin, setAdmin] = useState(false);
  const [page, setPage] = useState(1);
  const [error, setError] = useState("");
  const [notice, setNotice] = useState("");
  const [busy, setBusy] = useState(false);
  const [draft, setDraft] = useState<Entity>({
    report: "dashboard",
    from: new Date(Date.now() - 29 * 86400000).toISOString().slice(0, 10),
    to: new Date(Date.now() + 86400000).toISOString().slice(0, 10),
    granularity: "day",
    productId: "",
    supplierId: "",
    eventType: "",
    includeSynthetic: false,
  });
  const [applied, setApplied] = useState(draft);
  const [revision, setRevision] = useState(0);
  const query = new URLSearchParams();
  for (const key of [
    "from",
    "to",
    "granularity",
    "productId",
    "supplierId",
    "eventType",
    "includeSynthetic",
  ])
    if (applied[key] !== "" && applied[key] != null)
      query.set(
        key,
        ["from", "to"].includes(key)
          ? new Date(text(applied[key]) + "T00:00:00Z").toISOString()
          : text(applied[key]),
      );
  const state = useData<Report>(
    `${c}/analytics/${text(applied.report)}?${query}`,
    revision,
  );
  async function download() {
    setBusy(true);
    setError("");
    setNotice("");
    try {
      const file = await request<{ blob: Blob; truncated: boolean }>(
        `${c}/analytics/export?report=${text(applied.report)}&${query}`,
        { headers: { Accept: "text/csv" } },
      );
      const url = URL.createObjectURL(file.blob);
      const a = document.createElement("a");
      a.href = url;
      a.download = `supplytrace-${text(applied.report)}.csv`;
      document.body.appendChild(a);
      a.click();
      a.remove();
      setTimeout(() => URL.revokeObjectURL(url), 1000);
      setNotice(
        file.truncated
          ? "Eksportuotos pirmos 10 000 eilučių. Susiaurinkite laikotarpį ar filtrus likusiems duomenims."
          : "CSV failas paruoštas.",
      );
    } catch (e) {
      setError(message(e));
    } finally {
      setBusy(false);
    }
  }
  function apply(e: FormEvent) {
    e.preventDefault();
    const days =
      (Date.parse(text(draft.to)) - Date.parse(text(draft.from))) / 86400000;
    if (days <= 0 || days > 366) {
      setError("Pasirinkite teigiamą, ne ilgesnį nei 366 dienų laikotarpį.");
      return;
    }
    setError("");
    setApplied({ ...draft });
    setPage(1);
    setRevision((n) => n + 1);
  }
  return (
    <>
      <Heading
        title="Analitika"
        description="ClickHouse ataskaitos pagal laikotarpį, produktą ir tiekėją. Duomenys gali trumpai vėluoti po operacijos."
      >
        {can(company) && (
          <button className="button" onClick={() => setAdmin(!admin)}>
            {admin ? "Grįžti į raportus" : "Įvykių perdavimas"}
          </button>
        )}
      </Heading>
      {admin ? (
        <Outbox company={company} />
      ) : (
        <>
          <section className="panel settings-panel">
            <form onSubmit={apply}>
              <div className="filter-grid">
                <FormFields
                  fields={[
                    {
                      key: "report",
                      label: "Ataskaita",
                      type: "select",
                      options: reports,
                    },
                    {
                      key: "granularity",
                      label: "Grupavimas",
                      type: "select",
                      options: {
                        day: "Diena",
                        week: "Savaitė",
                        month: "Mėnuo",
                      },
                    },
                  ]}
                  values={draft}
                  busy={busy}
                  onChange={(k, v) => setDraft((d) => ({ ...d, [k]: v }))}
                />
                <label>
                  Nuo (UTC, įskaitytinai)
                  <input
                    type="date"
                    required
                    value={text(draft.from)}
                    onChange={(e) =>
                      setDraft((d) => ({ ...d, from: e.target.value }))
                    }
                  />
                </label>
                <label>
                  Iki (UTC, neįskaitytinai)
                  <input
                    type="date"
                    required
                    value={text(draft.to)}
                    onChange={(e) =>
                      setDraft((d) => ({ ...d, to: e.target.value }))
                    }
                  />
                </label>
                <FormFields
                  fields={[
                    {
                      key: "productId",
                      label: "Produktas",
                      source: `${c}/products`,
                      optional: true,
                    },
                    {
                      key: "supplierId",
                      label: "Tiekėjas",
                      source: `${c}/external-partners`,
                      optional: true,
                    },
                    {
                      key: "eventType",
                      label: "Įvykio tipas",
                      optional: true,
                      hint: "Pvz., goods_received. Tuščias laukas – visi įvykiai.",
                    },
                  ]}
                  values={draft}
                  busy={busy}
                  onChange={(k, v) => setDraft((d) => ({ ...d, [k]: v }))}
                />
              </div>
              <label className="checkbox-row">
                <input
                  type="checkbox"
                  checked={!!draft.includeSynthetic}
                  onChange={(e) =>
                    setDraft((d) => ({
                      ...d,
                      includeSynthetic: e.target.checked,
                    }))
                  }
                />
                Įtraukti demonstracinę istoriją
              </label>
              <div className="heading-actions">
                <button className="button primary">Rodyti ataskaitą</button>
                <button
                  type="button"
                  className="button"
                  disabled={busy || state.loading || !!state.error}
                  onClick={download}
                >
                  {busy ? "Ruošiama…" : "Atsisiųsti CSV"}
                </button>
              </div>
            </form>
          </section>
          <ErrorBanner>{error}</ErrorBanner>
          {notice && (
            <p className="success-banner" role="status">
              {notice}
            </p>
          )}
          <DataState loading={state.loading} error={state.error}>
            {state.data && (
              <>
                {state.data.truncated && (
                  <p className="warning-banner" role="alert">
                    Rodoma pirmų 10 000 rezultatų. Susiaurinkite laikotarpį arba
                    filtrus.
                  </p>
                )}
                <div className="section-title">
                  <h2>{reports[state.data.report]}</h2>
                  <span>Analitiniai duomenys · UTC</span>
                </div>
                {state.data.report === "dashboard" ? (
                  <div className="stats-grid analytics-stats">
                    {Object.entries(state.data.items[0] || {}).map(([k, v]) => (
                      <section className="stat-card" key={k}>
                        <span>{labels[k] || k}</span>
                        <strong>{display(k, v)}</strong>
                      </section>
                    ))}
                  </div>
                ) : (
                  <>
                    <ReportBars items={state.data.items} />
                    <section className="panel">
                      <Table
                        items={state.data.items.slice(
                          (page - 1) * 20,
                          page * 20,
                        )}
                        columns={columns(state.data.report)}
                      />
                      <Pager
                        size={20}
                        page={page}
                        total={state.data.items.length}
                        onPage={setPage}
                      />
                    </section>
                  </>
                )}
                <p className="form-help">
                  Trukmių raportai apima tik procesus, kurių abu susiję įvykiai
                  pateko į pasirinktą intervalą. Atsargos skirtingais vienetais
                  nesumuojamos.
                </p>
              </>
            )}
          </DataState>
        </>
      )}
    </>
  );
}
function columns(report: string) {
  return (
    (
      {
        overview: ["event_type", "events"],
        receipts: ["day", "product_id", "unit", "quantity"],
        production: ["day", "product_id", "unit", "orders", "quantity"],
        shipments: ["day", "event_type", "shipments"],
        quality: ["day", "supplier_id", "product_id", "event_type", "events"],
        "delivery-times": [
          "entity_id",
          "duration_seconds",
          "average_duration_seconds",
        ],
        "recall-times": [
          "entity_id",
          "duration_seconds",
          "average_duration_seconds",
        ],
      } as Record<string, string[]>
    )[report] || []
  );
}
function ReportBars({ items }: { items: Entity[] }) {
  const field =
    items[0]?.events != null
      ? "events"
      : items[0]?.shipments != null
        ? "shipments"
        : items[0]?.orders != null
          ? "orders"
          : null;
  if (!field || !items.length) return null;
  const top = items.slice(0, 12);
  const max = Math.max(1, ...top.map((r) => Number(r[field])));
  return (
    <section
      className="panel report-chart"
      aria-label="Ataskaitos įvykių diagrama"
    >
      <p className="form-help">
        Pirmi {top.length} ataskaitos įrašų · {labels[field]}
      </p>
      {top.map((r, i) => (
        <div className="bar-row" key={i}>
          <span title={text(r.event_type || r.day)}>
            {text(r.event_type || r.day)}
          </span>
          <div>
            <i style={{ width: `${(Number(r[field]) / max) * 100}%` }} />
          </div>
          <strong>{display(field, r[field])}</strong>
        </div>
      ))}
    </section>
  );
}
function Outbox({ company }: { company: Company }) {
  const [revision, setRevision] = useState(0);
  const state = useData<Entity>(
    `/companies/${company.id}/analytics/outbox`,
    revision,
  );
  return (
    <>
      <section className="panel settings-panel">
        <div className="section-title">
          <h2>Įvykių perdavimo būsena</h2>
          <button className="button" onClick={() => setRevision((n) => n + 1)}>
            Atnaujinti būseną
          </button>
        </div>
        <DataState loading={state.loading} error={state.error}>
          <dl className="record-grid">
            {Object.entries(state.data || {}).map(([k, v]) => (
              <div key={k}>
                <dt>
                  {{
                    Pending: "Laukia",
                    Processing: "Siunčiama",
                    Delivered: "Pristatyta",
                    DeadLetter: "Reikia taisymo",
                  }[k] || k}
                </dt>
                <dd>{text(v)}</dd>
              </div>
            ))}
          </dl>
        </DataState>
      </section>
      <OperationsPage company={company} resource="dead-letters" />
    </>
  );
}
