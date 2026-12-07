import { useState, type FormEvent } from "react";
import { api, message } from "../api/client";
import { useSession } from "../auth/Session";
import { Brand, ErrorBanner, Icon } from "../components/UI";

export function AuthPage() {
  const { login, error: sessionError } = useSession();
  const [register, setRegister] = useState(false);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");
  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    const data = new FormData(event.currentTarget);
    const email = String(data.get("email")).trim();
    const password = String(data.get("password"));
    setBusy(true);
    setError("");
    let registered = false;
    try {
      if (register) {
        await api("/auth/register", null, {
          method: "POST",
          body: JSON.stringify({
            email,
            password,
            name: String(data.get("name")).trim(),
          }),
        });
        registered = true;
      }
      const result = await api<{ accessToken: string }>("/auth/login", null, {
        method: "POST",
        body: JSON.stringify({ email, password }),
      });
      login(result.accessToken);
    } catch (e) {
      setError(
        (registered ? "Paskyra sukurta. Prisijunkite: " : "") + message(e),
      );
      if (registered) setRegister(false);
    } finally {
      setBusy(false);
    }
  }
  return (
    <div className="auth-layout">
      <section className="auth-story">
        <Brand />
        <div className="auth-copy">
          <span className="eyebrow">VISKAS SUSIJĘ.</span>
          <h1>
            Aiški kilmė. <br />
            Patikima <br />
            <span>tiekimo grandinė.</span>
          </h1>
          <p>
            Nuo pirmos žaliavos iki galutinės siuntos.
            <br />
            Matykite kiekvieną savo produkto žingsnį.
          </p>
          <div className="chain">
            <span>
              <Icon name="box" />
              Žaliavos
            </span>
            <i />
            <span>
              <Icon name="layers" />
              Gamyba
            </span>
            <i />
            <span>
              <Icon name="truck" />
              Siuntos
            </span>
          </div>
        </div>
        <div className="auth-footer">
          SUPPLYTRACE PLATFORM <span>ATSEKAMUMAS NUO PRADŽIOS IKI GALO</span>
        </div>
      </section>
      <main className="auth-form-panel">
        <div className="auth-card">
          <span className="eyebrow muted">JŪSŲ DARBO ERDVĖ</span>
          <h2>{register ? "Pradėkime." : "Sveiki sugrįžę."}</h2>
          <p>
            {register
              ? "Susikurkite paskyrą ir pradėkite valdyti savo įmonę."
              : "Prisijunkite prie savo tiekimo grandinės."}
          </p>
          <ErrorBanner>{error || sessionError}</ErrorBanner>
          <form onSubmit={submit}>
            {register && (
              <label>
                Vardas ir pavardė
                <input
                  name="name"
                  autoComplete="name"
                  required
                  maxLength={200}
                  placeholder="Vardas Pavardė"
                  disabled={busy}
                />
              </label>
            )}
            <label>
              El. paštas
              <input
                name="email"
                type="email"
                autoComplete="email"
                required
                maxLength={254}
                placeholder="vardas@imone.lt"
                disabled={busy}
              />
            </label>
            <label>
              Slaptažodis
              <input
                name="password"
                type="password"
                autoComplete={register ? "new-password" : "current-password"}
                required
                minLength={register ? 12 : 1}
                maxLength={128}
                placeholder={register ? "Bent 12 simbolių" : "Jūsų slaptažodis"}
                disabled={busy}
              />
            </label>
            <button className="button primary full" disabled={busy}>
              {busy
                ? "Palaukite…"
                : register
                  ? "Sukurti paskyrą"
                  : "Prisijungti"}
              <Icon name="arrow" size={18} />
            </button>
          </form>
          <div className="auth-switch">
            {register ? "Jau turite paskyrą?" : "Dar neturite paskyros?"}{" "}
            <button
              className="text-button"
              disabled={busy}
              onClick={() => {
                setRegister(!register);
                setError("");
              }}
            >
              {register ? "Prisijunkite" : "Registruokitės"}
            </button>
          </div>
          <div className="secure-note">
            <Icon name="check" size={15} />
            Saugi prieiga prie jūsų įmonės duomenų
          </div>
        </div>
      </main>
    </div>
  );
}
