import { defineConfig, devices } from "@playwright/test";

// Requires a running backend (default localhost:5000), uses its real API and creates test records.
export default defineConfig({
  testDir: "./e2e",
  fullyParallel: false,
  timeout: 60_000,
  use: { baseURL: "http://localhost:5173", trace: "retain-on-failure" },
  projects: [{ name: "chromium", use: { ...devices["Desktop Chrome"] } }],
  webServer: {
    command: "npm run dev",
    url: "http://localhost:5173",
    reuseExistingServer: !process.env.CI,
  },
});
