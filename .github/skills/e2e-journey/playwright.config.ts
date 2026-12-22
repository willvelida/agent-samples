import { defineConfig, devices } from '@playwright/test';

// Change both values to match the sample.
const baseURL = 'http://localhost:5000';
const startCommand = 'dotnet run --project ../src --urls http://localhost:5000';

export default defineConfig({
  testDir: '.',
  forbidOnly: !!process.env.CI,
  retries: 0, // a test that needs a retry is flaky: fix it
  reporter: process.env.CI ? [['github'], ['html', { open: 'never' }]] : 'list',
  use: {
    baseURL,
    trace: 'retain-on-failure',
    screenshot: 'only-on-failure',
  },
  projects: [{ name: 'chromium', use: { ...devices['Desktop Chrome'] } }],
  webServer: {
    command: startCommand,
    url: baseURL,
    reuseExistingServer: !process.env.CI,
    env: { USE_FAKE_MODEL: 'true' }, // the sample must support this setting
  },
});
