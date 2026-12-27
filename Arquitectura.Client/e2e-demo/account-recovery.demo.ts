import { test, scene, hold } from './demo-support'
import { expect } from '@playwright/test'
import { createHash, randomBytes, randomUUID } from 'node:crypto'
import { execFileSync } from 'node:child_process'

const container = process.env.AUTH_RECOVERY_E2E_SQL_CONTAINER

// The fixture runs only in the explicitly selected disposable CI database.
// It calls the real issuance procedure, passing a hash, never the raw token.
function issueFixtureToken(email: string, userId: number, sessionId: string, purpose: 1 | 2): string {
  if (!process.env.CI || !container || !/^[a-f0-9]{12,64}$/i.test(container)
      || !Number.isSafeInteger(userId) || userId < 1
      || !/^recovery-browser-[0-9a-f-]+@example\.invalid$/.test(email)
      || !/^[0-9a-f-]{36}$/i.test(sessionId)) {
    throw new Error('Recovery fixture is only available to the disposable CI database.')
  }
  const password = process.env.ConnectionStrings__DefaultConnection?.match(/(?:^|;)Password=([^;]+)/i)?.[1]
  if (!password) throw new Error('Disposable SQL fixture configuration is missing.')

  const token = randomBytes(32).toString('hex').toUpperCase()
  const verifier = 'sha256:' + createHash('sha256').update(token).digest('hex').toUpperCase()
  const sql = `EXEC dbo.sp_User_IssueAccountToken @Purpose=${purpose}, @TokenHash='${verifier}',
    @Email='${email}', @UserId=${userId}, @SessionId='${sessionId}';`
  execFileSync('docker', ['exec', '-i', '-e', 'SQLCMDPASSWORD', container,
    '/opt/mssql-tools18/bin/sqlcmd', '-S', 'localhost', '-U', 'sa', '-C', '-d', 'Arquitectura', '-b', '-r1'], {
    env: { ...process.env, SQLCMDPASSWORD: password },
    input: sql,
    stdio: ['pipe', 'ignore', 'pipe'],
  })
  return token
}

// Synthetic tokens are still credentials for these temporary accounts; keep
// them out of replayable browser trace attachments and screenshots.
test.use({ trace: 'off', screenshot: 'off', video: 'off' })

test.describe('account recovery', () => {
  test('requests a recovery link, verifies an email and resets password through the actual UI', async ({ page, request }) => {
    test.skip(!container, 'Requires the explicit disposable CI SQL fixture.')
    const api = process.env.VITE_API_URL ?? 'http://localhost:8080'
    const email = `recovery-browser-${randomUUID()}@example.invalid`
    const password = randomUUID()
    const replacement = randomUUID()

    const registration = await request.post(`${api}/api/auth/register`, {
      data: { email, password, firstName: 'Recovery', lastName: 'Fixture' },
    })
    expect(registration.status()).toBe(201)
    const account = await registration.json()
    const sid = JSON.parse(Buffer.from(account.accessToken.split('.')[1], 'base64url').toString('utf8')).session_id as string

    await page.goto('/login')
    await scene(page, "Identidad · solicitar recuperación de contraseña")
    await page.getByRole('button', { name: '¿Has olvidado tu contraseña?' }).click()
    await page.getByLabel('Correo electrónico').fill(email)
    await page.getByRole('button', { name: 'Solicitar enlace' }).click()
    await expect(page.getByRole('status')).toContainText('Si la cuenta puede recibir el enlace')
    await page.getByRole('button', { name: 'Volver al inicio de sesión' }).click()

    await scene(page, "Identidad · verificar correo mediante enlace de un solo uso")
    const verification = issueFixtureToken(email, account.user.id, sid, 2)
    await page.goto(`/login#verify=${verification}`)
    await page.getByRole('button', { name: 'Verificar correo electrónico' }).click()
    await expect(page.getByRole('status')).toContainText('Correo verificado')
    await expect.poll(() => page.evaluate(() => window.location.hash === '')).toBe(true)
    await scene(page, "Identidad · correo confirmado; comprobar enlace inválido")

    await page.goto('/login#reset=invalid')
    await page.getByRole('button', { name: 'Restablecer contraseña' }).click()
    await expect(page.getByRole('alert')).toHaveText('El enlace no es válido. Solicita uno nuevo.')
    await expect.poll(() => page.evaluate(() => window.location.hash === '')).toBe(true)

    await scene(page, "Identidad · restablecer contraseña y validar coincidencia")
    const reset = issueFixtureToken(email, account.user.id, sid, 1)
    await page.goto(`/login#reset=${reset}`)
    await page.getByLabel('Nueva contraseña', { exact: true }).fill(replacement)
    await page.getByLabel('Confirmar nueva contraseña', { exact: true }).fill(randomUUID())
    await page.getByRole('button', { name: 'Restablecer contraseña' }).click()
    await expect(page.getByRole('alert')).toHaveText('Las contraseñas nuevas no coinciden.')
    await page.getByRole('combobox', { name: 'Idioma' }).selectOption('en-US')
    await expect(page.getByRole('alert')).toHaveText('The new passwords do not match.')
    await expect(page.getByRole('button', { name: 'Reset password' })).toBeVisible()
    await page.getByRole('combobox', { name: 'Language' }).selectOption('es-ES')
    await expect(page.getByRole('alert')).toHaveText('Las contraseñas nuevas no coinciden.')
    await page.getByLabel('Confirmar nueva contraseña', { exact: true }).fill(replacement)
    await page.getByRole('button', { name: 'Restablecer contraseña' }).click()
    await expect(page.getByRole('status')).toContainText('Contraseña restablecida')
    await expect.poll(() => page.evaluate(() => window.location.hash === '')).toBe(true)

    await scene(page, "Identidad · contraseña restablecida y sesiones anteriores revocadas")
    const revoked = await request.post(`${api}/api/auth/refresh`, { data: { refreshToken: account.refreshToken } })
    expect(revoked.status()).toBe(401)
    await page.getByRole('button', { name: 'Volver al inicio de sesión' }).click()
    await page.getByLabel('Correo electrónico').fill(email)
    await page.getByLabel('Contraseña').fill(replacement)
    await page.locator('form').getByRole('button', { name: 'Iniciar sesión' }).click()
    await expect(page.getByRole('heading', { name: 'Inicio', exact: true })).toBeVisible()
    await expect(page.getByRole('button', { name: 'Solicitar verificación del correo' })).toHaveCount(0)
    await hold(page)
  })
})
