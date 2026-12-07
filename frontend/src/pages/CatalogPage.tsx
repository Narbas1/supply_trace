import { useEffect, useState, type FormEvent } from "react";
import { message } from "../api/client";
import { useSession } from "../auth/Session";
import { ErrorBanner, Icon, Loading, Modal } from "../components/UI";
import type { CatalogItem, Company, Page } from "../types";

const types: Record<string, string> = {
  RawMaterial: "Žaliava",
  Component: "Komponentas",
  FinishedProduct: "Gaminys",
};
const units: Record<string, string> = {
  pcs: "vnt.",
  kg: "kg",
  g: "g",
  l: "l",
  ml: "ml",
  m: "m",
};
export function CatalogPage({
  company,
  kind,
}: {
  company: Company;
  kind: "products" | "warehouses";
}) {
  const { request } = useSession();
  const product = kind === "products";
  const manage = (company.roles || [company.role]).some(
    (r) => r === "Owner" || r === "Admin",
  );
  const base = `/companies/${company.id}/${kind}`;
  const [search, setSearch] = useState("");
  const [query, setQuery] = useState("");
  const [status, setStatus] = useState("Active");
  const [page, setPage] = useState(1);
  const [data, setData] = useState<Page<CatalogItem> | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState("");
  const [revision, setRevision] = useState(0);
  const [editing, setEditing] = useState<CatalogItem | "new" | null>(null);
  const [archiving, setArchiving] = useState<CatalogItem | null>(null);
  const [busy, setBusy] = useState(false);
  const [formError, setFormError] = useState("");
  useEffect(() => {
    const timer = setTimeout(() => {
      setQuery(search.trim());
      setPage(1);
    }, 300);
    return () => clearTimeout(timer);
  }, [search]);
  useEffect(() => {
    const controller = new AbortController();
    setLoading(true);
    setError("");
    setData(null);
    const params = new URLSearchParams({
      page: String(page),
      pageSize: "10",
      status,
      search: query,
    });
    request<Page<CatalogItem>>(`${base}?${params}`, {
      signal: controller.signal,
    })
      .then(setData)
      .catch((e) => {
        if (!controller.signal.aborted) setError(message(e));
      })
      .finally(() => {
        if (!controller.signal.aborted) setLoading(false);
      });
    return () => controller.abort();
  }, [base, page, query, status, revision, request]);
  async function save(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    const f = new FormData(event.currentTarget);
    const value = (key: string) => String(f.get(key) || "").trim();
    const body = product
      ? {
          name: value("name"),
          sku: value("sku"),
          productType: value("productType"),
          unit: value("unit"),
          category: value("category") || null,
          description: value("description") || null,
        }
      : { name: value("name"), address: value("address") };
    setBusy(true);
    setFormError("");
    try {
      await request(
        `${base}${editing !== "new" && editing ? `/${editing.id}` : ""}`,
        {
          method: editing === "new" ? "POST" : "PUT",
          body: JSON.stringify(body),
        },
      );
      setEditing(null);
      setRevision((r) => r + 1);
    } catch (e) {
      setFormError(message(e));
    } finally {
      setBusy(false);
    }
  }
  async function archive() {
    if (!archiving) return;
    setBusy(true);
    setFormError("");
    try {
      await request(`${base}/${archiving.id}`, { method: "DELETE" });
      setArchiving(null);
      setPage(1);
      setRevision((r) => r + 1);
    } catch (e) {
      setFormError(message(e));
    } finally {
      setBusy(false);
    }
  }
  const item = editing && editing !== "new" ? editing : null;
  return (
    <>
      <div className="page-heading">
        <div>
          <span className="eyebrow muted">ĮMONĖS KATALOGAS</span>
          <h1>{product ? "Produktai" : "Sandėliai"}</h1>
          <p>
            {product
              ? "Žaliavos, komponentai ir galutiniai gaminiai vienoje vietoje."
              : "Jūsų atsargų saugojimo vietos ir jų adresai."}
          </p>
        </div>
        {manage && (
          <button
            className="button primary"
            onClick={() => {
              setEditing("new");
              setFormError("");
            }}
          >
            <Icon name="plus" />
            {product ? "Naujas produktas" : "Naujas sandėlis"}
          </button>
        )}
      </div>
      <section className="panel catalog-panel">
        <div className="toolbar">
          <div className="search-field">
            <Icon name="search" />
            <input
              aria-label="Ieškoti pagal pavadinimą"
              value={search}
              maxLength={200}
              onChange={(e) => setSearch(e.target.value)}
              placeholder={
                product
                  ? "Ieškoti pagal pavadinimą arba SKU…"
                  : "Ieškoti sandėlio…"
              }
            />
          </div>
          <select
            aria-label="Būsena"
            value={status}
            onChange={(e) => {
              setStatus(e.target.value);
              setPage(1);
            }}
          >
            <option value="Active">Aktyvūs</option>
            <option value="Archived">Archyvuoti</option>
          </select>
        </div>
        <ErrorBanner>{error}</ErrorBanner>
        {loading ? (
          <Loading />
        ) : (
          data && (
            <>
              <div className="table-scroll">
                <table>
                  <thead>
                    <tr>
                      {product && <th>SKU</th>}
                      <th>{product ? "Produktas" : "Sandėlis"}</th>
                      <th>{product ? "Tipas" : "Adresas"}</th>
                      {product && <th>Vienetas</th>}
                      <th>Būsena</th>
                      {manage && (
                        <th>
                          <span className="sr-only">Veiksmai</span>
                        </th>
                      )}
                    </tr>
                  </thead>
                  <tbody>
                    {data.items.map((row) => (
                      <tr key={row.id}>
                        {product && <td className="mono">{row.sku}</td>}
                        <td>
                          <span className="table-name">{row.name}</span>
                          {product && row.category && (
                            <small>{row.category}</small>
                          )}
                        </td>
                        <td>
                          {product
                            ? types[row.productType || ""] || row.productType
                            : row.address}
                        </td>
                        {product && (
                          <td>{units[row.unit || ""] || row.unit}</td>
                        )}
                        <td>
                          <span
                            className={`badge ${row.status === "Active" ? "green" : "neutral"}`}
                          >
                            <i />
                            {row.status === "Active"
                              ? "Aktyvus"
                              : "Archyvuotas"}
                          </span>
                        </td>
                        {manage && (
                          <td className="row-actions">
                            <button
                              className="text-button"
                              onClick={() => {
                                setEditing(row);
                                setFormError("");
                              }}
                            >
                              Redaguoti
                              <span className="sr-only"> {row.name}</span>
                            </button>
                            {row.status === "Active" && (
                              <button
                                className="text-button subtle"
                                onClick={() => {
                                  setArchiving(row);
                                  setFormError("");
                                }}
                              >
                                Archyvuoti
                                <span className="sr-only"> {row.name}</span>
                              </button>
                            )}
                          </td>
                        )}
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
              {!data.items.length && (
                <div className="empty-state">
                  <Icon name={product ? "box" : "warehouse"} size={34} />
                  <h3>Įrašų nerasta</h3>
                  <p>
                    {query
                      ? "Pabandykite kitą paiešką arba pakeiskite filtrą."
                      : manage
                        ? "Pridėkite pirmą įrašą ir pradėkite darbą."
                        : "Šioje įmonėje dar nėra šios būsenos įrašų."}
                  </p>
                </div>
              )}
              <div className="pagination">
                <span>Iš viso: {data.totalCount} įrašų</span>
                <div>
                  <button
                    className="button small"
                    disabled={page === 1}
                    onClick={() => setPage((p) => p - 1)}
                  >
                    Ankstesnis
                  </button>
                  <span>
                    {page} / {Math.max(1, Math.ceil(data.totalCount / 10))}
                  </span>
                  <button
                    className="button small"
                    disabled={page * 10 >= data.totalCount}
                    onClick={() => setPage((p) => p + 1)}
                  >
                    Kitas
                  </button>
                </div>
              </div>
            </>
          )
        )}
      </section>
      {editing && (
        <Modal
          title={
            editing === "new"
              ? product
                ? "Naujas produktas"
                : "Naujas sandėlis"
              : product
                ? "Redaguoti produktą"
                : "Redaguoti sandėlį"
          }
          busy={busy}
          onClose={() => setEditing(null)}
        >
          <ErrorBanner>{formError}</ErrorBanner>
          <form onSubmit={save}>
            <label>
              Pavadinimas
              <input
                name="name"
                required
                maxLength={200}
                defaultValue={item?.name}
                disabled={busy}
              />
            </label>
            {product ? (
              <>
                <div className="form-grid">
                  <label>
                    SKU
                    <input
                      name="sku"
                      required
                      maxLength={80}
                      defaultValue={item?.sku}
                      disabled={busy}
                    />
                  </label>
                  <label>
                    Tipas
                    <select
                      name="productType"
                      defaultValue={item?.productType || "RawMaterial"}
                      disabled={busy}
                    >
                      {Object.entries(types).map(([v, t]) => (
                        <option value={v} key={v}>
                          {t}
                        </option>
                      ))}
                    </select>
                  </label>
                </div>
                <div className="form-grid">
                  <label>
                    Matavimo vienetas
                    <select
                      name="unit"
                      defaultValue={item?.unit || "pcs"}
                      disabled={busy}
                    >
                      {Object.entries(units).map(([v, t]) => (
                        <option value={v} key={v}>
                          {t}
                        </option>
                      ))}
                    </select>
                  </label>
                  <label>
                    Kategorija
                    <input
                      name="category"
                      maxLength={100}
                      defaultValue={item?.category}
                      disabled={busy}
                    />
                  </label>
                </div>
                <label>
                  Aprašymas
                  <textarea
                    name="description"
                    maxLength={2000}
                    defaultValue={item?.description}
                    disabled={busy}
                  />
                </label>
                {item && (
                  <p className="form-help">
                    Operacijose panaudoto produkto vieneto keisti negalima.
                  </p>
                )}
              </>
            ) : (
              <label>
                Adresas
                <input
                  name="address"
                  required
                  maxLength={500}
                  defaultValue={item?.address}
                  disabled={busy}
                />
              </label>
            )}
            <div className="modal-actions">
              <button
                type="button"
                className="button"
                disabled={busy}
                onClick={() => setEditing(null)}
              >
                Atšaukti
              </button>
              <button className="button primary" disabled={busy}>
                {busy ? "Saugoma…" : "Išsaugoti"}
              </button>
            </div>
          </form>
        </Modal>
      )}
      {archiving && (
        <Modal
          title="Archyvuoti įrašą?"
          busy={busy}
          onClose={() => setArchiving(null)}
        >
          <p>„{archiving.name}“ bus archyvuotas. Operacijų istorija išliks.</p>
          <ErrorBanner>{formError}</ErrorBanner>
          <div className="modal-actions">
            <button
              className="button"
              disabled={busy}
              onClick={() => setArchiving(null)}
            >
              Atšaukti
            </button>
            <button className="button danger" disabled={busy} onClick={archive}>
              {busy ? "Archyvuojama…" : "Archyvuoti"}
            </button>
          </div>
        </Modal>
      )}
    </>
  );
}
