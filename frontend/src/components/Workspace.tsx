import { useEffect, useState, type FormEvent, type ReactNode } from "react";
import { useSession } from "../auth/Session";
import { message } from "../api/client";
import { ErrorBanner, Loading } from "./UI";
import { ReferenceValue } from "./References";
import type { Page } from "../types";
import {
  display,
  id,
  labels,
  records,
  text,
  title,
  type Entity,
} from "../lib/model";

export function useData<T>(path: string | null, revision = 0) {
  const { request } = useSession();
  const [data, setData] = useState<T | null>(null);
  const [error, setError] = useState("");
  const [loading, setLoading] = useState(true);
  useEffect(() => {
    if (!path) {
      setData(null);
      setError("");
      setLoading(false);
      return;
    }
    const c = new AbortController();
    setLoading(true);
    setError("");
    setData(null);
    request<T>(path, { signal: c.signal })
      .then((v) => {
        if (!c.signal.aborted) setData(v);
      })
      .catch((e) => {
        if (!c.signal.aborted) setError(message(e));
      })
      .finally(() => {
        if (!c.signal.aborted) setLoading(false);
      });
    return () => c.abort();
  }, [path, revision, request]);
  return { data, error, loading };
}
export function Heading({
  title,
  description,
  children,
}: {
  title: string;
  description: string;
  children?: ReactNode;
}) {
  return (
    <div className="page-heading">
      <div>
        <span className="eyebrow muted">TIEKIMO GRANDINĖS VALDYMAS</span>
        <h1>{title}</h1>
        <p>{description}</p>
      </div>
      <div className="heading-actions">{children}</div>
    </div>
  );
}
export function Pager({
  page,
  total,
  size = 10,
  onPage,
}: {
  page: number;
  total: number;
  size?: number;
  onPage: (page: number) => void;
}) {
  return (
    <div className="pagination">
      <span>Iš viso: {total}</span>
      <div>
        <button
          className="button small"
          disabled={page <= 1}
          onClick={() => onPage(page - 1)}
        >
          Ankstesnis
        </button>
        <span>
          {page} / {Math.max(1, Math.ceil(total / size))}
        </span>
        <button
          className="button small"
          disabled={page * size >= total}
          onClick={() => onPage(page + 1)}
        >
          Kitas
        </button>
      </div>
    </div>
  );
}
export function Status({ value }: { value: unknown }) {
  return (
    <span
      className={`badge ${["Active", "Confirmed", "Approved", "Completed", "Delivered", "Resolved", "Accepted"].includes(text(value)) ? "green" : ["Blocked", "Defective", "Open", "DeadLetter"].includes(text(value)) ? "red" : "neutral"}`}
    >
      {display("status", value)}
    </span>
  );
}
export function Table({
  items,
  columns,
  onOpen,
  actions,
}: {
  items: Entity[];
  columns: string[];
  onOpen?: (row: Entity) => void;
  actions?: (row: Entity) => ReactNode;
}) {
  return (
    <>
      <div className="table-scroll">
        <table>
          <thead>
            <tr>
              {columns.map((k) => (
                <th key={k}>{labels[k] || k}</th>
              ))}
              {(onOpen || actions) && <th>Veiksmai</th>}
            </tr>
          </thead>
          <tbody>
            {items.map((r, i) => (
              <tr key={id(r) || i}>
                {columns.map((k) => (
                  <td key={k} title={text(r[k])}>
                    {k === "status" || k === "qualityStatus" ? (
                      <Status value={r[k]} />
                    ) : (
                      <span
                        className={
                          k === "id" || k.endsWith("Id") || k.endsWith("_id")
                            ? "reference"
                            : ""
                        }
                      >
                        {k.endsWith("Id") || k.endsWith("_id") ? (
                          <ReferenceValue field={k} value={r[k]} />
                        ) : (
                          display(k, r[k])
                        )}
                      </span>
                    )}
                  </td>
                ))}
                {(onOpen || actions) && (
                  <td className="row-actions">
                    {onOpen && (
                      <button className="text-button" onClick={() => onOpen(r)}>
                        Peržiūrėti<span className="sr-only"> {title(r)}</span>
                      </button>
                    )}
                    {actions?.(r)}
                  </td>
                )}
              </tr>
            ))}
          </tbody>
        </table>
      </div>
      {!items.length && (
        <div className="empty-state">
          <h3>Įrašų nėra</h3>
          <p>Pakeiskite filtrus arba pridėkite naują įrašą.</p>
        </div>
      )}
    </>
  );
}
export function RecordView({
  record,
  skip = [],
}: {
  record: Entity;
  skip?: string[];
}) {
  const nested = Object.entries(record).filter(
    ([k, v]) =>
      !skip.includes(k) &&
      labels[k] &&
      Array.isArray(v) &&
      v.some((x) => x && typeof x === "object"),
  );
  return (
    <>
      <dl className="record-grid">
        {Object.entries(record)
          .filter(
            ([k, v]) =>
              labels[k] &&
              !skip.includes(k) &&
              v != null &&
              v !== "" &&
              typeof v !== "object" &&
              !k.endsWith("Micros"),
          )
          .map(([k, v]) => (
            <div key={k}>
              <dt>{labels[k]}</dt>
              <dd>
                {k === "status" || k === "qualityStatus" ? (
                  <Status value={v} />
                ) : k.endsWith("Id") || k.endsWith("_id") ? (
                  <ReferenceValue field={k} value={v} />
                ) : (
                  display(k, v)
                )}
              </dd>
            </div>
          ))}
        {Boolean(record.roles) && (
          <div>
            <dt>Rolės</dt>
            <dd>{display("roles", record.roles)}</dd>
          </div>
        )}
      </dl>
      {nested.map(([k, v]) => (
        <section className="detail-section" key={k}>
          <h3>{labels[k]}</h3>
          {records(v).map((row, i) => (
            <div className="nested-record" key={id(row) || i}>
              <RecordView record={row} />
            </div>
          ))}
        </section>
      ))}
    </>
  );
}
export interface Field {
  key: string;
  label: string;
  type?: "text" | "number" | "email" | "date" | "textarea" | "select" | "roles";
  optional?: boolean;
  max?: number;
  options?: Record<string, string>;
  source?: string | ((values: Entity) => string);
  hint?: string;
  default?: unknown;
  filter?: (row: Entity) => boolean;
}
export interface Lines {
  key: string;
  title: string;
  fields: Field[];
  hint?: string;
}
export function Lookup({
  source,
  value,
  onChange,
  label,
  disabled = false,
  required = false,
  filter,
}: {
  source: string;
  value: string;
  onChange: (value: string) => void;
  label: string;
  disabled?: boolean;
  required?: boolean;
  filter?: (row: Entity) => boolean;
}) {
  const [page, setPage] = useState(1);
  const [search, setSearch] = useState("");
  const [query, setQuery] = useState("");
  const [selected, setSelected] = useState<Entity | null>(null);
  const searchable =
    /\/(products|warehouses|external-partners|batches)(\?|$)/.test(source);
  useEffect(() => {
    const t = setTimeout(() => {
      setQuery(search.trim());
      setPage(1);
    }, 250);
    return () => clearTimeout(t);
  }, [search]);
  useEffect(() => {
    setPage(1);
    setSearch("");
    setSelected(null);
  }, [source]);
  const path = source
    ? `${source}${source.includes("?") ? "&" : "?"}page=${page}&pageSize=20${searchable && query ? `&search=${encodeURIComponent(query)}` : ""}`
    : "";
  const { data, error, loading } = useData<Page<Entity> & { lines?: Entity[] }>(
    path || null,
  );
  const options = source
    ? (data?.items || data?.lines || []).filter(filter || (() => true))
    : [];
  const visible = options.some((o) => id(o) === value);
  return (
    <div className="lookup">
      {searchable && (
        <input
          aria-label={`${label}: paieška`}
          placeholder="Ieškoti pasirinkimo…"
          value={search}
          maxLength={200}
          disabled={disabled || !source}
          onChange={(e) => setSearch(e.target.value)}
        />
      )}
      <select
        aria-label={label}
        value={value}
        required={required}
        disabled={disabled || !source}
        onChange={(e) => {
          setSelected(options.find((o) => id(o) === e.target.value) || null);
          onChange(e.target.value);
        }}
      >
        <option value="">
          {!source
            ? "Pirmiausia pasirinkite susijusį įrašą"
            : loading
              ? "Įkeliama…"
              : "Pasirinkite…"}
        </option>
        {value && !visible && (
          <option value={value}>
            {selected && id(selected) === value ? title(selected) : value}
          </option>
        )}
        {options.map((o) => (
          <option key={id(o)} value={id(o)}>
            {title(o)}
            {o.unit ? ` · ${display("unit", o.unit)}` : ""}
            {o.qualityStatus
              ? ` · ${display("qualityStatus", o.qualityStatus)}`
              : ""}
          </option>
        ))}
      </select>
      {source && error && (
        <span className="field-error" role="alert">
          {error}
        </span>
      )}
      {source && data && data.totalCount > 20 && (
        <div className="lookup-pager">
          <button
            type="button"
            disabled={disabled || page === 1}
            onClick={() => setPage((p) => p - 1)}
          >
            ‹ Ankstesni
          </button>
          <span>
            {page} / {Math.ceil(data.totalCount / 20)}
          </span>
          <button
            type="button"
            disabled={disabled || page * 20 >= data.totalCount}
            onClick={() => setPage((p) => p + 1)}
          >
            Kiti ›
          </button>
        </div>
      )}
    </div>
  );
}
export function FormFields({
  fields,
  values,
  onChange,
  busy,
  prefix = "",
}: {
  fields: Field[];
  values: Entity;
  onChange: (key: string, value: unknown) => void;
  busy: boolean;
  prefix?: string;
}) {
  return (
    <>
      {fields.map((f) => {
        const name = prefix + f.label;
        return (
          <div className="form-field" key={f.key}>
            <span>
              {f.label}
              {f.optional ? " (nebūtina)" : ""}
            </span>
            {f.source ? (
              <Lookup
                label={name}
                source={
                  typeof f.source === "function" ? f.source(values) : f.source
                }
                value={text(values[f.key])}
                onChange={(v) => onChange(f.key, v)}
                disabled={busy}
                required={!f.optional}
                filter={f.filter}
              />
            ) : f.type === "roles" ? (
              <div className="role-checkboxes">
                {Object.entries(f.options || {}).map(([v, t]) => (
                  <label key={v}>
                    <input
                      type="checkbox"
                      aria-label={`${name}: ${t}`}
                      checked={(Array.isArray(values[f.key])
                        ? (values[f.key] as unknown[])
                        : []
                      ).includes(v)}
                      disabled={busy}
                      onChange={(e) => {
                        const a = Array.isArray(values[f.key])
                          ? (values[f.key] as string[])
                          : [];
                        onChange(
                          f.key,
                          e.target.checked
                            ? [...a, v]
                            : a.filter((x) => x !== v),
                        );
                      }}
                    />
                    {t}
                  </label>
                ))}
              </div>
            ) : f.type === "select" ? (
              <select
                aria-label={name}
                required={!f.optional}
                disabled={busy}
                value={text(values[f.key])}
                onChange={(e) => onChange(f.key, e.target.value)}
              >
                <option value="">Pasirinkite…</option>
                {Object.entries(f.options || {}).map(([v, t]) => (
                  <option value={v} key={v}>
                    {t}
                  </option>
                ))}
              </select>
            ) : f.type === "textarea" ? (
              <textarea
                aria-label={name}
                required={!f.optional}
                maxLength={f.max || 2000}
                disabled={busy}
                value={text(values[f.key])}
                onChange={(e) => onChange(f.key, e.target.value)}
              />
            ) : (
              <input
                aria-label={name}
                type={f.type === "date" ? "datetime-local" : f.type || "text"}
                step={f.type === "number" ? "0.000001" : undefined}
                min={f.type === "number" ? "0.000001" : undefined}
                max={f.type === "number" ? 1e9 : undefined}
                maxLength={f.max || 200}
                required={!f.optional}
                disabled={busy}
                value={text(values[f.key])}
                onChange={(e) =>
                  onChange(
                    f.key,
                    f.type === "number"
                      ? e.target.value === ""
                        ? ""
                        : Number(e.target.value)
                      : e.target.value,
                  )
                }
              />
            )}
            {f.hint && <small className="form-help">{f.hint}</small>}
          </div>
        );
      })}
    </>
  );
}
export function EntityForm({
  fields,
  lines,
  initial = {},
  onSubmit,
  onCancel,
  submitLabel = "Išsaugoti",
  hint,
}: {
  fields: Field[];
  lines?: Lines;
  initial?: Entity;
  onSubmit: (value: Entity) => Promise<void>;
  onCancel: () => void;
  submitLabel?: string;
  hint?: string;
}) {
  const [values, setValues] = useState<Entity>(() =>
    Object.fromEntries(
      fields.map((f) => [
        f.key,
        initial[f.key] ?? f.default ?? (f.type === "roles" ? [] : ""),
      ]),
    ),
  );
  const [entries, setEntries] = useState<Entity[]>(lines ? [{}] : []);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");
  async function submit(e: FormEvent) {
    e.preventDefault();
    setBusy(true);
    setError("");
    try {
      const result: Entity = { ...values };
      for (const f of fields) {
        if (f.type === "date" && result[f.key])
          result[f.key] = new Date(text(result[f.key])).toISOString();
        if (f.optional && result[f.key] === "") result[f.key] = null;
      }
      if (lines) result[lines.key] = entries;
      await onSubmit(result);
    } catch (e) {
      setError(message(e));
    } finally {
      setBusy(false);
    }
  }
  return (
    <form onSubmit={submit}>
      <fieldset disabled={busy} className="form-fieldset">
        {hint && <p className="form-help">{hint}</p>}
        <ErrorBanner>{error}</ErrorBanner>
        <FormFields
          fields={fields}
          values={values}
          busy={busy}
          onChange={(k, v) =>
            setValues((old) => ({
              ...old,
              [k]: v,
              ...(k === "productId" ? { bomVersionId: "" } : {}),
              ...(k === "shipmentId" ? { shipmentLineId: "" } : {}),
            }))
          }
        />
        {lines && (
          <section className="line-editor">
            <h3>{lines.title}</h3>
            {lines.hint && <p className="form-help">{lines.hint}</p>}
            {entries.map((entry, i) => (
              <div className="line-entry" key={i}>
                <div className="line-heading">
                  <strong>Eilutė {i + 1}</strong>
                  <button
                    className="text-button subtle"
                    type="button"
                    disabled={entries.length === 1}
                    onClick={() =>
                      setEntries((a) => a.filter((_, n) => n !== i))
                    }
                  >
                    Pašalinti
                  </button>
                </div>
                <FormFields
                  fields={lines.fields}
                  values={entry}
                  prefix={`Eilutė ${i + 1}: `}
                  busy={busy}
                  onChange={(k, v) =>
                    setEntries((a) =>
                      a.map((r, n) =>
                        n === i
                          ? {
                              ...r,
                              [k]: v,
                              ...(k === "warehouseId" ? { batchId: "" } : {}),
                            }
                          : r,
                      ),
                    )
                  }
                />
              </div>
            ))}
            <button
              className="button small"
              type="button"
              disabled={entries.length >= 100}
              onClick={() => setEntries((a) => [...a, {}])}
            >
              + Pridėti eilutę
            </button>
          </section>
        )}
        <div className="modal-actions">
          <button
            className="button"
            type="button"
            disabled={busy}
            onClick={onCancel}
          >
            Atšaukti
          </button>
          <button className="button primary" disabled={busy}>
            {busy ? "Vykdoma…" : submitLabel}
          </button>
        </div>
      </fieldset>
    </form>
  );
}
export function DataState({
  loading,
  error,
  children,
}: {
  loading: boolean;
  error: string;
  children: ReactNode;
}) {
  return (
    <>
      <ErrorBanner>{error}</ErrorBanner>
      {loading ? <Loading /> : !error && children}
    </>
  );
}
