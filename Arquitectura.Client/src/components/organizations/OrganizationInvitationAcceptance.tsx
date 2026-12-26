import { useCallback, useEffect, useRef, useState, type FormEvent } from 'react'
import { Button } from '@/components/ui/button'
import { t, useUiLocale } from '@/lib/uiText'
import { problemMessage } from '@/lib/problem'
import { isCurrentSession } from '@/stores/authStore'
import { parseOrganizationId, type OrganizationFailure } from '@/services/organizationsApi'
import { organizationAdministrationApi } from '@/services/organizationAdministrationApi'

interface Props { epoch: number; userId: number; onRefreshMemberships: () => void }

export function OrganizationInvitationAcceptance({ epoch, userId, onRefreshMemberships }: Props) {
  useUiLocale()
  const operation = useRef<AbortController | null>(null)
  const [open, setOpen] = useState(false)
  const [organizationId, setOrganizationId] = useState('')
  const secretInput = useRef<HTMLInputElement | null>(null)
  const [hasToken, setHasToken] = useState(false)
  const attachSecret = useCallback((input: HTMLInputElement | null) => {
    if (!input) return
    secretInput.current = input
    return () => { input.value = ''; secretInput.current = null }
  }, [])
  const [pending, setPending] = useState(false)
  const [outcome, setOutcome] = useState<OrganizationFailure | 'accepted' | 'invalid' | 'unconfirmed' | null>(null)
  useEffect(() => () => operation.current?.abort(), [])

  function clearSecret() {
    if (secretInput.current) secretInput.current.value = ''
    setHasToken(false)
  }

  async function submit(event: FormEvent) {
    event.preventDefault()
    if (operation.current || !isCurrentSession(epoch)) return
    const id = parseOrganizationId(organizationId.trim())
    const supplied = secretInput.current?.value.trim() ?? ''
    // Never persist the invitation secret or retry a mutation automatically.
    clearSecret()
    if (!id || !/^[0-9a-f]{64}$/.test(supplied)) { setOutcome('invalid'); return }
    const controller = new AbortController()
    operation.current = controller
    setPending(true)
    setOutcome(null)
    const current = () => isCurrentSession(epoch) && operation.current === controller && !controller.signal.aborted
    try {
      const result = await organizationAdministrationApi.accept(id, epoch, controller.signal, supplied)
      if (!current()) return
      if (result.ok) {
        setOutcome('accepted')
        setOrganizationId('')
        onRefreshMemberships()
      } else setOutcome(result)
    } catch {
      // Transport failures can be ambiguous after commit; refresh the memberships rather than retrying.
      if (current()) { setOutcome('unconfirmed'); onRefreshMemberships() }
    } finally {
      if (current()) { operation.current = null; setPending(false) }
    }
  }

  function toggle() {
    if (pending) return
    setOpen(value => !value)
    clearSecret()
    setOutcome(null)
  }

  return <section className="space-y-2 border-t pt-3" aria-label={t('organization.invitationAccept')}>
    <p className="text-sm text-muted-foreground">{t('organization.invitationOwnId', { id: userId })}</p>
    <Button type="button" variant="outline" aria-expanded={open} disabled={pending} onClick={toggle}>
      {t('organization.invitationAccept')}
    </Button>
    {open && <form onSubmit={submit} className="flex flex-col gap-3 max-w-lg">
      <p className="text-sm">{t('organization.invitationAcceptHint')}</p>
      <label className="text-sm">
        {t('organization.invitationOrgId')}
        <input className="block rounded border bg-background p-2 w-full" value={organizationId}
          inputMode="numeric" autoComplete="off" disabled={pending} onChange={event => setOrganizationId(event.target.value)} />
      </label>
      <label className="text-sm">
        {t('organization.invitationReceivedToken')}
        <input className="block rounded border bg-background p-2 w-full" type="password" autoComplete="off"
          spellCheck={false} ref={attachSecret} disabled={pending} onChange={event => setHasToken(Boolean(event.target.value.trim()))} />
      </label>
      <Button type="submit" disabled={pending || !organizationId.trim() || !hasToken}>
        {pending ? t('organization.adminSaving') : t('organization.invitationConfirm')}
      </Button>
      {outcome === 'accepted' && <p role="status">{t('organization.invitationAccepted')}</p>}
      {outcome === 'invalid' && <p role="alert">{t('organization.invitationInvalid')}</p>}
      {outcome === 'unconfirmed' && <p role="alert">{t('organization.invitationUnconfirmed')}</p>}
      {outcome && typeof outcome === 'object' && <p role="alert">{problemMessage(outcome.error, t('organization.invitationInvalid'))}</p>}
    </form>}
  </section>
}
