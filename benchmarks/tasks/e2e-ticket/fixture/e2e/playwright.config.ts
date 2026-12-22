import { defineConfig } from '@playwright/test';

export default defineConfig({
  testDir: '.',
  timeout: 15_000,
  use: { baseURL: 'http://localhost:4321' },
  webServer: { command: 'node ../server.mjs', url: 'http://localhost:4321', reuseExistingServer: false },
});
