export class ApiError extends Error {
  constructor(
    message: string,
    public status: number,
  ) {
    super(message);
  }
}

export async function api<T>(
  path: string,
  token: string | null = null,
  init: RequestInit = {},
): Promise<T> {
  const headers = new Headers(init.headers);
  if (init.body) headers.set("Content-Type", "application/json");
  if (token) headers.set("Authorization", `Bearer ${token}`);
  let response: Response;
  try {
    response = await fetch(
      `${(import.meta.env.VITE_API_BASE_URL || "").replace(/\/$/, "")}/api/v1${path}`,
      { ...init, headers },
    );
  } catch (error) {
    if (error instanceof DOMException && error.name === "AbortError")
      throw error;
    throw new ApiError(
      "Nepavyko pasiekti serverio. Patikrinkite ryšį ir ar backend paleistas.",
      0,
    );
  }
  if (!response.ok) {
    const problem = await response.json().catch(() => null);
    const details = problem?.errors
      ? Object.values(problem.errors).flat().join(" ")
      : problem?.detail || problem?.title;
    const fallback: Record<number, string> = {
      401: "Prisijungimas netinkamas arba sesija baigėsi.",
      403: "Šiam veiksmui neturite teisių.",
      404: "Įrašas nerastas arba nebepasiekiamas.",
      429: "Per daug bandymų. Pabandykite po minutės.",
    };
    throw new ApiError(
      details ||
        fallback[response.status] ||
        `Serverio klaida (${response.status}).`,
      response.status,
    );
  }
  if (headers.get("Accept") === "text/csv") {
    return {
      blob: await response.blob(),
      truncated: response.headers.get("X-Export-Truncated") === "true",
    } as T;
  }
  return response.status === 204 ? (undefined as T) : response.json();
}

export function message(error: unknown) {
  return error instanceof Error ? error.message : "Įvyko netikėta klaida.";
}
