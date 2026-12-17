import { expect, test } from '@playwright/test'
import { existsSync, mkdirSync, readFileSync, rmSync, writeFileSync } from 'node:fs'
import { join } from 'node:path'

// The backend must run with HOME and CALYPSOV_DATA_FOLDER both pointing into a throwaway folder
// (CALYPSOV_TEST_HOME is that folder; its Downloads is the one this spec fills). HOME alone does not
// isolate the settings on macOS. The spec refuses to run unless the backend's data is fresh and empty.
const throwawayHome = process.env.CALYPSOV_TEST_HOME
const downloadsFolderPath = throwawayHome ? join(throwawayHome, 'Downloads') : ''

test.skip(!throwawayHome, 'Set CALYPSOV_TEST_HOME (see the comment above) before running.')

test.beforeAll(async ({ request }) => {
  const targets = await (await request.get('/api/encryption/targets')).json()
  const profiles = (await (await request.get('/api/profiles')).json()).profiles
  const looksDisposable = targets.length === 0 && profiles.length === 1 && profiles[0].name === 'Default'
  if (!looksDisposable) {
    throw new Error('The backend holds real-looking settings. Aborting: start it with CALYPSOV_DATA_FOLDER set to a temp folder.')
  }
})

const switchTestId = 'toggle-downloads-contents'

test.beforeEach(async ({ request }) => {
  await request.put('/api/encryption/downloads-setting', { data: { isIncludeDownloadsContents: false } })
  rmSync(downloadsFolderPath, { recursive: true, force: true })
  mkdirSync(join(downloadsFolderPath, 'photos'), { recursive: true })
})

test('the switch shows, saves and is remembered after a reload', async ({ page, request }) => {
  await page.goto('/#/settings')
  const downloadsSwitch = page.getByTestId(switchTestId)
  await expect(downloadsSwitch).toHaveAttribute('aria-checked', 'false')

  await downloadsSwitch.click()
  await expect(downloadsSwitch).toHaveAttribute('aria-checked', 'true')
  expect(await (await request.get('/api/encryption/downloads-setting')).json()).toEqual({ isIncludeDownloadsContents: true })

  await page.reload()
  await expect(page.getByTestId(switchTestId)).toHaveAttribute('aria-checked', 'true')
})

test('the Downloads section has an icon and the switch works with the keyboard', async ({ page }) => {
  await page.goto('/#/settings')
  const downloadsSwitch = page.getByTestId(switchTestId)
  await expect(downloadsSwitch.locator('xpath=ancestor::section[1]').locator('svg').first()).toBeVisible()
  await downloadsSwitch.focus()
  await page.keyboard.press('Enter')
  await expect(downloadsSwitch).toHaveAttribute('aria-checked', 'true')
})

test('protecting removes what is inside Downloads, keeps the folder, locks the switch, and restores', async ({ page, request }) => {
  writeFileSync(join(downloadsFolderPath, 'report.txt'), 'report body')
  writeFileSync(join(downloadsFolderPath, 'photos', 'nested.txt'), 'nested body')
  await request.put('/api/encryption/downloads-setting', { data: { isIncludeDownloadsContents: true } })

  const turnedOn = await request.post('/api/encryption/toggle')
  expect((await turnedOn.json()).isEnabled ?? (await turnedOn.json())).toBeTruthy()
  try {
    expect(existsSync(join(downloadsFolderPath, 'report.txt'))).toBe(false)
    expect(existsSync(join(downloadsFolderPath, 'photos'))).toBe(false)
    expect(existsSync(downloadsFolderPath)).toBe(true)

    await page.goto('/#/settings')
    await expect(page.getByTestId(switchTestId)).toBeDisabled()
    const refused = await request.put('/api/encryption/downloads-setting', { data: { isIncludeDownloadsContents: false } })
    expect(refused.status()).toBe(409)
  } finally {
    await request.post('/api/encryption/toggle')
  }

  expect(readFileSync(join(downloadsFolderPath, 'report.txt'), 'utf8')).toBe('report body')
  expect(readFileSync(join(downloadsFolderPath, 'photos', 'nested.txt'), 'utf8')).toBe('nested body')
  // A hash-only navigation does not reload the app, so reload to read the unlocked state.
  await page.reload()
  await expect(page.getByTestId(switchTestId)).toBeEnabled()
})

test('the dashboard shows the setting, and each profile keeps its own value', async ({ page, request }) => {
  const defaultProfileId = (await (await request.get('/api/profiles')).json()).currentProfileId
  const second = await (await request.post('/api/profiles', { data: { name: 'Second', color: 'violet', icon: 'code' } })).json()
  try {
    await page.goto('/#/settings')
    await page.reload()
    await expect(page.getByTestId(switchTestId)).toHaveAttribute('aria-checked', 'false')
    await page.getByTestId(switchTestId).click()
    await expect(page.getByTestId(switchTestId)).toHaveAttribute('aria-checked', 'true')

    // Navigate inside the app (no reload): the dashboard must follow the setting at once.
    await page.getByRole('link', { name: 'Home' }).click()
    await expect(page.getByTestId('dashboard-downloads-status')).toHaveText('On')

    // Switch to the other profile inside the app: its own value (off) shows up.
    await page.getByRole('button', { name: 'Second' }).click()
    await page.getByRole('button', { name: 'Default' }).click()
    await expect(page.getByTestId('dashboard-downloads-status')).toHaveText('Off')

    await page.getByRole('button', { name: 'Default' }).first().click()
    await page.getByRole('button', { name: 'Second' }).last().click()
    await expect(page.getByTestId('dashboard-downloads-status')).toHaveText('On')
  } finally {
    await request.post(`/api/profiles/${defaultProfileId}/switch`)
    await request.delete(`/api/profiles/${second.id}`)
  }
})

test('settings and home still load without console errors or failed API calls', async ({ page }) => {
  const problems: string[] = []
  page.on('pageerror', (error) => problems.push(error.message))
  page.on('console', (message) => message.type() === 'error' && problems.push(message.text()))
  page.on('response', (response) => response.url().includes('/api/') && response.status() >= 400 && problems.push(`${response.status()} ${response.url()}`))
  for (const route of ['/#/', '/#/settings', '/#/logs']) {
    await page.goto(route)
    await page.waitForLoadState('networkidle')
  }
  expect(problems).toEqual([])
})
