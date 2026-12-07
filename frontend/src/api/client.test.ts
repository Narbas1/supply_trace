import { describe, expect, it, vi } from "vitest";
import { api, ApiError } from "./client";

describe("API transport", () => {
  it("sends Bearer and JSON headers and supports empty logout responses", async () => {
    const fetch = vi
      .fn()
      .mockResolvedValue(new Response(null, { status: 204 }));
    vi.stubGlobal("fetch", fetch);
    expect(
      await api("/auth/logout", "test-token", { method: "POST" }),
    ).toBeUndefined();
    const [url, options] = fetch.mock.calls[0];
    expect(url).toBe("/api/v1/auth/logout");
    expect(options.headers.get("Authorization")).toBe("Bearer test-token");
  });
  it("preserves field validation errors from backend", async () => {
    vi.stubGlobal(
      "fetch",
      vi
        .fn()
        .mockResolvedValue(
          new Response(
            JSON.stringify({ errors: { Sku: ["SKU jau naudojamas."] } }),
            { status: 400 },
          ),
        ),
    );
    await expect(api("/companies/one/products")).rejects.toThrow(
      "SKU jau naudojamas.",
    );
  });
  it("handles non-JSON authentication failures", async () => {
    vi.stubGlobal(
      "fetch",
      vi.fn().mockResolvedValue(new Response(null, { status: 401 })),
    );
    await expect(api("/auth/me")).rejects.toMatchObject({ status: 401 });
  });
  it("makes network failures actionable and preserves abort semantics", async () => {
    vi.stubGlobal(
      "fetch",
      vi.fn().mockRejectedValue(new TypeError("Failed to fetch")),
    );
    await expect(api("/auth/me")).rejects.toBeInstanceOf(ApiError);
    vi.stubGlobal(
      "fetch",
      vi.fn().mockRejectedValue(new DOMException("Aborted", "AbortError")),
    );
    await expect(api("/auth/me")).rejects.toMatchObject({ name: "AbortError" });
  });
});

it("downloads a real CSV blob and exposes server truncation without JSON parsing", async () => {
  vi.stubGlobal(
    "fetch",
    vi.fn().mockResolvedValue(
      new Response('"events"\r\n"2"', {
        headers: { "Content-Type": "text/csv", "X-Export-Truncated": "true" },
      }),
    ),
  );
  const result = await api<{ blob: Blob; truncated: boolean }>(
    "/companies/c/analytics/export",
    "token",
    { headers: { Accept: "text/csv" } },
  );
  expect(result.truncated).toBe(true);
  expect(await result.blob.text()).toContain("events");
});
