import { useEffect, useState } from "react";
import { message } from "../api/client";
import { useSession } from "../auth/Session";
import { ErrorBanner, Icon, Loading } from "../components/UI";
import type { Company, Dashboard } from "../types";

export function DashboardPage({
  company,
  navigate,
}: {
  company: Company;
  navigate: (page: "products" | "warehouses" | "trace" | "incidents") => void;
}) {
  const { request, user } = useSession();
  const [data, setData] = useState<Dashboard | null>(null);
  const [error, setError] = useState("");
  const [revision, setRevision] = useState(0);
  const [loading, setLoading] = useState(true);
  const [updated, setUpdated] = useState("");
  useEffect(() => {
    const controller = new AbortController();
    setLoading(true);
    setData(null);
    setError("");
    request<Dashboard>(`/companies/${company.id}/dashboard`, {
      signal: controller.signal,
    })
      .then((value) => {
        setData(value);
        setUpdated(
          new Date().toLocaleTimeString("lt-LT", {
            hour: "2-digit",
            minute: "2-digit",
          }),
        );
      })
      .catch((e) => {
        if (!controller.signal.aborted) setError(message(e));
      })
      .finally(() => {
        if (!controller.signal.aborted) setLoading(false);
      });
    return () => controller.abort();
  }, [company.id, request, revision]);
  const cards = [
    {
      label: "Aktyvūs sandėliai",
      field: "warehouses",
      icon: "warehouse",
      tone: "mint",
      note: "Atsargų saugojimo vietos",
    },
    {
      label: "Visos partijos",
      field: "batches",
      icon: "box",
      tone: "violet",
      note: "Gautos ir pagamintos partijos",
    },
    {
      label: "Gamybos juodraščiai",
      field: "draftProduction",
      icon: "layers",
      tone: "sand",
      note: "Dar nebaigti gamybos užsakymai",
    },
    {
      label: "Išsiųstos siuntos",
      field: "dispatchedShipments",
      icon: "truck",
      tone: "blue",
      note: "Laukia pristatymo patvirtinimo",
    },
  ] as const;
  return (
    <>
      <div className="page-heading">
        <div>
          <span className="eyebrow muted">JŪSŲ TIEKIMO GRANDINĖ, AIŠKIAI.</span>
          <h1>
            Sveiki, {user?.name.split(" ")[0]}{" "}
            <span className="greeting-dot">✳</span>
          </h1>
          <p>Štai kas šiuo metu vyksta įmonėje „{company.name}“.</p>
        </div>
        <button
          className="button"
          onClick={() => setRevision((r) => r + 1)}
          disabled={loading}
        >
          Atnaujinti duomenis
          <Icon name="arrow" size={17} />
        </button>
      </div>
      <ErrorBanner>{error}</ErrorBanner>
      {loading ? (
        <Loading />
      ) : (
        data && (
          <>
            <div className="stats-grid">
              {cards.map((card) => (
                <section className="stat-card" key={card.field}>
                  <div className="stat-top">
                    <span>{card.label}</span>
                    <span className={`stat-icon ${card.tone}`}>
                      <Icon name={card.icon} />
                    </span>
                  </div>
                  <strong>{data[card.field].toLocaleString("lt-LT")}</strong>
                  <small>{card.note}</small>
                </section>
              ))}
            </div>
            <div
              className={`quality-strip ${data.openIncidents ? "warning" : ""}`}
            >
              <span className="quality-icon">
                <Icon name={data.openIncidents ? "alert" : "check"} />
              </span>
              <div>
                <strong>
                  {data.openIncidents
                    ? `Atviri kokybės incidentai: ${data.openIncidents}`
                    : "Atvirų kokybės incidentų nėra"}
                </strong>
                <p>
                  {data.openIncidents
                    ? "Incidentų ekrane peržiūrėkite broką ir susijusias partijas."
                    : "Pagal dabartinius duomenis atvirų incidentų neužregistruota."}
                </p>
              </div>
              <span className="badge neutral">KOKYBĖS KONTROLĖ</span>
            </div>
          </>
        )
      )}
      <div className="section-title">
        <h2>Jūsų darbo vieta</h2>
        <span>Pradėkite nuo pagrindų</span>
      </div>
      <div className="workspace-grid">
        <button className="workspace-card" onClick={() => navigate("products")}>
          <div className="workspace-icon mint">
            <Icon name="box" size={28} />
          </div>
          <span className="eyebrow muted">01 / KATALOGAS</span>
          <h3>
            Viskas prasideda <br />
            nuo produkto.
          </h3>
          <p>
            Peržiūrėkite ir tvarkykite savo žaliavas, komponentus bei gaminius.
          </p>
          <span className="workspace-link">
            Atidaryti produktus
            <Icon name="arrow" />
          </span>
        </button>
        <button
          className="workspace-card"
          onClick={() => navigate("warehouses")}
        >
          <div className="workspace-icon violet">
            <Icon name="warehouse" size={28} />
          </div>
          <span className="eyebrow muted">02 / INFRASTRUKTŪRA</span>
          <h3>
            Kiekviena atsarga <br />
            turi savo vietą.
          </h3>
          <p>Valdykite sandėlius ir pasiruoškite atsargų judėjimui.</p>
          <span className="workspace-link">
            Atidaryti sandėlius
            <Icon name="arrow" />
          </span>
        </button>
        <section className="trace-card">
          <div className="trace-art">
            <span>
              <Icon name="box" size={26} />
            </span>
            <i />
            <span>
              <Icon name="layers" size={26} />
            </span>
            <i />
            <span>
              <Icon name="truck" size={26} />
            </span>
          </div>
          <span className="eyebrow">SUSIJĘ NUO PRADŽIOS</span>
          <h3>
            Vienas produktas. <br />
            Visa jo istorija.
          </h3>
          <p>
            Nuo gautos žaliavos iki išsiųsto gaminio: peržiūrėkite kilmės grafą
            ir įvertinkite poveikį.
          </p>
          <button
            className="workspace-link text-button"
            onClick={() => navigate("trace")}
          >
            Atidaryti atsekamumą
            <Icon name="arrow" />
          </button>
        </section>
      </div>
      <div className="data-note">
        <i />
        {updated
          ? `Operaciniai duomenys · atnaujinta ${updated}`
          : "Operacinė apžvalga"}
        <span>SupplyTrace / {new Date().getFullYear()}</span>
      </div>
    </>
  );
}
