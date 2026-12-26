import { useRef, useState, type FormEvent } from 'react'
import { toast } from 'sonner'
import { Button } from '@/components/ui/button'
import { Dialog, DialogContent, DialogDescription, DialogFooter, DialogHeader, DialogTitle } from '@/components/ui/dialog'
import { Input } from '@/components/ui/input'
import { Label } from '@/components/ui/label'
import { API_BASE } from '@/lib/constants'
import { problemMessage, type ProblemDetails } from '@/lib/problem'
import { t } from '@/lib/uiText'
import { getValidAccessToken, isCurrentSession, useAuthStore } from '@/stores/authStore'

interface Props {
  open: boolean
  onOpenChange: (open: boolean) => void
}

export const changePasswordLabel = 'Cambiar contraseña'

export function ChangePasswordDialog({ open, onOpenChange }: Props) {
  const [pending, setPending] = useState(false)
  const [error, setError] = useState('')
  const formRef = useRef<HTMLFormElement>(null)
  const submitting = useRef(false)

  function setOpen(next: boolean) {
    if (submitting.current) return
    if (!next) {
      formRef.current?.reset()
      setError('')
    }
    onOpenChange(next)
  }

  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (submitting.current) return
    const form = event.currentTarget
    const data = new FormData(form)
    const currentPassword = String(data.get('currentPassword') ?? '')
    const newPassword = String(data.get('newPassword') ?? '')
    if (newPassword !== data.get('confirmPassword')) {
      setError('Las contraseñas nuevas no coinciden.')
      return
    }
    if (currentPassword === newPassword) {
      setError('La contraseña nueva debe ser distinta de la actual.')
      return
    }
    if (!currentPassword || newPassword.length < 8) {
      setError('Introduce la contraseña actual y una nueva de al menos 8 caracteres.')
      return
    }

    submitting.current = true
    setPending(true)
    setError('')
    const epoch = useAuthStore.getState().sessionEpoch
    try {
      const token = await getValidAccessToken(epoch)
      if (!isCurrentSession(epoch)) return
      if (!token) {
        useAuthStore.getState().logout()
        return
      }
      const response = await fetch(`${API_BASE}/api/auth/change-password`, {
        method: 'POST',
        headers: { Authorization: `Bearer ${token}`, 'Content-Type': 'application/json' },
        body: JSON.stringify({ currentPassword, newPassword }),
      })
      if (!isCurrentSession(epoch)) return
      form.reset()
      if (response.status === 204) {
        onOpenChange(false)
        useAuthStore.getState().logout()
        toast.success('Contraseña cambiada. Inicia sesión con la nueva contraseña.')
        return
      }

      if (response.status === 401) {
        useAuthStore.getState().logout()
        toast.error('Tu sesión ya no es válida. Vuelve a iniciar sesión.')
        return
      }
      const problem = await response.json().catch(() => null) as ProblemDetails | null
      if (isCurrentSession(epoch)) {
        setError(problemMessage(problem ?? { status: response.status }, 'No se pudo cambiar la contraseña.'))
      }
    } catch {
      if (isCurrentSession(epoch)) {
        form.reset()
        setError('No se pudo confirmar el cambio. Si se completó, vuelve a iniciar sesión con la nueva contraseña.')
      }
    } finally {
      submitting.current = false
      setPending(false)
    }
  }

  return (
    <Dialog open={open} onOpenChange={setOpen}>
      <DialogContent>
        <DialogHeader>
          <DialogTitle>{changePasswordLabel}</DialogTitle>
          <DialogDescription>Se cerrarán tus sesiones y tendrás que volver a iniciar sesión. Usa al menos 8 caracteres.</DialogDescription>
        </DialogHeader>
        <form ref={formRef} onSubmit={submit} className="space-y-4" noValidate>
          <fieldset disabled={pending} className="space-y-4">
            <div className="space-y-2">
              <Label htmlFor="current-password">Contraseña actual</Label>
              <Input id="current-password" name="currentPassword" type="password" autoComplete="current-password" required />
            </div>
            <div className="space-y-2">
              <Label htmlFor="new-password">Nueva contraseña</Label>
              <Input id="new-password" name="newPassword" type="password" autoComplete="new-password" required minLength={8} />
            </div>
            <div className="space-y-2">
              <Label htmlFor="confirm-password">Confirmar nueva contraseña</Label>
              <Input id="confirm-password" name="confirmPassword" type="password" autoComplete="new-password" required minLength={8} />
            </div>
          </fieldset>
          {error && <p role="alert" className="text-sm text-destructive">{error}</p>}
          <DialogFooter>
            <Button type="button" variant="outline" disabled={pending} onClick={() => setOpen(false)}>{t('common.cancel')}</Button>
            <Button type="submit" disabled={pending}>{pending ? 'Guardando…' : changePasswordLabel}</Button>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  )
}
