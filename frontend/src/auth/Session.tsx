import {
  createContext,
  useCallback,
  useContext,
  useEffect,
  useMemo,
  useState,
  type ReactNode,
} from "react";
import { api, ApiError, message } from "../api/client";
import type { Request, User } from "../types";

const KEY = "supplytrace.session";
function stored() {
  try {
    return sessionStorage.getItem(KEY);
  } catch {
    return null;
  }
}
interface Session {
  user: User | null;
  loading: boolean;
  error: string;
  request: Request;
  login: (token: string) => void;
  logout: () => Promise<void>;
  reload: () => Promise<User>;
}
const Context = createContext<Session | null>(null);

export function SessionProvider({ children }: { children: ReactNode }) {
  const [token, setToken] = useState(stored);
  const [user, setUser] = useState<User | null>(null);
  const [loading, setLoading] = useState(Boolean(token));
  const [error, setError] = useState("");
  const login = useCallback((value: string) => {
    setError("");
    setUser(null);
    setLoading(true);
    try {
      sessionStorage.setItem(KEY, value);
    } catch {
      /* Memory-only session remains usable. */
    }
    setToken(value);
  }, []);
  const clear = useCallback(() => {
    try {
      sessionStorage.removeItem(KEY);
    } catch {
      /* Storage can be disabled. */
    }
    setToken(null);
    setUser(null);
    setLoading(false);
  }, []);
  const request = useCallback<Request>(
    async (path, init) => {
      try {
        return await api(path, token, init);
      } catch (e) {
        if (e instanceof ApiError && e.status === 401) {
          clear();
          setError("Sesija baigėsi. Prisijunkite iš naujo.");
        }
        throw e;
      }
    },
    [token, clear],
  );
  const reload = useCallback(async () => {
    const value = await request<User>("/auth/me");
    setUser(value);
    return value;
  }, [request]);
  useEffect(() => {
    if (!token) return;
    const controller = new AbortController();
    setLoading(true);
    request<User>("/auth/me", { signal: controller.signal })
      .then(setUser)
      .catch((e) => {
        if (!controller.signal.aborted) setError(message(e));
      })
      .finally(() => {
        if (!controller.signal.aborted) setLoading(false);
      });
    return () => controller.abort();
  }, [token, request]);
  const logout = useCallback(async () => {
    await request("/auth/logout", { method: "POST" });
    clear();
    setError("");
  }, [request, clear]);
  const value = useMemo(
    () => ({ user, loading, error, request, login, logout, reload }),
    [user, loading, error, request, login, logout, reload],
  );
  return <Context.Provider value={value}>{children}</Context.Provider>;
}
export function useSession() {
  const value = useContext(Context);
  if (!value) throw new Error("SessionProvider missing");
  return value;
}
