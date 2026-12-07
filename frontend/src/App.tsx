import { useEffect, useState, type FormEvent } from "react";
import { useSession } from "./auth/Session";
import { message } from "./api/client";
import { Brand, ErrorBanner, Icon, Loading, Modal } from "./components/UI";
import { AuthPage } from "./pages/AuthPage";
import { DashboardPage } from "./pages/DashboardPage";
import { CatalogPage } from "./pages/CatalogPage";
import type { Company } from "./types";
import { OperationsPage } from "./pages/OperationsPage";
import { BomPage } from "./pages/BomPage";
import { TracePage } from "./pages/TracePage";
import { SettingsPage } from "./pages/SettingsPage";
import { SharingPage, InvitationDialog } from "./pages/SharingPage";
import { AnalyticsPage } from "./pages/AnalyticsPage";
import { can } from "./lib/model";
import { References } from "./components/References";

const nav = [
  { id: "dashboard", title: "Apžvalga", icon: "grid", group: "DARBO ERDVĖ" },
  { id: "products", title: "Produktai", icon: "box", group: "KATALOGAI" },
  { id: "warehouses", title: "Sandėliai", icon: "warehouse" },
  { id: "external-partners", title: "Tiekėjai ir klientai", icon: "people" },
  {
    id: "receipts",
    title: "Prekių gavimai",
    icon: "receipt",
    group: "OPERACIJOS",
  },
  { id: "batches", title: "Partijos", icon: "box" },
  { id: "balances", title: "Likučiai", icon: "warehouse" },
  { id: "movements", title: "Judėjimai", icon: "arrow" },
  { id: "transfers", title: "Pervežimai", icon: "truck" },
  { id: "bom", title: "BOM specifikacijos", icon: "layers" },
  { id: "production", title: "Gamyba", icon: "factory" },
  { id: "shipments", title: "Siuntos", icon: "truck" },
  { id: "trace", title: "Atsekamumas", icon: "trace", group: "KOKYBĖ" },
  { id: "incidents", title: "Incidentai", icon: "alert" },
  { id: "recalls", title: "Atšaukimai", icon: "receipt" },
  { id: "analytics", title: "Analitika", icon: "chart", group: "ĮMONĖ" },
  { id: "partnerships", title: "Partnerystės", icon: "people" },
  { id: "sharing", title: "Perdavimo ryšiai", icon: "trace" },
  { id: "members", title: "Komanda", icon: "people" },
  { id: "invitations", title: "Kvietimai", icon: "receipt" },
  { id: "notifications", title: "Pranešimai", icon: "bell" },
  { id: "audit", title: "Auditas", icon: "receipt" },
  { id: "settings", title: "Nustatymai", icon: "settings" },
] as const;
type View = (typeof nav)[number]["id"];
const adminViews: View[] = ["members", "invitations", "audit"];
function initialView(): View {
  const hash = window.location.hash.slice(1);
  return nav.some((n) => n.id === hash) ? (hash as View) : "dashboard";
}
export default function App() {
  const { user, loading, logout, request, reload } = useSession();
  const [companyId, setCompanyId] = useState("");
  const [view, setView] = useState<View>(initialView);
  const [creating, setCreating] = useState(false);
  const [accepting, setAccepting] = useState(false);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");
  const [logoutBusy, setLogoutBusy] = useState(false);
  const [logoutError, setLogoutError] = useState("");
  useEffect(() => {
    const listener = () => setView(initialView());
    window.addEventListener("hashchange", listener);
    return () => window.removeEventListener("hashchange", listener);
  }, []);
  useEffect(() => {
    if (!user) {
      setCompanyId("");
      setCreating(false);
      setLogoutError("");
    }
  }, [user]);
  useEffect(() => {
    if (!user?.id) return;
    try {
      setCompanyId(
        sessionStorage.getItem(`supplytrace.company.${user.id}`) || "",
      );
    } catch {
      /* Memory selection remains available. */
    }
  }, [user?.id]);
  function selectCompany(value: string) {
    setCompanyId(value);
    try {
      if (user) sessionStorage.setItem(`supplytrace.company.${user.id}`, value);
    } catch {
      /* Storage is optional. */
    }
  }
  function navigate(value: View) {
    setView(value);
    window.location.hash = value;
  }
  const company =
    user?.companies.find((c) => c.id === companyId) || user?.companies[0];
  const visibleNav = nav.filter(
    (n) =>
      n.id === "notifications" ||
      (company && (!adminViews.includes(n.id) || can(company))),
  );
  async function createCompany(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    const f = new FormData(event.currentTarget);
    setBusy(true);
    setError("");
    try {
      const created = await request<Company>("/companies", {
        method: "POST",
        body: JSON.stringify({
          name: String(f.get("name")).trim(),
          email: String(f.get("email")).trim(),
        }),
      });
      await reload();
      selectCompany(created.id);
      setCreating(false);
      navigate("dashboard");
    } catch (e) {
      setError(message(e));
    } finally {
      setBusy(false);
    }
  }
  if (loading)
    return (
      <div className="boot">
        <Brand />
        <Loading />
      </div>
    );
  if (!user) return <AuthPage />;
  return (
    <div className="app-shell">
      <aside className="sidebar">
        <Brand />

        <nav aria-label="Pagrindinė navigacija">
          {visibleNav.map((n) => (
            <div key={n.id}>
              {"group" in n && <div className="nav-section">{n.group}</div>}
              <button
                aria-current={view === n.id ? "page" : undefined}
                title={n.title}
                className={view === n.id ? "active" : ""}
                onClick={() => navigate(n.id)}
              >
                <Icon name={n.icon} />
                {n.title}
                {view === n.id && <span className="nav-dot" />}
              </button>
            </div>
          ))}
        </nav>
        <div className="user-card">
          <span className="avatar">{user.name.slice(0, 1).toUpperCase()}</span>
          <div>
            <strong>{user.name}</strong>
            <small>{user.email}</small>
          </div>
          <button
            className="icon-button"
            aria-label="Atsijungti"
            disabled={logoutBusy}
            onClick={async () => {
              setLogoutBusy(true);
              setLogoutError("");
              try {
                await logout();
              } catch (e) {
                setLogoutError(message(e));
              } finally {
                setLogoutBusy(false);
              }
            }}
          >
            <Icon name="logout" size={18} />
          </button>
        </div>
      </aside>
      <div className="main-shell">
        <header className="topbar">
          <div className="breadcrumb">
            Darbo erdvė <span>/</span>
            <strong>{nav.find((n) => n.id === view)?.title}</strong>
          </div>
          <div className="company-controls">
            <button
              className="text-button invite-button"
              onClick={() => setAccepting(true)}
            >
              Priimti kvietimą
            </button>
            <button
              className="icon-button"
              aria-label="Atidaryti pranešimus"
              onClick={() => navigate("notifications")}
            >
              <Icon name="bell" size={18} />
            </button>
            <span className="company-icon">
              <Icon name="warehouse" size={17} />
            </span>
            <select
              aria-label="Aktyvi įmonė"
              value={company?.id || ""}
              disabled={!user.companies.length}
              onChange={(e) => {
                selectCompany(e.target.value);
                navigate("dashboard");
              }}
            >
              {!user.companies.length && <option value="">Nėra įmonių</option>}
              {user.companies.map((c) => (
                <option key={c.id} value={c.id}>
                  {c.name}
                </option>
              ))}
            </select>
            <button
              className="icon-button"
              aria-label="Sukurti įmonę"
              onClick={() => {
                setCreating(true);
                setError("");
              }}
            >
              <Icon name="plus" size={18} />
            </button>
          </div>
        </header>
        <main className="main-content">
          <ErrorBanner>{logoutError}</ErrorBanner>
          {view === "notifications" ? (
            <OperationsPage
              key={`notifications:${user.id}`}
              company={company || { id: "", name: "", roles: [] }}
              resource="notifications"
            />
          ) : company ? (
            <References key={`${company.id}:${view}`} companyId={company.id}>
              {adminViews.includes(view) && !can(company) ? (
                <section className="panel settings-panel">
                  <h2>Šis ekranas skirtas įmonės administratoriui.</h2>
                  <p>Jūsų rolė leidžia naudotis kitais įmonės moduliais.</p>
                </section>
              ) : view === "dashboard" ? (
                <DashboardPage company={company} navigate={navigate} />
              ) : view === "products" || view === "warehouses" ? (
                <CatalogPage company={company} kind={view} />
              ) : view === "bom" ? (
                <BomPage company={company} />
              ) : view === "trace" ? (
                <TracePage company={company} />
              ) : view === "settings" ? (
                <SettingsPage company={company} />
              ) : view === "sharing" ? (
                <SharingPage company={company} />
              ) : view === "analytics" ? (
                <AnalyticsPage company={company} />
              ) : (
                <OperationsPage company={company} resource={view} />
              )}
            </References>
          ) : (
            <section className="onboarding panel">
              <span className="onboarding-icon mint">
                <Icon name="warehouse" size={36} />
              </span>
              <span className="eyebrow muted">PIRMAS ŽINGSNIS</span>
              <h1>Sukurkite savo darbo erdvę.</h1>
              <p>
                Pridėkite įmonę, tuomet galėsite registruoti produktus ir
                sandėlius.
                <br />
                Jei laukiate kvietimo, kreipkitės į savo įmonės administratorių.
              </p>
              <button
                className="button primary"
                onClick={() => {
                  setCreating(true);
                  setError("");
                }}
              >
                <Icon name="plus" />
                Sukurti įmonę
              </button>
            </section>
          )}
        </main>
      </div>
      {accepting && (
        <InvitationDialog
          onClose={() => setAccepting(false)}
          onAccepted={() => navigate("dashboard")}
        />
      )}
      {creating && (
        <Modal
          title="Nauja įmonė"
          busy={busy}
          onClose={() => setCreating(false)}
        >
          <p>Sukūrę įmonę tapsite jos savininku.</p>
          <ErrorBanner>{error}</ErrorBanner>
          <form onSubmit={createCompany}>
            <label>
              Įmonės pavadinimas
              <input name="name" required maxLength={200} disabled={busy} />
            </label>
            <label>
              Kontaktinis el. paštas
              <input
                name="email"
                type="email"
                required
                maxLength={254}
                defaultValue={user.email}
                disabled={busy}
              />
            </label>
            <div className="modal-actions">
              <button
                type="button"
                className="button"
                disabled={busy}
                onClick={() => setCreating(false)}
              >
                Atšaukti
              </button>
              <button className="button primary" disabled={busy}>
                {busy ? "Kuriama…" : "Sukurti įmonę"}
              </button>
            </div>
          </form>
        </Modal>
      )}
    </div>
  );
}
